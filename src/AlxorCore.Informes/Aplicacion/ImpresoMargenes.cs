using System.Globalization;
using System.Text;
using AlxorCore.Documentos.Aplicacion;
using static AlxorCore.Informes.Aplicacion.FormatoPrecios;

namespace AlxorCore.Informes.Aplicacion;

/// <summary>Los márgenes en papel y en hoja de cálculo.</summary>
public static class ImpresoMargenes
{
    public static InformePdf Pdf(MargenesDto datos)
    {
        ArgumentNullException.ThrowIfNull(datos);
        var conMarca = datos.Agrupacion != AgrupacionMargenes.Marca && datos.Grupos.SelectMany(g => g.Articulos).Any(a => a.Marca is not null);
        List<(InformePdfColumna Columna, Func<MargenArticuloDto, string> Valor)> columnas = [(new("Código", false, 1f), a => a.Referencia ?? ""), (new("Artículo", false, 2.8f), a => a.Articulo)];
        if (conMarca)
        {
            columnas.Add((new("Marca", false, 1.1f), a => a.Marca ?? ""));
        }

        columnas.AddRange(
        [
            (new("Coste", true, 1f), a => a.Coste is { } c ? Precio(c) + (a.CosteDeFicha ? " *" : "") : ""),
            (new("Precio", true, 1f), a => Precio(a.Precio)),
            (new("Con IVA", true, 1f), a => Precio(a.PrecioConIva)),
            (new("Por", false, 0.6f), a => a.Unidad),
            (new("Margen", true, 1f), a => a.Margen is { } m ? Precio(m) : ""),
            (new("%", true, 0.8f), a => a.MargenPorcentaje is { } p ? Tanto(p) : ""),
            (new("Objetivo", true, 0.8f), a => a.Objetivo is { } o ? Tanto(o) : ""),
            (new("Precio objetivo", true, 1.1f), a => a.PrecioObjetivo is { } p ? Precio(p) : ""),
        ]);

        var filas = new List<IReadOnlyList<string>>();
        var estilos = new List<string>();
        foreach (var g in datos.Grupos)
        {
            if (datos.Agrupacion != AgrupacionMargenes.Ninguna)
            {
                filas.Add([$"{g.Nombre} · {Contar(g.Articulos.Count)}", .. Enumerable.Repeat("", columnas.Count - 1)]);
                estilos.Add(EstiloFilaInforme.Grupo);
            }

            foreach (var a in g.Articulos)
            {
                filas.Add(columnas.Select(c => c.Valor(a)).ToList());
                estilos.Add("");
            }
        }

        var coste = $"{NombreCoste(datos.Coste)}{(datos.Grupos.SelectMany(g => g.Articulos).Any(a => a.CosteDeFicha) ? " (* el de la ficha: no ha entrado en el almacén)" : "")}";
        var subtitulo = string.Join(" · ", new[] { $"El {Fecha(datos.Dia)}", datos.Tarifa is null ? "Precios de la ficha" : $"Tarifa {datos.Tarifa}", coste }.Concat(datos.Filtros));
        return new InformePdf("MÁRGENES", subtitulo, columnas.Select(c => c.Columna).ToList(), filas, null, estilos);
    }

    public static string Csv(MargenesDto datos)
    {
        ArgumentNullException.ThrowIfNull(datos);
        var sb = new StringBuilder(Fila(["Código", "Artículo", "Familia", "Marca", "Unidad", "Coste", "Coste de la ficha", "Precio", "Precio con IVA", "Margen", "Margen %", "Objetivo %", "Precio objetivo", "Situación"]))
            .Append('\n');
        foreach (var a in datos.Grupos.SelectMany(g => g.Articulos))
        {
            sb.Append(Fila([a.Referencia, a.Articulo, a.Familia, a.Marca, a.Unidad, Num(a.Coste), datos.Coste == CosteMargen.Ficha || a.CosteDeFicha ? "Sí" : "No", Num(a.Precio), Num(a.PrecioConIva),
                Num(a.Margen), Num(a.MargenPorcentaje), Num(a.Objetivo), Num(a.PrecioObjetivo), ConsultarMargenes.NombreSituacion(a.Situacion)])).Append('\n');
        }

        return sb.ToString();
    }

    /// <summary>«margenes-20261222.pdf».</summary>
    public static string NombreArchivo(MargenesDto datos, string extension)
    {
        ArgumentNullException.ThrowIfNull(datos);
        return string.Create(CultureInfo.InvariantCulture, $"margenes-{datos.Dia:yyyyMMdd}.{extension}");
    }

    private static string NombreCoste(CosteMargen c) => c switch
    {
        CosteMargen.Medio => "Coste medio del almacén",
        CosteMargen.UltimaCompra => "Coste de la última entrada",
        _ => "Precio de compra de la ficha",
    };

    private static string Contar(int n) => n == 1 ? "1 artículo" : $"{n} artículos";

    private static string Tanto(decimal n) => n.ToString("0.0#", CultureInfo.InvariantCulture).Replace('.', ',') + " %";
}
