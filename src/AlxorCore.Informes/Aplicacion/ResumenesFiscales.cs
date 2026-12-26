using AlxorCore.Facturacion.Aplicacion;
using AlxorCore.Gastos.Aplicacion;
using AlxorCore.Nucleo.Aplicacion;
using AlxorCore.Nucleo.Comun;

namespace AlxorCore.Informes.Aplicacion;

/// <summary>
/// Resumen del <b>modelo 303</b> (autoliquidación trimestral de IVA): IVA devengado en el trimestre
/// (el de lo entregado en él, aunque la factura lleve otra fecha) menos lo deducible: el IVA soportado en los
/// gastos del trimestre y, aparte, las compensaciones pagadas a agricultores del REAGP.
/// </summary>
/// <param name="IvaDeducibleBase">Base de los gastos del trimestre con IVA (sin las compras con compensación).</param>
/// <param name="IvaDeducibleCuota">IVA soportado de esos gastos.</param>
/// <param name="Resultado">El total devengado menos el total a deducir, más el IVA a la importación diferido.</param>
/// <param name="ComprasReagpBase">Base de las compras a agricultores del REAGP (el precio sobre el que se calcula la compensación).</param>
/// <param name="CompensacionesReagp">Compensaciones pagadas en el trimestre: casilla 42 del 303 («Compensaciones régimen especial A.G. y P.»).</param>
/// <param name="FacturasDeOtraFecha">Cuántas de las que cuentan llevan una fecha de otro trimestre.</param>
/// <param name="CuotaDeOtraFecha">El IVA de esas facturas.</param>
/// <param name="FacturasDeOtroTrimestre">Cuántas con fecha de este trimestre no cuentan, porque su IVA es de otro.</param>
/// <param name="CuotaDeOtroTrimestre">El IVA de esas facturas.</param>
public sealed record Modelo303Dto(
    int Anio, int Trimestre, DateOnly Desde, DateOnly Hasta,
    decimal IvaDevengadoBase, decimal IvaDevengadoCuota,
    decimal IvaDeducibleBase, decimal IvaDeducibleCuota,
    decimal Resultado,
    decimal ComprasReagpBase = 0m, decimal CompensacionesReagp = 0m,
    int FacturasDeOtraFecha = 0, decimal CuotaDeOtraFecha = 0m, int FacturasDeOtroTrimestre = 0, decimal CuotaDeOtroTrimestre = 0m)
{
    /// <summary>Total devengado: el de las ventas más el que autoliquida la empresa en sus compras.</summary>
    public decimal TotalDevengado => IvaDevengadoCuota + IntracomunitariaCuota + InversionCuota + ComprasRectificadasCuota;

    /// <summary>Total a deducir: IVA soportado en operaciones interiores, importaciones e intracomunitarias más compensaciones del REAGP.</summary>
    public decimal TotalADeducir => IvaDeducibleCuota + ImportacionCuota + IntracomunitariaDeducibleCuota + CompensacionesReagp + DeduccionesRectificadasCuota;

    /// <summary>Lo que se deduce del IVA a la importación: casilla 32.</summary>
    public decimal ImportacionBase { get; init; }

    /// <summary>Casilla 33.</summary>
    public decimal ImportacionCuota { get; init; }

    /// <summary>IVA a la importación liquidado por la aduana y pendiente de ingreso, que se suma al resultado: casilla 77.</summary>
    public decimal ImportacionDiferida { get; init; }

    /// <summary>Lo que ponen o quitan las rectificativas, que está en lo devengado y se declara aparte: casilla 14 (modificación de bases).</summary>
    public decimal RectificativasBase { get; init; }

    /// <summary>La cuota de esas rectificativas: casilla 15.</summary>
    public decimal RectificativasCuota { get; init; }

    /// <summary>Lo que autoliquida la empresa por sus adquisiciones intracomunitarias: casilla 10.</summary>
    public decimal IntracomunitariaBase { get; init; }

    /// <summary>Casilla 11.</summary>
    public decimal IntracomunitariaCuota { get; init; }

    /// <summary>Lo que autoliquida por otras operaciones con inversión del sujeto pasivo: casilla 12.</summary>
    public decimal InversionBase { get; init; }

    /// <summary>Casilla 13.</summary>
    public decimal InversionCuota { get; init; }

    /// <summary>Lo que se deduce de las adquisiciones intracomunitarias: casilla 36.</summary>
    public decimal IntracomunitariaDeducibleBase { get; init; }

    /// <summary>Casilla 37.</summary>
    public decimal IntracomunitariaDeducibleCuota { get; init; }

    /// <summary>Lo que las rectificativas de proveedores cambian de la base que autoliquidó la empresa. Suma en la casilla 14 con las de ventas.</summary>
    public decimal ComprasRectificadasBase { get; init; }

    /// <summary>La cuota de esa base. Suma en la casilla 15 con las de ventas.</summary>
    public decimal ComprasRectificadasCuota { get; init; }

    /// <summary>Lo que las rectificativas de proveedores cambian de lo deducido: casilla 40 (rectificación de deducciones).</summary>
    public decimal DeduccionesRectificadasBase { get; init; }

    /// <summary>Casilla 41.</summary>
    public decimal DeduccionesRectificadasCuota { get; init; }
}

