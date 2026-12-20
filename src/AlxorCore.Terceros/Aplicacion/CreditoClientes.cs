using AlxorCore.Nucleo.Autorizacion;
using AlxorCore.Nucleo.Resultados;
using AlxorCore.Nucleo.Tiempo;
using AlxorCore.Terceros.Dominio;

namespace AlxorCore.Terceros.Aplicacion;

/// <summary>Un aval del cliente, con si cubre hoy.</summary>
public sealed record AvalClienteDto(Guid Id, string Entidad, decimal Importe, string? Referencia, DateOnly? FechaInicio, DateOnly? FechaVencimiento, string? Notas, bool Vigente)
{
    public static AvalClienteDto Desde(AvalCliente a, DateOnly hoy) =>
        new(a.Id, a.Entidad, a.Importe, a.Referencia, a.FechaInicio, a.FechaVencimiento, a.Notas, a.VigenteEl(hoy));
}

/// <summary>Un cambio del límite de riesgo (null = sin límite).</summary>
public sealed record CambioLimiteRiesgoDto(DateTimeOffset Fecha, decimal? Anterior, decimal? Nuevo, string? Motivo, string? Usuario);

/// <summary>
/// Crédito concedido a un cliente: su límite de riesgo, los avales que lo respaldan (y lo que cubren hoy)
/// y, en la consulta de un cliente, el historial de cambios del límite, del más reciente al más antiguo.
/// </summary>
public sealed record CreditoClienteDto(
    Guid ClienteId, string? Codigo, string Nombre, bool Activo, decimal? LimiteRiesgo, decimal AvalVigente,
    IReadOnlyList<AvalClienteDto> Avales, IReadOnlyList<CambioLimiteRiesgoDto> Historial)
{
    public static CreditoClienteDto Desde(Cliente c, DateOnly hoy, bool conHistorial) => new(
        c.Id, c.Codigo, c.NombreComercial ?? c.Nombre, c.Activo, c.LimiteRiesgo, c.AvalVigente(hoy),
        c.Avales.OrderBy(a => a.FechaVencimiento ?? DateOnly.MaxValue).Select(a => AvalClienteDto.Desde(a, hoy)).ToList(),
        conHistorial
            ? c.HistorialLimiteRiesgo.OrderByDescending(h => h.Fecha).Select(h => new CambioLimiteRiesgoDto(h.Fecha, h.Anterior, h.Nuevo, h.Motivo, h.Usuario)).ToList()
            : []);
}

/// <summary>Consulta del crédito concedido a los clientes (límite y avales).</summary>
public interface IConsultaCreditoClientes
{
    /// <summary>El crédito de un cliente, con su historial de límites; null si no existe.</summary>
    Task<CreditoClienteDto?> ObtenerAsync(Guid clienteId, DateOnly hoy, CancellationToken ct = default);

    /// <summary>El crédito de todos los clientes del grupo, sin historial.</summary>
    Task<IReadOnlyList<CreditoClienteDto>> ListarAsync(Guid grupoId, DateOnly hoy, CancellationToken ct = default);
}

/// <summary>Cambio del límite de riesgo: el nuevo límite (null o 0 = sin límite) y por qué.</summary>
public sealed record ComandoLimiteRiesgo(decimal? Limite, string? Motivo);

/// <summary>Avales del cliente: sustituyen a los que tenga.</summary>
public sealed record ComandoAvalesCliente(IReadOnlyList<DatosAval>? Avales);

/// <summary>
/// Quién puede cambiar el crédito de un cliente: el usuario con <see cref="Permisos.RiesgoGestionar"/>.
/// Sin usuario (procesos internos y pruebas de dominio) no se restringe.
/// </summary>
internal static class PermisoRiesgo
{
    public static Error SinPermiso() =>
        Error.Prohibido("riesgo.sin_permiso", "No tienes permiso para cambiar el límite de riesgo ni los avales de un cliente.");

    public static bool Puede(IPermisosUsuario? permisos) => permisos is null || permisos.Tiene(Permisos.RiesgoGestionar);

    /// <summary>Cambia el límite si el usuario puede; si el límite no cambia, no pide permiso.</summary>
    public static Resultado CambiarLimite(Cliente cliente, decimal? limite, string? motivo, IPermisosUsuario? permisos, IReloj reloj)
    {
        decimal? nuevo = limite is > 0m ? decimal.Round(limite.Value, 2) : null;
        if (nuevo != cliente.LimiteRiesgo && limite is not < 0m && !Puede(permisos))
        {
            return Resultado.Fallo(SinPermiso());
        }

        return cliente.CambiarLimiteRiesgo(limite, motivo, permisos?.NombreUsuario, reloj);
    }
}

