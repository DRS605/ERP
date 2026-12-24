using System.Globalization;
using AlxorCore.Documentos.Aplicacion;
using AlxorCore.Nucleo.Comun;
using AlxorCore.Nucleo.Resultados;
using static AlxorCore.Informes.Aplicacion.FormatoPrecios;

namespace AlxorCore.Informes.Aplicacion.Analisis;

/// <summary>Una columna de una hoja de cálculo.</summary>
public sealed record ColumnaTabla(string Titulo, FormatoDato Formato);

/// <summary>Una tabla con sus datos sin escribir todavía: textos, números y fechas.</summary>
/// <param name="Total">La última fila. Null = no lleva.</param>
public sealed record TablaAnalisis(IReadOnlyList<ColumnaTabla> Columnas, IReadOnlyList<IReadOnlyList<object?>> Filas, IReadOnlyList<object?>? Total);

/// <summary>El análisis en papel y en hoja de cálculo.</summary>
public static class ImpresoAnalisis
{
    /// <summary>Las columnas de cifras que caben en una hoja apaisada.</summary>
    public const int MaximoColumnas = 16;

    // Un espacio que no se junta con los demás ni se quita al principio de la celda.
    private const string Sangria = "\u00a0\u00a0\u00a0\u00a0";

    /// <summary>Como en pantalla: cada grupo con su subtotal y, debajo, lo que lleva dentro.</summary>
    /// <param name="titulo">El del informe guardado. Null = el que dicen sus dimensiones.</param>
    public static Resultado<InformePdf> Pdf(ResultadoAnalisis datos, string? titulo)
    {
        ArgumentNullException.ThrowIfNull(datos);
        var cifras = Cifras(datos, enPapel: true).ToList();
        if (cifras.Count > MaximoColumnas)
        {
            return Resultado.Fallo<InformePdf>(Error.Validacion("analisis.impreso",
                $"El informe tiene {cifras.Count} columnas de cifras y en una hoja caben {MaximoColumnas}: expórtalo a Excel o quita columnas."));
        }

        string[] Escribir(FilaAnalisis f) =>
        [
            string.Concat(Enumerable.Repeat(Sangria, Math.Max(0, f.Nivel - 1))) + (f.Valor.Codigo is { Length: > 0 } codigo ? $"{codigo} · {f.Valor.Nombre}" : f.Valor.Nombre),
            .. cifras.Select(c => c.Valor(f) switch
            {
                decimal n when c.ConSigno && n > 0m => "+" + EscribirDato.De(n, c.Columna.Formato),
                decimal n => EscribirDato.De(n, c.Columna.Formato),
                var v => v as string ?? "",
            }),
        ];

        var peso = cifras.Count > 10 ? 1f : 1.3f;
        var detalle = datos.Filas.Where(f => f.Nivel > 0).ToList();
        var ultimo = datos.Dimensiones.Count;
        return Resultado.Ok(new InformePdf(
            (string.IsNullOrWhiteSpace(titulo) ? datos.Titulo : titulo.Trim()).ToUpperInvariant(),
            Criterios(datos),
            [Col(ultimo == 0 ? "" : string.Join(" / ", datos.Dimensiones.Select(d => d.Nombre)), 4f), .. cifras.Select(c => Cifra(c.Columna.Titulo, peso))],
            detalle.Select(f => (IReadOnlyList<string>)Escribir(f)).ToList(),
            Escribir(datos.Filas[0]),
            detalle.Select(f => f.Nivel < ultimo && !f.EsResto ? EstiloFilaInforme.Subtotal : "").ToList(),
            Vertical: cifras.Count <= 5));
    }

