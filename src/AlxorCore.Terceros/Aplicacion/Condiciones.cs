using AlxorCore.Nucleo.Resultados;
using AlxorCore.Nucleo.Tiempo;
using AlxorCore.Terceros.Dominio;

namespace AlxorCore.Terceros.Aplicacion;

/// <summary>Condiciones de un tercero (cliente/proveedor) en la empresa activa.</summary>
public sealed record CondicionesTerceroDto(
    Guid TerceroId,
    TipoTercero Tipo,
    string? CuentaContable,
    Guid? FormaPagoId,
    int DiasVencimiento,
    int DiaVencimientoFijo,
    string? IbanDomiciliacion)
{
    public static CondicionesTerceroDto Desde(CondicionesTerceroEmpresa c) =>
        new(c.TerceroId, c.Tipo, c.CuentaContable, c.FormaPagoId, c.DiasVencimiento, c.DiaVencimientoFijo, c.IbanDomiciliacion);

    /// <summary>Condiciones vacías (cuando el tercero aún no tiene overlay en esta empresa).</summary>
    public static CondicionesTerceroDto Vacias(TipoTercero tipo, Guid terceroId) =>
        new(terceroId, tipo, null, null, 0, 0, null);
}

/// <summary>Datos para fijar las condiciones de un tercero en la empresa activa.</summary>
public sealed record DatosCondicionesTercero(
    string? CuentaContable = null,
    Guid? FormaPagoId = null,
    int DiasVencimiento = 0,
    int DiaVencimientoFijo = 0,
    string? IbanDomiciliacion = null);

/// <summary>Repositorio de condiciones por empresa de terceros.</summary>
public interface IRepositorioCondicionesTercero
{
    Task<CondicionesTerceroEmpresa?> ObtenerAsync(TipoTercero tipo, Guid terceroId, CancellationToken ct = default);

    void Agregar(CondicionesTerceroEmpresa condiciones);

    /// <summary>Quita las condiciones del tercero en todas las empresas del grupo (al eliminar el tercero).</summary>
    Task EliminarDeTerceroAsync(TipoTercero tipo, Guid terceroId, CancellationToken ct = default);
}

/// <summary>Caso de uso: obtener las condiciones de un tercero en la empresa activa (vacías si no existen).</summary>
public sealed class ObtenerCondicionesTercero
{
    private readonly IRepositorioCondicionesTercero _repo;

    public ObtenerCondicionesTercero(IRepositorioCondicionesTercero repo) => _repo = repo;

    public async Task<CondicionesTerceroDto> EjecutarAsync(TipoTercero tipo, Guid terceroId, CancellationToken ct = default)
    {
        var c = await _repo.ObtenerAsync(tipo, terceroId, ct).ConfigureAwait(false);
        return c is null ? CondicionesTerceroDto.Vacias(tipo, terceroId) : CondicionesTerceroDto.Desde(c);
    }
}

/// <summary>Caso de uso: fijar (upsert) las condiciones de un tercero en la empresa activa.</summary>
public sealed class GuardarCondicionesTercero
{
    private readonly IRepositorioCondicionesTercero _repo;
    private readonly IUnidadDeTrabajoTerceros _unidadDeTrabajo;
    private readonly IReloj _reloj;

    public GuardarCondicionesTercero(IRepositorioCondicionesTercero repo, IUnidadDeTrabajoTerceros unidadDeTrabajo, IReloj reloj)
    {
        _repo = repo;
        _unidadDeTrabajo = unidadDeTrabajo;
        _reloj = reloj;
    }

    public async Task<Resultado<CondicionesTerceroDto>> EjecutarAsync(Guid empresaId, TipoTercero tipo, Guid terceroId, DatosCondicionesTercero datos, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(datos);

        var condiciones = await _repo.ObtenerAsync(tipo, terceroId, ct).ConfigureAwait(false);
        if (condiciones is null)
        {
            var creado = CondicionesTerceroEmpresa.Crear(empresaId, tipo, terceroId, _reloj);
            if (creado.EsFallo)
            {
                return Resultado.Fallo<CondicionesTerceroDto>(creado.Error);
            }

            condiciones = creado.Valor;
            _repo.Agregar(condiciones);
        }

        var r = condiciones.Establecer(datos.CuentaContable, datos.FormaPagoId, datos.DiasVencimiento, datos.DiaVencimientoFijo, datos.IbanDomiciliacion, _reloj);
        if (r.EsFallo)
        {
            return Resultado.Fallo<CondicionesTerceroDto>(r.Error);
        }

        await _unidadDeTrabajo.GuardarCambiosAsync(ct).ConfigureAwait(false);
        return Resultado.Ok(CondicionesTerceroDto.Desde(condiciones));
    }
}
