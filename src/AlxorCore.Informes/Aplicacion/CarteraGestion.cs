using AlxorCore.Facturacion.Aplicacion;
using AlxorCore.Gastos.Aplicacion;
using AlxorCore.Nucleo.Comun;
using AlxorCore.Nucleo.Tiempo;
using AlxorCore.Tesoreria.Aplicacion;
using AlxorCore.Tesoreria.Dominio;

namespace AlxorCore.Informes.Aplicacion;

// ---------------------------------------------------------------------------
// Informes de cartera: extracto de un tercero (documentos y su pendiente) y
// aging de cobros (antigüedad del saldo pendiente por tramos de vencimiento).
// Cruzan los documentos (Facturación/Gastos) con lo liquidado en Tesorería.
// ---------------------------------------------------------------------------

/// <summary>Una línea del extracto de un tercero (un documento con su total, liquidado y pendiente).</summary>
public sealed record LineaExtractoDto(DateOnly Fecha, string Documento, decimal Total, decimal Liquidado, decimal Pendiente, string Estado);

/// <summary>Extracto de cuenta de un cliente (facturas y cobros) o proveedor (gastos y pagos).</summary>
public sealed record ExtractoTerceroDto(
    string Tipo, Guid TerceroId, string Nombre, DateOnly Desde, DateOnly Hasta,
    decimal TotalDocumentos, decimal TotalLiquidado, decimal Pendiente, IReadOnlyList<LineaExtractoDto> Lineas);

/// <summary>
/// Caso de uso: extracto de cuenta de un tercero. Para un <b>cliente</b> lista sus facturas del periodo
/// con lo cobrado y el pendiente; para un <b>proveedor</b>, sus gastos con lo pagado. El pendiente sale
/// de cruzar el total del documento con lo liquidado en Tesorería.
/// </summary>
public sealed class GenerarExtractoTercero
{
    private readonly IConsultaFacturas _facturas;
    private readonly IConsultaGastos _gastos;
    private readonly IConsultaTesoreria _tesoreria;

    public GenerarExtractoTercero(IConsultaFacturas facturas, IConsultaGastos gastos, IConsultaTesoreria tesoreria)
    {
        _facturas = facturas;
        _gastos = gastos;
        _tesoreria = tesoreria;
    }

    public async Task<ExtractoTerceroDto> EjecutarAsync(Guid empresaId, string tipo, Guid terceroId, DateOnly desde, DateOnly hasta, CancellationToken ct = default)
    {
        var esProveedor = string.Equals(tipo, "Proveedor", StringComparison.OrdinalIgnoreCase);
        var lineas = new List<LineaExtractoDto>();
        var nombre = "";

        if (esProveedor)
        {
            var gastos = (await _gastos.ListarAsync(empresaId, ct).ConfigureAwait(false))
                .Where(g => g.ProveedorId == terceroId && EstadosGasto.Computa(g.Estado) && g.Fecha >= desde && g.Fecha <= hasta)
                .OrderBy(g => g.Fecha).ToList();
            var liquidado = await _tesoreria.LiquidadoPorDocumentosAsync(TipoDocumentoTesoreria.Gasto, gastos.Select(g => g.Id).ToList(), ct).ConfigureAwait(false);
            nombre = gastos.Select(g => g.ProveedorTexto).FirstOrDefault(t => !string.IsNullOrWhiteSpace(t)) ?? "";
            foreach (var g in gastos)
            {
                var pagado = liquidado.TryGetValue(g.Id, out var l) ? l : 0m;
                lineas.Add(new LineaExtractoDto(g.Fecha, g.Concepto, g.Total, Redondeo.Dos(pagado), Redondeo.Dos(g.Total - pagado), g.Estado));
            }
        }
        else
        {
            var facturas = EfectoDeFacturas.ANombreDeSuFactura(await _facturas.ListarAsync(empresaId, ct).ConfigureAwait(false))
                .Where(f => f.ClienteId == terceroId && f.FechaEmision >= desde && f.FechaEmision <= hasta)
                .OrderBy(f => f.FechaEmision).ThenBy(f => f.NumeroCompleto).ToList();
            var liquidado = await _tesoreria.LiquidadoPorDocumentosAsync(TipoDocumentoTesoreria.Factura, facturas.Select(f => f.Id).ToList(), ct).ConfigureAwait(false);
            nombre = facturas.Select(f => f.ClienteNombre).FirstOrDefault() ?? "";
            foreach (var f in facturas)
            {
                var cobrado = liquidado.TryGetValue(f.Id, out var l) ? l : 0m;
                lineas.Add(new LineaExtractoDto(f.FechaEmision, f.NumeroCompleto, f.Total, Redondeo.Dos(cobrado), Redondeo.Dos(f.Total - cobrado), f.Estado));
            }
        }

        return new ExtractoTerceroDto(
            esProveedor ? "Proveedor" : "Cliente", terceroId, nombre, desde, hasta,
            Redondeo.Dos(lineas.Sum(l => l.Total)), Redondeo.Dos(lineas.Sum(l => l.Liquidado)), Redondeo.Dos(lineas.Sum(l => l.Pendiente)), lineas);
    }
}

