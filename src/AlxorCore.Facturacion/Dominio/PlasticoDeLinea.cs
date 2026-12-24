using AlxorCore.Nucleo.Comun;

namespace AlxorCore.Facturacion.Dominio;

/// <summary>
/// El plástico que lleva una unidad de una línea vendida, tal como estaba en la ficha del artículo al venderlo. La línea de un kit guarda
/// uno por cada componente que lo lleva.
/// </summary>
/// <param name="ProductoId">El artículo que lo lleva: el de la línea o un componente del kit.</param>
/// <param name="Kg">Kilos de plástico por unidad de la línea; de ellos, <paramref name="KgNoReciclado"/> son los que tributan.</param>
/// <param name="Fabricado">El envase lo fabrica la empresa: repercute el impuesto. Si no, lo pagó al comprarlo.</param>
public sealed record PlasticoDeLinea(Guid ProductoId, string Articulo, ClavePlastico Clave, decimal Kg, decimal KgNoReciclado, RegimenPlastico Regimen = RegimenPlastico.Sujeto,
    bool Fabricado = false)
{
    /// <summary>La empresa repercute el impuesto de este plástico: lo ha fabricado y no está exento.</summary>
    public bool SeRepercute => Fabricado && Regimen == RegimenPlastico.Sujeto && KgNoReciclado > 0m;
}

/// <summary>El plástico de las líneas de un documento de venta: lo que se repercute, y lo que hay que decir de él al cliente.</summary>
public static class PlasticoDocumento
{
    /// <summary>Kilos no reciclados que se repercuten por una unidad de la línea.</summary>
    public static decimal KgRepercutidos(IReadOnlyList<PlasticoDeLinea>? plastico) => plastico?.Where(p => p.SeRepercute).Sum(p => p.KgNoReciclado) ?? 0m;

    /// <summary>El impuesto que se repercute por esa cantidad de la línea.</summary>
    public static decimal CuotaRepercutida(IReadOnlyList<PlasticoDeLinea>? plastico, decimal cantidad) =>
        cantidad <= 0m ? 0m : ImpuestoPlastico.Cuota(cantidad * KgRepercutidos(plastico));

    /// <summary>
    /// Las líneas de una factura con la del impuesto detrás: los kilos por su tipo, una por cada tipo de IVA, porque el impuesto lleva el de
    /// la mercancía (es parte de su base, art. 78 de la Ley del IVA).
    /// </summary>
    public static List<NuevaLinea> ConLineaDeImpuesto(IReadOnlyList<NuevaLinea> lineas)
    {
        ArgumentNullException.ThrowIfNull(lineas);
        var impuesto = lineas
            .Where(l => l is { Cantidad: > 0m, Plastico: not null })
            .GroupBy(l => (l.CodigoIva, l.PorcentajeIva, l.PorcentajeRecargo))
            .Select(g => (Iva: g.Key, Kg: ImpuestoPlastico.Kg(g.Sum(l => l.Cantidad * KgRepercutidos(l.Plastico)))))
            .Where(g => g.Kg > 0m)
            .Select(g => new NuevaLinea(DescripcionLineaImpuesto, g.Kg, ImpuestoPlastico.EurosPorKg, g.Iva.CodigoIva, g.Iva.PorcentajeIva,
                // Lo repercutido se ingresa: no deja margen.
                CosteUnitario: ImpuestoPlastico.EurosPorKg, PorcentajeRecargo: g.Iva.PorcentajeRecargo,
                UnidadPrecio: "kg", PrecioEnUnidadPrecio: ImpuestoPlastico.EurosPorKg, ImpuestoPlastico: true, EnEuros: true));
        return [.. lineas, .. impuesto];
    }

    /// <summary>Las líneas de una factura cuyo precio ya lleva el impuesto: cuenta como coste, porque se ingresa.</summary>
    public static List<NuevaLinea> ConImpuestoIncluido(IReadOnlyList<NuevaLinea> lineas)
    {
        ArgumentNullException.ThrowIfNull(lineas);
        return lineas.Select(l => KgRepercutidos(l.Plastico) is > 0m and var kg ? l with { CosteUnitario = Redondeo.Precio(l.CosteUnitario + (kg * ImpuestoPlastico.EurosPorKg)) } : l).ToList();
    }

    /// <summary>Los kilos y la cuota van en la cantidad y el importe de la línea.</summary>
    public const string DescripcionLineaImpuesto = ImpuestoPlastico.Nombre + " (kg de plástico no reciclado)";

    /// <summary>
    /// Lo que la factura o el albarán dicen del impuesto (art. 82.9 de la Ley 7/2022): lo que se repercute dentro del precio, el artículo por
    /// el que algo no tributa y, si el cliente lo pide, lo ya pagado por los envases que no fabrica la empresa. Null si no hay nada que decir.
    /// </summary>
    /// <param name="informar">El cliente pide los datos de los envases comprados.</param>
    /// <param name="repercutido">Cómo se dice lo que se repercute: «el precio incluye» o «se añade en la factura». Null si ya lleva su línea.</param>
    public static string? Mencion(IEnumerable<(decimal Cantidad, IReadOnlyList<PlasticoDeLinea>? Plastico)> lineas, bool informar, Func<string, string, string>? repercutido)
    {
        ArgumentNullException.ThrowIfNull(lineas);
        var plasticos = lineas.Where(l => l.Cantidad > 0m).SelectMany(l => (l.Plastico ?? []).Select(p => (Plastico: p, Kg: l.Cantidad * p.KgNoReciclado)))
            .Where(x => x.Kg > 0m && (x.Plastico.Fabricado || informar)).ToList();
        var partes = new List<string>();
        var suyo = ImpuestoPlastico.Kg(plasticos.Where(x => x.Plastico.SeRepercute).Sum(x => x.Kg));
        if (suyo > 0m && repercutido is not null)
        {
            partes.Add(repercutido(Euros(ImpuestoPlastico.Cuota(suyo)), Kilos(suyo)));
        }

        var pagado = ImpuestoPlastico.Kg(plasticos.Where(x => !x.Plastico.Fabricado && x.Plastico.Regimen == RegimenPlastico.Sujeto).Sum(x => x.Kg));
        if (pagado > 0m)
        {
            partes.Add($"{Euros(ImpuestoPlastico.Cuota(pagado))} ya satisfechos por {Kilos(pagado)} de plástico no reciclado");
        }

        partes.AddRange(plasticos.Where(x => x.Plastico.Regimen != RegimenPlastico.Sujeto)
            .GroupBy(x => (Articulo: ImpuestoPlastico.ArticuloLey(x.Plastico.Regimen, x.Plastico.Clave), NoSujeto: ImpuestoPlastico.EsNoSujeto(x.Plastico.Regimen)))
            .OrderBy(g => g.Key.Articulo, StringComparer.Ordinal)
            .Select(g => $"{Kilos(ImpuestoPlastico.Kg(g.Sum(x => x.Kg)))} de plástico no reciclado {(g.Key.NoSujeto ? "no sujetos" : "exentos")} (art. {g.Key.Articulo})"));
        return partes.Count == 0 ? null : $"{ImpuestoPlastico.Nombre} (Ley 7/2022): {string.Join("; ", partes)}.";
    }

    private static string Euros(decimal importe) => $"{importe.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture).Replace('.', ',')} €";

    private static string Kilos(decimal kg) => $"{kg.EnEspanol()} kg";
}
