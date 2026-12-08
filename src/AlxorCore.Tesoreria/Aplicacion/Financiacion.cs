using AlxorCore.Nucleo.Resultados;
using AlxorCore.Nucleo.Tiempo;
using AlxorCore.Tesoreria.Dominio;

namespace AlxorCore.Tesoreria.Aplicacion;

/// <summary>Repositorio de financiaciones (préstamos y leasing).</summary>
public interface IRepositorioFinanciacion
{
    void Agregar(Financiacion financiacion);

    void Eliminar(Financiacion financiacion);

    Task<Financiacion?> ObtenerAsync(Guid empresaId, Guid id, CancellationToken ct = default);

    Task<IReadOnlyList<Financiacion>> ListarAsync(Guid empresaId, CancellationToken ct = default);
}

/// <summary>Una financiación con sus datos derivados (cuota, pendiente, próxima cuota).</summary>
public sealed record FinanciacionDto(
    Guid Id, string Tipo, string Descripcion, string? Entidad, decimal Capital, decimal TipoInteresAnual,
    int NumeroCuotas, int PeriodicidadMeses, decimal ValorResidual, int CuotasPagadas, string Estado,
    decimal CuotaPeriodica, decimal PendienteActual, DateOnly? ProximaCuota)
{
    public static FinanciacionDto Desde(Financiacion f)
    {
        var cuadro = f.CalcularCuadro();
        var proxima = cuadro.FirstOrDefault(l => !l.Pagada)?.Fecha;
        return new FinanciacionDto(
            f.Id, f.Tipo.ToString(), f.Descripcion, f.Entidad, f.Capital, f.TipoInteresAnual,
            f.NumeroCuotas, f.PeriodicidadMeses, f.ValorResidual, f.CuotasPagadas, f.Estado.ToString(),
            f.CuotaPeriodica(), f.PendienteActual(), proxima);
    }
}

/// <summary>Una línea del cuadro de amortización.</summary>
public sealed record LineaCuadroDto(int Numero, DateOnly Fecha, decimal Cuota, decimal Interes, decimal Amortizacion, decimal Pendiente, bool Pagada);

/// <summary>Una cuota futura pendiente (para la previsión de tesorería).</summary>
public sealed record CuotaPendienteDto(Guid FinanciacionId, string Descripcion, int Numero, DateOnly Fecha, decimal Cuota);

/// <summary>Datos para dar de alta una financiación.</summary>
public sealed record DatosFinanciacion(
    string Tipo, string Descripcion, string? Entidad, decimal Capital, decimal TipoInteresAnual,
    int NumeroCuotas, int PeriodicidadMeses, DateOnly FechaPrimeraCuota, decimal ValorResidual = 0m);

/// <summary>Caso de uso: dar de alta un préstamo o leasing.</summary>
public sealed class CrearFinanciacion
{
    private readonly IRepositorioFinanciacion _repositorio;
    private readonly IUnidadDeTrabajoTesoreria _unidad;
    private readonly IReloj _reloj;

    public CrearFinanciacion(IRepositorioFinanciacion repositorio, IUnidadDeTrabajoTesoreria unidad, IReloj reloj)
    {
        _repositorio = repositorio;
        _unidad = unidad;
        _reloj = reloj;
    }

    public async Task<Resultado<FinanciacionDto>> EjecutarAsync(Guid empresaId, DatosFinanciacion datos, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(datos);

        if (!Enum.TryParse<TipoFinanciacion>(datos.Tipo, ignoreCase: true, out var tipo))
        {
            return Resultado.Fallo<FinanciacionDto>(Error.Validacion("financiacion.tipo_invalido", "El tipo debe ser «Prestamo» o «Leasing»."));
        }

        var f = Financiacion.Crear(
            empresaId, tipo, datos.Descripcion, datos.Entidad, datos.Capital, datos.TipoInteresAnual,
            datos.NumeroCuotas, datos.PeriodicidadMeses, datos.FechaPrimeraCuota, datos.ValorResidual, _reloj);
        if (f.EsFallo)
        {
            return Resultado.Fallo<FinanciacionDto>(f.Error);
        }

        _repositorio.Agregar(f.Valor);
        await _unidad.GuardarCambiosAsync(ct).ConfigureAwait(false);
        return Resultado.Ok(FinanciacionDto.Desde(f.Valor));
    }
}

/// <summary>Caso de uso: listar las financiaciones de la empresa.</summary>
public sealed class ListarFinanciaciones
{
    private readonly IRepositorioFinanciacion _repositorio;

    public ListarFinanciaciones(IRepositorioFinanciacion repositorio) => _repositorio = repositorio;