/// <summary>
/// Periodo medio de cobro (DSO) y de pago (DPO) de un periodo, con sus componentes, y el ciclo de caja
/// (DSO − DPO) en días. DSO = pendiente de cobro de las ventas del periodo ÷ ventas × días del periodo;
/// DPO, análogo con compras/pagos. Un ciclo de caja positivo indica que se financia a los clientes más
/// de lo que financian los proveedores.
/// </summary>
public sealed record PeriodoMedioDto(
    DateOnly Desde, DateOnly Hasta, int DiasPeriodo,
    decimal Ventas, decimal PendienteCobro, decimal DiasCobro,
    decimal Compras, decimal PendientePago, decimal DiasPago,
    decimal CicloCaja);

/// <summary>
/// Caso de uso: periodo medio de cobro y de pago de un periodo. Cruza las facturas de venta (que cuentan)
/// y los gastos del periodo con lo liquidado en Tesorería para obtener el pendiente, y lo expresa en días
/// con la fórmula clásica (saldo ÷ flujo × días). El ciclo de caja es la diferencia DSO − DPO.
/// </summary>
public sealed class GenerarPeriodoMedio
{
    private readonly IConsultaFacturas _facturas;
    private readonly IConsultaGastos _gastos;
    private readonly IConsultaTesoreria _tesoreria;

    public GenerarPeriodoMedio(IConsultaFacturas facturas, IConsultaGastos gastos, IConsultaTesoreria tesoreria)
    {
        _facturas = facturas;
        _gastos = gastos;
        _tesoreria = tesoreria;
    }

    public async Task<PeriodoMedioDto> EjecutarAsync(Guid empresaId, DateOnly desde, DateOnly hasta, CancellationToken ct = default)
    {
        var dias = Math.Max(1, hasta.DayNumber - desde.DayNumber + 1);

        // Cobro: facturas que cuentan emitidas en el periodo, con lo cobrado en Tesorería.
        var facturas = (await _facturas.ListarAsync(empresaId, ct).ConfigureAwait(false))
            .Where(f => EstadosVenta.Cuenta(f.Estado) && f.FechaEmision >= desde && f.FechaEmision <= hasta)
            .ToList();
        var cobradoPorId = await _tesoreria.LiquidadoPorDocumentosAsync(
            TipoDocumentoTesoreria.Factura, facturas.Select(f => f.Id).ToList(), ct).ConfigureAwait(false);
        var ventas = Redondeo.Dos(facturas.Where(f => !f.EsDeImpago).Sum(f => f.Total));
        // Lo que se le debe a un cliente por un abono rebaja lo pendiente, igual que el abono rebaja las ventas.
        var pendienteCobro = Math.Max(0m, Redondeo.Dos(facturas.Sum(f => f.Total - (cobradoPorId.TryGetValue(f.Id, out var c) ? c : 0m))));
        var diasCobro = ventas > 0m ? Redondeo.Dos(pendienteCobro / ventas * dias) : 0m;

        // Pago: gastos del periodo (no anulados), con lo pagado en Tesorería.
        var gastos = (await _gastos.ListarAsync(empresaId, ct).ConfigureAwait(false))
            .Where(g => EstadosGasto.Computa(g.Estado) && g.Fecha >= desde && g.Fecha <= hasta)
            .ToList();
        var pagadoPorId = await _tesoreria.LiquidadoPorDocumentosAsync(
            TipoDocumentoTesoreria.Gasto, gastos.Select(g => g.Id).ToList(), ct).ConfigureAwait(false);
        var compras = Redondeo.Dos(gastos.Sum(g => g.Total));
        var pendientePago = Math.Max(0m, Redondeo.Dos(gastos.Sum(g => g.Total - (pagadoPorId.TryGetValue(g.Id, out var p) ? p : 0m))));
        var diasPago = compras > 0m ? Redondeo.Dos(pendientePago / compras * dias) : 0m;

        return new PeriodoMedioDto(
            desde, hasta, dias,
            ventas, pendienteCobro, diasCobro,
            compras, pendientePago, diasPago,
            Redondeo.Dos(diasCobro - diasPago));
    }
}