/// <summary>
/// Resumen del <b>modelo 130</b> (pago fraccionado del IRPF en estimación directa). Es
/// <b>acumulativo</b> desde el 1 de enero: sobre el rendimiento neto acumulado (ingresos − gastos)
/// se aplica el 20 %, del que se descuentan las retenciones soportadas y los pagos fraccionados de
/// los trimestres anteriores del mismo ejercicio.
/// </summary>
public sealed record Modelo130Dto(
    int Anio, int Trimestre, DateOnly Desde, DateOnly Hasta,
    decimal IngresosAcumulados, decimal GastosAcumulados, decimal RendimientoAcumulado,
    decimal PagoFraccionadoBruto, decimal RetencionesAcumuladas, decimal PagosAnteriores,
    decimal Resultado);

/// <summary>
/// Resumen fiscal de un trimestre: modelos 303 (IVA) y 130 (IRPF) y, si ha habido operaciones con IGIC,
/// <paramref name="Igic"/> (lo que se declara en el modelo 420 de Canarias); null en otro caso.
/// </summary>
public sealed record ResumenTrimestralDto(Modelo303Dto Modelo303, Modelo130Dto Modelo130, ResumenIgicDto? Igic = null);

/// <summary>
/// Caso de uso: calcula los resúmenes fiscales de un trimestre (303 y 130) a partir de las facturas
/// emitidas y los gastos registrados. Es una <b>ayuda informativa</b> para preparar la
/// autoliquidación con la gestoría, no un envío oficial a la AEAT.
/// </summary>
public sealed class GenerarResumenesFiscales
{
    private const decimal PorcentajePagoFraccionado = 0.20m;

    private readonly IConsultaFacturas _facturas;
    private readonly IConsultaGastos _gastos;
    private readonly IConsultaUsoIva? _usoIva;

    public GenerarResumenesFiscales(IConsultaFacturas facturas, IConsultaGastos gastos, IConsultaUsoIva? usoIva = null)
    {
        _facturas = facturas;
        _gastos = gastos;
        _usoIva = usoIva;
    }

    public async Task<ResumenTrimestralDto> EjecutarAsync(Guid empresaId, int anio, int trimestre, CancellationToken ct = default)
    {
        if (trimestre is < 1 or > 4)
        {
            throw new ArgumentOutOfRangeException(nameof(trimestre), trimestre, "El trimestre debe estar entre 1 y 4.");
        }

        var facturas = await _facturas.ListarAsync(empresaId, ct).ConfigureAwait(false);
        var gastos = (await _gastos.ListarAsync(empresaId, ct).ConfigureAwait(false)).Where(g => EstadosGasto.Computa(g.Estado)).ToList();

        // Cada factura en su trimestre, aunque después se rectifique; la rectificativa, por la diferencia, en el suyo.
        var emitidas = EfectoDeFacturas.Calcular(facturas);
        var compensaciones = await CompensacionesReagp.CargarAsync(empresaId, _usoIva, ct).ConfigureAwait(false);

        var (desde, hasta) = RangoTrimestre(anio, trimestre);
        return new ResumenTrimestralDto(
            Calcular303(anio, trimestre, emitidas, gastos, compensaciones),
            Calcular130(anio, trimestre, emitidas.Where(f => !f.EsDeImpago).ToList(), gastos),
            ImpuestoIndirecto.Resumir(desde, hasta, emitidas, gastos));
    }

