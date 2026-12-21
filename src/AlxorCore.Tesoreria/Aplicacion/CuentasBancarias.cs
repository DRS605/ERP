using AlxorCore.Nucleo.Aplicacion;
using AlxorCore.Nucleo.Comun;
using AlxorCore.Nucleo.Resultados;
using AlxorCore.Nucleo.Tiempo;
using AlxorCore.Tesoreria.Dominio;

namespace AlxorCore.Tesoreria.Aplicacion;

/// <summary>Repositorio de cuentas bancarias.</summary>
public interface IRepositorioCuentasBancarias
{
    void Agregar(CuentaBancaria cuenta);

    void Eliminar(CuentaBancaria cuenta);

    Task<CuentaBancaria?> ObtenerAsync(Guid empresaId, Guid id, CancellationToken ct = default);

    Task<IReadOnlyList<CuentaBancaria>> ListarAsync(Guid empresaId, CancellationToken ct = default);
}

/// <summary>Vista de una cuenta bancaria.</summary>
public sealed record CuentaBancariaDto(Guid Id, string Alias, string Iban, string? Bic, string? Banco, bool Predeterminada, bool Activa, decimal SaldoActual, DateTimeOffset? SaldoActualizadoEn)
{
    public static CuentaBancariaDto Desde(CuentaBancaria c) => new(c.Id, c.Alias, c.Iban, c.Bic, c.Banco, c.Predeterminada, c.Activa, c.SaldoActual, c.SaldoActualizadoEn);
}

/// <summary>
/// Una cuenta de la empresa para elegirla (banco propio de un tercero, cuenta de abono de una remesa): sin saldos,
/// para quien no gestiona la tesorería.
/// </summary>
public sealed record CuentaBancariaOpcionDto(Guid Id, string Alias, string Iban, string? Banco, bool Predeterminada, bool Activa)
{
    public static CuentaBancariaOpcionDto Desde(CuentaBancariaDto c)
    {
        ArgumentNullException.ThrowIfNull(c);
        return new(c.Id, c.Alias, CuentaIban.Formatear(c.Iban), c.Banco, c.Predeterminada, c.Activa);
    }
}

/// <summary>Datos para crear o editar una cuenta bancaria.</summary>
public sealed record DatosCuentaBancaria(string Alias, string Iban, string? Bic = null, string? Banco = null, bool Predeterminada = false);

/// <summary>
/// Caso de uso: dar de alta una cuenta bancaria (si es predeterminada, deja de serlo cualquier otra). El banco y el BIC que
/// no se escriban se toman del maestro de entidades bancarias del grupo.
/// </summary>
public sealed class CrearCuentaBancaria
{
    private readonly IRepositorioCuentasBancarias _repositorio;
    private readonly IUnidadDeTrabajoTesoreria _unidad;
    private readonly IReloj _reloj;
    private readonly IEntidadesBancarias? _entidades;

    public CrearCuentaBancaria(IRepositorioCuentasBancarias repositorio, IUnidadDeTrabajoTesoreria unidad, IReloj reloj, IEntidadesBancarias? entidades = null)
    {
        _repositorio = repositorio;
        _unidad = unidad;
        _reloj = reloj;
        _entidades = entidades;
    }

    public async Task<Resultado<CuentaBancariaDto>> EjecutarAsync(Guid empresaId, DatosCuentaBancaria datos, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(datos);

        var directorio = _entidades is null ? null : await _entidades.DirectorioAsync(ct).ConfigureAwait(false);
        var cuenta = CuentaBancaria.Crear(empresaId, datos.Alias, datos.Iban, datos.Bic, datos.Banco, datos.Predeterminada, _reloj, directorio);
        if (cuenta.EsFallo)
        {
            return Resultado.Fallo<CuentaBancariaDto>(cuenta.Error);
        }

        if (datos.Predeterminada)
        {
            await QuitarPredeterminadasAsync(empresaId, ct).ConfigureAwait(false);
        }
        else if ((await _repositorio.ListarAsync(empresaId, ct).ConfigureAwait(false)).Count == 0)
        {
            // La primera cuenta es predeterminada por comodidad.
            cuenta.Valor.MarcarPredeterminada(true);
        }

        _repositorio.Agregar(cuenta.Valor);
        await _unidad.GuardarCambiosAsync(ct).ConfigureAwait(false);
        return Resultado.Ok(CuentaBancariaDto.Desde(cuenta.Valor));
    }