/// <summary>Tramo de antigüedad del saldo pendiente de cobro.</summary>
public sealed record TramoAgingDto(string Tramo, int NumDocumentos, decimal Importe);

/// <summary>Aging (antigüedad) de la cartera de cobro pendiente, clasificada por tramos de vencimiento.</summary>
/// <param name="AFavor">Lo que los clientes tienen a favor, que no está descontado de lo pendiente.</param>
public sealed record AgingCarteraDto(DateOnly ALaFecha, decimal TotalPendiente, IReadOnlyList<TramoAgingDto> Tramos, decimal AFavor = 0m);

/// <summary>
/// Caso de uso: aging de la <b>cartera de cobro</b>. Toma las facturas con saldo pendiente (total −
/// cobrado &gt; 0) y las clasifica según los días transcurridos entre su fecha de vencimiento y hoy:
/// «Por vencer», «1-30», «31-60», «61-90» y «Más de 90» días vencidos. Es la foto de qué se debe y
/// desde cuándo, para priorizar el recobro.
/// </summary>
public sealed class GenerarAgingCartera
{
    private static readonly string[] Orden = ["Por vencer", "1-30 días", "31-60 días", "61-90 días", "Más de 90 días"];

    private readonly IConsultaFacturas _facturas;
    private readonly IConsultaTesoreria _tesoreria;
    private readonly IReloj _reloj;

    public GenerarAgingCartera(IConsultaFacturas facturas, IConsultaTesoreria tesoreria, IReloj reloj)
    {
        _facturas = facturas;
        _tesoreria = tesoreria;
        _reloj = reloj;
    }

    public async Task<AgingCarteraDto> EjecutarAsync(Guid empresaId, CancellationToken ct = default)
    {
        var hoy = _reloj.Hoy;
        var facturas = (await _facturas.ListarAsync(empresaId, ct).ConfigureAwait(false))
            .Where(f => EstadosVenta.Cuenta(f.Estado))
            .ToList();
        var ids = facturas.Select(f => f.Id).ToList();
        var liquidado = await _tesoreria.LiquidadoPorDocumentosAsync(TipoDocumentoTesoreria.Factura, ids, ct).ConfigureAwait(false);
        var vencimientos = await _facturas.VencimientosPorFacturaAsync(empresaId, ids, ct).ConfigureAwait(false);

        var asignado = await _tesoreria.AsignadoPorVencimientoAsync(TipoDocumentoTesoreria.Factura, ids, ct).ConfigureAwait(false);
        var acumulado = new Dictionary<string, TramoAgingDto>();
        var aFavor = 0m;
        foreach (var f in facturas)
        {
            var cobrado = liquidado.TryGetValue(f.Id, out var l) ? l : 0m;
            // Cada vencimiento con su pendiente (el cobrado se reparte FIFO: cubre antes los más antiguos)
            // y se clasifica por SU fecha, no por una fecha única de la factura.
            foreach (var p in CarteraMultiplazo.PendientePorVencimiento(f.Id, f.Total, f.FechaVencimiento, cobrado, vencimientos, asignado: asignado.GetValueOrDefault(f.Id)))
            {
                if (p.Pendiente <= 0m)
                {
                    aFavor -= p.Pendiente;
                    continue;
                }

                var tramo = Clasificar(hoy.DayNumber - p.Fecha.DayNumber);
                var prev = acumulado.TryGetValue(tramo, out var v) ? v : new TramoAgingDto(tramo, 0, 0m);
                acumulado[tramo] = prev with { NumDocumentos = prev.NumDocumentos + 1, Importe = Redondeo.Dos(prev.Importe + p.Pendiente) };
            }
        }

        var tramos = Orden
            .Select(t => acumulado.TryGetValue(t, out var v) ? v : new TramoAgingDto(t, 0, 0m))
            .ToList();

        return new AgingCarteraDto(hoy, Redondeo.Dos(tramos.Sum(t => t.Importe)), tramos, Redondeo.Dos(aFavor));
    }

    private static string Clasificar(int diasVencido) => diasVencido switch
    {
        <= 0 => "Por vencer",
        <= 30 => "1-30 días",
        <= 60 => "31-60 días",
        <= 90 => "61-90 días",
        _ => "Más de 90 días",
    };
}

