using AlxorCore.Gastos.Aplicacion;
using AlxorCore.Gastos.Dominio;
using AlxorCore.Nucleo.Comun;

namespace AlxorCore.Informes.Aplicacion;

/// <summary>Lo que una factura de compra suma con uno de sus impuestos: una fila del libro de recibidas y lo que se lleva a las declaraciones.</summary>
/// <param name="Compensacion">Su cuota es la compensación del régimen especial de la agricultura, y no IVA.</param>
internal sealed record ImpuestoRecibido(GastoDto Gasto, DesgloseGasto Fila, bool Compensacion)
{
    /// <summary>La parte de la base que corresponde a lo que se deduce.</summary>
    public decimal BaseDeducible => Fila.PorcentajeDeducible == 100m ? Fila.Base : Redondeo.Dos(Fila.Base * Fila.PorcentajeDeducible / 100m);

    /// <summary>Las facturas de compra computables, separadas por impuesto.</summary>
    public static IEnumerable<ImpuestoRecibido> De(IEnumerable<GastoDto> gastos, CompensacionesReagp compensaciones) =>
        gastos.SelectMany(g => Juntos(g.PorImpuesto()).Select(d => new ImpuestoRecibido(g, d, compensaciones.Es(g, d))));

    /// <summary>La mercancía y los servicios del mismo proveedor de la Unión solo se separan en el 349: aquí van en una sola fila.</summary>
    private static IEnumerable<DesgloseGasto> Juntos(IReadOnlyList<DesgloseGasto> desglose) =>
        !desglose.Any(d => d.Servicio) ? desglose : desglose.GroupBy(d => (d.CodigoIva, d.PorcentajeIva, d.PorcentajeRecargo, d.Operacion, d.PorcentajeDeducible, d.DeRectificada, d.Diferida))
            .Select(x => x.First() with { Servicio = false, Base = x.Sum(d => d.Base), Cuota = x.Sum(d => d.Cuota), Recargo = x.Sum(d => d.Recargo), CuotaDeducible = x.Sum(d => d.CuotaDeducible) });
}

