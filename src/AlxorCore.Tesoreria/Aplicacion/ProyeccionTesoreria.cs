using AlxorCore.Facturacion.Aplicacion;
using AlxorCore.Gastos.Aplicacion;
using AlxorCore.Nucleo.Comun;
using AlxorCore.Nucleo.Tiempo;
using AlxorCore.Tesoreria.Dominio;

namespace AlxorCore.Tesoreria.Aplicacion;

/// <summary>Un tramo (semana o «vencido») de la proyección de tesorería.</summary>
public sealed record TramoTesoreriaDto(
    string Etiqueta, DateOnly? Desde, DateOnly? Hasta, bool Vencido,
    decimal Entradas, decimal Salidas, decimal Neto, decimal SaldoProyectado);

/// <summary>
/// Flujo de caja proyectado: saldo de partida y evolución semanal del saldo previsto a partir de los
/// cobros y pagos esperados (facturas y cartera por cobrar, gastos y cartera por pagar, cuotas de
/// financiación y previsiones manuales).
/// </summary>
public sealed record ProyeccionTesoreriaDto(
    DateOnly Hoy, decimal SaldoInicial, int Semanas,
    IReadOnlyList<TramoTesoreriaDto> Tramos, decimal SaldoFinal, decimal SaldoMinimo, DateOnly? FechaSaldoMinimo,
    int RetrasoCobrosDias, decimal TasaImpagoPct);

/// <summary>Proyecta el saldo de tesorería semana a semana combinando todos los vencimientos previstos.</summary>
public sealed class ProyectarTesoreria
{
    public const int MaximoSemanas = 26;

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
        Guid empresaId, decimal? saldoInicial, int semanas,
        int retrasoCobrosDias = 0, decimal tasaImpagoPct = 0m, CancellationToken ct = default)
    {
        var n = Math.Clamp(semanas, 1, MaximoSemanas);
        var retraso = Math.Clamp(retrasoCobrosDias, 0, 120);
        var impago = Math.Clamp(tasaImpagoPct, 0m, 100m);
        var factorCobro = (100m - impago) / 100m;
        var hoy = DateOnly.FromDateTime(_reloj.AhoraUtc.UtcDateTime);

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

            var semana = (fecha.DayNumber - hoy.DayNumber) / 7;
            if (semana >= n)
            {
                return; // fuera del horizonte
            }

            if (esEntrada) { entradas[semana] += importe; } else { salidas[semana] += importe; }
        }

        // 1) Facturas emitidas pendientes de cobro (por su vencimiento).
        var facturas = (await _facturas.ListarAsync(empresaId, ct).ConfigureAwait(false))
            .Where(f => string.Equals(f.Estado, "Emitida", StringComparison.OrdinalIgnoreCase)).ToList();
        if (facturas.Count > 0)
        {
            var liquidado = await _tesoreria.LiquidadoPorDocumentosAsync(TipoDocumentoTesoreria.Factura, facturas.Select(f => f.Id).ToList(), ct).ConfigureAwait(false);
            foreach (var f in facturas)
            {
                Añadir(f.FechaVencimiento, Redondeo.Dos(f.Total - liquidado.GetValueOrDefault(f.Id, 0m)), esEntrada: true);
            }
        }

        // 2) Gastos pendientes de pago (por su fecha).
        var gastos = await _gastos.ListarAsync(empresaId, ct).ConfigureAwait(false);
        if (gastos.Count > 0)
        {
            var liquidado = await _tesoreria.LiquidadoPorDocumentosAsync(TipoDocumentoTesoreria.Gasto, gastos.Select(g => g.Id).ToList(), ct).ConfigureAwait(false);
            foreach (var g in gastos)
            {
                Añadir(g.Fecha, Redondeo.Dos(g.Total - liquidado.GetValueOrDefault(g.Id, 0m)), esEntrada: false);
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
                    await _tesoreria.TotalLiquidadoAsync(TipoDocumentoTesoreria.Factura, ct).ConfigureAwait(false)
                    - await _tesoreria.TotalLiquidadoAsync(TipoDocumentoTesoreria.Gasto, ct).ConfigureAwait(false));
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

        for (var k = 0; k < n; k++)
        {
            var desde = hoy.AddDays(7 * k);
            var hasta = desde.AddDays(6);
            var neto = Redondeo.Dos(entradas[k] - salidas[k]);
            saldo = Redondeo.Dos(saldo + neto);
            tramos.Add(new TramoTesoreriaDto($"Semana del {desde:dd/MM}", desde, hasta, false, Redondeo.Dos(entradas[k]), Redondeo.Dos(salidas[k]), neto, saldo));
            if (saldo < saldoMinimo) { saldoMinimo = saldo; fechaMinimo = desde; }
        }

        return new ProyeccionTesoreriaDto(hoy, saldo0, n, tramos, saldo, saldoMinimo, fechaMinimo, retraso, impago);
    }
}
