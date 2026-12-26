using AlxorCore.Aprobaciones.Dominio;
using AlxorCore.Nucleo.Aplicacion;
using AlxorCore.Nucleo.Autorizacion;
using AlxorCore.Nucleo.Comun;
using AlxorCore.Nucleo.Resultados;
using AlxorCore.Nucleo.Tiempo;

namespace AlxorCore.Aprobaciones.Aplicacion;

/// <summary>Implementación del puerto transversal <see cref="IFlujoAprobaciones"/>.</summary>
public sealed class FlujoAprobaciones : IFlujoAprobaciones
{
    private readonly ReglasDeDocumento _reglas;
    private readonly IRepositorioSolicitudes _solicitudes;
    private readonly IUsuariosDeEmpresa _usuarios;
    private readonly IAvisosDeAprobacion _avisar;
    private readonly IAvisosPeticion _avisos;
    private readonly IUnidadDeTrabajoAprobaciones _unidad;
    private readonly IReloj _reloj;

    public FlujoAprobaciones(ReglasDeDocumento reglas, IRepositorioSolicitudes solicitudes, IUsuariosDeEmpresa usuarios, IAvisosDeAprobacion avisar, IAvisosPeticion avisos,
        IUnidadDeTrabajoAprobaciones unidad, IReloj reloj)
    {
        _reglas = reglas;
        _solicitudes = solicitudes;
        _usuarios = usuarios;
        _avisar = avisar;
        _avisos = avisos;
        _unidad = unidad;
        _reloj = reloj;
    }

    public Task<bool> RequiereAprobacionAsync(Guid empresaId, DocumentoPorAprobar documento, CancellationToken ct = default) => _reglas.RequiereAsync(empresaId, documento, ct);

    public async Task AbrirSolicitudAsync(Guid empresaId, DocumentoPorAprobar documento, Guid documentoId, string referencia, Guid solicitanteUsuarioId, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(documento);

        var regla = await _reglas.AplicableAsync(empresaId, documento, ct).ConfigureAwait(false);
        var nombre = (await _usuarios.NombresAsync([solicitanteUsuarioId], ct).ConfigureAwait(false)).GetValueOrDefault(solicitanteUsuarioId, "Usuario");
        var solicitud = SolicitudAprobacion.Crear(empresaId, documento, documentoId, referencia, regla?.Pasos(documento.Importe) ?? [], new Autor(solicitanteUsuarioId, nombre), _reloj);
        if (solicitud.EsFallo)
        {
            throw new InvalidOperationException(solicitud.Error.Mensaje);
        }

        _solicitudes.Agregar(solicitud.Valor);
        await _unidad.GuardarCambiosAsync(ct).ConfigureAwait(false);

        var plantilla = await _reglas.PlantillaAsync(empresaId, ct).ConfigureAwait(false);
        if (await PedirFirmaAsync(_avisar, solicitud.Valor, plantilla, solicitanteUsuarioId, ct).ConfigureAwait(false) == 0)
        {
            _avisos.Avisar("Ningún otro usuario de la empresa tiene permiso para aprobar documentos.");
        }
    }

    public async Task AnularSolicitudAsync(Guid empresaId, string tipoDocumento, Guid documentoId, CancellationToken ct = default)
    {
        var suyas = await _solicitudes.PendientesDeAsync(empresaId, tipoDocumento, documentoId, ct).ConfigureAwait(false);
        if (suyas.Count == 0)
        {
            return;
        }

        foreach (var solicitud in suyas)
        {
            solicitud.Anular(_reloj);
        }

        await _unidad.GuardarCambiosAsync(ct).ConfigureAwait(false);
    }

    /// <summary>Avisa a quienes pueden dar la firma que toca. Devuelve cuántos son.</summary>
    internal static async Task<int> PedirFirmaAsync(IAvisosDeAprobacion avisar, SolicitudAprobacion solicitud, PlantillaAprobadores plantilla, Guid de, CancellationToken ct)
    {
        if (solicitud.PasoActual is not { } paso)
        {
            return 0;
        }

        var para = plantilla.Para(solicitud, paso).Select(x => x.Usuario).ToList();
        if (para.Count > 0)
        {
            var firma = solicitud.Pasos.Count > 1 ? $" Firma {paso.Nivel} de {solicitud.Pasos.Count}{(paso.Nombre is { } n ? $" ({n})" : string.Empty)}." : string.Empty;
            await avisar.AvisarAsync(solicitud, de, para, $"Pendiente de aprobación: {solicitud.Referencia}",
                $"{TiposAprobacion.Nombre(solicitud.TipoDocumento)} de {Redondeo.Formatear(solicitud.Importe)} €, solicitada por {solicitud.SolicitanteNombre}.{firma}", ct).ConfigureAwait(false);
        }

        return para.Count;
    }
}

