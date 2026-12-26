using AlxorCore.Facturacion.Aplicacion;
using AlxorCore.Gastos.Aplicacion;
using AlxorCore.Nucleo.Comun;
using AlxorCore.Nucleo.Tiempo;
using AlxorCore.Tesoreria.Dominio;

namespace AlxorCore.Tesoreria.Aplicacion;

/// <summary>Granularidad de los tramos de la proyección de tesorería.</summary>
public enum GranularidadTesoreria
{
    /// <summary>Tramos semanales (horizonte operativo, hasta 26 semanas).</summary>
    Semanal = 0,

    /// <summary>Tramos por mes natural (horizonte de planificación, hasta 18 meses).</summary>
    Mensual = 1,
}

/// <summary>Un tramo (semana, mes o «vencido») de la proyección de tesorería.</summary>
public sealed record TramoTesoreriaDto(
    string Etiqueta, DateOnly? Desde, DateOnly? Hasta, bool Vencido,
    decimal Entradas, decimal Salidas, decimal Neto, decimal SaldoProyectado);

/// <summary>
/// Flujo de caja proyectado: saldo de partida y evolución del saldo previsto —semana a semana o mes a
/// mes— a partir de los cobros y pagos esperados (facturas y cartera por cobrar, gastos y cartera por
/// pagar, cuotas de financiación y previsiones manuales).
/// </summary>
public sealed record ProyeccionTesoreriaDto(
    DateOnly Hoy, decimal SaldoInicial, int Semanas,
    IReadOnlyList<TramoTesoreriaDto> Tramos, decimal SaldoFinal, decimal SaldoMinimo, DateOnly? FechaSaldoMinimo,
    int RetrasoCobrosDias, decimal TasaImpagoPct, GranularidadTesoreria Granularidad = GranularidadTesoreria.Semanal);

/// <summary>Proyecta el saldo de tesorería semana a semana combinando todos los vencimientos previstos.</summary>
public sealed class ProyectarTesoreria
{
    public const int MaximoSemanas = 26;
    public const int MaximoMeses = 18;

    private static readonly string[] NombresMes =
    {
        "Enero", "Febrero", "Marzo", "Abril", "Mayo", "Junio",
        "Julio", "Agosto", "Septiembre", "Octubre", "Noviembre", "Diciembre",
    };

    private readonly IConsultaFacturas _facturas;
    private readonly IConsultaGastos _gastos;
    private readonly IConsultaTesoreria _tesoreria;
    private readonly ListarCarteraInicial _cartera;
    private readonly ListarCuotasPendientes _cuotas;
    private readonly IRepositorioPrevisiones _previsiones;
    private readonly IRepositorioCuentasBancarias _cuentas;
    private readonly IReloj _reloj;

    public ProyectarTesoreria(
        IConsultaFacturas facturas, IConsultaGastos gastos, IConsultaTesoreria tesoreria,
        ListarCarteraInicial cartera, ListarCuotasPendientes cuotas, IRepositorioPrevisiones previsiones,
        IRepositorioCuentasBancarias cuentas, IReloj reloj)
    {
        _facturas = facturas;
        _gastos = gastos;
        _tesoreria = tesoreria;
        _cartera = cartera;
        _cuotas = cuotas;
        _previsiones = previsiones;
        _cuentas = cuentas;
        _reloj = reloj;
    }

