using AlxorCore.Facturacion.Aplicacion;
using AlxorCore.Gastos.Aplicacion;
using AlxorCore.Gastos.Dominio;
using AlxorCore.Nucleo.Comun;

namespace AlxorCore.Informes.Aplicacion;

/// <summary>
/// Liquidación del <b>IGIC</b> de un periodo: lo repercutido en las facturas menos lo soportado en los gastos. El IGIC lo
/// gestiona la Agencia Tributaria Canaria (modelo 420 trimestral y 425 anual), así que no entra en el 303, el 390, los
/// libros de IVA ni el SII de la AEAT.
/// </summary>
public sealed record ResumenIgicDto(
    DateOnly Desde, DateOnly Hasta,
    decimal DevengadoBase, decimal DevengadoCuota, decimal DeducibleBase, decimal DeducibleCuota, decimal Resultado);

/// <summary>
/// Separa lo que va por IVA de lo que va por IGIC. Una factura de venta puede llevar los dos en líneas distintas; una de
/// compra, uno solo.
/// </summary>
internal static class ImpuestoIndirecto
{
    public static bool LlevaIva(FacturaResumen f) => !f.SoloIgic;

    public static bool LlevaIgic(FacturaResumen f) => f.SoloIgic || f.BaseIgic != 0m || f.CuotaIgic != 0m;

    public static bool EsIgic(GastoDto g) => g.Igic || Impuesto.EsIgic(g.CodigoIva);

    /// <summary>Null si en el periodo no hay ninguna operación con IGIC.</summary>
    public static ResumenIgicDto? Resumir(DateOnly desde, DateOnly hasta, IEnumerable<FacturaResumen> facturas, IEnumerable<GastoDto> gastos)
    {
        var ventas = facturas.Where(f => LlevaIgic(f) && f.FechaDevengo >= desde && f.FechaDevengo <= hasta).ToList();
        var compras = gastos.Where(g => EsIgic(g) && g.Fecha >= desde && g.Fecha <= hasta).ToList();
        if (ventas.Count == 0 && compras.Count == 0)
        {
            return null;
        }

        // Lo que autoliquida la empresa por inversión del sujeto pasivo está en lo devengado y en lo deducible.
        var filas = compras.SelectMany(g => g.PorImpuesto()).Where(d => d.Operacion is not (OperacionCompra.Exenta or OperacionCompra.NoSujeta)).ToList();
        var autoliquidadas = filas.Where(d => d.Autoliquidada).ToList();
        var devengado = Redondeo.Dos(ventas.Sum(f => f.CuotaIgic) + autoliquidadas.Sum(d => d.Cuota));
        var deducible = Redondeo.Dos(filas.Sum(d => d.CuotaDeducible));
        return new ResumenIgicDto(desde, hasta, Redondeo.Dos(ventas.Sum(f => f.BaseIgic) + autoliquidadas.Sum(d => d.Base)), devengado,
            Redondeo.Dos(filas.Sum(d => d.PorcentajeDeducible == 100m ? d.Base : Redondeo.Dos(d.Base * d.PorcentajeDeducible / 100m))), deducible, Redondeo.Dos(devengado - deducible));
    }
}