/// <summary>Lista y enseña las solicitudes con sus firmas.</summary>
public sealed class ConsultaSolicitudes
{
    /// <summary>Las que se listan como mucho de una vez.</summary>
    public const int Maximo = 1000;

    private readonly IRepositorioSolicitudes _solicitudes;
    private readonly ReglasDeDocumento _reglas;
    private readonly IUsuariosDeEmpresa _usuarios;
    private readonly IPermisosUsuario _permisos;
    private readonly IConsultaCentrosCoste _centros;

    public ConsultaSolicitudes(IRepositorioSolicitudes solicitudes, ReglasDeDocumento reglas, IUsuariosDeEmpresa usuarios, IPermisosUsuario permisos, IConsultaCentrosCoste centros)
    {
        _centros = centros;
        _solicitudes = solicitudes;
        _reglas = reglas;
        _usuarios = usuarios;
        _permisos = permisos;
    }

    /// <summary>Quien ni aprueba ni configura las aprobaciones solo ve las que ha pedido.</summary>
    private bool VeTodas => _permisos.Tiene(Permisos.AprobacionAprobar) || _permisos.Tiene(Permisos.AprobacionConfigurar);

    public async Task<IReadOnlyList<SolicitudAprobacionDto>> ListarAsync(Guid empresaId, FiltroSolicitudes filtro, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(filtro);

        var yo = await YoAsync(ct).ConfigureAwait(false);
        var lista = await ConFirmasAsync(empresaId, await _solicitudes.ListarAsync(empresaId, filtro.PorFirmar ? filtro with { Estado = nameof(EstadoAprobacion.Pendiente) } : filtro,
            filtro.Mias || !VeTodas ? yo : null, Maximo, ct).ConfigureAwait(false), yo, ct).ConfigureAwait(false);
        return filtro.PorFirmar ? lista.Where(s => s.PuedoResolver).ToList() : lista;
    }

    public async Task<SolicitudAprobacionDto?> ObtenerAsync(Guid empresaId, Guid id, CancellationToken ct = default)
    {
        var yo = await YoAsync(ct).ConfigureAwait(false);
        return await _solicitudes.ObtenerAsync(empresaId, id, ct).ConfigureAwait(false) is { } s && (VeTodas || s.SolicitanteUsuarioId == yo)
            ? (await ConFirmasAsync(empresaId, [s], yo, ct).ConfigureAwait(false))[0] : null;
    }

    /// <summary>Las de un documento, con sus firmas: las ve quien puede ver el documento.</summary>
    public async Task<IReadOnlyList<SolicitudAprobacionDto>> DeDocumentoAsync(Guid empresaId, string tipoDocumento, Guid documentoId, CancellationToken ct = default) =>
        await ConFirmasAsync(empresaId, await _solicitudes.DeDocumentoAsync(empresaId, TiposAprobacion.Normalizar(tipoDocumento) ?? string.Empty, documentoId, ct).ConfigureAwait(false),
            await YoAsync(ct).ConfigureAwait(false), ct).ConfigureAwait(false);

    /// <summary>Las de un documento que ha solicitado quien pregunta.</summary>
    public async Task<IReadOnlyList<SolicitudAprobacionDto>> MiasDeDocumentoAsync(Guid empresaId, string tipoDocumento, Guid documentoId, CancellationToken ct = default)
    {
        var yo = await YoAsync(ct).ConfigureAwait(false);
        return (await DeDocumentoAsync(empresaId, tipoDocumento, documentoId, ct).ConfigureAwait(false)).Where(s => s.SolicitanteUsuarioId == yo).ToList();
    }

    private async Task<Guid> YoAsync(CancellationToken ct) => (await _usuarios.ActualAsync(ct).ConfigureAwait(false)).Id ?? Guid.Empty;