    private async Task QuitarPredeterminadasAsync(Guid empresaId, CancellationToken ct)
    {
        foreach (var c in await _repositorio.ListarAsync(empresaId, ct).ConfigureAwait(false))
        {
            if (c.Predeterminada)
            {
                c.MarcarPredeterminada(false);
            }
        }
    }
}

/// <summary>Caso de uso: listar las cuentas bancarias de la empresa.</summary>
public sealed class ListarCuentasBancarias
{
    private readonly IRepositorioCuentasBancarias _repositorio;

    public ListarCuentasBancarias(IRepositorioCuentasBancarias repositorio) => _repositorio = repositorio;

    public async Task<IReadOnlyList<CuentaBancariaDto>> EjecutarAsync(Guid empresaId, CancellationToken ct = default)
    {
        var lista = await _repositorio.ListarAsync(empresaId, ct).ConfigureAwait(false);
        return lista.Select(CuentaBancariaDto.Desde).ToList();
    }
}

/// <summary>Caso de uso: editar una cuenta bancaria (el banco y el BIC que falten, del maestro de entidades bancarias).</summary>
public sealed class ActualizarCuentaBancaria
{
    private readonly IRepositorioCuentasBancarias _repositorio;
    private readonly IUnidadDeTrabajoTesoreria _unidad;
    private readonly IEntidadesBancarias? _entidades;

    public ActualizarCuentaBancaria(IRepositorioCuentasBancarias repositorio, IUnidadDeTrabajoTesoreria unidad, IEntidadesBancarias? entidades = null)
    {
        _repositorio = repositorio;
        _unidad = unidad;
        _entidades = entidades;
    }

    public async Task<Resultado<CuentaBancariaDto>> EjecutarAsync(Guid empresaId, Guid id, DatosCuentaBancaria datos, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(datos);

        var cuenta = await _repositorio.ObtenerAsync(empresaId, id, ct).ConfigureAwait(false);
        if (cuenta is null)
        {
            return Resultado.Fallo<CuentaBancariaDto>(Error.NoEncontrado("cuenta.no_encontrada", "La cuenta bancaria no existe."));
        }

        var directorio = _entidades is null ? null : await _entidades.DirectorioAsync(ct).ConfigureAwait(false);
        var r = cuenta.Actualizar(datos.Alias, datos.Iban, datos.Bic, datos.Banco, directorio);
        if (r.EsFallo)
        {
            return Resultado.Fallo<CuentaBancariaDto>(r.Error);
        }

        await _unidad.GuardarCambiosAsync(ct).ConfigureAwait(false);
        return Resultado.Ok(CuentaBancariaDto.Desde(cuenta));
    }
}

/// <summary>Caso de uso: marcar una cuenta como predeterminada (las demás dejan de serlo).</summary>
public sealed class MarcarCuentaPredeterminada
{
    private readonly IRepositorioCuentasBancarias _repositorio;
    private readonly IUnidadDeTrabajoTesoreria _unidad;

    public MarcarCuentaPredeterminada(IRepositorioCuentasBancarias repositorio, IUnidadDeTrabajoTesoreria unidad)
    {
        _repositorio = repositorio;
        _unidad = unidad;
    }

    public async Task<Resultado> EjecutarAsync(Guid empresaId, Guid id, CancellationToken ct = default)
    {
        var cuentas = await _repositorio.ListarAsync(empresaId, ct).ConfigureAwait(false);
        var objetivo = cuentas.FirstOrDefault(c => c.Id == id);
        if (objetivo is null)
        {
            return Resultado.Fallo(Error.NoEncontrado("cuenta.no_encontrada", "La cuenta bancaria no existe."));
        }

        foreach (var c in cuentas)
        {
            c.MarcarPredeterminada(c.Id == id);
        }

        await _unidad.GuardarCambiosAsync(ct).ConfigureAwait(false);
        return Resultado.Ok();
    }
}