    public async Task<IReadOnlyList<FinanciacionDto>> EjecutarAsync(Guid empresaId, CancellationToken ct = default)
    {
        var lista = await _repositorio.ListarAsync(empresaId, ct).ConfigureAwait(false);
        return lista.Select(FinanciacionDto.Desde).ToList();
    }
}

/// <summary>Caso de uso: cuadro de amortización completo de una financiación.</summary>
public sealed class ObtenerCuadroAmortizacion
{
    private readonly IRepositorioFinanciacion _repositorio;

    public ObtenerCuadroAmortizacion(IRepositorioFinanciacion repositorio) => _repositorio = repositorio;

    public async Task<Resultado<IReadOnlyList<LineaCuadroDto>>> EjecutarAsync(Guid empresaId, Guid id, CancellationToken ct = default)
    {
        var f = await _repositorio.ObtenerAsync(empresaId, id, ct).ConfigureAwait(false);
        if (f is null)
        {
            return Resultado.Fallo<IReadOnlyList<LineaCuadroDto>>(Error.NoEncontrado("financiacion.no_encontrada", "No existe esa financiación."));
        }

        IReadOnlyList<LineaCuadroDto> cuadro = f.CalcularCuadro()
            .Select(l => new LineaCuadroDto(l.Numero, l.Fecha, l.Cuota, l.Interes, l.Amortizacion, l.Pendiente, l.Pagada)).ToList();
        return Resultado.Ok(cuadro);
    }
}

/// <summary>Caso de uso: registrar (o deshacer) el pago de una cuota.</summary>
public sealed class RegistrarCuota
{
    private readonly IRepositorioFinanciacion _repositorio;
    private readonly IUnidadDeTrabajoTesoreria _unidad;

    public RegistrarCuota(IRepositorioFinanciacion repositorio, IUnidadDeTrabajoTesoreria unidad)
    {
        _repositorio = repositorio;
        _unidad = unidad;
    }

    public async Task<Resultado<FinanciacionDto>> EjecutarAsync(Guid empresaId, Guid id, bool deshacer, CancellationToken ct = default)
    {
        var f = await _repositorio.ObtenerAsync(empresaId, id, ct).ConfigureAwait(false);
        if (f is null)
        {
            return Resultado.Fallo<FinanciacionDto>(Error.NoEncontrado("financiacion.no_encontrada", "No existe esa financiación."));
        }

        var r = deshacer ? f.DeshacerUltimaCuota() : f.RegistrarCuotaPagada();
        if (r.EsFallo)
        {
            return Resultado.Fallo<FinanciacionDto>(r.Error);
        }

        await _unidad.GuardarCambiosAsync(ct).ConfigureAwait(false);
        return Resultado.Ok(FinanciacionDto.Desde(f));
    }
}

/// <summary>Caso de uso: cancelar una financiación.</summary>
public sealed class CancelarFinanciacion
{
    private readonly IRepositorioFinanciacion _repositorio;
    private readonly IUnidadDeTrabajoTesoreria _unidad;

    public CancelarFinanciacion(IRepositorioFinanciacion repositorio, IUnidadDeTrabajoTesoreria unidad)
    {
        _repositorio = repositorio;
        _unidad = unidad;
    }

    public async Task<Resultado> EjecutarAsync(Guid empresaId, Guid id, CancellationToken ct = default)
    {
        var f = await _repositorio.ObtenerAsync(empresaId, id, ct).ConfigureAwait(false);
        if (f is null)
        {
            return Resultado.Fallo(Error.NoEncontrado("financiacion.no_encontrada", "No existe esa financiación."));
        }

        f.Cancelar();
        await _unidad.GuardarCambiosAsync(ct).ConfigureAwait(false);
        return Resultado.Ok();
    }
}

/// <summary>Caso de uso: cuotas futuras pendientes (para el flujo de caja de la previsión).</summary>
public sealed class ListarCuotasPendientes
{
    private readonly IRepositorioFinanciacion _repositorio;

    public ListarCuotasPendientes(IRepositorioFinanciacion repositorio) => _repositorio = repositorio;

    public async Task<IReadOnlyList<CuotaPendienteDto>> EjecutarAsync(Guid empresaId, DateOnly? hasta, CancellationToken ct = default)
    {
        var financiaciones = await _repositorio.ListarAsync(empresaId, ct).ConfigureAwait(false);
        var cuotas = new List<CuotaPendienteDto>();
        foreach (var f in financiaciones.Where(x => x.Estado == EstadoFinanciacion.Vigente))
        {
            foreach (var l in f.CalcularCuadro().Where(l => !l.Pagada))
            {
                if (hasta is { } h && l.Fecha > h)
                {
                    continue;
                }

                cuotas.Add(new CuotaPendienteDto(f.Id, f.Descripcion, l.Numero, l.Fecha, l.Cuota));
            }
        }

        return cuotas.OrderBy(c => c.Fecha).ToList();
    }
}