    public async Task<ProyeccionTesoreriaDto> EjecutarAsync(
        Guid empresaId, decimal? saldoInicial, int periodos,
        int retrasoCobrosDias = 0, decimal tasaImpagoPct = 0m,
        GranularidadTesoreria granularidad = GranularidadTesoreria.Semanal, CancellationToken ct = default)
    {
        var mensual = granularidad == GranularidadTesoreria.Mensual;
        var n = Math.Clamp(periodos, 1, mensual ? MaximoMeses : MaximoSemanas);
        var retraso = Math.Clamp(retrasoCobrosDias, 0, 120);
        var impago = Math.Clamp(tasaImpagoPct, 0m, 100m);
        var factorCobro = (100m - impago) / 100m;
        var hoy = _reloj.Hoy;

        // Índice del tramo en el que cae una fecha futura: semanas o meses naturales desde hoy.
        int IndiceTramo(DateOnly fecha) => mensual
            ? ((fecha.Year - hoy.Year) * 12) + (fecha.Month - hoy.Month)
            : (fecha.DayNumber - hoy.DayNumber) / 7;

        var entradas = new decimal[n];
        var salidas = new decimal[n];
        decimal vencidoEntradas = 0m, vencidoSalidas = 0m;

        void Añadir(DateOnly fecha, decimal importe, bool esEntrada)
        {
            if (importe <= 0m)
            {
                return;
            }

            // Escenario: los cobros (entradas) se retrasan y sufren un impago; los pagos no cambian.
            if (esEntrada)
            {
                if (retraso > 0)
                {
                    fecha = fecha.AddDays(retraso);
                }

                importe = Redondeo.Dos(importe * factorCobro);
                if (importe <= 0m)
                {
                    return;
                }
            }

            if (fecha < hoy)
            {
                if (esEntrada) { vencidoEntradas += importe; } else { vencidoSalidas += importe; }
                return;
            }

            var tramo = IndiceTramo(fecha);
            if (tramo >= n)
            {
                return; // fuera del horizonte
            }

            if (esEntrada) { entradas[tramo] += importe; } else { salidas[tramo] += importe; }
        }

        // 1) Facturas emitidas pendientes de cobro, plazo a plazo: cada vencimiento en su fecha, con lo cobrado
        //    saldando primero los que vencen antes (una factura a 30/60/90 entra en tres tramos).
        var facturas = (await _facturas.ListarAsync(empresaId, ct).ConfigureAwait(false))
            .Where(f => string.Equals(f.Estado, "Emitida", StringComparison.OrdinalIgnoreCase)).ToList();
        if (facturas.Count > 0)
        {
            var ids = facturas.Select(f => f.Id).ToList();
            var liquidado = await _tesoreria.LiquidadoPorDocumentosAsync(TipoDocumentoTesoreria.Factura, ids, ct).ConfigureAwait(false);
            var asignado = await _tesoreria.AsignadoPorVencimientoAsync(TipoDocumentoTesoreria.Factura, ids, ct).ConfigureAwait(false);
            var vencimientos = await _facturas.VencimientosPorFacturaAsync(empresaId, ids, ct).ConfigureAwait(false);
            foreach (var f in facturas)
            {
                foreach (var v in CarteraMultiplazo.PendientePorVencimiento(f.Id, f.Total, f.FechaVencimiento, liquidado.GetValueOrDefault(f.Id, 0m), vencimientos, asignado: asignado.GetValueOrDefault(f.Id)))
                {
                    // Lo que el cliente tiene a favor habrá que devolvérselo.
                    Añadir(v.Fecha, Math.Abs(v.Pendiente), esEntrada: v.Pendiente > 0m);
                }
            }
        }

        // 2) Gastos registrados pendientes de pago, también plazo a plazo (los anulados y los pendientes de
        //    aprobación no se pagan).
        var gastos = (await _gastos.ListarAsync(empresaId, ct).ConfigureAwait(false))
            .Where(g => EstadosGasto.Computa(g.Estado)).ToList();
        if (gastos.Count > 0)
        {
            var liquidado = await _tesoreria.LiquidadoPorDocumentosAsync(TipoDocumentoTesoreria.Gasto, gastos.Select(g => g.Id).ToList(), ct).ConfigureAwait(false);
            var asignado = await _tesoreria.AsignadoPorVencimientoAsync(TipoDocumentoTesoreria.Gasto, gastos.Select(g => g.Id).ToList(), ct).ConfigureAwait(false);
            foreach (var g in gastos)
            {
                foreach (var v in g.PendientePorVencimiento(liquidado.GetValueOrDefault(g.Id, 0m), asignado: asignado.GetValueOrDefault(g.Id)))
                {
                    // Lo que la empresa tiene a favor lo devolverá el proveedor, o se descontará de lo que se le debe.
                    Añadir(v.Fecha, Math.Abs(v.Pendiente), esEntrada: v.Pendiente < 0m);
                }
            }
        }

        // 3) Cartera inicial pendiente (cobros y pagos de apertura, por su vencimiento).
        var cartera = await _cartera.EjecutarAsync(empresaId, null, soloVivas: true, ct).ConfigureAwait(false);
        foreach (var p in cartera)
        {
            if (p.Pendiente > 0m)
            {
                Añadir(p.Vencimiento, p.Pendiente, esEntrada: string.Equals(p.Sentido, "Cobro", StringComparison.OrdinalIgnoreCase));
            }
        }

        // 4) Cuotas de financiación pendientes (préstamos y leasing) → pagos.
        var cuotas = await _cuotas.EjecutarAsync(empresaId, null, ct).ConfigureAwait(false);
        foreach (var c in cuotas)
        {
            Añadir(c.Fecha, c.Cuota, esEntrada: false);
        }

        // 5) Previsiones manuales (ingresos y gastos previstos).
        var previsiones = await _previsiones.ListarAsync(empresaId, ct).ConfigureAwait(false);
        foreach (var pr in previsiones)
        {
            Añadir(pr.Fecha, pr.Importe, esEntrada: string.Equals(pr.Sentido, SentidoPrevision.Ingreso.ToString(), StringComparison.OrdinalIgnoreCase));
        }

        // Saldo de partida: el indicado; si no, la posición bancaria consolidada (suma de saldos de las
        // cuentas activas); y si no hay cuentas, el neto cobrado − pagado de operaciones liquidadas.
        decimal saldo0;
        if (saldoInicial is { } indicado)
        {
            saldo0 = Redondeo.Dos(indicado);
        }
        else
        {
            var cuentas = (await _cuentas.ListarAsync(empresaId, ct).ConfigureAwait(false)).Where(c => c.Activa).ToList();
            if (cuentas.Count > 0)
            {
                saldo0 = Redondeo.Dos(cuentas.Sum(c => c.SaldoActual));
            }
            else
            {
                saldo0 = Redondeo.Dos(
                    await _tesoreria.TotalEnBancoAsync(TipoDocumentoTesoreria.Factura, ct).ConfigureAwait(false)
                    - await _tesoreria.TotalEnBancoAsync(TipoDocumentoTesoreria.Gasto, ct).ConfigureAwait(false));
            }
        }

        var tramos = new List<TramoTesoreriaDto>();
        var saldo = saldo0;
        var saldoMinimo = saldo0;
        DateOnly? fechaMinimo = null;

        if (vencidoEntradas > 0m || vencidoSalidas > 0m)
        {
            var neto = Redondeo.Dos(vencidoEntradas - vencidoSalidas);
            saldo = Redondeo.Dos(saldo + neto);
            tramos.Add(new TramoTesoreriaDto("Vencido", null, null, true, Redondeo.Dos(vencidoEntradas), Redondeo.Dos(vencidoSalidas), neto, saldo));
            if (saldo < saldoMinimo) { saldoMinimo = saldo; fechaMinimo = hoy; }
        }

        var primerDiaMes = new DateOnly(hoy.Year, hoy.Month, 1);
        for (var k = 0; k < n; k++)
        {
            DateOnly desde, hasta;
            string etiqueta;
            if (mensual)
            {
                var inicioMes = primerDiaMes.AddMonths(k);
                desde = k == 0 ? hoy : inicioMes;              // el mes en curso arranca en hoy
                hasta = inicioMes.AddMonths(1).AddDays(-1);     // último día del mes
                etiqueta = $"{NombresMes[inicioMes.Month - 1]} {inicioMes.Year}";
            }
            else
            {
                desde = hoy.AddDays(7 * k);
                hasta = desde.AddDays(6);
                etiqueta = $"Semana del {desde:dd/MM}";
            }

            var neto = Redondeo.Dos(entradas[k] - salidas[k]);
            saldo = Redondeo.Dos(saldo + neto);
            tramos.Add(new TramoTesoreriaDto(etiqueta, desde, hasta, false, Redondeo.Dos(entradas[k]), Redondeo.Dos(salidas[k]), neto, saldo));
            if (saldo < saldoMinimo) { saldoMinimo = saldo; fechaMinimo = desde; }
        }

        return new ProyeccionTesoreriaDto(hoy, saldo0, n, tramos, saldo, saldoMinimo, fechaMinimo, retraso, impago, granularidad);
    }
}
