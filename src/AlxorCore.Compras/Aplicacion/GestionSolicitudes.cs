using AlxorCore.Catalogo.Aplicacion;
using AlxorCore.Compras.Dominio;
using AlxorCore.Nucleo.Aplicacion;
using AlxorCore.Nucleo.Autorizacion;
using AlxorCore.Nucleo.Comun;
using AlxorCore.Nucleo.Multiempresa;
using AlxorCore.Nucleo.Resultados;
using AlxorCore.Nucleo.Tiempo;
using AlxorCore.Organizacion.Aplicacion.CasosDeUso;
using AlxorCore.Organizacion.Aplicacion.Puertos;
using AlxorCore.Organizacion.Dominio;

namespace AlxorCore.Compras.Aplicacion;

/// <summary>Las solicitudes de compra que se pueden consultar: quien solo solicita, las suyas.</summary>
public sealed class ConsultarSolicitudes
{
    private readonly IRepositorioSolicitudes _solicitudes;
    private readonly IConsultaCentrosCoste _centros;
    private readonly IUsuariosDeEmpresa _usuarios;
    private readonly IPermisosUsuario _permisos;
    private readonly IRepositorioPeticionesOferta _peticiones;

    public ConsultarSolicitudes(IRepositorioSolicitudes solicitudes, IConsultaCentrosCoste centros, IUsuariosDeEmpresa usuarios, IPermisosUsuario permisos, IRepositorioPeticionesOferta peticiones)
    {
        _peticiones = peticiones;
        _solicitudes = solicitudes;
        _centros = centros;
        _usuarios = usuarios;
        _permisos = permisos;
    }

    public async Task<IReadOnlyList<SolicitudDto>> ListarAsync(Guid empresaId, CancellationToken ct = default)
    {
        var todas = await _solicitudes.ListarAsync(empresaId, await SoloDeAsync(ct).ConfigureAwait(false), ct).ConfigureAwait(false);
        var pedidos = await PedidosAsync(empresaId, todas, ct).ConfigureAwait(false);
        return todas.Select(s => SolicitudDto.Desde(s, pedidos)).ToList();
    }

    /// <param name="mias">Solo las de quien pregunta.</param>
    public async Task<ListaSolicitudesCompra> BuscarAsync(Guid empresaId, FiltroSolicitudesCompra filtro, bool mias, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(filtro);
        var soloDe = mias ? await YoAsync(ct).ConfigureAwait(false) : await SoloDeAsync(ct).ConfigureAwait(false);
        var encontradas = await _solicitudes.BuscarAsync(empresaId, filtro with { SolicitanteId = soloDe ?? filtro.SolicitanteId }, ct).ConfigureAwait(false);
        var suyas = encontradas.Take(FiltroSolicitudesCompra.Maximo).ToList();
        var pedidos = await PedidosAsync(empresaId, suyas, ct).ConfigureAwait(false);
        var centros = await CentrosAsync(empresaId, ct).ConfigureAwait(false);
        return new ListaSolicitudesCompra(suyas.Select(s => Resumen(SolicitudDto.Desde(s, pedidos), centros)).ToList(), encontradas.Count > FiltroSolicitudesCompra.Maximo);
    }

    public async Task<Resultado<SolicitudDto>> ObtenerAsync(Guid empresaId, Guid id, CancellationToken ct = default)
    {
        var solicitud = await _solicitudes.ObtenerAsync(empresaId, id, ct).ConfigureAwait(false);
        return solicitud is null || (await SoloDeAsync(ct).ConfigureAwait(false) is { } yo && !solicitud.EsDe(yo)) ? Resultado.Fallo<SolicitudDto>(NoExiste())
            : Resultado.Ok(await DtoAsync(solicitud, ct).ConfigureAwait(false));
    }

    /// <summary>Lo aprobado que falta por pedir, lo urgente y lo que antes hace falta primero.</summary>
    public async Task<IReadOnlyList<LineaPorPedirDto>> PorPedirAsync(Guid empresaId, CancellationToken ct = default)
    {
        var suyas = await _solicitudes.PorPedirAsync(empresaId, ct).ConfigureAwait(false);
        var pedidos = await PedidosAsync(empresaId, suyas, ct).ConfigureAwait(false);
        var ofertas = await PeticionesAsync(empresaId, suyas, ct).ConfigureAwait(false);
        var centros = await CentrosAsync(empresaId, ct).ConfigureAwait(false);
        return suyas.SelectMany(s => s.Lineas.Select(l => new LineaPorPedirDto(l.Id, s.Id, s.NumeroCompleto, s.Fecha, s.Solicitante, s.Urgente, s.CentroCosteId, Nombre(centros, s.CentroCosteId), s.AlmacenNombre,
                l.ProductoId, l.Descripcion, l.Unidad, l.Cantidad, l.Pendiente(pedidos[l.Id].Sum(p => p.EnStock)), l.PrecioEstimado, l.ProveedorId, l.ProveedorTexto, l.FechaNecesaria ?? s.FechaNecesaria)
                { PeticionesOferta = [.. ofertas[l.Id]] }))
            .Where(l => l.Pendiente > 0m)
            .OrderByDescending(l => l.Urgente).ThenBy(l => l.FechaNecesaria ?? DateOnly.MaxValue).ThenBy(l => l.Solicitud, StringComparer.Ordinal).ToList();
    }