    internal async Task<IReadOnlyList<SolicitudAprobacionDto>> ConFirmasAsync(Guid empresaId, IReadOnlyList<SolicitudAprobacion> lista, Guid yo, CancellationToken ct)
    {
        if (lista.Count == 0)
        {
            return [];
        }

        var plantilla = lista.Any(s => s.PasoActual is not null) ? await _reglas.PlantillaAsync(empresaId, ct).ConfigureAwait(false) : new PlantillaAprobadores([], []);
        var ids = lista.SelectMany(s => s.Pasos.SelectMany(p => p.Aprobadores.Append(p.Firma?.EnNombreDe ?? Guid.Empty)).Append(s.SolicitanteUsuarioId)).Concat(plantilla.ConPermiso).Where(i => i != Guid.Empty).ToHashSet();
        var nombres = await _usuarios.NombresAsync(ids, ct).ConfigureAwait(false);
        var centros = await GestionReglas.CentrosAsync(_centros, empresaId, lista.Any(s => s.CentroCosteId is not null), ct).ConfigureAwait(false);
        string Nombre(Guid id) => nombres.GetValueOrDefault(id, "Usuario");

        return lista.Select(s =>
        {
            var actual = s.PasoActual;
            var firman = actual is null ? [] : plantilla.Para(s, actual);
            return new SolicitudAprobacionDto(s.Id, s.TipoDocumento, s.DocumentoId, s.Referencia, s.Importe, s.SolicitanteUsuarioId, s.Estado.ToString(), s.AprobadorUsuarioId, s.Motivo, s.CreadoEn, s.ResueltaEn)
            {
                TipoNombre = TiposAprobacion.Nombre(s.TipoDocumento),
                SolicitanteNombre = s.SolicitanteNombre ?? Nombre(s.SolicitanteUsuarioId),
                CentroCosteId = s.CentroCosteId,
                CentroCoste = s.CentroCosteId is { } centro ? centros.GetValueOrDefault(centro) : null,
                PuedoResolver = firman.Any(f => f.Usuario == yo),
                Incidencia = s.Incidencia,
                Pasos = s.Pasos.Select(p => new PasoAprobacionDto(p.Nivel, p.Nombre,
                    p.Firma is { } f ? f.Aprobado ? "Aprobado" : "Rechazado" : p == actual ? "Pendiente" : actual is not null ? "EnEspera" : "SinFirmar",
                    (p == actual ? firman.Select(x => x.EnNombreDe is { } otro ? $"{Nombre(x.Usuario)} (sustituye a {Nombre(otro)})" : Nombre(x.Usuario)) : p.Aprobadores.Select(Nombre)).Order(StringComparer.Ordinal).ToList(),
                    p.Firma?.Nombre, p.Firma?.EnNombreDe is { } por ? Nombre(por) : null, p.Firma?.En, p.Firma?.Comentario)).ToList(),
            };
        }).ToList();
    }
}

/// <summary>Firma o rechaza una solicitud y, cuando se resuelve, lleva la decisión a su documento y avisa a quien la pidió.</summary>
public sealed class ResolverSolicitud
{
    private const string SinAplicar = "El documento no se ha actualizado con la aprobación.";

    private readonly IRepositorioSolicitudes _solicitudes;
    private readonly ReglasDeDocumento _reglas;
    private readonly ConsultaSolicitudes _consulta;
    private readonly IUsuariosDeEmpresa _usuarios;
    private readonly IEnumerable<IAplicadorResolucionAprobacion> _aplicadores;
    private readonly IAvisosDeAprobacion _avisar;
    private readonly IAvisosPeticion _avisos;
    private readonly IUnidadDeTrabajoAprobaciones _unidad;
    private readonly IReloj _reloj;

    public ResolverSolicitud(IRepositorioSolicitudes solicitudes, ReglasDeDocumento reglas, ConsultaSolicitudes consulta, IUsuariosDeEmpresa usuarios,
        IEnumerable<IAplicadorResolucionAprobacion> aplicadores, IAvisosDeAprobacion avisar, IAvisosPeticion avisos, IUnidadDeTrabajoAprobaciones unidad, IReloj reloj)
    {
        _solicitudes = solicitudes;
        _reglas = reglas;
        _consulta = consulta;
        _usuarios = usuarios;
        _aplicadores = aplicadores;
        _avisar = avisar;
        _avisos = avisos;
        _unidad = unidad;
        _reloj = reloj;
    }

    public Task<Resultado<SolicitudAprobacionDto>> AprobarAsync(Guid empresaId, Guid id, string? comentario, CancellationToken ct = default) =>
        ResolverAsync(empresaId, id, (s, quien, plantilla) => s.Aprobar(quien, plantilla, comentario, _reloj), ct);

    public Task<Resultado<SolicitudAprobacionDto>> RechazarAsync(Guid empresaId, Guid id, string? motivo, CancellationToken ct = default) =>
        ResolverAsync(empresaId, id, (s, quien, plantilla) => s.Rechazar(quien, plantilla, motivo, _reloj), ct);

    /// <summary>Vuelve a llevar al documento una aprobación que no pudo seguir adelante o, si ya no interesa, lo descarta.</summary>
    public async Task<Resultado<SolicitudAprobacionDto>> ReintentarAsync(Guid empresaId, Guid id, bool descartar, CancellationToken ct = default)
    {
        await _unidad.BloquearAsync(Turnos.De("aprobacion", id), ct).ConfigureAwait(false);
        if (await _solicitudes.ObtenerAsync(empresaId, id, ct).ConfigureAwait(false) is not { } solicitud)
        {
            return NoExiste();
        }

        if (solicitud.Incidencia is null)
        {
            return Resultado.Fallo<SolicitudAprobacionDto>(Error.Conflicto("aprobacion.sin_incidencia", "La solicitud no tiene ninguna incidencia por resolver."));
        }

        await AplicarAsync(solicitud, descartar, ct).ConfigureAwait(false);
        return await VistaAsync(solicitud, ct).ConfigureAwait(false);
    }