/// <summary>Una línea de la cartera de cobro: un vencimiento pendiente de una factura.</summary>
/// <param name="Divisa">La moneda de la factura. Los importes son en euros.</param>
/// <param name="PendienteDivisa">Lo que falta de ese plazo en su moneda. Null si es el euro.</param>
public sealed record LineaCarteraVencimientoDto(
    Guid FacturaId, string NumeroCompleto, Guid? ClienteId, string ClienteNombre,
    int Numero, int TotalPlazos, DateOnly Fecha, decimal Importe, decimal Pendiente, int DiasVencido, string Tramo,
    string Divisa = DivisasConocidas.Euro, decimal? PendienteDivisa = null);

/// <summary>Lo que un cliente tiene a favor en una factura, por devolverle o por descontar de otra.</summary>
/// <param name="Importe">En euros y en positivo.</param>
/// <param name="ImporteDivisa">En la moneda de la factura. Null si es el euro.</param>
public sealed record SaldoAFavorDto(Guid FacturaId, string NumeroCompleto, Guid? ClienteId, string ClienteNombre, DateOnly FechaEmision, decimal Importe, string Divisa, decimal? ImporteDivisa);

/// <summary>Cartera de cobro detallada por vencimientos pendientes.</summary>
/// <param name="AFavor">Las facturas en las que se le debe dinero al cliente, que no están descontadas de lo pendiente.</param>
public sealed record CarteraVencimientosDto(DateOnly ALaFecha, decimal TotalPendiente, IReadOnlyList<LineaCarteraVencimientoDto> Vencimientos, IReadOnlyList<SaldoAFavorDto> AFavor)
{
    public decimal TotalAFavor => Redondeo.Dos(AFavor.Sum(x => x.Importe));
}

/// <summary>
/// Caso de uso: cartera de cobro <b>detallada por vencimientos</b>. Lista cada plazo pendiente de cobro de
/// cada factura (con su fecha, importe y días vencido), repartiendo lo cobrado FIFO. Es la cartera
/// multiplazo: una factura a 30/60/90 aparece como tres líneas que se van saldando por orden.
/// </summary>
public sealed class GenerarCarteraVencimientos
{
    private static readonly string[] Orden = ["Por vencer", "1-30 días", "31-60 días", "61-90 días", "Más de 90 días"];

    private readonly IConsultaFacturas _facturas;
    private readonly IConsultaTesoreria _tesoreria;
    private readonly IReloj _reloj;

    public GenerarCarteraVencimientos(IConsultaFacturas facturas, IConsultaTesoreria tesoreria, IReloj reloj)
    {
        _facturas = facturas;
        _tesoreria = tesoreria;
        _reloj = reloj;
    }