    internal async Task<SolicitudDto> DtoAsync(SolicitudCompra solicitud, CancellationToken ct)
    {
        var dto = SolicitudDto.Desde(solicitud, await PedidosAsync(solicitud.EmpresaId, [solicitud], ct).ConfigureAwait(false));
        var ofertas = await PeticionesAsync(solicitud.EmpresaId, [solicitud], ct).ConfigureAwait(false);
        return dto with
        {
            Lineas = dto.Lineas.Select(l => l with { PeticionesOferta = [.. ofertas[l.Id]] }).ToList(),
            CentroCoste = Nombre(await CentrosAsync(solicitud.EmpresaId, ct).ConfigureAwait(false), solicitud.CentroCosteId),
        };
    }

    internal static Error NoExiste() => Error.NoEncontrado("solicitud.no_encontrada", "No se encontró la solicitud.");

    private async Task<Guid?> YoAsync(CancellationToken ct) => (await _usuarios.ActualAsync(ct).ConfigureAwait(false)).Id ?? Guid.Empty;

    // Null = las de todos.
    private async Task<Guid?> SoloDeAsync(CancellationToken ct) => _permisos.Tiene(Permisos.CompraLeer) ? null : await YoAsync(ct).ConfigureAwait(false);

    private async Task<ILookup<Guid, PedidoDeLinea>> PedidosAsync(Guid empresaId, IReadOnlyList<SolicitudCompra> solicitudes, CancellationToken ct) =>
        (await _solicitudes.PedidosDeLineasAsync(empresaId, solicitudes.SelectMany(s => s.Lineas).Select(l => l.Id).ToList(), ct).ConfigureAwait(false)).ToLookup(p => p.LineaSolicitudId);

    private async Task<ILookup<Guid, DocumentoDeFacturaDto>> PeticionesAsync(Guid empresaId, IReadOnlyList<SolicitudCompra> solicitudes, CancellationToken ct) =>
        (await _peticiones.DeSolicitudesAsync(empresaId, solicitudes.SelectMany(s => s.Lineas).Select(l => l.Id).ToList(), ct).ConfigureAwait(false))
            .ToLookup(p => p.LineaSolicitudId, p => new DocumentoDeFacturaDto(p.Id, p.Numero, p.Fecha));

    private async Task<Dictionary<Guid, string>> CentrosAsync(Guid empresaId, CancellationToken ct) =>
        (await _centros.ListarAsync(empresaId, ct).ConfigureAwait(false)).ToDictionary(c => c.Id, c => c.Texto);

    private static string? Nombre(Dictionary<Guid, string> centros, Guid? id) => id is { } suyo ? centros.GetValueOrDefault(suyo) : null;

    private static SolicitudCompraResumen Resumen(SolicitudDto s, Dictionary<Guid, string> centros) => new(s.Id, s.Numero, s.Fecha, s.Situacion, s.Solicitante, s.FechaNecesaria, s.Urgente, s.CentroCosteId,
        Nombre(centros, s.CentroCosteId), s.AlmacenNombre, s.Justificacion, s.Lineas.Count, string.Join(", ", s.Lineas.Take(3).Select(l => l.Descripcion)) + (s.Lineas.Count > 3 ? "…" : string.Empty), s.Total,
        s.Lineas.SelectMany(l => l.Pedidos).Select(p => p.Numero).Distinct().ToList());
}

/// <summary>Hace y cambia solicitudes de compra. Quien solo solicita, las suyas.</summary>
public sealed class PrepararSolicitud
{
    private readonly IRepositorioSolicitudes _solicitudes;
    private readonly ConsultarSolicitudes _consulta;
    private readonly DecidirSolicitud _decidir;
    private readonly CabecerasDePedido _cabeceras;
    private readonly IConsultaProductos _productos;
    private readonly MaestroUnidades _unidades;
    private readonly PreciosDeCompra _precios;
    private readonly ImputacionCentros _centros;
    private readonly IResolverSerie _series;
    private readonly IUsuariosDeEmpresa _usuarios;
    private readonly IContextoEmpresa _contexto;
    private readonly IUnidadDeTrabajoCompras _unidad;
    private readonly IReloj _reloj;

