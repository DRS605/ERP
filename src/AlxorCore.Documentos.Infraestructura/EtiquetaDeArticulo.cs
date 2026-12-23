using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using AlxorCore.Documentos.Aplicacion;
using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;

namespace AlxorCore.Documentos.Infraestructura;

/// <summary>
/// Dibuja la etiqueta de un artículo en su hueco: el nombre arriba, el código de barras en medio y debajo el código y el precio. La letra
/// es la mayor con la que queda sitio para unas barras que se lean, de las etiquetas de 65 por hoja a las de una caja.
/// </summary>
internal static partial class EtiquetaDeArticulo
{
    // Un código con barras más anchas que esto no se lee mejor.
    private const float ModuloMaximo = 0.5f;

    // Las impresoras de etiquetas ponen 8 puntos por milímetro: una barra que no sea de puntos enteros sale con el ancho cambiado.
    private const float PuntoImpresora = 0.125f;

    private const float MmPorPunto = 25.4f / 72f;
    private const float Interlineado = 1.15f;
    private const float LetraMinima = 5f;
    private const float LetraMaxima = 24f;

    public static void Pintar(IContainer hueco, EtiquetaArticuloPdf e, FormatoEtiquetas formato, bool rollo)
    {
        var (ancho, alto) = (formato.Ancho - (2 * formato.MargenLados), formato.Alto - (2 * formato.MargenBordes) - 0.2f);
        if (e is { Titular: true, Nombre: { Length: > 0 } titular })
        {
            PintarTitular(hueco, e, titular, formato, ancho, alto, rollo);
            return;
        }

        var minimo = Math.Clamp(alto * 0.36f, 5f, 28f);
        var letra = LetraMaxima;
        while (letra > LetraMinima && Letras(e, letra, ancho) + (e.Barras is null ? 0f : minimo) > alto)
        {
            letra -= 0.25f;
        }

        var barras = Math.Clamp(alto - Letras(e, letra, ancho), 4f, 35f);
        // Si una etiqueta diminuta no da para todo, se encoge antes que partirse en dos.
        hueco.PaddingHorizontal(formato.MargenLados, Unit.Millimetre).PaddingVertical(formato.MargenBordes, Unit.Millimetre).AlignMiddle().ScaleToFit().Column(col =>
        {
            if (e.Marca is { Length: > 0 } marca)
            {
                col.Item().Text(marca).FontSize(letra * 0.8f).FontColor(Colors.Grey.Darken2).LineHeight(Interlineado).ClampLines(1);
            }

            if (e.Nombre is { Length: > 0 } nombre)
            {
                col.Item().Text(SinPartir().Replace(nombre, "$1\u00a0$2")).FontSize(letra).SemiBold().LineHeight(Interlineado).ClampLines(LineasDelNombre(nombre, letra, ancho));
            }

            if (e.Barras is { } codigo)
            {
                PintarBarras(col, codigo, AnchoDe(codigo, ancho, rollo), barras, Numeros(letra));
            }

            if (e.Lote is { Length: > 0 } lote)
            {
                col.Item().Text(lote).FontSize(letra * 0.9f).SemiBold().LineHeight(Interlineado).ClampLines(1);
            }

            var aparte = VaAparte(e, letra, ancho);
            if (Pie(e).Length > 0 && (aparte || e.Precio is null))
            {
                col.Item().Text(Pie(e)).FontSize(letra * 0.8f).LineHeight(Interlineado).ClampLines(1);
            }

            if (e.Precio is not null)
            {
                col.Item().Row(fila =>
                {
                    fila.RelativeItem().AlignBottom().Text(aparte ? "" : Pie(e)).FontSize(letra * 0.8f).LineHeight(Interlineado).ClampLines(1);
                    if (e.Precio is { } precio)
                    {
                        fila.AutoItem().PaddingLeft(1f, Unit.Millimetre).AlignBottom().Column(p =>
                        {
                            p.Item().AlignRight().Text(precio).FontSize(letra * 1.7f).Bold().LineHeight(1f);
                            if (e.Detalle is { Length: > 0 } detalle)
                            {
                                p.Item().AlignRight().Text(detalle).FontSize(letra * 0.7f).LineHeight(Interlineado);
                            }
                        });
                    }
                });
            }
        });
    }

