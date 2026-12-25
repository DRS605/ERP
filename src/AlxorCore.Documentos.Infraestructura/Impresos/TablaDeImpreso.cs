using AlxorCore.Documentos.Disenos;
using QuestPDF.Fluent;
using QuestPDF.Infrastructure;

namespace AlxorCore.Documentos.Infraestructura.Impresos;

// La tabla de líneas, vencimientos o impuestos, con las columnas del diseño.
internal sealed partial class DibujanteDeImpreso
{
    // Una línea de varios renglones no se parte al pie de la página, salvo que ocupe más que esto.
    private const float AltoLinea = 90;
    private const float MargenCelda = 5;

    /// <param name="Ancho">En puntos. Null = lo que dejen las demás.</param>
    private sealed record ColumnaVista(ColumnaDiseno Diseno, string Titulo, float? Ancho);

    private sealed record FilaDeTabla(FilaVista Fila, string Grupo);

    private Action<IContainer>? Tabla(Elemento e, float ancho)
    {
        var filas = Filas(e);
        var columnas = Columnas(e, ancho);
        if (filas.Count == 0 || columnas.Count == 0)
        {
            return null;
        }

        void Definir(TableDescriptor tabla) => tabla.ColumnsDefinition(def =>
        {
            foreach (var c in columnas)
            {
                if (c.Ancho is { } fijo)
                {
                    def.ConstantColumn(fijo);
                }
                else
                {
                    def.RelativeColumn();
                }
            }
        });

        void Fila(TableDescriptor tabla, FilaVista fila, bool sigue, bool conFondo)
        {
            for (var i = 0; i < columnas.Count; i++)
            {
                var (d, titulo, _) = columnas[i];
                var celda = Celda(tabla.Cell().EnsureSpace(AltoLinea), e.Rayado, sigue, fila.DeLaDeEncima, conFondo);
                celda = i == 0 && fila.DeLaDeEncima ? celda.PaddingLeft(10) : celda;
                var valor = _lector.Escribir(d.Valor, fila, e.Origen, d.Formato);
                var detalle = _lector.Escribir(d.Detalle, fila, e.Origen);
                celda.Column(col =>
                {
                    if (valor.Length > 0 || detalle.Length == 0)
                    {
                        col.Item().Text(t =>
                        {
                            Alinear(t, d.Alineacion);
                            var escrito = t.Span(valor);
                            if (d.Negrita)
                            {
                                escrito.Bold();
                            }
                        });
                    }

                    if (detalle.Length > 0)
                    {
                        col.Item().Text(t =>
                        {
                            Alinear(t, d.Alineacion);
                            t.Span(detalle).FontSize(8).FontColor(PlantillaImpreso.Gris);
                        });
                    }
                });
            }
        }

        // Lo que suman esas filas en las columnas que se suman.
        void Suma(TableDescriptor tabla, IReadOnlyList<FilaDeTabla> sumadas, string rotulo, bool final)
        {
            for (var i = 0; i < columnas.Count; i++)
            {
                var d = columnas[i].Diseno;
                var celda = tabla.Cell().BorderTop(final ? 0.75f : 0.5f).BorderColor(final ? PlantillaImpreso.Gris : PlantillaImpreso.Raya).PaddingVertical(3.5f).PaddingHorizontal(MargenCelda);
                var texto = d.Suma ? _lector.Con(d.Valor, e.Origen, d.Formato, sumadas.Sum(f => _lector.Numero(d.Valor, f.Fila, e.Origen) ?? 0m)) : i == 0 ? _t[rotulo] : string.Empty;
                celda.Text(t =>
                {
                    Alinear(t, d.Alineacion);
                    t.Span(texto).SemiBold();
                });
            }
        }

        var haySumas = columnas.Exists(c => c.Diseno.Suma);
        return hueco => ConRotulo(hueco, e, dentro => dentro.Table(tabla =>
        {
            Definir(tabla);
            if (e.ConTitulos)
            {
                tabla.Header(cabecera =>
                {
                    foreach (var c in columnas)
                    {
                        PlantillaImpreso.CeldaTitulo(cabecera.Cell(), MargenCelda).Text(t =>
                        {
                            Alinear(t, c.Diseno.Alineacion);
                            t.Span(c.Titulo);
                        });
                    }
                });
            }

            var (grupo, desde, par) = (string.Empty, 0, false);
            for (var i = 0; i < filas.Count; i++)
            {
                var (fila, suyo) = filas[i];
                var sigue = i + 1 < filas.Count && filas[i + 1].Fila.DeLaDeEncima;
                par = fila.DeLaDeEncima ? par : !par;
                if (suyo == grupo)
                {
                    Fila(tabla, fila, sigue, !par);
                    continue;
                }

                if (e.Subtotales && haySumas && grupo.Length > 0)
                {
                    Suma(tabla, filas.GetRange(desde, i - desde), "Subtotal", final: false);
                }

                // El título de un grupo va con su primera línea: nunca solo al pie de una página.
                (grupo, desde) = (suyo, i);
                var (sinRaya, conFondo) = (sigue, !par);
                tabla.Cell().ColumnSpan((uint)columnas.Count).EnsureSpace(AltoLinea).PaddingTop(suyo.Length == 0 ? 10 : 7).Column(col =>
                {
                    if (suyo.Length > 0)
                    {
                        col.Item().PaddingHorizontal(MargenCelda).Text(suyo).SemiBold().FontSize(9).FontColor(PlantillaImpreso.Gris);
                    }

                    col.Item().Table(primera =>
                    {
                        Definir(primera);
                        Fila(primera, fila, sinRaya, conFondo);
                    });
                });
            }

            if (e.Subtotales && haySumas && grupo.Length > 0)
            {
                Suma(tabla, filas.GetRange(desde, filas.Count - desde), "Subtotal", final: false);
            }

            if (haySumas)
            {
                Suma(tabla, filas, "Total", final: true);
            }
        }));
    }