    public PrepararSolicitud(IRepositorioSolicitudes solicitudes, ConsultarSolicitudes consulta, DecidirSolicitud decidir, CabecerasDePedido cabeceras, IConsultaProductos productos, MaestroUnidades unidades,
        PreciosDeCompra precios, ImputacionCentros centros, IResolverSerie series, IUsuariosDeEmpresa usuarios, IContextoEmpresa contexto, IUnidadDeTrabajoCompras unidad, IReloj reloj)
    {
        _solicitudes = solicitudes;
        _consulta = consulta;
        _decidir = decidir;
        _cabeceras = cabeceras;
        _productos = productos;
        _unidades = unidades;
        _precios = precios;
        _centros = centros;
        _series = series;
        _usuarios = usuarios;
        _contexto = contexto;
        _unidad = unidad;
        _reloj = reloj;
    }

    public async Task<Resultado<SolicitudDto>> CrearAsync(Guid empresaId, CrearSolicitudComando c, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(c);
        var fecha = c.Fecha ?? _reloj.Hoy;
        var almacen = await CabeceraAsync(empresaId, c, null, ct).ConfigureAwait(false);
        if (almacen.EsFallo)
        {
            return No(almacen.Error);
        }

        var lineas = await LineasAsync(empresaId, c, fecha, null, ct).ConfigureAwait(false);
        if (lineas.EsFallo)
        {
            return No(lineas.Error);
        }

        var serie = await _series.ParaAsync(empresaId, TipoDocumento.SolicitudCompra, fecha.Year, c.Serie, null, c.CentroCosteId, ct).ConfigureAwait(false);
        if (serie.EsFallo)
        {
            return No(serie.Error);
        }

        var numero = await _solicitudes.SiguienteNumeroAsync(empresaId, serie.Valor, ct).ConfigureAwait(false);
        var creada = SolicitudCompra.Crear(empresaId, fecha, serie.Valor.PrefijoONulo, numero, await _usuarios.ActualAsync(ct).ConfigureAwait(false), lineas.Valor, _reloj);
        if (creada.EsFallo)
        {
            return No(creada.Error);
        }

        var solicitud = creada.Valor;
        if (Cabecera(solicitud, c, almacen.Valor) is { EsFallo: true } noVale)
        {
            return No(noVale.Error);
        }

        _solicitudes.Agregar(solicitud);
        return await GuardarAsync(solicitud, c.Enviar, ct).ConfigureAwait(false);
    }

    public async Task<Resultado<SolicitudDto>> CambiarAsync(Guid empresaId, Guid id, CrearSolicitudComando c, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(c);
        await _unidad.BloquearAsync(Turnos.Compras(empresaId), ct).ConfigureAwait(false);
        if (await _decidir.SuyaAsync(empresaId, id, ct).ConfigureAwait(false) is not { } solicitud)
        {
            return No(ConsultarSolicitudes.NoExiste());
        }

        var almacen = await CabeceraAsync(empresaId, c, solicitud, ct).ConfigureAwait(false);
        if (almacen.EsFallo)
        {
            return No(almacen.Error);
        }

        var lineas = await LineasAsync(empresaId, c, solicitud.Fecha, solicitud, ct).ConfigureAwait(false);
        if (lineas.EsFallo)
        {
            return No(lineas.Error);
        }

        // Una rechazada se corrige y vuelve a empezar.
        if (solicitud.Estado is EstadoSolicitud.Rechazada)
        {
            solicitud.VolverABorrador(conPedidos: false);
        }

        if (solicitud.CambiarLineas(lineas.Valor) is { EsFallo: true } noCambia)
        {
            return No(noCambia.Error);
        }

        return Cabecera(solicitud, c, almacen.Valor) is { EsFallo: true } noVale ? No(noVale.Error) : await GuardarAsync(solicitud, c.Enviar, ct).ConfigureAwait(false);
    }

    private async Task<Resultado<SolicitudDto>> GuardarAsync(SolicitudCompra solicitud, bool enviar, CancellationToken ct)
    {
        var despues = enviar ? await _decidir.EnviarSinGuardarAsync(solicitud, ct).ConfigureAwait(false) : Resultado.Ok(TrasEnviar.Nada);
        if (despues.EsFallo)
        {
            return No(despues.Error);
        }

        await _unidad.GuardarCambiosAsync(ct).ConfigureAwait(false);
        await _decidir.TrasGuardarAsync(solicitud, despues.Valor, ct).ConfigureAwait(false);
        return Resultado.Ok(await _consulta.DtoAsync(solicitud, ct).ConfigureAwait(false));
    }