    // El código llena el ancho sin pasar de media etiqueta; las barras, lo que queda.
    private static void PintarTitular(IContainer hueco, EtiquetaArticuloPdf e, string titular, FormatoEtiquetas formato, float ancho, float alto, bool rollo)
    {
        var pie = Pie(e);
        var letraPie = Math.Clamp(alto * 0.09f / MmPorPunto, LetraMinima, 14f);
        var altoPie = pie.Length == 0 ? 0f : letraPie * Interlineado * MmPorPunto;
        var letra = Math.Clamp(Math.Min(ancho / (titular.Length * 0.62f * MmPorPunto), alto * (e.Barras is null ? 0.7f : 0.45f) / (1.2f * MmPorPunto)), LetraMinima, 160f);
        var barras = Math.Clamp(alto - (letra * 1.2f * MmPorPunto) - altoPie - 1.5f, 4f, 45f);
        hueco.PaddingHorizontal(formato.MargenLados, Unit.Millimetre).PaddingVertical(formato.MargenBordes, Unit.Millimetre).AlignMiddle().ScaleToFit().Column(col =>
        {
            col.Item().AlignCenter().Text(titular).FontSize(letra).Bold().LineHeight(1.2f).ClampLines(1);
            if (e.Barras is { } codigo)
            {
                col.Item().AlignCenter().Width(AnchoDe(codigo, ancho, rollo), Unit.Millimetre).Height(barras, Unit.Millimetre).Svg(hoja => Svg(codigo, hoja));
            }

            if (pie.Length > 0)
            {
                col.Item().PaddingTop(0.7f, Unit.Millimetre).AlignCenter().Text(pie).FontSize(letraPie).LineHeight(Interlineado).ClampLines(1);
            }
        });
    }

    /// <summary>Las barras, de ese ancho y ese alto en milímetros, y debajo lo que dicen.</summary>
    public static void PintarBarras(ColumnDescriptor col, CodigoDeBarrasPdf codigo, float ancho, float alto, float letra)
    {
        // Lo que se lee va separado de las barras lo justo para que el lector no lo pise.
        col.Item().PaddingTop(0.5f, Unit.Millimetre).AlignCenter().Width(ancho, Unit.Millimetre).Height(alto, Unit.Millimetre).Svg(hoja => Svg(codigo, hoja));
        col.Item().PaddingTop(0.2f, Unit.Millimetre).AlignCenter().Text(Legible(codigo)).FontSize(letra).LineHeight(Interlineado).ClampLines(1);
    }

    // Lo que ocupa de alto todo lo que no son barras, en milímetros.
    private static float Letras(EtiquetaArticuloPdf e, float letra, float ancho)
    {
        float Lineas(float tamano, int cuantas = 1) => tamano * Interlineado * cuantas * MmPorPunto;
        var alto = (e.Marca is { Length: > 0 } ? Lineas(letra * 0.8f) : 0f) + (e.Nombre is { Length: > 0 } n ? Lineas(letra, LineasDelNombre(n, letra, ancho)) : 0f)
            + (e.Barras is null ? 0f : Lineas(Numeros(letra)) + 0.7f) + (e.Lote is { Length: > 0 } ? Lineas(letra * 0.9f) : 0f);
        var pie = Pie(e).Length == 0 ? 0f : Lineas(letra * 0.8f);
        var precio = e.Precio is null ? 0f : (letra * 1.7f * 1.25f * MmPorPunto) + (e.Detalle is null ? 0f : Lineas(letra * 0.7f));
        return alto + (VaAparte(e, letra, ancho) ? pie + precio : Math.Max(pie, precio));
    }