/// <summary>
/// El IVA de las compras de un periodo tal como se declara: lo que autoliquida la empresa va a lo devengado y, en la parte que se deduce, a lo deducible.
/// </summary>
/// <param name="InteriorBase">Bases deducibles de operaciones interiores, con las de inversión del sujeto pasivo: casilla 28 del 303.</param>
/// <param name="InteriorCuota">Casilla 29 del 303.</param>
/// <param name="IntracomunitariaBase">Adquisiciones intracomunitarias devengadas: casilla 10 del 303.</param>
/// <param name="IntracomunitariaCuota">Casilla 11 del 303.</param>
/// <param name="InversionBase">Otras operaciones con inversión del sujeto pasivo devengadas: casilla 12 del 303.</param>
/// <param name="InversionCuota">Casilla 13 del 303.</param>
/// <param name="IntracomunitariaDeducibleBase">Casilla 36 del 303.</param>
/// <param name="IntracomunitariaDeducibleCuota">Casilla 37 del 303.</param>
internal sealed record IvaDeCompras(
    decimal InteriorBase, decimal InteriorCuota, decimal IntracomunitariaBase, decimal IntracomunitariaCuota, decimal InversionBase, decimal InversionCuota,
    decimal IntracomunitariaDeducibleBase, decimal IntracomunitariaDeducibleCuota, decimal ReagpBase, decimal ReagpCompensacion)
{
    /// <summary>Lo que las rectificativas recibidas cambian de lo que se dedujo: casilla 40 del 303.</summary>
    public decimal RectificadoBase { get; init; }

    /// <summary>Casilla 41 del 303.</summary>
    public decimal RectificadoCuota { get; init; }

    /// <summary>Lo que cambian de lo que autoliquidó la empresa: casilla 14 del 303, con las rectificativas de ventas.</summary>
    public decimal AutoliquidadoRectificadoBase { get; init; }

    /// <summary>Casilla 15 del 303.</summary>
    public decimal AutoliquidadoRectificadoCuota { get; init; }

    /// <summary>IVA a la importación que se deduce: casilla 32 del 303.</summary>
    public decimal ImportacionBase { get; init; }

    /// <summary>Casilla 33 del 303.</summary>
    public decimal ImportacionCuota { get; init; }

    /// <summary>La cuota que ha liquidado la aduana y no se le ha pagado: casilla 77 del 303.</summary>
    public decimal ImportacionDiferida { get; init; }

    public decimal Devengado => IntracomunitariaCuota + InversionCuota + AutoliquidadoRectificadoCuota;

    public decimal Deducible => InteriorCuota + ImportacionCuota + IntracomunitariaDeducibleCuota + ReagpCompensacion + RectificadoCuota;

    /// <summary>
    /// Lo exento y lo no sujeto no suman base ni cuota. El IVA a la importación es el de la declaración aduanera, y no el de la factura del proveedor extranjero. Lo que rectifica el proveedor se declara aparte, en el periodo en que se recibe su
    /// factura (LIVA art. 114.Dos.2.º). Las compensaciones agrarias tienen una sola casilla.
    /// </summary>
    public static IvaDeCompras Sumar(IEnumerable<GastoDto> gastos, CompensacionesReagp compensaciones)
    {
        var filas = ImpuestoRecibido.De(gastos.Where(g => !ImpuestoIndirecto.EsIgic(g)), compensaciones).ToList();
        var reagp = filas.Where(f => f.Compensacion).ToList();
        var declaradas = filas.Where(f => !f.Compensacion && f.Fila.Operacion is OperacionCompra.Interior or OperacionCompra.InversionSujetoPasivo or OperacionCompra.Intracomunitaria
                or OperacionCompra.Importacion)
            .ToLookup(f => f.Gasto.Rectificacion is not null || f.Gasto.Dua is { PuedeRestar: true });
        var interior = declaradas[false].Where(f => f.Fila.Operacion is OperacionCompra.Interior or OperacionCompra.InversionSujetoPasivo).ToList();
        var importacion = declaradas[false].Where(f => f.Fila.Operacion == OperacionCompra.Importacion && f.Fila.PorcentajeIva != 0m).ToList();
        var intra = declaradas[false].Where(f => f.Fila.Operacion == OperacionCompra.Intracomunitaria).ToList();
        var inversion = declaradas[false].Where(f => f.Fila.Operacion == OperacionCompra.InversionSujetoPasivo).ToList();
        var autoliquidadas = declaradas[true].Where(f => f.Fila is { Autoliquidada: true, Diferida: false }).ToList();
        return new IvaDeCompras(
            Redondeo.Dos(interior.Sum(f => f.BaseDeducible)), Redondeo.Dos(interior.Sum(f => f.Fila.CuotaDeducible)),
            Redondeo.Dos(intra.Sum(f => f.Fila.Base)), Redondeo.Dos(intra.Sum(f => f.Fila.Cuota)),
            Redondeo.Dos(inversion.Sum(f => f.Fila.Base)), Redondeo.Dos(inversion.Sum(f => f.Fila.Cuota)),
            Redondeo.Dos(intra.Sum(f => f.BaseDeducible)), Redondeo.Dos(intra.Sum(f => f.Fila.CuotaDeducible)),
            Redondeo.Dos(reagp.Sum(f => f.Fila.Base)), Redondeo.Dos(reagp.Sum(f => f.Fila.CuotaDeducible)))
        {
            ImportacionBase = Redondeo.Dos(importacion.Sum(f => f.BaseDeducible)), ImportacionCuota = Redondeo.Dos(importacion.Sum(f => f.Fila.CuotaDeducible)),
            ImportacionDiferida = Redondeo.Dos(filas.Where(f => f.Fila.Diferida).Sum(f => f.Fila.Cuota)),
            RectificadoBase = Redondeo.Dos(declaradas[true].Sum(f => f.BaseDeducible)), RectificadoCuota = Redondeo.Dos(declaradas[true].Sum(f => f.Fila.CuotaDeducible)),
            AutoliquidadoRectificadoBase = Redondeo.Dos(autoliquidadas.Sum(f => f.Fila.Base)), AutoliquidadoRectificadoCuota = Redondeo.Dos(autoliquidadas.Sum(f => f.Fila.Cuota)),
        };
    }
}
