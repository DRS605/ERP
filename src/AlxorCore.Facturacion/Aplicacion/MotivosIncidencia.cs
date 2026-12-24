using AlxorCore.Facturacion.Dominio;
using AlxorCore.Nucleo.Aplicacion;
using AlxorCore.Nucleo.Multiempresa;
using AlxorCore.Nucleo.Resultados;

namespace AlxorCore.Facturacion.Aplicacion;

/// <summary>Un motivo de devolución o de reclamación.</summary>
public sealed record MotivoIncidenciaDto(Guid Id, string Codigo, string Nombre, bool ParaDevoluciones, bool ParaReclamaciones, DestinoDevolucion Destino, bool EsDeEnvases, bool PideExplicacion, bool Activo,
    bool EsFalta = false, CompensacionReclamacion? Compensacion = null)
{
    public static MotivoIncidenciaDto Desde(MotivoIncidencia m)
    {
        ArgumentNullException.ThrowIfNull(m);
        return new(m.Id, m.Codigo, m.Nombre, m.ParaDevoluciones, m.ParaReclamaciones, m.Destino, m.EsDeEnvases, m.PideExplicacion, m.Activo, m.EsFalta, m.Compensacion);
    }
}

/// <summary>Los datos con los que se da de alta o se cambia un motivo.</summary>
public sealed record GuardarMotivoIncidencia(string? Codigo, string? Nombre, bool ParaDevoluciones = true, bool ParaReclamaciones = false, DestinoDevolucion Destino = DestinoDevolucion.Almacen,
    bool EsDeEnvases = false, bool PideExplicacion = false, bool Activo = true, bool EsFalta = false, CompensacionReclamacion? Compensacion = null)
{
    internal DatosMotivoIncidencia Datos => new(Codigo ?? string.Empty, Nombre ?? string.Empty, ParaDevoluciones, ParaReclamaciones, Destino, EsDeEnvases, PideExplicacion, EsFalta, Compensacion);
}

public interface IRepositorioMotivosIncidencia
{
    void Agregar(MotivoIncidencia motivo);

    void Quitar(MotivoIncidencia motivo);

    Task<MotivoIncidencia?> ObtenerAsync(Guid id, CancellationToken ct = default);

    /// <summary>Los del grupo, por nombre, también los de baja.</summary>
    Task<IReadOnlyList<MotivoIncidencia>> ListarAsync(CancellationToken ct = default);

    /// <summary>Espera a que nadie más esté creando los del grupo, hasta que se guarde.</summary>
    Task BloquearAltaAsync(Guid grupoId, CancellationToken ct = default);
}

/// <summary>Por qué devuelven y por qué reclaman los clientes. Los habituales se crean solos la primera vez que hacen falta.</summary>
public sealed class GestionMotivosIncidencia
{
    private readonly IRepositorioMotivosIncidencia _motivos;
    private readonly IContextoEmpresa _contexto;
    private readonly IComprobadorUso _uso;
    private readonly IUnidadDeTrabajoFacturacion _unidad;

    public GestionMotivosIncidencia(IRepositorioMotivosIncidencia motivos, IContextoEmpresa contexto, IComprobadorUso uso, IUnidadDeTrabajoFacturacion unidad)
    {
        _motivos = motivos;
        _contexto = contexto;
        _uso = uso;
        _unidad = unidad;
    }

    public async Task<IReadOnlyList<MotivoIncidenciaDto>> ListarAsync(CancellationToken ct = default)
    {
        var motivos = await _motivos.ListarAsync(ct).ConfigureAwait(false);
        if (motivos.Count == 0 && _contexto.GrupoId is { } grupo)
        {
            await _motivos.BloquearAltaAsync(grupo, ct).ConfigureAwait(false);
            motivos = await _motivos.ListarAsync(ct).ConfigureAwait(false);
            if (motivos.Count == 0)
            {
                foreach (var datos in MotivoIncidencia.Habituales)
                {
                    _motivos.Agregar(MotivoIncidencia.Crear(grupo, datos).Valor);
                }
            }

            await _unidad.GuardarCambiosAsync(ct).ConfigureAwait(false);
            motivos = await _motivos.ListarAsync(ct).ConfigureAwait(false);
        }

        return motivos.Select(MotivoIncidenciaDto.Desde).ToList();
    }

    public async Task<Resultado<MotivoIncidenciaDto>> CrearAsync(GuardarMotivoIncidencia datos, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(datos);
        if (_contexto.GrupoId is not { } grupo)
        {
            return Resultado.Fallo<MotivoIncidenciaDto>(Error.Validacion("motivo_incidencia.sin_grupo", "Selecciona antes la empresa."));
        }

        var motivo = MotivoIncidencia.Crear(grupo, datos.Datos);
        if (motivo.EsFallo)
        {
            return Resultado.Fallo<MotivoIncidenciaDto>(motivo.Error);
        }

        // Con los habituales puestos antes, para que el primero que se cree a mano no los deje sin crear.
        await ListarAsync(ct).ConfigureAwait(false);
        await _motivos.BloquearAltaAsync(grupo, ct).ConfigureAwait(false);
        if (await RepetidoAsync(motivo.Valor, ct).ConfigureAwait(false) is { } repetido)
        {
            return Resultado.Fallo<MotivoIncidenciaDto>(repetido);
        }

        _motivos.Agregar(motivo.Valor);
        await _unidad.GuardarCambiosAsync(ct).ConfigureAwait(false);
        return Resultado.Ok(MotivoIncidenciaDto.Desde(motivo.Valor));
    }