    /// <summary>Una fila por cada combinación de dimensiones, con sus códigos en su columna: lista para ordenar, filtrar o sumar en una hoja de cálculo.</summary>
    public static TablaAnalisis Tabla(ResultadoAnalisis datos)
    {
        ArgumentNullException.ThrowIfNull(datos);
        var cifras = Cifras(datos).ToList();
        var columnas = datos.Dimensiones.SelectMany(d => d.ConCodigo ? new[] { new ColumnaTabla($"Código {Minuscula(d.Nombre)}", FormatoDato.Texto), new ColumnaTabla(d.Nombre, FormatoDato.Texto) }
            : [new ColumnaTabla(d.Nombre, FormatoDato.Texto)]).Concat(cifras.Select(c => c.Columna)).ToList();

        IReadOnlyList<object?> Fila(IReadOnlyList<ValorAnalisis?> ejes, FilaAnalisis f) =>
        [
            .. datos.Dimensiones.SelectMany((d, i) => d.ConCodigo ? new object?[] { ejes[i]?.Codigo, ejes[i]?.Nombre } : [ejes[i]?.Nombre]),
            .. cifras.Select(c => c.Valor(f)),
        ];

        var filas = new List<IReadOnlyList<object?>>();
        var camino = new ValorAnalisis?[datos.Dimensiones.Count];
        foreach (var f in datos.Filas.Where(f => f.Nivel > 0))
        {
            camino[f.Nivel - 1] = f.Valor;
            Array.Clear(camino, f.Nivel, camino.Length - f.Nivel);
            if (f.Nivel == datos.Dimensiones.Count || f.EsResto)
            {
                filas.Add(Fila(camino, f));
            }
        }

        var total = Fila(new ValorAnalisis?[datos.Dimensiones.Count], datos.Filas[0]);
        return new TablaAnalisis(columnas, filas, datos.Dimensiones.Count == 0 ? total : ["Total", .. total.Skip(1)]);
    }

    /// <summary>Los registros de una cifra, con la suma de los que se suman.</summary>
    public static TablaAnalisis Tabla(RegistrosAnalisis datos)
    {
        ArgumentNullException.ThrowIfNull(datos);
        return new TablaAnalisis(datos.Columnas.Select(c => new ColumnaTabla(c.Nombre, c.Formato)).ToList(), datos.Filas.Select(f => f.Celdas).ToList(),
            [.. datos.Totales.Select((t, i) => i == 0 ? "Total" : (object?)t)]);
    }

    /// <summary>La tabla en texto separado por punto y coma, sin el total.</summary>
    public static string Csv(TablaAnalisis tabla)
    {
        ArgumentNullException.ThrowIfNull(tabla);
        return FormatoPrecios.Csv(tabla.Columnas.Select(c => c.Titulo).ToArray(), tabla.Filas.Select(f => f.Select(c => c switch
        {
            null => "",
            decimal n => Num(n),
            DateOnly d => Fecha(d),
            _ => c.ToString(),
        }).ToArray()));
    }

    /// <summary>El periodo, con qué se compara y los filtros, para escribirlos debajo del título.</summary>
    public static string Criterios(ResultadoAnalisis datos)
    {
        ArgumentNullException.ThrowIfNull(datos);
        var partes = new List<string?>
        {
            (datos.Desde, datos.Hasta) switch
            {
                ({ } desde, { } hasta) => $"{datos.Fecha.Nombre}: del {Fecha(desde)} al {Fecha(hasta)}",
                ({ } desde, null) => $"{datos.Fecha.Nombre}: desde el {Fecha(desde)}",
                (null, { } hasta) => $"{datos.Fecha.Nombre}: hasta el {Fecha(hasta)}",
                _ => null,
            },
            datos.DesdeAnterior is { } de && datos.HastaAnterior is { } a ? $"Periodo anterior: del {Fecha(de)} al {Fecha(a)}" : null,
        };
        partes.AddRange(datos.Filtros.Select(Escrito));
        partes.Add("Importes en euros");
        return string.Join(" · ", partes.OfType<string>());
    }

    /// <summary>«Comercial: Laura Gil, Juan Pérez».</summary>
    private static string Escrito(FiltroEscrito f)
    {
        var valores = string.Join(", ", f.Valores.Take(5).Select(v => v.Nombre)) + (f.Valores.Count > 5 ? $" y {f.Valores.Count - 5} más" : "");
        return f.Operador switch
        {
            OperadorFiltro.Distinto => $"{f.Nombre} distinto de: {valores}",
            OperadorFiltro.Contiene => $"{f.Nombre} contiene: {valores}",
            OperadorFiltro.ConValor => $"Con {Minuscula(f.Nombre)}",
            OperadorFiltro.SinValor => $"Sin {Minuscula(f.Nombre)}",
            OperadorFiltro.Desde => $"{f.Nombre} desde: {valores}",
            OperadorFiltro.Hasta => $"{f.Nombre} hasta: {valores}",
            _ => $"{f.Nombre}: {valores}",
        };
    }

    private sealed record ColumnaCifra(ColumnaTabla Columna, Func<FilaAnalisis, object?> Valor, bool ConSigno = false);