    private async Task<Resultado<DeMaestro>> CabeceraAsync(Guid empresaId, CrearSolicitudComando c, SolicitudCompra? actual, CancellationToken ct) =>
        await _centros.ComprobarAsync(empresaId, c.CentroCosteId, actual?.CentroCosteId, ct).ConfigureAwait(false) is { } centro ? Resultado.Fallo<DeMaestro>(centro)
            : await _cabeceras.AlmacenAsync(c.AlmacenId, new DeMaestro(actual?.AlmacenId, actual?.AlmacenNombre), ct).ConfigureAwait(false);

    private static Resultado Cabecera(SolicitudCompra solicitud, CrearSolicitudComando c, DeMaestro almacen) =>
        solicitud.EstablecerCabecera(c.FechaNecesaria, c.Urgente, c.CentroCosteId, almacen.Id, almacen.Nombre, c.Justificacion, c.Notas);

    // Completa las líneas con lo que dejan sin decir: descripción, unidad, proveedor habitual y precio.
    private async Task<Resultado<IReadOnlyList<DatosLineaSolicitud>>> LineasAsync(Guid empresaId, CrearSolicitudComando c, DateOnly fecha, SolicitudCompra? actual, CancellationToken ct)
    {
        var suyas = actual?.Lineas.ToDictionary(l => l.Id) ?? [];
        var lineas = c.Lineas ?? [];
        var nuevos = lineas.Where(l => l.ProductoId is not null && !(l.Id is { } id && suyas.GetValueOrDefault(id)?.ProductoId == l.ProductoId)).Select(l => l.ProductoId);
        if (await ArticuloEnDocumento.ComprobarCompraAsync(_productos, nuevos, ct).ConfigureAwait(false) is { } articulo)
        {
            return Resultado.Fallo<IReadOnlyList<DatosLineaSolicitud>>(articulo);
        }

        var preparadas = new List<DatosLineaSolicitud>(lineas.Count);
        foreach (var l in lineas)
        {
            var suya = l.Id is { } id ? suyas.GetValueOrDefault(id) : null;
            var producto = l.ProductoId is { } p ? await _productos.ObtenerAsync(p, ct).ConfigureAwait(false) : null;
            var texto = l.ProveedorTexto ?? c.ProveedorSugerido;
            var suProveedor = l.ProveedorId ?? (string.IsNullOrWhiteSpace(texto) ? producto?.ProveedorHabitualId : null);
            var proveedor = suProveedor is { } elegido && elegido != Guid.Empty ? await _cabeceras.ProveedorAsync(elegido, ct).ConfigureAwait(false) : null;
            if (l.ProveedorId is { } pedido && pedido != Guid.Empty && proveedor is null)
            {
                return Resultado.Fallo<IReadOnlyList<DatosLineaSolicitud>>(Error.Validacion("proveedor.no_encontrado", "El proveedor no existe."));
            }

            // Uno de baja no se propone; el que ya estaba se queda.
            proveedor = proveedor is { Activo: false } && suya?.ProveedorId != proveedor.Id ? null : proveedor;
            var datos = new DatosLineaSolicitud(l.ProductoId, l.Descripcion ?? producto?.Nombre ?? string.Empty, l.Cantidad, l.Unidad, 1m, l.PrecioEstimado, proveedor?.Id, proveedor?.Nombre ?? texto, l.FechaNecesaria) { LineaId = l.Id };
            if (producto is not null)
            {
                var unidad = await UnidadesDePedido.ResolverAsync(_unidades, _contexto.GrupoId, producto, l.Unidad, ct).ConfigureAwait(false);
                if (unidad.EsFallo)
                {
                    return Resultado.Fallo<IReadOnlyList<DatosLineaSolicitud>>(unidad.Error);
                }

                var propuesta = await _precios.ProponerAsync(empresaId, producto, proveedor?.Id, unidad.Valor, l.Cantidad, fecha, null, ct).ConfigureAwait(false);
                datos = datos with
                {
                    Unidad = propuesta.Unidad, Factor = suya is not null && suya.ProductoId == producto.Id && suya.Unidad == propuesta.Unidad ? suya.FactorUnidad : producto.FactorDe(propuesta.Unidad),
                    PrecioEstimado = l.PrecioEstimado ?? (propuesta.PrecioNeto > 0m ? propuesta.PrecioNeto : null),
                };
            }

            preparadas.Add(datos);
        }

        return Resultado.Ok<IReadOnlyList<DatosLineaSolicitud>>(preparadas);
    }