    // El código va a la izquierda del precio si le queda sitio; si no, encima.
    private static bool VaAparte(EtiquetaArticuloPdf e, float letra, float ancho) => e.Precio is not null && Pie(e).Length > 0
        && AnchoTexto(Pie(e), letra * 0.8f) + Math.Max(AnchoTexto(e.Precio, letra * 1.7f), AnchoTexto(e.Detalle ?? "", letra * 0.7f)) + 2f > ancho;

    private static int LineasDelNombre(string nombre, float letra, float ancho) => AnchoTexto(nombre, letra) > ancho ? 2 : 1;

    // Una letra mide de ancho algo más de la mitad que de alto.
    private static float AnchoTexto(string texto, float letra) => texto.Length * letra * 0.57f * MmPorPunto;

    // «4 l» o «80 g» no se separan al pasar de línea.
    [GeneratedRegex(@"(\d) (\p{Ll}{1,3})\b")]
    private static partial Regex SinPartir();

    private static float Numeros(float letra) => Math.Clamp(letra * 0.85f, LetraMinima, 12f);

    private static string Pie(EtiquetaArticuloPdf e) => string.Join(" · ", new[] { e.Codigo, e.Unidad }.Where(t => !string.IsNullOrWhiteSpace(t)));

    private static float AnchoDe(CodigoDeBarrasPdf c, float disponible, bool rollo)
    {
        var modulos = (float)c.Ancho / c.ModulosPorUnidad;
        var modulo = Math.Min(ModuloMaximo, disponible / modulos);
        if (rollo && modulo >= 2 * PuntoImpresora)
        {
            modulo = MathF.Floor(modulo / PuntoImpresora) * PuntoImpresora;
        }

        return modulo * modulos;
    }

    private static string Legible(CodigoDeBarrasPdf c) => c.Simbologia switch
    {
        SimbologiaBarras.Ean13 when c.Texto.Length == 13 => $"{c.Texto[0]} {c.Texto[1..7]} {c.Texto[7..]}",
        SimbologiaBarras.Ean13 => $"{c.Texto[0]} {c.Texto[1..6]} {c.Texto[6..11]} {c.Texto[11..]}",
        SimbologiaBarras.Ean8 => $"{c.Texto[..4]} {c.Texto[4..]}",
        SimbologiaBarras.Itf14 => $"{c.Texto[0]} {c.Texto[1..3]} {c.Texto[3..8]} {c.Texto[8..13]} {c.Texto[13..]}",
        _ => c.Texto,
    };

    // En vectores, para que las barras salgan nítidas a cualquier tamaño.
    private static string Svg(CodigoDeBarrasPdf c, Size hoja)
    {
        static string N(float n) => n.ToString("0.####", CultureInfo.InvariantCulture);
        var parte = hoja.Width / c.Ancho;
        var alto = N(hoja.Height);
        var sb = new StringBuilder($"<svg xmlns=\"http://www.w3.org/2000/svg\" width=\"{N(hoja.Width)}\" height=\"{alto}\" viewBox=\"0 0 {N(hoja.Width)} {alto}\"><path fill=\"#000000\" d=\"");
        var x = c.Izquierda;
        for (var i = 0; i < c.Anchos.Count; i++)
        {
            if (i % 2 == 0)
            {
                sb.Append($"M{N(x * parte)} 0H{N((x + c.Anchos[i]) * parte)}V{alto}H{N(x * parte)}Z");
            }

            x += c.Anchos[i];
        }

        if (c.Simbologia == SimbologiaBarras.Itf14)
        {
            // Las barras que lo encierran por arriba y por abajo evitan que se lea a medias.
            var marco = Math.Min(hoja.Height * 0.1f, parte * 8f);
            sb.Append($"M0 0H{N(hoja.Width)}V{N(marco)}H0ZM0 {N(hoja.Height - marco)}H{N(hoja.Width)}V{alto}H0Z");
        }

        return sb.Append("\"/></svg>").ToString();
    }
}