    public async Task<CarteraVencimientosDto> EjecutarAsync(Guid empresaId, CancellationToken ct = default)
    {
        var hoy = _reloj.Hoy;
        var facturas = EfectoDeFacturas.ANombreDeSuFactura(await _facturas.ListarAsync(empresaId, ct).ConfigureAwait(false))
            .Where(f => EstadosVenta.Cuenta(f.Estado))
            .ToList();
        var ids = facturas.Select(f => f.Id).ToList();
        var liquidado = await _tesoreria.LiquidadoPorDocumentosAsync(TipoDocumentoTesoreria.Factura, ids, ct).ConfigureAwait(false);
        var vencimientos = await _facturas.VencimientosPorFacturaAsync(empresaId, ids, ct).ConfigureAwait(false);

        var enDivisa = await _tesoreria.LiquidadoDivisaPorDocumentosAsync(TipoDocumentoTesoreria.Factura, facturas.Where(f => f.TotalDivisa is not null).Select(f => f.Id).ToList(), ct).ConfigureAwait(false);

        var asignado = await _tesoreria.AsignadoPorVencimientoAsync(TipoDocumentoTesoreria.Factura, ids, ct).ConfigureAwait(false);
        var lineas = new List<LineaCarteraVencimientoDto>();
        var aFavor = new List<SaldoAFavorDto>();
        foreach (var f in facturas)
        {
            var cobrado = liquidado.TryGetValue(f.Id, out var l) ? l : 0m;
            if (f.Total < cobrado)
            {
                aFavor.Add(new SaldoAFavorDto(f.Id, f.NumeroCompleto, f.ClienteId, f.ClienteNombre, f.FechaEmision, Redondeo.Dos(cobrado - f.Total), f.Divisa,
                    f.TotalDivisa is { } suyo ? Redondeo.Dos(enDivisa.GetValueOrDefault(f.Id) - suyo) : null));
            }

            var pendientes = CarteraMultiplazo.PendientePorVencimiento(f.Id, f.Total, f.FechaVencimiento, cobrado, vencimientos, asignado: asignado.GetValueOrDefault(f.Id));
            var enSuMoneda = f.TotalDivisa is { } total
                ? CarteraMultiplazo.PendientePorVencimiento(f.Id, total, f.FechaVencimiento, enDivisa.GetValueOrDefault(f.Id), vencimientos, enDivisa: true, asignado.GetValueOrDefault(f.Id)).ToDictionary(v => v.Numero, v => v.Pendiente)
                : null;
            var totalPlazos = pendientes.Count;
            foreach (var p in pendientes)
            {
                if (p.Pendiente <= 0m)
                {
                    continue;
                }

                var dias = hoy.DayNumber - p.Fecha.DayNumber;
                lineas.Add(new LineaCarteraVencimientoDto(
                    f.Id, f.NumeroCompleto, f.ClienteId, f.ClienteNombre, p.Numero, totalPlazos, p.Fecha, p.Importe, p.Pendiente, Math.Max(0, dias), Clasificar(dias),
                    f.Divisa, enSuMoneda?.GetValueOrDefault(p.Numero)));
            }
        }

        lineas = lineas.OrderBy(x => x.Fecha).ThenBy(x => x.NumeroCompleto).ToList();
        return new CarteraVencimientosDto(hoy, Redondeo.Dos(lineas.Sum(x => x.Pendiente)), lineas,
            aFavor.OrderBy(x => x.FechaEmision).ThenBy(x => x.NumeroCompleto, StringComparer.Ordinal).ToList());
    }

    private static string Clasificar(int diasVencido) => diasVencido switch
    {
        <= 0 => "Por vencer",
        <= 30 => "1-30 días",
        <= 60 => "31-60 días",
        <= 90 => "61-90 días",
        _ => "Más de 90 días",
    };
}

/// <summary>Una línea de la cartera de pago: un vencimiento pendiente de un gasto (factura recibida).</summary>
public sealed record LineaCarteraPagoDto(
    Guid GastoId, string Concepto, string? NumeroFacturaProveedor, Guid? ProveedorId, string ProveedorNombre, DateOnly FechaGasto,
    int Numero, int TotalPlazos, DateOnly Fecha, decimal Importe, decimal Pendiente, int DiasVencido, string Tramo)
{
    /// <summary>La moneda de la factura.</summary>
    public string Divisa { get; init; } = DivisasConocidas.Euro;

    /// <summary>Lo que falta del plazo en ella. Null si es el euro.</summary>
    public decimal? PendienteDivisa { get; init; }
}

/// <summary>Lo que la empresa tiene a favor en una factura de compra, que el proveedor tiene que devolver o descontar de otra.</summary>
/// <param name="Importe">En euros y en positivo.</param>
public sealed record SaldoDeProveedorDto(Guid GastoId, string? Numero, string? NumeroFacturaProveedor, string Concepto, Guid? ProveedorId, string ProveedorNombre, DateOnly Fecha, decimal Importe)
{
    /// <summary>La moneda de la factura.</summary>
    public string Divisa { get; init; } = DivisasConocidas.Euro;

    /// <summary>El importe en ella. Null si es el euro.</summary>
    public decimal? ImporteDivisa { get; init; }
}

/// <summary>Cartera de pago detallada por vencimientos pendientes, con lo que ya ha vencido.</summary>
public sealed record CarteraPagosDto(DateOnly ALaFecha, decimal TotalPendiente, decimal TotalVencido, IReadOnlyList<LineaCarteraPagoDto> Vencimientos)
{
    /// <summary>Los saldos a favor de la empresa, que no están descontados de lo pendiente.</summary>
    public IReadOnlyList<SaldoDeProveedorDto> AFavor { get; init; } = [];

    public decimal TotalAFavor { get; init; }
}

/// <summary>
/// Caso de uso: cartera de <b>pago</b> por vencimientos, la de cobro vista desde las compras. Lista cada plazo
/// pendiente de los gastos registrados (con su fecha, importe y días vencido), repartiendo lo pagado por orden
/// de vencimiento. Los anulados y los pendientes de aprobación no se pagan y no salen.
/// </summary>
public sealed class GenerarCarteraPagos
{
    private readonly IConsultaGastos _gastos;
    private readonly IConsultaTesoreria _tesoreria;
    private readonly IReloj _reloj;

