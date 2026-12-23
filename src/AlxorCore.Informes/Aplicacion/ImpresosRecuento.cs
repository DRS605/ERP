using AlxorCore.Documentos.Aplicacion;
using AlxorCore.Inventario.Aplicacion;
using AlxorCore.Inventario.Dominio;
using AlxorCore.Nucleo.Comun;
using AlxorCore.Nucleo.Tiempo;
using static AlxorCore.Informes.Aplicacion.FormatoPrecios;

namespace AlxorCore.Informes.Aplicacion;

/// <summary>Los recuentos en papel (la hoja para contar y las diferencias) y en hoja de cálculo.</summary>
public static class ImpresosRecuento
{
    private const string ParaEscribir = "__________";
    private const string ParaAnotar = "________________";

    /// <summary>La hoja con la que se va contando por el almacén: en el orden del recorrido y con sitio para escribir.</summary>
    /// <param name="conTeorico">Con lo que dice el programa. En un recuento a ciegas no sale aunque se pida.</param>
    /// <param name="pendientes">Solo lo que falta por contar.</param>
    public static FichaPdf Hoja(RecuentoDto r, bool conTeorico, bool pendientes)
    {
        ArgumentNullException.ThrowIfNull(r);
        var teorico = conTeorico && !r.SinVerTeorico;
        var lineas = (r.Detalle ?? []).Where(l => !pendientes || !l.Contada).ToList();
        var lotes = lineas.Any(l => l.Lote is not null);
        IReadOnlyList<InformePdfColumna> columnas = [Col("Línea", 0.6f), Col("Ubicación", 1.4f), Col("Código", 1.4f), Col("Artículo", 3f), .. lotes ? [Col("Lote", 1.4f)] : Array.Empty<InformePdfColumna>(), .. teorico ? [Cifra("Según el programa")] : Array.Empty<InformePdfColumna>(),
            Cifra("Contado"), Col("Observaciones", 1.8f)];
        var filas = lineas.Select(l => (string[])[Cantidad(l.Orden), l.UbicacionCodigo ?? "", l.Codigo ?? "", l.Articulo, .. lotes ? [l.Lote ?? ""] : Array.Empty<string>(), .. teorico ? [Con(l.StockTeorico ?? 0m, l)] : Array.Empty<string>(),
            l.CantidadContada is { } contado ? Con(contado, l) : ParaEscribir, l.Observaciones ?? ParaAnotar]).ToList();
        return new FichaPdf("Hoja de recuento", r.Numero, Datos(r), [], [new(pendientes ? "Lo que falta por contar" : "Lo que hay que contar", columnas, filas, SinDatos: "Está todo contado.")],
            [], $"hoja-{Archivo(r)}.pdf") { Texto = r.Descripcion, Firmas = ["Contado por", "Revisado por"] };
    }