    private async Task<Resultado<SolicitudAprobacionDto>> ResolverAsync(Guid empresaId, Guid id, Func<SolicitudAprobacion, Autor, PlantillaAprobadores, Resultado> accion, CancellationToken ct)
    {
        await _unidad.BloquearAsync(Turnos.De("aprobacion", id), ct).ConfigureAwait(false);
        if (await _solicitudes.ObtenerAsync(empresaId, id, ct).ConfigureAwait(false) is not { } solicitud)
        {
            return NoExiste();
        }

        var yo = await _usuarios.ActualAsync(ct).ConfigureAwait(false);
        var plantilla = await _reglas.PlantillaAsync(empresaId, ct).ConfigureAwait(false);
        if (accion(solicitud, yo, plantilla) is { EsFallo: true, Error: var error })
        {
            return Resultado.Fallo<SolicitudAprobacionDto>(error);
        }

        if (solicitud.Estado is EstadoAprobacion.Pendiente)
        {
            await _unidad.GuardarCambiosAsync(ct).ConfigureAwait(false);
            await FlujoAprobaciones.PedirFirmaAsync(_avisar, solicitud, plantilla, yo.Id!.Value, ct).ConfigureAwait(false);
            return await VistaAsync(solicitud, ct).ConfigureAwait(false);
        }

        // La decisión se guarda antes de llevarla al documento: si algo falla por el camino, la solicitud lo dice y se puede volver a intentar.
        solicitud.AnotarIncidencia(SinAplicar);
        await _unidad.GuardarCambiosAsync(ct).ConfigureAwait(false);
        await _unidad.BloquearAsync(Turnos.De("aprobacion", id), ct).ConfigureAwait(false);
        await AplicarAsync(solicitud, descartar: false, ct).ConfigureAwait(false);

        var aprobada = solicitud.Estado is EstadoAprobacion.Aprobada;
        var porque = aprobada ? solicitud.Incidencia is { } incidencia ? $" {incidencia}" : string.Empty : $" Motivo: {solicitud.Motivo}";
        await _avisar.AvisarAsync(solicitud, yo.Id!.Value, [solicitud.SolicitanteUsuarioId], $"{(aprobada ? "Aprobación concedida" : "Aprobación denegada")}: {solicitud.Referencia}",
            $"{TiposAprobacion.Nombre(solicitud.TipoDocumento)} de {Redondeo.Formatear(solicitud.Importe)} €, {(aprobada ? "aprobada" : "rechazada")} por {yo.Nombre}.{porque}", ct).ConfigureAwait(false);
        return await VistaAsync(solicitud, ct).ConfigureAwait(false);
    }

    /// <summary>Propaga la decisión al documento de origen. Cada aplicador actúa solo sobre su tipo de documento.</summary>
    private async Task AplicarAsync(SolicitudAprobacion solicitud, bool descartar, CancellationToken ct)
    {
        string? incidencia = null;
        foreach (var aplicador in _aplicadores)
        {
            var resultado = await aplicador.AplicarAsync(solicitud.EmpresaId, solicitud.TipoDocumento, solicitud.DocumentoId, !descartar && solicitud.Estado is EstadoAprobacion.Aprobada, ct).ConfigureAwait(false);
            if (resultado.EsFallo)
            {
                incidencia = resultado.Error.Mensaje;
            }
        }

        if (incidencia is null && descartar)
        {
            solicitud.Descartar(_reloj);
        }

        solicitud.AnotarIncidencia(incidencia);
        if (incidencia is not null)
        {
            _avisos.Avisar(solicitud.Estado is EstadoAprobacion.Aprobada && !descartar
                ? $"El documento está aprobado, pero no ha podido seguir adelante: {incidencia}" : $"El documento no se ha podido actualizar: {incidencia}");
        }

        await _unidad.GuardarCambiosAsync(ct).ConfigureAwait(false);
    }

    private async Task<Resultado<SolicitudAprobacionDto>> VistaAsync(SolicitudAprobacion solicitud, CancellationToken ct) =>
        Resultado.Ok((await _consulta.ConFirmasAsync(solicitud.EmpresaId, [solicitud], (await _usuarios.ActualAsync(ct).ConfigureAwait(false)).Id ?? Guid.Empty, ct).ConfigureAwait(false))[0]);

    private static Resultado<SolicitudAprobacionDto> NoExiste() => Resultado.Fallo<SolicitudAprobacionDto>(Error.NoEncontrado("aprobacion.no_encontrada", "La solicitud no existe."));
}