    /// <summary>Todas las columnas que no son dimensiones, en el orden de la pantalla.</summary>
    /// <param name="enPapel">Con los títulos cortos: los de la comparación van detrás de su medida y los de una hoja de cálculo se leen sueltos.</param>
    private static IEnumerable<ColumnaCifra> Cifras(ResultadoAnalisis datos, bool enPapel = false)
    {
        var varias = datos.Medidas.Count > 1;
        string Comparada(string medida, string que) => enPapel || !varias ? $"{char.ToUpperInvariant(que[0])}{que[1..]}" : $"{medida} {que}";
        // En papel, los meses abreviados y sin el año si es el mismo en todos: ya está en el periodo.
        var unAnio = datos.Columnas.Select(v => v.Nombre.Split(' ')[^1]).Distinct().Count() == 1;
        string Encabezado(ValorAnalisis v) => enPapel && datos.Columna?.Clave == "mes" && v.Nombre.Split(' ') is [var mes, var anio]
            ? (mes.Length > 4 ? $"{mes[..3]}." : mes) + (unAnio ? "" : $" {anio}")
            : v.Nombre;
        for (var c = 0; c < datos.Columnas.Count; c++)
        {
            for (var m = 0; m < datos.Medidas.Count; m++)
            {
                var (columna, medida) = (c, m);
                yield return new ColumnaCifra(new ColumnaTabla(varias ? $"{Encabezado(datos.Columnas[c])} · {datos.Medidas[m].Nombre}" : Encabezado(datos.Columnas[c]), datos.Medidas[m].Formato), f => f.Celdas?[columna][medida]);
            }
        }

        for (var m = 0; m < datos.Medidas.Count; m++)
        {
            var medida = m;
            var columna = datos.Medidas[m];
            yield return new ColumnaCifra(new ColumnaTabla(datos.Columna is null ? columna.Nombre : varias ? $"Total · {columna.Nombre}" : "Total", columna.Formato), f => f.Medidas[medida]);
            if (datos.DesdeAnterior is not null)
            {
                yield return new ColumnaCifra(new ColumnaTabla(Comparada(columna.Nombre, "anterior"), columna.Formato), f => f.Anteriores?[medida]);
                yield return new ColumnaCifra(new ColumnaTabla(Comparada(columna.Nombre, "diferencia"), columna.Formato), f => Diferencia(f, medida, columna.CeroSinDatos), ConSigno: true);
                if (columna.Formato != FormatoDato.Porcentaje)
                {
                    yield return new ColumnaCifra(new ColumnaTabla(Comparada(columna.Nombre, "variación %"), FormatoDato.Porcentaje), f => Variacion(f, medida, columna.CeroSinDatos), ConSigno: true);
                }
            }
        }

        if (datos.Filas.Any(f => f.Participacion is not null))
        {
            yield return new ColumnaCifra(new ColumnaTabla(enPapel ? "Partic. %" : "Participación %", FormatoDato.Porcentaje), f => f.Participacion);
        }

        if (datos.Filas.Any(f => f.Clase is not null))
        {
            yield return new ColumnaCifra(new ColumnaTabla(enPapel ? "Acum. %" : "Acumulado %", FormatoDato.Porcentaje), f => f.Acumulado);
            yield return new ColumnaCifra(new ColumnaTabla("Clase", FormatoDato.Texto), f => f.Clase);
        }
    }

    /// <summary>Lo que cambia de un periodo al otro. Lo que se suma o se cuenta y en uno de los dos no tuvo nada es cero; un precio o un porcentaje, no.</summary>
    private static decimal? Diferencia(FilaAnalisis fila, int medida, bool ceroSinDatos) => (fila.Medidas[medida], fila.Anteriores?[medida]) switch
    {
        ({ } ahora, { } antes) => ahora - antes,
        (null, null) => null,
        var (ahora, antes) => ceroSinDatos ? (ahora ?? 0m) - (antes ?? 0m) : null,
    };

    /// <summary>En qué tanto por ciento cambia. De un importe negativo, sobre su valor absoluto: pasar de −50 a 100 es subir.</summary>
    private static decimal? Variacion(FilaAnalisis fila, int medida, bool ceroSinDatos) =>
        Diferencia(fila, medida, ceroSinDatos) is { } diferencia && fila.Anteriores?[medida] is { } antes && antes != 0m ? Redondeo.Dos(diferencia / Math.Abs(antes) * 100m) : null;

    private static string Minuscula(string nombre) => nombre.Length > 1 && char.IsUpper(nombre[1]) ? nombre : nombre.ToLower(CultureInfo.InvariantCulture)[..1] + nombre[1..];
}