    private static Resultado<SolicitudDto> No(Error error) => Resultado.Fallo<SolicitudDto>(error);
}

/// <summary>Lo que hay que hacer después de guardar una solicitud que se ha enviado.</summary>
/// <param name="Firmar">Abrir su solicitud de aprobación.</param>
/// <param name="AvisarACompras">Nadie la ha de firmar: la aprueba Compras.</param>
internal sealed record TrasEnviar(bool Firmar = false, bool AvisarACompras = false)
{
    public static readonly TrasEnviar Nada = new();
}

/// <summary>Envía, aprueba, rechaza, anula y cierra las solicitudes de compra. Si hay una regla de aprobación para su importe, la firman quienes diga; si no, la aprueba quien gestiona las compras.</summary>
public sealed class DecidirSolicitud
{
    /// <summary>Código de tipo de documento usado en las reglas de aprobación.</summary>
    public const string TipoDocumentoAprobacion = "SolicitudCompra";

    private const int MaximoAvisados = 20;

    private readonly IRepositorioSolicitudes _solicitudes;
    private readonly ConsultarSolicitudes _consulta;
    private readonly IFlujoAprobaciones _aprobaciones;
    private readonly GestionAvisos _mensajes;
    private readonly IUsuariosDeEmpresa _usuarios;
    private readonly IPermisosUsuario _permisos;
    private readonly IContextoEmpresa _contexto;
    private readonly IAvisosPeticion _avisos;
    private readonly IUnidadDeTrabajoCompras _unidad;
    private readonly IReloj _reloj;

    public DecidirSolicitud(IRepositorioSolicitudes solicitudes, ConsultarSolicitudes consulta, IFlujoAprobaciones aprobaciones, GestionAvisos mensajes, IUsuariosDeEmpresa usuarios, IPermisosUsuario permisos,
        IContextoEmpresa contexto, IAvisosPeticion avisos, IUnidadDeTrabajoCompras unidad, IReloj reloj)
    {
        _solicitudes = solicitudes;
        _consulta = consulta;
        _aprobaciones = aprobaciones;
        _mensajes = mensajes;
        _usuarios = usuarios;
        _permisos = permisos;
        _contexto = contexto;
        _avisos = avisos;
        _unidad = unidad;
        _reloj = reloj;
    }

    public async Task<Resultado<SolicitudDto>> EnviarAsync(Guid empresaId, Guid id, CancellationToken ct = default)
    {
        if (await LeerAsync(empresaId, id, ct).ConfigureAwait(false) is not { } solicitud)
        {
            return No(ConsultarSolicitudes.NoExiste());
        }

        var despues = await EnviarSinGuardarAsync(solicitud, ct).ConfigureAwait(false);
        return despues.EsFallo ? No(despues.Error) : await GuardarAsync(solicitud, despues.Valor, ct).ConfigureAwait(false);
    }

    /// <summary>La aprueba quien gestiona las compras. Si su importe pide firmas, la deja pendiente de ellas.</summary>
    public async Task<Resultado<SolicitudDto>> AprobarAsync(Guid empresaId, Guid id, CancellationToken ct = default)
    {
        if (await LeerAsync(empresaId, id, ct).ConfigureAwait(false) is not { } solicitud)
        {
            return No(ConsultarSolicitudes.NoExiste());
        }

        if (solicitud.Estado is EstadoSolicitud.Borrador)
        {
            var enviada = await EnviarSinGuardarAsync(solicitud, ct).ConfigureAwait(false);
            return enviada.EsFallo ? No(enviada.Error) : await GuardarAsync(solicitud, enviada.Valor, ct).ConfigureAwait(false);
        }

        if (solicitud.Estado is EstadoSolicitud.PendienteAprobacion && await RequiereFirmasAsync(solicitud, ct).ConfigureAwait(false))
        {
            return No(Error.Conflicto("solicitud.requiere_firma", $"La solicitud {solicitud.NumeroCompleto} requiere la firma de sus aprobadores."));
        }

        var esperaba = solicitud.Estado is EstadoSolicitud.PendienteAprobacion;
        if (solicitud.Aprobar(await DecisionAsync(null, ct).ConfigureAwait(false)) is { EsFallo: true } no)
        {
            return No(no.Error);
        }

        return await GuardarDecisionAsync(solicitud, esperaba, "aprobada", ct).ConfigureAwait(false);
    }