/// <summary>Caso de uso: ver el crédito de un cliente (límite, avales e historial).</summary>
public sealed class ObtenerCreditoCliente
{
    private readonly IConsultaCreditoClientes _consulta;
    private readonly IReloj _reloj;

    public ObtenerCreditoCliente(IConsultaCreditoClientes consulta, IReloj reloj)
    {
        _consulta = consulta;
        _reloj = reloj;
    }

    public async Task<Resultado<CreditoClienteDto>> EjecutarAsync(Guid clienteId, CancellationToken ct = default)
    {
        var credito = await _consulta.ObtenerAsync(clienteId, DateOnly.FromDateTime(_reloj.AhoraUtc.UtcDateTime), ct).ConfigureAwait(false);
        return credito is null
            ? Resultado.Fallo<CreditoClienteDto>(Error.NoEncontrado("cliente.no_encontrado", "El cliente no existe."))
            : Resultado.Ok(credito);
    }
}

/// <summary>Caso de uso: cambiar el límite de riesgo de un cliente, con su motivo (queda en el historial).</summary>
public sealed class CambiarLimiteRiesgoCliente
{
    private readonly IRepositorioClientes _clientes;
    private readonly IUnidadDeTrabajoTerceros _unidadDeTrabajo;
    private readonly IReloj _reloj;
    private readonly IPermisosUsuario? _permisos;

    public CambiarLimiteRiesgoCliente(IRepositorioClientes clientes, IUnidadDeTrabajoTerceros unidadDeTrabajo, IReloj reloj, IPermisosUsuario? permisos = null)
    {
        _clientes = clientes;
        _unidadDeTrabajo = unidadDeTrabajo;
        _reloj = reloj;
        _permisos = permisos;
    }

    public async Task<Resultado<CreditoClienteDto>> EjecutarAsync(Guid clienteId, ComandoLimiteRiesgo comando, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(comando);
        if (!PermisoRiesgo.Puede(_permisos))
        {
            return Resultado.Fallo<CreditoClienteDto>(PermisoRiesgo.SinPermiso());
        }

        var cliente = await _clientes.ObtenerPorIdAsync(clienteId, ct).ConfigureAwait(false);
        if (cliente is null)
        {
            return Resultado.Fallo<CreditoClienteDto>(Error.NoEncontrado("cliente.no_encontrado", "El cliente no existe."));
        }

        var r = cliente.CambiarLimiteRiesgo(comando.Limite, comando.Motivo, _permisos?.NombreUsuario, _reloj);
        if (r.EsFallo)
        {
            return Resultado.Fallo<CreditoClienteDto>(r.Error);
        }

        await _unidadDeTrabajo.GuardarCambiosAsync(ct).ConfigureAwait(false);
        return Resultado.Ok(CreditoClienteDto.Desde(cliente, DateOnly.FromDateTime(_reloj.AhoraUtc.UtcDateTime), conHistorial: true));
    }
}

/// <summary>Caso de uso: fijar los avales de un cliente (todos a la vez, todo o nada).</summary>
public sealed class EstablecerAvalesCliente
{
    private readonly IRepositorioClientes _clientes;
    private readonly IUnidadDeTrabajoTerceros _unidadDeTrabajo;
    private readonly IReloj _reloj;
    private readonly IPermisosUsuario? _permisos;

    public EstablecerAvalesCliente(IRepositorioClientes clientes, IUnidadDeTrabajoTerceros unidadDeTrabajo, IReloj reloj, IPermisosUsuario? permisos = null)
    {
        _clientes = clientes;
        _unidadDeTrabajo = unidadDeTrabajo;
        _reloj = reloj;
        _permisos = permisos;
    }

    public async Task<Resultado<CreditoClienteDto>> EjecutarAsync(Guid clienteId, ComandoAvalesCliente comando, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(comando);
        if (!PermisoRiesgo.Puede(_permisos))
        {
            return Resultado.Fallo<CreditoClienteDto>(PermisoRiesgo.SinPermiso());
        }

        var cliente = await _clientes.ObtenerPorIdAsync(clienteId, ct).ConfigureAwait(false);
        if (cliente is null)
        {
            return Resultado.Fallo<CreditoClienteDto>(Error.NoEncontrado("cliente.no_encontrado", "El cliente no existe."));
        }

        var r = cliente.EstablecerAvales(comando.Avales ?? [], _reloj);
        if (r.EsFallo)
        {
            return Resultado.Fallo<CreditoClienteDto>(r.Error);
        }

        await _unidadDeTrabajo.GuardarCambiosAsync(ct).ConfigureAwait(false);
        return Resultado.Ok(CreditoClienteDto.Desde(cliente, DateOnly.FromDateTime(_reloj.AhoraUtc.UtcDateTime), conHistorial: true));
    }
}