    /// <summary>Lo que no ha cuadrado, con lo que vale.</summary>
    public static FichaPdf Diferencias(RecuentoDto r, IReloj reloj)
    {
        ArgumentNullException.ThrowIfNull(r);
        ArgumentNullException.ThrowIfNull(reloj);
        var lineas = r.Detalle ?? [];
        var sinContar = lineas.Count(l => !l.Contada);
        var avisos = new List<FichaPdfAviso>();
        if (r.Estado == nameof(EstadoRecuento.Anulado))
        {
            avisos.Add(new FichaPdfAviso("ANULADO: no se ha corregido nada.", TonoFichaPdf.Alerta));
        }
        else if (r.RegularizacionAnulada)
        {
            avisos.Add(new FichaPdfAviso($"Su regularización {r.RegularizacionNumero} está anulada: las existencias han vuelto a estar como antes.", TonoFichaPdf.Alerta));
        }
        else if (r.SinVerTeorico)
        {
            avisos.Add(new FichaPdfAviso("Se está contando a ciegas: las diferencias salen cuando se da por contado."));
        }
        else if (r.Estado != nameof(EstadoRecuento.Aplicado))
        {
            avisos.Add(new FichaPdfAviso("Todavía no se ha regularizado: las existencias siguen como estaban."));
        }

        if (sinContar > 0)
        {
            avisos.Add(new FichaPdfAviso(sinContar == 1 ? "Queda una línea sin contar." : $"Quedan {sinContar} líneas sin contar."));
        }

        var datos = Datos(r);
        if (r.AplicadoEn is { } cuando)
        {
            datos.Add(new FichaPdfDato("Regularizado", $"{Fecha(reloj.Zona.Dia(cuando))}{(r.AplicadoPorNombre is null ? "" : $" por {r.AplicadoPorNombre}")}"));
        }

        if (r.RegularizacionNumero is { } documento)
        {
            datos.Add(new FichaPdfDato("Regularización", documento));
        }

        var neto = r.Sobra - r.Falta;
        var distintas = lineas.Where(l => l.Diferencia != 0m).ToList();
        return new FichaPdf("DIFERENCIAS DE INVENTARIO", r.Numero, datos,
        [
            new("No cuadran", Cantidad(r.ConDiferencia), $"de {Cantidad(r.Contadas)} {(r.Contadas == 1 ? "contada" : "contadas")}",  r.ConDiferencia > 0 ? TonoFichaPdf.Aviso : TonoFichaPdf.Bien),
            new("Falta", Redondeo.Formatear(r.Falta), Tono: r.Falta > 0m ? TonoFichaPdf.Alerta : TonoFichaPdf.Normal),
            new("Sobra", Redondeo.Formatear(r.Sobra)),
            new("En total", Redondeo.Formatear(neto), Tono: neto < 0m ? TonoFichaPdf.Alerta : TonoFichaPdf.Normal),
        ],
        [
            new("Lo que no cuadra", [Col("Ubicación", 1.4f), Col("Código", 1.4f), Col("Artículo", 2.8f), Cifra("Según el programa"), Cifra("Contado"), Cifra("Diferencia"), Cifra("Coste"), Cifra("Importe")],
                distintas.Select(l => Celdas(l.UbicacionCodigo ?? "", l.Codigo ?? "", Articulo(l), Con(l.StockTeorico ?? 0m, l), (l.CantidadContada ?? 0m).EnEspanol(), ConSigno(l.Diferencia),
                    l.CosteUnitario is { } coste ? Redondeo.FormatearPrecio(coste) : "", l.Importe is { } importe ? Redondeo.Formatear(importe) : "")).ToList(),
                ["Total", "", "", "", "", "", "", Redondeo.Formatear(neto)], r.SinVerTeorico ? "Aún no se ven." : "Todo lo contado cuadra."),
        ], avisos, $"diferencias-{Archivo(r)}.pdf") { Texto = r.Descripcion, Firmas = ["Contado por", "Visto bueno"] };
    }

    /// <summary>Todas las líneas, cuadren o no.</summary>
    public static string Csv(RecuentoDto r, IReloj reloj)
    {
        ArgumentNullException.ThrowIfNull(r);
        ArgumentNullException.ThrowIfNull(reloj);
        return Tabla(["Línea", "Ubicación", "Zona", "Código", "Artículo", "Lote", "Unidad", "Según el programa", "Contado", "Diferencia", "Coste", "Importe", "Contado antes", "Apareció al contar", "Contado por", "Contado el", "Observaciones"],
            (r.Detalle ?? []).Select(l => new string?[] { Cantidad(l.Orden), l.UbicacionCodigo, l.Zona, l.Codigo, l.Articulo, l.Lote, l.Unidad, Num(l.StockTeorico), Num(l.CantidadContada),
                l.Contada && !r.SinVerTeorico ? Num(l.Diferencia) : null, Num(l.CosteUnitario), Num(l.Importe), Num(l.ConteoAnterior), l.Anadida ? "Sí" : "No", l.ContadoPorNombre,
                l.ContadoEn is { } cuando ? Fecha(reloj.Zona.Dia(cuando)) : null, l.Observaciones }));
    }

    private static List<FichaPdfDato> Datos(RecuentoDto r)
    {
        var datos = new List<FichaPdfDato> { new("Almacén", r.AlmacenNombre), new("Existencias a", Fecha(r.Fecha)), new("Qué se cuenta", r.Alcance ?? "Todo el almacén") };
        if (r.CreadoPorNombre is { } quien)
        {
            datos.Add(new FichaPdfDato("Abierto por", quien));
        }

        return datos;
    }

    private static string Articulo(LineaRecuentoDto l) => string.Join("\n", new[] { l.Articulo, l.Lote is null ? null : $"Lote {l.Lote}", l.Anadida ? "Apareció al contar" : null, l.Observaciones }.Where(x => !string.IsNullOrWhiteSpace(x)));

    private static string Archivo(RecuentoDto r) => GenerarPdfFicha.Slug(r.Numero.Replace('/', '-'));

    private static string ConSigno(decimal n) => (n > 0m ? "+" : "") + n.EnEspanol();

    private static string Con(decimal n, LineaRecuentoDto l) => CantidadEscrita.Con(n, l.Unidad);

    private static string Tabla(string[] cabecera, IEnumerable<string?[]> filas) => string.Join("\r\n", filas.Select(Fila).Prepend(Fila(cabecera))) + "\r\n";

    private static string[] Celdas(params string[] celdas) => celdas;

    private static InformePdfColumna Col(string titulo, float peso) => new(titulo, false, peso);

    private static InformePdfColumna Cifra(string titulo) => new(titulo, true);
}
