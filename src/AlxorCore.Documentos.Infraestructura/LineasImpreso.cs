using AlxorCore.Documentos.Aplicacion;
using QuestPDF.Fluent;
using QuestPDF.Infrastructure;

namespace AlxorCore.Documentos.Infraestructura;

/// <summary>Una columna de cifras de la tabla de líneas, con su anchura en puntos.</summary>
internal sealed record ColumnaImpresa(string Titulo, float Ancho);

/// <summary>Una línea de un documento: su descripción, sus cifras (en el orden de las columnas) y el documento del que sale.</summary>
/// <param name="Grupo">Lo que se escribe encima de la primera línea de cada documento de origen. Null = no sale de ninguno.</param>
internal sealed record LineaImpresa(Action<IContainer> Descripcion, IReadOnlyList<string> Cifras, string? Grupo = null);

/// <summary>La tabla de líneas de presupuestos, pedidos, albaranes y facturas: la misma para todos.</summary>
internal static class LineasImpreso
{
    // Una línea de varios renglones no se parte al pie de la página, salvo que ocupe más que esto.
    private const float AltoLinea = 90;

    public static void Escribir(IContainer hueco, TextosImpreso t, IReadOnlyList<ColumnaImpresa> columnas, IEnumerable<LineaImpresa> lineas)
    {
        void Columnas(TableDescriptor tabla) => tabla.ColumnsDefinition(def =>
        {
            def.RelativeColumn();
            foreach (var c in columnas)
            {
                def.ConstantColumn(c.Ancho);
            }
        });

        void Fila(TableDescriptor tabla, LineaImpresa linea)
        {
            PlantillaImpreso.Celda(tabla.Cell().EnsureSpace(AltoLinea)).Element(linea.Descripcion);
            foreach (var cifra in linea.Cifras)
            {
                PlantillaImpreso.Celda(tabla.Cell().EnsureSpace(AltoLinea)).AlignRight().Text(cifra);
            }
        }

        hueco.Table(tabla =>
        {
            Columnas(tabla);
            tabla.Header(cabecera =>
            {
                PlantillaImpreso.CeldaTitulo(cabecera.Cell()).Text(t["Descripción"]);
                foreach (var c in columnas)
                {
                    PlantillaImpreso.CeldaTitulo(cabecera.Cell()).AlignRight().Text(c.Titulo);
                }
            });

            string? grupo = null;
            foreach (var linea in lineas)
            {
                if (linea.Grupo == grupo)
                {
                    Fila(tabla, linea);
                    continue;
                }

                // El título de un grupo va con su primera línea: nunca solo al pie de una página.
                grupo = linea.Grupo;
                tabla.Cell().ColumnSpan((uint)columnas.Count + 1).EnsureSpace(AltoLinea).PaddingTop(grupo is null ? 10 : 7).Column(col =>
                {
                    if (grupo is not null)
                    {
                        col.Item().PaddingHorizontal(5).Text(grupo).SemiBold().FontSize(9).FontColor(PlantillaImpreso.Gris);
                    }

                    col.Item().Table(primera =>
                    {
                        Columnas(primera);
                        Fila(primera, linea);
                    });
                });
            }
        });
    }
}
