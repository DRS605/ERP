using System.Globalization;
using System.Text;
using AlxorCore.Documentos.Aplicacion;
using static AlxorCore.Informes.Aplicacion.FormatoPrecios;

namespace AlxorCore.Informes.Aplicacion;

/// <summary>Qué se enseña en el impreso.</summary>
/// <param name="CodigoBarras">Con el código de barras de cada artículo.</param>
/// <param name="SoloNeto">Solo el precio final, sin el descuento que lleva.</param>
public sealed record OpcionesListaPrecios(bool CodigoBarras = false, bool SoloNeto = false);

/// <summary>
/// La lista de precios de venta en papel, para el cliente, y en hoja de cálculo. El CSV lleva un tramo por fila y los nombres de
/// columna que entiende la importación de precios: se puede cambiar en Excel y volver a leerlo.
/// </summary>
public static class ImpresoPreciosVenta
{
    private const string SinPrecio = "Consultar";

    public static InformePdf Pdf(PreciosVentaDto datos, OpcionesListaPrecios? opciones = null)
    {
        ArgumentNullException.ThrowIfNull(datos);
        var o = opciones ?? new OpcionesListaPrecios();
        var precios = datos.Grupos.SelectMany(g => g.Precios).ToList();
        // Una columna vacía en todas las filas solo quita sitio.
        var conDescuento = !o.SoloNeto && precios.Exists(p => p.Tramos.Any(t => t.Descuento != 0m));
        var conFin = precios.Exists(p => p.Hasta is not null);
        var comparada = datos.Comparar is not null;
        var conSuya = precios.Exists(p => p.DelCliente is not null);
        List<InformePdfColumna> columnas = [new("Código", false, 1.1f)];
        if (conSuya)
        {
            columnas.Add(new("Su referencia", false, 1.2f));
        }

        columnas.Add(new("Artículo", false, 3.2f));
        if (o.CodigoBarras)
        {
            columnas.Add(new("Código de barras", false, 1.4f));
        }

        columnas.Add(new("Precio", true, 1.7f));
        if (conDescuento)
        {
            columnas.AddRange([new("Dto. %", true, 0.7f), new("Neto", true, 1f)]);
        }

        columnas.AddRange([new("Por", false, 1.1f), new("IVA %", true, 0.6f)]);
        if (comparada)
        {
            columnas.AddRange([new($"El {Fecha(datos.Comparar)}", true, 1.1f), new("Variación", true, 0.9f)]);
        }

        if (conFin)
        {
            columnas.Add(new("Oferta hasta", true, 1.1f));
        }

        var filas = new List<IReadOnlyList<string>>();
        var estilos = new List<string>();
        foreach (var g in datos.Grupos)
        {
            if (datos.Agrupacion != AgrupacionPreciosVenta.Ninguna)
            {
                filas.Add([g.Nombre, .. Enumerable.Repeat("", columnas.Count - 1)]);
                estilos.Add(EstiloFilaInforme.Grupo);
            }

            foreach (var p in g.Precios)
            {
                var desde = p.Tramos.Select(t => t.CantidadDesde).ToList();
                List<string> fila = [p.Referencia ?? ""];
                if (conSuya)
                {
                    fila.Add(p.DelCliente?.Codigo ?? "");
                }

                fila.Add(p.DelCliente?.Nombre ?? p.Articulo);
                if (o.CodigoBarras)
                {
                    fila.Add(p.CodigoBarras ?? "");
                }

                fila.Add(p.Tramos.Count == 0 ? SinPrecio : string.Join('\n', p.Tramos.Select((t, i) => Tramo(desde, i) + Precio(conDescuento ? t.Precio : t.Neto))));
                if (conDescuento)
                {
                    fila.AddRange([string.Join('\n', p.Tramos.Select(t => t.Descuento == 0m ? "" : Cantidad(t.Descuento))), string.Join('\n', p.Tramos.Select(t => Precio(t.Neto)))]);
                }

                fila.AddRange([PorUnidad(datos.Divisa, p.PrecioPor, p.Unidad), Cantidad(p.PorcentajeIva)]);
                if (comparada)
                {
                    fila.AddRange([p.Anterior is { } a ? Precio(a) : "", p.Variacion is { } v and not 0m ? Porcentaje(v) : ""]);
                }

                if (conFin)
                {
                    fila.Add(Fecha(p.Hasta));
                }

                filas.Add(fila);
                estilos.Add("");
            }
        }

        return new InformePdf("Tarifa de precios", Subtitulo(datos), columnas, filas, null, estilos, Vertical: true);
    }

    public static string Csv(PreciosVentaDto datos)
    {
        ArgumentNullException.ThrowIfNull(datos);
        var sb = new StringBuilder(Fila(["Código", "Código de barras", "Descripción", "Familia", datos.ConIva ? "Precio con IVA" : "Precio sin IVA", "Dto.", "Divisa", "Unidad", "Precio por", "Cantidad desde",
            "Neto", "IVA %", "Vigente hasta", "Variantes", "Anterior", "Variación %", "Su referencia", "Su nombre"])).Append('\n');
        foreach (var p in datos.Grupos.SelectMany(g => g.Precios))
        {
            foreach (var t in p.Tramos.Count == 0 ? [null] : p.Tramos.Cast<TramoPrecioVentaDto?>())
            {
                sb.Append(Fila([p.Referencia, p.CodigoBarras, p.Articulo, p.Familia, Num(t?.Precio), Num(t?.Descuento), datos.Divisa, p.Unidad, Num(p.PrecioPor), Num(t?.CantidadDesde), Num(t?.Neto),
                    Num(p.PorcentajeIva), Fecha(t?.Hasta), p.Variantes == 0 ? "" : Num(p.Variantes), Num(p.Anterior), Num(p.Variacion), p.DelCliente?.Codigo, p.DelCliente?.Nombre])).Append('\n');
            }
        }

        return sb.ToString();
    }

    /// <summary>«tarifa-mayorista-20261222.pdf».</summary>
    public static string NombreArchivo(PreciosVentaDto datos, string extension)
    {
        ArgumentNullException.ThrowIfNull(datos);
        var nombre = string.Join('-', new string(Plano(datos.Nombre).Select(c => char.IsAsciiLetterOrDigit(c) ? c : ' ').ToArray()).Split(' ', StringSplitOptions.RemoveEmptyEntries));
        return $"tarifa-{(nombre.Length == 0 ? "precios" : nombre)}-{datos.Dia.ToString("yyyyMMdd", CultureInfo.InvariantCulture)}.{extension}";
    }

    private static string Subtitulo(PreciosVentaDto datos)
    {
        List<string> partes = [datos.Nombre, $"Precios del {Fecha(datos.Dia)}", datos.ConIva ? "IVA incluido" : "Sin IVA"];
        if (datos.Divisa != "EUR")
        {
            partes.Add($"En {datos.Divisa}");
        }

        if (datos.ValeHasta is not null)
        {
            partes.Add($"Vigente hasta el {Fecha(datos.ValeHasta)}");
        }

        return string.Join(" · ", partes.Concat(datos.Filtros));
    }
}