    public async Task<Resultado<MotivoIncidenciaDto>> ActualizarAsync(Guid id, GuardarMotivoIncidencia datos, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(datos);
        if (await _motivos.ObtenerAsync(id, ct).ConfigureAwait(false) is not { } motivo)
        {
            return Resultado.Fallo<MotivoIncidenciaDto>(NoEncontrado);
        }

        await _motivos.BloquearAltaAsync(motivo.GrupoId, ct).ConfigureAwait(false);
        var cambio = motivo.Actualizar(datos.Datos, datos.Activo);
        if ((cambio.EsFallo ? cambio.Error : await RepetidoAsync(motivo, ct).ConfigureAwait(false)) is { } error)
        {
            return Resultado.Fallo<MotivoIncidenciaDto>(error);
        }

        await _unidad.GuardarCambiosAsync(ct).ConfigureAwait(false);
        return Resultado.Ok(MotivoIncidenciaDto.Desde(motivo));
    }

    /// <summary>Lo borra si no está en ningún documento de ninguna empresa del grupo; si está, se da de baja.</summary>
    public async Task<Resultado> EliminarAsync(Guid id, CancellationToken ct = default)
    {
        if (await _motivos.ObtenerAsync(id, ct).ConfigureAwait(false) is not { } motivo)
        {
            return Resultado.Fallo(NoEncontrado);
        }

        if (await _uso.BuscarUsoAsync(TiposRegistro.MotivoIncidencia, id, ct).ConfigureAwait(false) is { } uso)
        {
            return Resultado.Fallo(Bajas.EnUso("motivo_incidencia", $"el motivo «{motivo.Nombre}»", uso));
        }

        _motivos.Quitar(motivo);
        await _unidad.GuardarCambiosAsync(ct).ConfigureAwait(false);
        return Resultado.Ok();
    }

    /// <summary>Uno que se puede poner en una devolución.</summary>
    /// <param name="actual">El que ya lleva: vale aunque ahora esté de baja.</param>
    internal async Task<Resultado<MotivoIncidencia>> ParaDevolverAsync(Guid? id, Guid? actual, CancellationToken ct) =>
        id is not { } elegido || elegido == Guid.Empty ? Resultado.Fallo<MotivoIncidencia>(Error.Validacion("devolucion.sin_motivo", "Indica el motivo de la devolución."))
        : await _motivos.ObtenerAsync(elegido, ct).ConfigureAwait(false) is not { } motivo ? Resultado.Fallo<MotivoIncidencia>(NoEncontrado)
        : motivo is { Activo: true, ParaDevoluciones: true } || elegido == actual ? Resultado.Ok(motivo)
        : Resultado.Fallo<MotivoIncidencia>(Error.Validacion("motivo_incidencia.no_vale", motivo.Activo ? $"El motivo «{motivo.Nombre}» no es para devoluciones." : $"El motivo «{motivo.Nombre}» está de baja."));

    /// <summary>Uno que se puede poner en una reclamación.</summary>
    /// <param name="actual">El que ya lleva: vale aunque ahora esté de baja.</param>
    internal async Task<Resultado<MotivoIncidencia>> ParaReclamarAsync(Guid? id, Guid? actual, CancellationToken ct) =>
        id is not { } elegido || elegido == Guid.Empty ? Resultado.Fallo<MotivoIncidencia>(Error.Validacion("reclamacion.sin_motivo", "Indica el motivo de la reclamación."))
        : await _motivos.ObtenerAsync(elegido, ct).ConfigureAwait(false) is not { } motivo ? Resultado.Fallo<MotivoIncidencia>(NoEncontrado)
        : motivo is { Activo: true, ParaReclamaciones: true } || elegido == actual ? Resultado.Ok(motivo)
        : Resultado.Fallo<MotivoIncidencia>(Error.Validacion("motivo_incidencia.no_vale", motivo.Activo ? $"El motivo «{motivo.Nombre}» no es para reclamaciones." : $"El motivo «{motivo.Nombre}» está de baja."));

    private async Task<Error?> RepetidoAsync(MotivoIncidencia motivo, CancellationToken ct) =>
        (await _motivos.ListarAsync(ct).ConfigureAwait(false)).Any(m => m.Id != motivo.Id && string.Equals(m.Codigo, motivo.Codigo, StringComparison.OrdinalIgnoreCase))
            ? Error.Conflicto("motivo_incidencia.codigo_duplicado", $"Ya hay un motivo con el código {motivo.Codigo}.")
            : null;

    private static readonly Error NoEncontrado = Error.NoEncontrado("motivo_incidencia.no_encontrado", "El motivo no existe.");
}