    public async Task<Resultado<SolicitudDto>> RechazarAsync(Guid empresaId, Guid id, string? motivo, CancellationToken ct = default)
    {
        if (await LeerAsync(empresaId, id, ct).ConfigureAwait(false) is not { } solicitud)
        {
            return No(ConsultarSolicitudes.NoExiste());
        }

        var esperaba = solicitud.Estado is EstadoSolicitud.PendienteAprobacion;
        return SinMotivo(motivo) is { } falta ? No(falta)
            : solicitud.Rechazar(await DecisionAsync(motivo, ct).ConfigureAwait(false)) is { EsFallo: true } no ? No(no.Error)
            : await GuardarDecisionAsync(solicitud, esperaba, "rechazada", ct).ConfigureAwait(false);
    }

    /// <summary>La devuelve a borrador para cambiarla.</summary>
    public async Task<Resultado<SolicitudDto>> VolverABorradorAsync(Guid empresaId, Guid id, CancellationToken ct = default)
    {
        if (await LeerAsync(empresaId, id, ct).ConfigureAwait(false) is not { } solicitud)
        {
            return No(ConsultarSolicitudes.NoExiste());
        }

        var esperaba = solicitud.Estado is EstadoSolicitud.PendienteAprobacion;
        return solicitud.VolverABorrador(await ConPedidosAsync(solicitud, ct).ConfigureAwait(false)) is { EsFallo: true } no ? No(no.Error)
            : await GuardarDecisionAsync(solicitud, esperaba, null, ct).ConfigureAwait(false);
    }

    public async Task<Resultado<SolicitudDto>> AnularAsync(Guid empresaId, Guid id, string? motivo, CancellationToken ct = default)
    {
        if (await LeerAsync(empresaId, id, ct).ConfigureAwait(false) is not { } solicitud)
        {
            return No(ConsultarSolicitudes.NoExiste());
        }

        var esperaba = solicitud.Estado is EstadoSolicitud.PendienteAprobacion;
        return SinMotivo(motivo) is { } falta ? No(falta)
            : solicitud.Anular(await DecisionAsync(motivo, ct).ConfigureAwait(false), await ConPedidosAsync(solicitud, ct).ConfigureAwait(false)) is { EsFallo: true } no ? No(no.Error)
            : await GuardarDecisionAsync(solicitud, esperaba, "anulada", ct).ConfigureAwait(false);
    }

    /// <summary>Lo que falta por pedir ya no se va a pedir.</summary>
    public async Task<Resultado<SolicitudDto>> CerrarPendienteAsync(Guid empresaId, Guid id, PendienteDeSolicitudComando? d, CancellationToken ct = default)
    {
        if (await LeerAsync(empresaId, id, ct).ConfigureAwait(false) is not { } solicitud)
        {
            return No(ConsultarSolicitudes.NoExiste());
        }

        return d?.Motivo?.Trim().Length > SolicitudCompra.LongitudMaximaTexto ? No(Error.Validacion("solicitud.texto_largo", $"El motivo no puede pasar de {SolicitudCompra.LongitudMaximaTexto} caracteres."))
            : solicitud.CerrarPendiente(d?.LineaIds, d?.Motivo, await PedidasAsync(solicitud, ct).ConfigureAwait(false)) is { EsFallo: true } no ? No(no.Error)
            : await GuardarDecisionAsync(solicitud, false, null, ct).ConfigureAwait(false);
    }

    public async Task<Resultado<SolicitudDto>> ReabrirPendienteAsync(Guid empresaId, Guid id, PendienteDeSolicitudComando? d, CancellationToken ct = default)
    {
        if (await LeerAsync(empresaId, id, ct).ConfigureAwait(false) is not { } solicitud)
        {
            return No(ConsultarSolicitudes.NoExiste());
        }

        return solicitud.ReabrirPendiente(d?.LineaIds) is { EsFallo: true } no ? No(no.Error) : await GuardarDecisionAsync(solicitud, false, null, ct).ConfigureAwait(false);
    }

    /// <summary>La solicitud, si quien la pide la puede cambiar.</summary>
    internal async Task<SolicitudCompra?> SuyaAsync(Guid empresaId, Guid id, CancellationToken ct) =>
        await _solicitudes.ObtenerAsync(empresaId, id, ct).ConfigureAwait(false) is { } solicitud
            && (_permisos.Tiene(Permisos.CompraGestionar) || solicitud.EsDe((await _usuarios.ActualAsync(ct).ConfigureAwait(false)).Id)) ? solicitud : null;