    /// <summary>Las filas que cumplen el filtro, con el grupo en el que van. Los conceptos adicionales de una línea van siempre con ella.</summary>
    private List<FilaDeTabla> Filas(Elemento e)
    {
        var elegidas = new List<FilaDeTabla>();
        var (conLaDeEncima, grupo) = (false, string.Empty);
        foreach (var fila in _documento.FilasDe(e.Origen))
        {
            var cumple = _lector.Cumple(e.Filtro, fila, e.Origen);
            if (!fila.DeLaDeEncima)
            {
                (conLaDeEncima, grupo) = (cumple, _lector.Escribir(e.Grupo, fila, e.Origen));
            }

            if (cumple && conLaDeEncima)
            {
                elegidas.Add(new(fila, grupo));
            }
        }

        return e.ReunirGrupos ? elegidas.GroupBy(f => f.Grupo).SelectMany(g => g).ToList() : elegidas;
    }

    /// <summary>Las que se imprimen en este documento y lo que mide cada una. Si las fijas no caben, se encogen todas igual.</summary>
    private List<ColumnaVista> Columnas(Elemento e, float ancho)
    {
        var columnas = e.Columnas.Where(c => _lector.Cumple(c.Condicion)).Select(c =>
        {
            var titulo = _lector.Escribir(c.Titulo);
            // Nunca más estrecha que la palabra más larga de su título: si no, se partiría.
            var palabra = e.ConTitulos && titulo.Length > 0 ? titulo.Split(' ').Max(p => AnchoTexto(p, 8.5f)) + (2f * MargenCelda) : 0f;
            return new ColumnaVista(c, titulo, c.Ancho is { } suyo ? Math.Max((float)suyo, palabra) : null);
        }).ToList();
        var (fijas, libres) = (columnas.Sum(c => c.Ancho ?? 0f), columnas.Count(c => c.Ancho is null));
        if (fijas <= 0f)
        {
            return columnas;
        }

        // Sin ninguna que ocupe lo que sobra, se reparte entre todas.
        var disponible = Math.Max(1f, ancho - (libres * 60f));
        var escala = libres == 0 ? ancho / fijas : Math.Min(1f, disponible / fijas);
        return columnas.ConvertAll(c => c.Ancho is { } fijo ? c with { Ancho = fijo * escala * (libres == 0 ? 0.9999f : 1f) } : c);
    }

    private static IContainer Celda(IContainer celda, RayadoTabla rayado, bool sigue, bool deLaDeEncima, bool conFondo) => rayado switch
    {
        RayadoTabla.Rayas => PlantillaImpreso.Celda(celda, MargenCelda, raya: !sigue, arriba: !deLaDeEncima),
        RayadoTabla.Rejilla => celda.Border(0.5f).BorderColor(PlantillaImpreso.Raya).PaddingVertical(3.5f).PaddingHorizontal(MargenCelda),
        RayadoTabla.Alterno => (conFondo ? celda.Background(PlantillaImpreso.Banda) : celda).PaddingVertical(3.5f).PaddingHorizontal(MargenCelda),
        _ => celda.PaddingVertical(2.5f).PaddingHorizontal(MargenCelda),
    };
}
