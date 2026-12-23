using AlxorCore.Facturacion.Aplicacion;
using AlxorCore.Gastos.Aplicacion;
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
/// Separa lo que va por IVA de lo que va por IGIC. Una factura puede llevar los dos en líneas distintas; un gasto lleva
/// un solo tipo.
/// </summary>
internal static class ImpuestoIndirecto
{
    public static bool LlevaIva(FacturaResumen f) => !f.SoloIgic;

    public static bool LlevaIgic(FacturaResumen f) => f.SoloIgic || f.BaseIgic != 0m || f.CuotaIgic != 0m;

    public static bool EsIgic(GastoDto g) => Impuesto.EsIgic(g.CodigoIva);

    /// <summary>Null si en el periodo no hay ninguna operación con IGIC.</summary>
    public static ResumenIgicDto? Resumir(DateOnly desde, DateOnly hasta, IEnumerable<FacturaResumen> facturas, IEnumerable<GastoDto> gastos)
    {
        var ventas = facturas.Where(f => LlevaIgic(f) && f.FechaDevengo >= desde && f.FechaDevengo <= hasta).ToList();
        var compras = gastos.Where(g => EsIgic(g) && g.Fecha >= desde && g.Fecha <= hasta).ToList();
        if (ventas.Count == 0 && compras.Count == 0)
        {
            return null;
        }

        var devengado = Redondeo.Dos(ventas.Sum(f => f.CuotaIgic));
        var deducible = Redondeo.Dos(compras.Sum(g => g.CuotaIva));
        return new ResumenIgicDto(desde, hasta, Redondeo.Dos(ventas.Sum(f => f.BaseIgic)), devengado,
            Redondeo.Dos(compras.Sum(g => g.BaseImponible)), deducible, Redondeo.Dos(devengado - deducible));
    }
}