    /// <summary>La envía. Si nadie la ha de firmar y quien la envía gestiona las compras, queda ya aprobada.</summary>
    internal async Task<Resultado<TrasEnviar>> EnviarSinGuardarAsync(SolicitudCompra solicitud, CancellationToken ct)
    {
        if (solicitud.Enviar() is { EsFallo: true } no)
        {
            return Resultado.Fallo<TrasEnviar>(no.Error);
        }

        if (await RequiereFirmasAsync(solicitud, ct).ConfigureAwait(false))
        {
            return Resultado.Ok(new TrasEnviar(Firmar: true));
        }

        if (!_permisos.Tiene(Permisos.CompraGestionar))
        {
            return Resultado.Ok(new TrasEnviar(AvisarACompras: true));
        }

        return solicitud.Aprobar(await DecisionAsync(null, ct).ConfigureAwait(false)) is { EsFallo: true } noVale ? Resultado.Fallo<TrasEnviar>(noVale.Error) : Resultado.Ok(TrasEnviar.Nada);
    }

    internal async Task TrasGuardarAsync(SolicitudCompra solicitud, TrasEnviar despues, CancellationToken ct)
    {
        if (despues.Firmar)
        {
            await _aprobaciones.AbrirSolicitudAsync(solicitud.EmpresaId, PorAprobar(solicitud), solicitud.Id, $"{solicitud.NumeroCompleto} · {solicitud.Solicitante}",
                (await _usuarios.ActualAsync(ct).ConfigureAwait(false)).Id ?? Guid.Empty, ct).ConfigureAwait(false);
        }

        if (despues.AvisarACompras)
        {
            var yo = (await _usuarios.ActualAsync(ct).ConfigureAwait(false)).Id;
            var quienes = (await _usuarios.ConPermisoAsync(solicitud.EmpresaId, Permisos.CompraGestionar, ct).ConfigureAwait(false)).Where(u => u.Id is not null && u.Id != yo).Take(MaximoAvisados).ToList();
            foreach (var u in quienes)
            {
                await MensajeAsync(solicitud, u.Id!.Value, $"Solicitud de compra {solicitud.NumeroCompleto} pendiente de aprobación",
                    $"{solicitud.Solicitante} solicita {(solicitud.Lineas.Count == 1 ? $"«{solicitud.Lineas[0].Descripcion}»" : $"{solicitud.Lineas.Count} artículos")}{(solicitud.Urgente ? ", con urgencia" : string.Empty)}.", ct).ConfigureAwait(false);
            }

            if (quienes.Count == 0)
            {
                _avisos.Avisar("Ningún otro usuario de la empresa tiene permiso para aprobar la solicitud.");
            }
        }
    }

    internal async Task<IReadOnlyDictionary<Guid, decimal>> PedidasAsync(SolicitudCompra solicitud, CancellationToken ct) =>
        (await _solicitudes.PedidosDeLineasAsync(solicitud.EmpresaId, solicitud.Lineas.Select(l => l.Id).ToList(), ct).ConfigureAwait(false))
            .GroupBy(p => p.LineaSolicitudId).ToDictionary(g => g.Key, g => g.Sum(p => p.EnStock));

    private async Task<bool> ConPedidosAsync(SolicitudCompra solicitud, CancellationToken ct) => (await PedidasAsync(solicitud, ct).ConfigureAwait(false)).Values.Any(c => c > 0m);

    private async Task<SolicitudCompra?> LeerAsync(Guid empresaId, Guid id, CancellationToken ct)
    {
        await _unidad.BloquearAsync(Turnos.Compras(empresaId), ct).ConfigureAwait(false);
        return await SuyaAsync(empresaId, id, ct).ConfigureAwait(false);
    }

    private async Task<Resultado<SolicitudDto>> GuardarAsync(SolicitudCompra solicitud, TrasEnviar despues, CancellationToken ct)
    {
        await _unidad.GuardarCambiosAsync(ct).ConfigureAwait(false);
        await TrasGuardarAsync(solicitud, despues, ct).ConfigureAwait(false);
        return Resultado.Ok(await _consulta.DtoAsync(solicitud, ct).ConfigureAwait(false));
    }

    /// <param name="esperaba">Podía tener una solicitud de aprobación abierta, que ya no vale.</param>
    /// <param name="decidida">Qué se le dice a quien la hizo. Null = nada.</param>
    private async Task<Resultado<SolicitudDto>> GuardarDecisionAsync(SolicitudCompra solicitud, bool esperaba, string? decidida, CancellationToken ct)
    {
        await _unidad.GuardarCambiosAsync(ct).ConfigureAwait(false);
        if (esperaba)
        {
            await _aprobaciones.AnularSolicitudAsync(solicitud.EmpresaId, TipoDocumentoAprobacion, solicitud.Id, ct).ConfigureAwait(false);
        }

        if (decidida is not null && solicitud.SolicitanteId is { } suyo && suyo != (await _usuarios.ActualAsync(ct).ConfigureAwait(false)).Id)
        {
            await MensajeAsync(solicitud, suyo, $"Solicitud de compra {solicitud.NumeroCompleto} {decidida}",
                $"{solicitud.DecididaPor} ha dejado la solicitud {decidida}.{(solicitud.MotivoDecision is { } motivo ? $" Motivo: {motivo}" : string.Empty)}", ct).ConfigureAwait(false);
        }

        return Resultado.Ok(await _consulta.DtoAsync(solicitud, ct).ConfigureAwait(false));
    }

