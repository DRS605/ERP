using AlxorCore.Contabilidad.Dominio;
using AlxorCore.Nucleo.Comun;
using AlxorCore.Nucleo.Resultados;

namespace AlxorCore.Contabilidad.Aplicacion;

// --------------------------------------------------------------------------------------------
//  Puerto
// --------------------------------------------------------------------------------------------

/// <summary>Repositorio del presupuesto contable por cuenta y ejercicio.</summary>
public interface IRepositorioPresupuesto
{
    Task<IReadOnlyList<PresupuestoCuenta>> ListarAsync(Guid empresaId, int ejercicio, CancellationToken ct = default);

    /// <summary>Fila de presupuesto (con seguimiento) de una cuenta; null si no existe.</summary>
    Task<PresupuestoCuenta?> ObtenerAsync(Guid empresaId, int ejercicio, string cuentaCodigo, CancellationToken ct = default);

    void Agregar(PresupuestoCuenta presupuesto);

    void Eliminar(PresupuestoCuenta presupuesto);
}

// --------------------------------------------------------------------------------------------
//  DTOs
// --------------------------------------------------------------------------------------------

/// <summary>Línea del presupuesto de una cuenta.</summary>
public sealed record PresupuestoLineaDto(string CuentaCodigo, string CuentaNombre, int Grupo, decimal Importe);

/// <summary>Una línea al guardar el presupuesto de un ejercicio.</summary>
public sealed record GuardarPresupuestoLinea(string CuentaCodigo, decimal Importe);

/// <summary>Comando para guardar (upsert) el presupuesto de un ejercicio.</summary>
public sealed record GuardarPresupuestoComando(int Ejercicio, IReadOnlyList<GuardarPresupuestoLinea> Lineas);

/// <summary>Línea del informe presupuesto vs real: previsto, real y desviación de una cuenta.</summary>
public sealed record PresupuestoVsRealLineaDto(
    string CuentaCodigo, string CuentaNombre, int Grupo,
    decimal Presupuesto, decimal Real, decimal Desviacion, decimal? DesviacionPorcentaje);

/// <summary>Informe de ejecución presupuestaria del ejercicio (gastos grupo 6, ingresos grupo 7).</summary>
public sealed record PresupuestoVsRealDto(
    int Ejercicio,
    IReadOnlyList<PresupuestoVsRealLineaDto> Gastos,
    IReadOnlyList<PresupuestoVsRealLineaDto> Ingresos,
    decimal PresupuestoGastos, decimal RealGastos,
    decimal PresupuestoIngresos, decimal RealIngresos,
    decimal ResultadoPresupuestado, decimal ResultadoReal);

// --------------------------------------------------------------------------------------------
//  Casos de uso
// --------------------------------------------------------------------------------------------

/// <summary>Lista el presupuesto de un ejercicio (importe previsto por cuenta de gestión).</summary>
public sealed class ListarPresupuesto
{
    private readonly IRepositorioPresupuesto _presupuesto;
    private readonly IRepositorioCuentas _cuentas;

    public ListarPresupuesto(IRepositorioPresupuesto presupuesto, IRepositorioCuentas cuentas)
    {
        _presupuesto = presupuesto;
        _cuentas = cuentas;
    }

    public async Task<IReadOnlyList<PresupuestoLineaDto>> EjecutarAsync(Guid empresaId, int ejercicio, CancellationToken ct = default)
    {
        var lineas = await _presupuesto.ListarAsync(empresaId, ejercicio, ct).ConfigureAwait(false);
        var cuentas = await _cuentas.ListarAsync(empresaId, ct).ConfigureAwait(false);
        var nombres = cuentas.ToDictionary(c => c.Codigo, c => c.Nombre, StringComparer.Ordinal);

        return lineas
            .OrderBy(l => l.CuentaCodigo, StringComparer.Ordinal)
            .Select(l => new PresupuestoLineaDto(l.CuentaCodigo, nombres.GetValueOrDefault(l.CuentaCodigo, "—"), Grupo(l.CuentaCodigo), l.ImporteAnual))
            .ToList();
    }

    internal static int Grupo(string codigo) => codigo.Length > 0 && char.IsDigit(codigo[0]) ? codigo[0] - '0' : 0;
}

/// <summary>
/// Guarda (upsert) el presupuesto de un ejercicio. Cada línea con importe &gt; 0 crea o actualiza la
/// cuenta; con importe 0 la elimina. Solo se presupuestan cuentas de gestión (grupos 6 y 7).
/// </summary>
public sealed class GuardarPresupuesto
{
    private readonly IRepositorioPresupuesto _presupuesto;
    private readonly IUnidadDeTrabajoContabilidad _unidad;

    public GuardarPresupuesto(IRepositorioPresupuesto presupuesto, IUnidadDeTrabajoContabilidad unidad)
    {
        _presupuesto = presupuesto;
        _unidad = unidad;
    }