/// <summary>Caso de uso: fijar el saldo actual de una cuenta bancaria.</summary>
public sealed class ActualizarSaldoCuenta
{
    private readonly IRepositorioCuentasBancarias _repositorio;
    private readonly IUnidadDeTrabajoTesoreria _unidad;
    private readonly IReloj _reloj;

    public ActualizarSaldoCuenta(IRepositorioCuentasBancarias repositorio, IUnidadDeTrabajoTesoreria unidad, IReloj reloj)
    {
        _repositorio = repositorio;
        _unidad = unidad;
        _reloj = reloj;
    }

    public async Task<Resultado<CuentaBancariaDto>> EjecutarAsync(Guid empresaId, Guid id, decimal saldo, CancellationToken ct = default)
    {
        var cuenta = await _repositorio.ObtenerAsync(empresaId, id, ct).ConfigureAwait(false);
        if (cuenta is null)
        {
            return Resultado.Fallo<CuentaBancariaDto>(Error.NoEncontrado("cuenta.no_encontrada", "La cuenta bancaria no existe."));
        }

        cuenta.ActualizarSaldo(saldo, _reloj);
        await _unidad.GuardarCambiosAsync(ct).ConfigureAwait(false);
        return Resultado.Ok(CuentaBancariaDto.Desde(cuenta));
    }
}

/// <summary>Saldo consolidado por banco.</summary>
public sealed record SaldoPorBancoDto(string Banco, decimal Saldo, int Cuentas);

/// <summary>Posición de tesorería consolidada: saldo total, por banco y por cuenta.</summary>
public sealed record PosicionTesoreriaDto(decimal Total, IReadOnlyList<SaldoPorBancoDto> PorBanco, IReadOnlyList<CuentaBancariaDto> Cuentas);

/// <summary>Caso de uso: posición de tesorería consolidada (suma de saldos de las cuentas, por banco).</summary>
public sealed class ObtenerPosicionTesoreria
{
    private readonly IRepositorioCuentasBancarias _repositorio;

    public ObtenerPosicionTesoreria(IRepositorioCuentasBancarias repositorio) => _repositorio = repositorio;

    public async Task<PosicionTesoreriaDto> EjecutarAsync(Guid empresaId, CancellationToken ct = default)
    {
        var cuentas = (await _repositorio.ListarAsync(empresaId, ct).ConfigureAwait(false))
            .Where(c => c.Activa).Select(CuentaBancariaDto.Desde).ToList();

        var porBanco = cuentas
            .GroupBy(c => string.IsNullOrWhiteSpace(c.Banco) ? "Sin banco" : c.Banco!, StringComparer.OrdinalIgnoreCase)
            .Select(g => new SaldoPorBancoDto(g.Key, decimal.Round(g.Sum(c => c.SaldoActual), 2, MidpointRounding.AwayFromZero), g.Count()))
            .OrderByDescending(b => b.Saldo).ToList();

        var total = decimal.Round(cuentas.Sum(c => c.SaldoActual), 2, MidpointRounding.AwayFromZero);
        return new PosicionTesoreriaDto(total, porBanco, cuentas);
    }
}

/// <summary>Caso de uso: eliminar una cuenta bancaria.</summary>
public sealed class EliminarCuentaBancaria
{
    private readonly IRepositorioCuentasBancarias _repositorio;
    private readonly IUnidadDeTrabajoTesoreria _unidad;

    public EliminarCuentaBancaria(IRepositorioCuentasBancarias repositorio, IUnidadDeTrabajoTesoreria unidad)
    {
        _repositorio = repositorio;
        _unidad = unidad;
    }

    public async Task<Resultado> EjecutarAsync(Guid empresaId, Guid id, CancellationToken ct = default)
    {
        var cuenta = await _repositorio.ObtenerAsync(empresaId, id, ct).ConfigureAwait(false);
        if (cuenta is null)
        {
            return Resultado.Fallo(Error.NoEncontrado("cuenta.no_encontrada", "La cuenta bancaria no existe."));
        }

        _repositorio.Eliminar(cuenta);
        await _unidad.GuardarCambiosAsync(ct).ConfigureAwait(false);
        return Resultado.Ok();
    }
}
