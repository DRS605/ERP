using System.Globalization;
using System.Text;
using AlxorCore.Documentos.Aplicacion;

namespace AlxorCore.Informes.Aplicacion;

/// <summary>
/// Los precios de compra en papel y en hoja de cálculo. El CSV lleva un tramo por fila y los nombres de columna que entiende la
/// importación de tarifas: se le puede mandar al proveedor, que lo rellene y volver a leerlo.
/// </summary>
public static class ImpresoPreciosCompra
{
    private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

    public static InformePdf Pdf(PreciosCompraDto datos)
    {
        ArgumentNullException.ThrowIfNull(datos);
        var porArticulo = datos.Agrupacion == AgrupacionPreciosCompra.Articulo;
        var porProveedor = datos.Agrupacion == AgrupacionPreciosCompra.Proveedor;
        var columnas = new List<InformePdfColumna>();
        if (!porArticulo)
        {
            columnas.AddRange([new("Código", false, 0.9f), new("Artículo", false, 2.6f)]);
        }

        if (!porProveedor)
        {
            columnas.Add(new("Proveedor", false, 2f));
        }

        columnas.AddRange([new("Su referencia", false, 1.3f), new("Precio", true, 1.6f), new("Dto.", true, 0.6f), new("Neto", true, 0.9f), new("Por", false, 1f), new("€ por unidad", true, 1.2f),
            new("Variación", true, 0.8f), new("Vale desde", true, 1.1f), new("Hasta", true, 1.1f), new("Última compra", true, 1.2f)]);

        var filas = new List<IReadOnlyList<string>>();
        var estilos = new List<string>();
        foreach (var g in datos.Grupos)
        {
            if (datos.Agrupacion != AgrupacionPreciosCompra.Ninguna)
            {
                filas.Add([$"{g.Nombre} · {Contar(g.Precios.Count)}", .. Enumerable.Repeat("", columnas.Count - 1)]);
                estilos.Add(EstiloFilaInforme.Grupo);
            }

            foreach (var p in g.Precios)
            {
                var fila = new List<string>();
                if (!porArticulo)
                {
                    fila.AddRange([p.Referencia ?? "", p.Articulo]);
                }

                if (!porProveedor)
                {
                    fila.Add(p.Habitual ? $"{p.Proveedor} (habitual)" : p.Proveedor);
                }

                var tramos = p.Tramos;
                fila.AddRange([p.ReferenciaProveedor ?? "",
                    tramos.Count == 0 ? "Sin precio" : string.Join('\n', tramos.Select((t, i) => Tramo(tramos, i) + Precio(t.Precio))),
                    string.Join('\n', tramos.Select(t => Descuentos(t))), string.Join('\n', tramos.Select(t => Precio(t.Neto))), tramos.Count == 0 ? "" : PorUnidad(p),
                    p.PrecioBase is { } b ? $"{Precio(b)} / {p.UnidadBase}" : p.FaltaCambio ? $"Sin cambio {p.Divisa}" : "",
                    p.Variacion is { } v ? Porcentaje(v) : "", Fecha(p.Desde), Fecha(p.Hasta),
                    p.UltimaCompra is { } u ? $"{Precio(u.Precio)}\n{Fecha(u.Fecha)}" : ""]);
                filas.Add(fila);
                estilos.Add("");
            }
        }

        return new InformePdf("PRECIOS DE COMPRA", Subtitulo(datos), columnas, filas, null, estilos);
    }

    public static string Csv(PreciosCompraDto datos)
    {
        ArgumentNullException.ThrowIfNull(datos);
        var sb = new StringBuilder("Proveedor;Referencia proveedor;Nuestro código;Código de barras;Descripción;Familia;Precio;Dto. 1;Dto. 2;Divisa;Unidad;Precio por;Cantidad desde;Mínimo;Múltiplo;Plazo;"
            + "Neto;Euros por unidad base;Unidad base;Anterior;Variación %;Vale desde;Vale hasta;Habitual;Más barato;Última compra;Precio última compra\n");
        foreach (var p in datos.Grupos.SelectMany(g => g.Precios))
        {
            foreach (var t in p.Tramos.Count == 0 ? [null] : p.Tramos.Cast<TramoPrecioCompraDto?>())
            {
                sb.AppendJoin(';', new[]
                {
                    p.Proveedor, p.ReferenciaProveedor, p.Referencia, p.CodigoBarras, p.Articulo, p.Familia, Num(t?.Precio), Num(t?.Descuento), Num(t?.Descuento2), p.Divisa, p.UnidadPrecio, Num(p.PrecioPor),
                    Num(t?.CantidadDesde), Num(p.CantidadMinima), Num(p.Multiplo), p.PlazoEntregaDias.ToString(Inv), Num(t?.Neto), Num(p.PrecioBase), p.UnidadBase, Num(p.AnteriorBase), Num(p.Variacion),
                    Fecha(p.Desde), Fecha(p.Hasta), p.Habitual ? "Sí" : "No", p.MasBarato, Fecha(p.UltimaCompra?.Fecha), Num(p.UltimaCompra?.Precio),
                }.Select(v => Escapar(v ?? ""))).Append('\n');
            }
        }

        return sb.ToString();
    }

    /// <summary>«precios-compra-20261222.pdf».</summary>
    public static string NombreArchivo(PreciosCompraDto datos, string extension)
    {
        ArgumentNullException.ThrowIfNull(datos);
        return $"precios-compra-{datos.Dia.ToString("yyyyMMdd", Inv)}.{extension}";
    }

    private static string Subtitulo(PreciosCompraDto datos) => string.Join(" · ", datos.Filtros.Prepend($"A {Fecha(datos.Dia)}").Append(Contar(datos.Grupos.Sum(g => g.Precios.Count))));

    private static string Contar(int n) => n == 1 ? "1 precio" : $"{n} precios";

    private static string PorUnidad(PrecioCompraDto p) =>
        (p.Divisa == "EUR" ? "" : $"{p.Divisa} / ") + (p.PrecioPor == 1m ? p.UnidadPrecio : $"{Cantidad(p.PrecioPor)} × {p.UnidadPrecio}");

    // Un solo precio para cualquier cantidad no necesita decirlo.
    private static string Tramo(IReadOnlyList<TramoPrecioCompraDto> tramos, int i) =>
        tramos[i].CantidadDesde > 0m ? $"{Cantidad(tramos[i].CantidadDesde)} o más: " : tramos.Count > 1 ? $"Menos de {Cantidad(tramos[1].CantidadDesde)}: " : "";

    private static string Descuentos(TramoPrecioCompraDto t) =>
        t.Descuento2 != 0m ? $"{Cantidad(t.Descuento)}+{Cantidad(t.Descuento2)}" : t.Descuento != 0m ? Cantidad(t.Descuento) : "";

    private static string Precio(decimal n) => n.ToString("0.00##", Inv).Replace('.', ',');

    private static string Cantidad(decimal n) => n.ToString("0.####", Inv).Replace('.', ',');

    private static string Num(decimal? n) => n is { } v ? Cantidad(v) : "";

    private static string Porcentaje(decimal n) => (n > 0m ? "+" : "") + n.ToString("0.0", Inv).Replace('.', ',') + " %";

    private static string Fecha(DateOnly? f) => f?.ToString("dd/MM/yyyy", Inv) ?? "";

    private static string Escapar(string valor) =>
        valor.Contains(';', StringComparison.Ordinal) || valor.Contains('"', StringComparison.Ordinal) || valor.Contains('\n', StringComparison.Ordinal)
            ? "\"" + valor.Replace("\"", "\"\"", StringComparison.Ordinal) + "\""
            : valor;
}