    public GenerarCarteraPagos(IConsultaGastos gastos, IConsultaTesoreria tesoreria, IReloj reloj)
    {
        _gastos = gastos;
        _tesoreria = tesoreria;
        _reloj = reloj;
    }

    public async Task<CarteraPagosDto> EjecutarAsync(Guid empresaId, Guid? proveedorId = null, CancellationToken ct = default)
    {
        var hoy = _reloj.Hoy;
        var gastos = (await _gastos.ListarAsync(empresaId, ct).ConfigureAwait(false))
            .Where(g => EstadosGasto.Computa(g.Estado) && (proveedorId is null || g.ProveedorId == proveedorId))
            .ToList();
        var pagado = await _tesoreria.LiquidadoPorDocumentosAsync(TipoDocumentoTesoreria.Gasto, gastos.Select(g => g.Id).ToList(), ct).ConfigureAwait(false);
        var pagadoDivisa = await _tesoreria.LiquidadoDivisaPorDocumentosAsync(TipoDocumentoTesoreria.Gasto, gastos.Where(g => g.TotalEnOtraMoneda is not null).Select(g => g.Id).ToList(), ct).ConfigureAwait(false);

        var asignado = await _tesoreria.AsignadoPorVencimientoAsync(TipoDocumentoTesoreria.Gasto, gastos.Select(g => g.Id).ToList(), ct).ConfigureAwait(false);
        var lineas = new List<LineaCarteraPagoDto>();
        var aFavor = new List<SaldoDeProveedorDto>();
        foreach (var g in gastos)
        {
            if (Redondeo.Dos(pagado.GetValueOrDefault(g.Id) - g.Total) is > 0m and var suyo)
            {
                aFavor.Add(new SaldoDeProveedorDto(g.Id, g.NumeroCompleto, g.NumeroFacturaProveedor, g.Concepto, g.ProveedorId, g.ProveedorTexto ?? "", g.Fecha, suyo)
                {
                    Divisa = g.Divisa, ImporteDivisa = g.TotalEnOtraMoneda is { } enSuMoneda ? Redondeo.Dos(pagadoDivisa.GetValueOrDefault(g.Id) - enSuMoneda) : null,
                });
            }

            var pendientes = g.PendientePorVencimiento(pagado.TryGetValue(g.Id, out var l) ? l : 0m, asignado: asignado.GetValueOrDefault(g.Id));
            var enDivisa = g.TotalEnOtraMoneda is null ? null : g.PendientePorVencimiento(pagadoDivisa.GetValueOrDefault(g.Id), enDivisa: true, asignado.GetValueOrDefault(g.Id)).ToDictionary(p => p.Numero, p => p.Pendiente);
            foreach (var p in pendientes.Where(p => p.Pendiente > 0m))
            {
                var dias = hoy.DayNumber - p.Fecha.DayNumber;
                lineas.Add(new LineaCarteraPagoDto(
                    g.Id, g.Concepto, g.NumeroFacturaProveedor, g.ProveedorId, g.ProveedorTexto ?? "", g.Fecha,
                    p.Numero, pendientes.Count, p.Fecha, p.Importe, p.Pendiente, Math.Max(0, dias), Clasificar(dias)) { Divisa = g.Divisa, PendienteDivisa = enDivisa?[p.Numero] });
            }
        }

        lineas = lineas.OrderBy(x => x.Fecha).ThenBy(x => x.ProveedorNombre, StringComparer.CurrentCultureIgnoreCase).ThenBy(x => x.Numero).ToList();
        return new CarteraPagosDto(
            hoy, Redondeo.Dos(lineas.Sum(x => x.Pendiente)), Redondeo.Dos(lineas.Where(x => x.DiasVencido > 0).Sum(x => x.Pendiente)), lineas)
        {
            AFavor = aFavor.OrderBy(x => x.Fecha).ThenBy(x => x.Numero, StringComparer.Ordinal).ToList(), TotalAFavor = Redondeo.Dos(aFavor.Sum(x => x.Importe)),
        };
    }

    private static string Clasificar(int diasVencido) => diasVencido switch
    {
        <= 0 => "Por vencer",
        <= 30 => "1-30 días",
        <= 60 => "31-60 días",
        <= 90 => "61-90 días",
        _ => "Más de 90 días",
    };
}