    // Un aviso que no se puede entregar no impide seguir.
    private async Task MensajeAsync(SolicitudCompra solicitud, Guid para, string asunto, string mensaje, CancellationToken ct)
    {
        if (_contexto.GrupoId is { } grupo && (await _usuarios.ActualAsync(ct).ConfigureAwait(false)).Id is { } yo)
        {
            await _mensajes.EnviarAsync(grupo, solicitud.EmpresaId, yo, new EnviarAvisoComando(para, asunto, mensaje, solicitud.Urgente ? PrioridadAviso.Alta : PrioridadAviso.Normal,
                TipoDocumentoAprobacion, solicitud.Id.ToString(), solicitud.NumeroCompleto, $"/solicitudes-compra/{solicitud.Id}"), ct).ConfigureAwait(false);
        }
    }

    // Lo que hace el programa por su cuenta no lo aprueba nadie.
    private async Task<bool> RequiereFirmasAsync(SolicitudCompra solicitud, CancellationToken ct) =>
        (await _usuarios.ActualAsync(ct).ConfigureAwait(false)).Id is not null && await _aprobaciones.RequiereAprobacionAsync(solicitud.EmpresaId, PorAprobar(solicitud), ct).ConfigureAwait(false);

    private static DocumentoPorAprobar PorAprobar(SolicitudCompra solicitud) => new(TipoDocumentoAprobacion, solicitud.Total, solicitud.CentroCosteId);

    private async Task<DecisionSolicitud> DecisionAsync(string? motivo, CancellationToken ct) => new(await _usuarios.ActualAsync(ct).ConfigureAwait(false), _reloj.AhoraUtc, motivo);

    private static Error? SinMotivo(string? motivo) => string.IsNullOrWhiteSpace(motivo) ? Error.Validacion("solicitud.sin_motivo", "Indica el motivo.") : null;

    private static Resultado<SolicitudDto> No(Error error) => Resultado.Fallo<SolicitudDto>(error);
}

/// <summary>Aplica a una solicitud de compra la resolución de su aprobación: aprobada se puede pedir; rechazada, se corrige o se anula. Es idempotente.</summary>
public sealed class AplicadorResolucionSolicitudes : IAplicadorResolucionAprobacion
{
    private readonly IRepositorioSolicitudes _solicitudes;
    private readonly IUsuariosDeEmpresa _usuarios;
    private readonly IUnidadDeTrabajoCompras _unidad;
    private readonly IReloj _reloj;

    public AplicadorResolucionSolicitudes(IRepositorioSolicitudes solicitudes, IUsuariosDeEmpresa usuarios, IUnidadDeTrabajoCompras unidad, IReloj reloj)
    {
        _solicitudes = solicitudes;
        _usuarios = usuarios;
        _unidad = unidad;
        _reloj = reloj;
    }

    public async Task<Resultado> AplicarAsync(Guid empresaId, string tipoDocumento, Guid documentoId, bool aprobada, CancellationToken ct = default)
    {
        if (!string.Equals(tipoDocumento, DecidirSolicitud.TipoDocumentoAprobacion, StringComparison.OrdinalIgnoreCase) || documentoId == Guid.Empty)
        {
            return Resultado.Ok();
        }

        await _unidad.BloquearAsync(Turnos.Compras(empresaId), ct).ConfigureAwait(false);
        if (await _solicitudes.ObtenerAsync(empresaId, documentoId, ct).ConfigureAwait(false) is not { Estado: EstadoSolicitud.PendienteAprobacion } solicitud)
        {
            return Resultado.Ok();
        }

        var decision = new DecisionSolicitud(await _usuarios.ActualAsync(ct).ConfigureAwait(false), _reloj.AhoraUtc);
        var resultado = aprobada ? solicitud.Aprobar(decision) : solicitud.Rechazar(decision);
        if (resultado.EsCorrecto)
        {
            await _unidad.GuardarCambiosAsync(ct).ConfigureAwait(false);
        }

        return resultado;
    }
}