    public async Task<Resultado<int>> EjecutarAsync(Guid empresaId, GuardarPresupuestoComando comando, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(comando);
        var lineas = comando.Lineas ?? Array.Empty<GuardarPresupuestoLinea>();

        foreach (var linea in lineas)
        {
            var existente = await _presupuesto.ObtenerAsync(empresaId, comando.Ejercicio, (linea.CuentaCodigo ?? string.Empty).Trim(), ct).ConfigureAwait(false);

            if (linea.Importe <= 0m)
            {
                if (existente is not null)
                {
                    _presupuesto.Eliminar(existente);
                }

                continue;
            }

            if (existente is null)
            {
                var creada = PresupuestoCuenta.Crear(empresaId, comando.Ejercicio, linea.CuentaCodigo, linea.Importe);
                if (creada.EsFallo)
                {
                    return Resultado.Fallo<int>(creada.Error);
                }

                _presupuesto.Agregar(creada.Valor);
            }
            else
            {
                var cambio = existente.CambiarImporte(linea.Importe);
                if (cambio.EsFallo)
                {
                    return Resultado.Fallo<int>(cambio.Error);
                }
            }
        }

        await _unidad.GuardarCambiosAsync(ct).ConfigureAwait(false);
        var total = await _presupuesto.ListarAsync(empresaId, comando.Ejercicio, ct).ConfigureAwait(false);
        return Resultado.Ok(total.Count);
    }
}

/// <summary>
/// Informe de presupuesto vs real del ejercicio: compara el importe previsto de cada cuenta de gestión
/// con lo efectivamente contabilizado (grupo 6 por saldo deudor, grupo 7 por saldo acreedor) y calcula
/// la desviación (real − presupuesto) y su porcentaje.
/// </summary>
public sealed class InformePresupuestoVsReal
{
    private readonly IRepositorioPresupuesto _presupuesto;
    private readonly IRepositorioAsientos _asientos;
    private readonly IRepositorioCuentas _cuentas;

    public InformePresupuestoVsReal(IRepositorioPresupuesto presupuesto, IRepositorioAsientos asientos, IRepositorioCuentas cuentas)
    {
        _presupuesto = presupuesto;
        _asientos = asientos;
        _cuentas = cuentas;
    }

    public async Task<PresupuestoVsRealDto> EjecutarAsync(Guid empresaId, int ejercicio, CancellationToken ct = default)
    {
        var presupuesto = await _presupuesto.ListarAsync(empresaId, ejercicio, ct).ConfigureAwait(false);
        var saldos = await _asientos.SaldosAgregadosAsync(empresaId, ejercicio, ct).ConfigureAwait(false);
        var cuentas = await _cuentas.ListarAsync(empresaId, ct).ConfigureAwait(false);
        var nombres = cuentas.ToDictionary(c => c.Codigo, c => c.Nombre, StringComparer.Ordinal);

        var presupuestado = presupuesto.ToDictionary(p => p.CuentaCodigo, p => p.ImporteAnual, StringComparer.Ordinal);

        // Real por cuenta de gestión: grupo 6 (gasto) por saldo deudor, grupo 7 (ingreso) por saldo acreedor.
        var real = new Dictionary<string, decimal>(StringComparer.Ordinal);
        foreach (var s in saldos)
        {
            var grupo = ListarPresupuesto.Grupo(s.CuentaCodigo);
            if (grupo is 6)
            {
                real[s.CuentaCodigo] = Redondeo.Dos(s.Debe - s.Haber);
            }
            else if (grupo is 7)
            {
                real[s.CuentaCodigo] = Redondeo.Dos(s.Haber - s.Debe);
            }
        }

        var codigos = presupuestado.Keys.Union(real.Keys, StringComparer.Ordinal)
            .OrderBy(c => c, StringComparer.Ordinal).ToList();

        var gastos = new List<PresupuestoVsRealLineaDto>();
        var ingresos = new List<PresupuestoVsRealLineaDto>();

        foreach (var codigo in codigos)
        {
            var grupo = ListarPresupuesto.Grupo(codigo);
            if (grupo is not (6 or 7))
            {
                continue;
            }

            var prev = presupuestado.GetValueOrDefault(codigo, 0m);
            var rea = real.GetValueOrDefault(codigo, 0m);
            var desviacion = Redondeo.Dos(rea - prev);
            decimal? porcentaje = prev != 0m ? Redondeo.Dos(desviacion / prev * 100m) : null;

            var linea = new PresupuestoVsRealLineaDto(codigo, nombres.GetValueOrDefault(codigo, "—"), grupo, prev, rea, desviacion, porcentaje);
            if (grupo is 6)
            {
                gastos.Add(linea);
            }
            else
            {
                ingresos.Add(linea);
            }
        }

        var presupGastos = Redondeo.Dos(gastos.Sum(l => l.Presupuesto));
        var realGastos = Redondeo.Dos(gastos.Sum(l => l.Real));
        var presupIngresos = Redondeo.Dos(ingresos.Sum(l => l.Presupuesto));
        var realIngresos = Redondeo.Dos(ingresos.Sum(l => l.Real));

        return new PresupuestoVsRealDto(
            ejercicio, gastos, ingresos,
            presupGastos, realGastos, presupIngresos, realIngresos,
            Redondeo.Dos(presupIngresos - presupGastos), Redondeo.Dos(realIngresos - realGastos));
    }
}