    private static Modelo303Dto Calcular303(
        int anio, int trimestre, IReadOnlyList<FacturaResumen> facturas, IReadOnlyList<GastoDto> gastos, CompensacionesReagp compensaciones)
    {
        var (desde, hasta) = RangoTrimestre(anio, trimestre);

        // El IVA va en el trimestre en que se devenga, que puede no ser el de la fecha de la factura.
        bool DelTrimestre(DateOnly fecha) => fecha >= desde && fecha <= hasta;
        var devengado = facturas.Where(f => DelTrimestre(f.FechaDevengo)).ToList();
        var deOtraFecha = devengado.Where(f => !DelTrimestre(f.FechaEmision) && ImpuestoIndirecto.LlevaIva(f)).ToList();
        var deOtroTrimestre = facturas.Where(f => DelTrimestre(f.FechaEmision) && !DelTrimestre(f.FechaDevengo) && ImpuestoIndirecto.LlevaIva(f)).ToList();
        var compras = IvaDeCompras.Sumar(gastos.Where(g => g.Fecha >= desde && g.Fecha <= hasta), compensaciones);

        var devBase = Redondeo.Dos(devengado.Sum(f => f.BaseSinIgic));
        var devCuota = Redondeo.Dos(devengado.Sum(f => f.CuotaSinIgic));

        return new Modelo303Dto(anio, trimestre, desde, hasta, devBase, devCuota, compras.InteriorBase, compras.InteriorCuota,
            Redondeo.Dos(devCuota + compras.Devengado - compras.Deducible + compras.ImportacionDiferida), compras.ReagpBase, compras.ReagpCompensacion,
            deOtraFecha.Count, Redondeo.Dos(deOtraFecha.Sum(f => f.CuotaSinIgic)), deOtroTrimestre.Count, Redondeo.Dos(deOtroTrimestre.Sum(f => f.CuotaSinIgic)))
        {
            RectificativasBase = Redondeo.Dos(devengado.Where(f => f.EsRectificativa).Sum(f => f.BaseSinIgic)),
            RectificativasCuota = Redondeo.Dos(devengado.Where(f => f.EsRectificativa).Sum(f => f.CuotaSinIgic)),
            IntracomunitariaBase = compras.IntracomunitariaBase, IntracomunitariaCuota = compras.IntracomunitariaCuota,
            ImportacionBase = compras.ImportacionBase, ImportacionCuota = compras.ImportacionCuota, ImportacionDiferida = compras.ImportacionDiferida,
            InversionBase = compras.InversionBase, InversionCuota = compras.InversionCuota,
            IntracomunitariaDeducibleBase = compras.IntracomunitariaDeducibleBase, IntracomunitariaDeducibleCuota = compras.IntracomunitariaDeducibleCuota,
            ComprasRectificadasBase = compras.AutoliquidadoRectificadoBase, ComprasRectificadasCuota = compras.AutoliquidadoRectificadoCuota,
            DeduccionesRectificadasBase = compras.RectificadoBase, DeduccionesRectificadasCuota = compras.RectificadoCuota,
        };
    }

    private static Modelo130Dto Calcular130(int anio, int trimestre, IReadOnlyList<FacturaResumen> facturas, IReadOnlyList<GastoDto> gastos)
    {
        // El 130 es acumulativo: para calcular los "pagos anteriores" hay que recorrer trimestre a
        // trimestre desde el primero hasta el pedido, arrastrando lo ya ingresado.
        decimal pagosAnteriores = 0m;
        Modelo130Dto? actual = null;

        for (var t = 1; t <= trimestre; t++)
        {
            var (_, hasta) = RangoTrimestre(anio, t);
            var inicioAnio = new DateOnly(anio, 1, 1);

            // Un ingreso es del día en que se entrega o se presta el servicio, no del de la factura; lo que se corrige después, de cuando se corrige.
            var delPeriodo = facturas.Where(f => (f.EsRectificativa ? f.FechaDevengo : f.FechaOperacion) is var dia && dia >= inicioAnio && dia <= hasta).ToList();
            var ingresos = Redondeo.Dos(delPeriodo.Sum(f => f.BaseImponible));
            var gastosAcum = Redondeo.Dos(gastos.Where(g => g.Fecha >= inicioAnio && g.Fecha <= hasta).Sum(g => g.Coste));
            var retenciones = Redondeo.Dos(delPeriodo.Sum(f => f.RetencionIrpf));

            var rendimiento = Redondeo.Dos(ingresos - gastosAcum);
            var bruto = Redondeo.Dos(Math.Max(0m, rendimiento * PorcentajePagoFraccionado));
            var resultado = Redondeo.Dos(Math.Max(0m, bruto - retenciones - pagosAnteriores));

            var (desdeT, hastaT) = RangoTrimestre(anio, t);
            actual = new Modelo130Dto(anio, t, desdeT, hastaT, ingresos, gastosAcum, rendimiento, bruto, retenciones, Redondeo.Dos(pagosAnteriores), resultado);
            pagosAnteriores += resultado;
        }

        return actual!;
    }

    private static (DateOnly Desde, DateOnly Hasta) RangoTrimestre(int anio, int trimestre)
    {
        var mesInicio = ((trimestre - 1) * 3) + 1;
        var desde = new DateOnly(anio, mesInicio, 1);
        var hasta = desde.AddMonths(3).AddDays(-1);
        return (desde, hasta);
    }
}
