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
public sealed record CuentaBancariaDto(Guid Id, string Alias, string Iban, string? Bic, string? Banco, bool Predeterminada, bool Activa)
{
    public static CuentaBancariaDto Desde(CuentaBancaria c) => new(c.Id, c.Alias, c.Iban, c.Bic, c.Banco, c.Predeterminada, c.Activa);
}

/// <summary>Datos para crear o editar una cuenta bancaria.</summary>
public sealed record DatosCuentaBancaria(string Alias, string Iban, string? Bic = null, string? Banco = null, bool Predeterminada = false);

/// <summary>Caso de uso: dar de alta una cuenta bancaria (si es predeterminada, deja de serlo cualquier otra).</summary>
public sealed class CrearCuentaBancaria
{
    private readonly IRepositorioCuentasBancarias _repositorio;
    private readonly IUnidadDeTrabajoTesoreria _unidad;
    private readonly IReloj _reloj;

    public CrearCuentaBancaria(IRepositorioCuentasBancarias repositorio, IUnidadDeTrabajoTesoreria unidad, IReloj reloj)
    {
        _repositorio = repositorio;
        _unidad = unidad;
        _reloj = reloj;
    }

    public async Task<Resultado<CuentaBancariaDto>> EjecutarAsync(Guid empresaId, DatosCuentaBancaria datos, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(datos);

        var cuenta = CuentaBancaria.Crear(empresaId, datos.Alias, datos.Iban, datos.Bic, datos.Banco, datos.Predeterminada, _reloj);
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

/// <summary>Caso de uso: editar una cuenta bancaria.</summary>
public sealed class ActualizarCuentaBancaria
{
    private readonly IRepositorioCuentasBancarias _repositorio;
    private readonly IUnidadDeTrabajoTesoreria _unidad;

    public ActualizarCuentaBancaria(IRepositorioCuentasBancarias repositorio, IUnidadDeTrabajoTesoreria unidad)
    {
        _repositorio = repositorio;
        _unidad = unidad;
    }

    public async Task<Resultado<CuentaBancariaDto>> EjecutarAsync(Guid empresaId, Guid id, DatosCuentaBancaria datos, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(datos);

        var cuenta = await _repositorio.ObtenerAsync(empresaId, id, ct).ConfigureAwait(false);
        if (cuenta is null)
        {
            return Resultado.Fallo<CuentaBancariaDto>(Error.NoEncontrado("cuenta.no_encontrada", "La cuenta bancaria no existe."));
        }

        var r = cuenta.Actualizar(datos.Alias, datos.Iban, datos.Bic, datos.Banco);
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
