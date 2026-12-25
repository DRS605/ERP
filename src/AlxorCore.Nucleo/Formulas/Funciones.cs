using System.Globalization;
using AlxorCore.Nucleo.Comun;

namespace AlxorCore.Nucleo.Formulas;

/// <summary>Una función de las fórmulas, con lo que hace falta para enseñarla.</summary>
/// <param name="Sintaxis">«REDONDEAR(número; decimales)».</param>
public sealed record FuncionFormula(string Nombre, string Grupo, string Sintaxis, string Descripcion, string Ejemplo);

/// <summary>Las funciones que se pueden usar. Se buscan sin distinguir mayúsculas ni tildes.</summary>
public static class Funciones
{
    /// <summary>La tabla que se cuenta si no se dice otra.</summary>
    public const string TablaPorDefecto = "Linea";

    private const string Logica = "Lógica";
    private const string Numeros = "Números";
    private const string Textos = "Texto";
    private const string Fechas = "Fecha";
    private const string Filas = "Resumen de filas";

    internal delegate Nodo Constructor(IReadOnlyList<Nodo> argumentos, string? tabla, Func<string, Exception> mal);

    internal sealed record Definicion(FuncionFormula Ficha, Constructor Construir, bool Resume = false)
    {
        public string Nombre => Ficha.Nombre;
    }

    private static readonly List<Definicion> Todas =
    [
        De(Logica, "SI(condición; valor si se cumple; valor si no)", "Un valor u otro según se cumpla la condición. Sin el tercero, queda vacío.", "SI(Total < 0; \"A su favor\"; \"A pagar\")", (a, _, mal) =>
        {
            Cuantos(a, 2, 3, "SI", mal);
            Pide(a[0], TipoValor.Logico, "La primera parte de SI es una condición, como Total > 0", mal);
            var otro = a.Count == 3 ? a[2] : null;
            if (otro is null || otro.Tipo == a[1].Tipo)
            {
                return new Calculado(otro is null || otro.Formato == a[1].Formato || otro is Constante ? a[1].Formato : a[1] is Constante ? otro.Formato : a[1].Tipo == TipoValor.Numero ? FormatoValor.Decimales : a[1].Formato,
                    c => a[0].Calcular(c) is true ? a[1].Calcular(c) : otro?.Calcular(c));
            }

            // Un número o nada: SI(Total > 0; Total; "").
            return new Calculado(FormatoValor.Texto, c => c.Texto(a[0].Calcular(c) is true ? a[1] : otro));
        }),
        De(Logica, "Y(condición; condición; …)", "Se cumplen todas.", "Y(Total > 0; Total < 1000)", (a, _, mal) => Varias(a, "Y", mal, c => a.All(x => x.Calcular(c) is true))),
        De(Logica, "O(condición; condición; …)", "Se cumple alguna.", "O(Total = 0; VACIO(Referencia))", (a, _, mal) => Varias(a, "O", mal, c => a.Any(x => x.Calcular(c) is true))),
        De(Logica, "NO(condición)", "No se cumple.", "NO(VACIO(Referencia))", (a, _, mal) => Varias(a, "NO", mal, c => a[0].Calcular(c) is not true, 1)),
        De(Logica, "VACIO(valor)", "El valor no está informado.", "VACIO(Observaciones)", (a, _, mal) =>
        {
            Cuantos(a, 1, 1, "VACIO", mal);
            return new Calculado(FormatoValor.Logico, c => EstaVacio(a[0].Calcular(c)));
        }),

        De(Numeros, "REDONDEAR(número; decimales)", "Redondeo al número de decimales indicado.", "REDONDEAR(Total / 3; 2)", (a, _, mal) =>
        {
            Cuantos(a, 1, 2, "REDONDEAR", mal);
            Pide(a, TipoValor.Numero, "REDONDEAR", mal);
            return new Calculado(a[0].Formato, c => a[0].Calcular(c) is decimal n ? Math.Round(n, Decimales(a, c), MidpointRounding.AwayFromZero) : null);
        }),
        De(Numeros, "ENTERO(número)", "Parte entera, sin decimales.", "ENTERO(Linea.Cantidad)", (a, _, mal) => DeNumero(a, "ENTERO", mal, FormatoValor.Entero, decimal.Truncate)),
        De(Numeros, "ABS(número)", "Valor sin signo.", "ABS(Total)", (a, _, mal) => DeNumero(a, "ABS", mal, null, Math.Abs)),
        De(Numeros, "MAYOR(número; número; …)", "El mayor de los valores.", "MAYOR(Total; 0)", (a, _, mal) => Entre(a, "MAYOR", mal, v => v.Max())),
        De(Numeros, "MENOR(número; número; …)", "El menor de los valores.", "MENOR(Linea.Cantidad; 100)", (a, _, mal) => Entre(a, "MENOR", mal, v => v.Min())),
        De(Numeros, "LETRAS(importe; moneda)", "Importe escrito con palabras, en español. Sin moneda, en euros.", "LETRAS(Total)", (a, _, mal) =>
        {
            Cuantos(a, 1, 2, "LETRAS", mal);
            Pide(a[0], TipoValor.Numero, "LETRAS necesita un importe", mal);
            return new Calculado(FormatoValor.Texto, c => a[0].Calcular(c) is decimal n ? NumeroEnLetras.Importe(n, a.Count > 1 && c.Texto(a[1]) is { Length: > 0 } moneda ? moneda : null) : null);
        }),

        De(Textos, "TEXTO(valor; formato)", "Número o fecha con el formato indicado: \"#.##0,00\", \"0,0 %\", \"d de mmmm de aaaa\".", "TEXTO(Fecha; \"d de mmmm de aaaa\")", (a, _, mal) =>
        {
            Cuantos(a, 2, 2, "TEXTO", mal);
            if (a[0].Tipo is not (TipoValor.Numero or TipoValor.Fecha))
            {
                throw mal("TEXTO da formato a un número o a una fecha");
            }

            return a[1].Tipo == TipoValor.Texto && a[1] is Constante { Valor: string patron }
                ? !Patron.Vale(patron, a[0].Tipo) ? throw mal($"«{patron}» no es un formato válido") : new Calculado(FormatoValor.Texto, c => Patron.Aplicar(a[0].Calcular(c), patron, c.Idioma))
                : throw mal("El formato de TEXTO va entre comillas, como \"#.##0,00\"");
        }),
        De(Textos, "UNIR(separador; texto; texto; …)", "Une los textos informados con el separador.", "UNIR(\" · \"; Cliente.Telefono; Cliente.Email)", (a, _, mal) =>
        {
            Cuantos(a, 2, int.MaxValue, "UNIR", mal);
            return new Calculado(FormatoValor.Texto, c => string.Join(c.Texto(a[0]), a.Skip(1).Select(c.Texto).Where(t => !string.IsNullOrWhiteSpace(t))));
        }),
        De(Textos, "MAYUSCULAS(texto)", "Texto en mayúsculas.", "MAYUSCULAS(Cliente.Nombre)", (a, _, mal) => DeTexto(a, "MAYUSCULAS", mal, t => t.ToUpperInvariant())),
        De(Textos, "MINUSCULAS(texto)", "Texto en minúsculas.", "MINUSCULAS(Cliente.Email)", (a, _, mal) => DeTexto(a, "MINUSCULAS", mal, t => t.ToLowerInvariant())),
        De(Textos, "IZQUIERDA(texto; cuántos)", "Primeros caracteres del texto.", "IZQUIERDA(Linea.Codigo; 3)", (a, _, mal) => Trozo(a, "IZQUIERDA", mal, (t, n) => t[..n])),
        De(Textos, "DERECHA(texto; cuántos)", "Últimos caracteres del texto.", "DERECHA(Numero; 5)", (a, _, mal) => Trozo(a, "DERECHA", mal, (t, n) => t[^n..])),
        De(Textos, "EXTRAE(texto; posición; cuántos)", "Caracteres a partir de una posición. El primero es el 1.", "EXTRAE(Linea.Codigo; 4; 2)", (a, _, mal) =>
        {
            Cuantos(a, 3, 3, "EXTRAE", mal);
            Pide(a[1], TipoValor.Numero, "La posición de EXTRAE es un número", mal);
            Pide(a[2], TipoValor.Numero, "La longitud de EXTRAE es un número", mal);
            return new Calculado(FormatoValor.Texto, c =>
            {
                var t = c.Texto(a[0]);
                var desde = Math.Clamp(Cuantas(a[1], c) - 1, 0, t.Length);
                return t.Substring(desde, Math.Min(Cuantas(a[2], c), t.Length - desde));
            });
        }),
        De(Textos, "SUSTITUIR(texto; buscado; nuevo)", "Cambia un texto por otro.", "SUSTITUIR(Numero; \"/\"; \"-\")", (a, _, mal) =>
        {
            Cuantos(a, 3, 3, "SUSTITUIR", mal);
            return new Calculado(FormatoValor.Texto, c => c.Texto(a[1]) is { Length: > 0 } busca ? c.Texto(a[0]).Replace(busca, c.Texto(a[2]), StringComparison.Ordinal) : c.Texto(a[0]));
        }),
        De(Textos, "LARGO(texto)", "Número de caracteres.", "LARGO(Observaciones) > 200", (a, _, mal) =>
        {
            Cuantos(a, 1, 1, "LARGO", mal);
            return new Calculado(FormatoValor.Entero, c => (decimal)c.Texto(a[0]).Length);
        }),

        De(Fechas, "HOY()", "Fecha en la que se imprime.", "HOY()", (a, _, mal) =>
        {
            Cuantos(a, 0, 0, "HOY", mal);
            return new Calculado(FormatoValor.Fecha, c => c.Idioma.Hoy);
        }),
        De(Fechas, "DIA(fecha)", "Día del mes.", "DIA(Fecha)", (a, _, mal) => DeFecha(a, "DIA", mal, FormatoValor.Entero, (d, _) => (decimal)d.Day)),
        De(Fechas, "MES(fecha)", "Número del mes.", "MES(Fecha)", (a, _, mal) => DeFecha(a, "MES", mal, FormatoValor.Entero, (d, _) => (decimal)d.Month)),
        De(Fechas, "AÑO(fecha)", "Año.", "AÑO(Fecha)", (a, _, mal) => DeFecha(a, "AÑO", mal, FormatoValor.Entero, (d, _) => (decimal)d.Year)),
        De(Fechas, "NOMBRE.MES(fecha)", "Nombre del mes, en el idioma del documento.", "NOMBRE.MES(Fecha)", (a, _, mal) => DeFecha(a, "NOMBRE.MES", mal, FormatoValor.Texto, (d, i) => i.Mes(d.Month))),
        De(Fechas, "NOMBRE.DIA(fecha)", "Día de la semana, en el idioma del documento.", "NOMBRE.DIA(Fecha)", (a, _, mal) => DeFecha(a, "NOMBRE.DIA", mal, FormatoValor.Texto, (d, i) => i.Dia(d.DayOfWeek))),
        De(Fechas, "FIN.MES(fecha)", "Último día del mes.", "FIN.MES(Fecha)", (a, _, mal) => DeFecha(a, "FIN.MES", mal, FormatoValor.Fecha, (d, _) => new DateOnly(d.Year, d.Month, DateTime.DaysInMonth(d.Year, d.Month)))),
        De(Fechas, "SUMAR.MESES(fecha; meses)", "Fecha tras sumar meses. Los días se suman con +.", "SUMAR.MESES(Fecha; 3)", (a, _, mal) =>
        {
            Cuantos(a, 2, 2, "SUMAR.MESES", mal);
            Pide(a[0], TipoValor.Fecha, "SUMAR.MESES necesita una fecha", mal);
            Pide(a[1], TipoValor.Numero, "Los meses de SUMAR.MESES son un número", mal);
            return new Calculado(FormatoValor.Fecha, c => a[0].Calcular(c) is DateOnly d ? d.AddMonths((int)Math.Clamp(a[1].Calcular(c) as decimal? ?? 0m, -1200m, 1200m)) : null);
        }),

        DeFilas("SUMA(valor; condición)", "Suma del valor en todas las filas, o en las que cumplen la condición.", "SUMA(Linea.Cantidad)", (a, tabla, mal) => Resumir(a, tabla, "SUMA", mal, a.Count > 0 ? a[0].Formato : default,
            v => v.Count == 0 ? 0m : Operaciones.Cuenta(v.Sum))),
        DeFilas("PROMEDIO(valor; condición)", "Media del valor en las filas.", "PROMEDIO(Linea.Precio)", (a, tabla, mal) => Resumir(a, tabla, "PROMEDIO", mal, a.Count > 0 ? a[0].Formato : default,
            v => v.Count == 0 ? null : Operaciones.Cuenta(v.Average))),
        DeFilas("MAXIMO(valor; condición)", "Mayor valor de las filas.", "MAXIMO(Linea.Precio)", (a, tabla, mal) => Extremo(a, tabla, "MAXIMO", mal, 1)),
        DeFilas("MINIMO(valor; condición)", "Menor valor de las filas.", "MINIMO(Vencimiento.Fecha)", (a, tabla, mal) => Extremo(a, tabla, "MINIMO", mal, -1)),
        DeFilas("CONTAR(condición)", "Número de filas, o de las que cumplen la condición.", "CONTAR(Linea.Descuento > 0)", (a, tabla, mal) =>
        {
            Cuantos(a, 0, 1, "CONTAR", mal);
            if (a.Count == 1)
            {
                Pide(a[0], TipoValor.Logico, "CONTAR recibe una condición, como Linea.Cantidad > 0", mal);
            }

            return new Resumen(FormatoValor.Entero, tabla ?? TablaPorDefecto, filas => (decimal)filas.Count(f => a.Count == 0 || a[0].Calcular(f) is true));
        }),
        DeFilas("LISTA(texto; separador; condición)", "Valores distintos de las filas, unidos con el separador. Sin separador, con comas.", "LISTA(Linea.Albaran; \", \")", (a, tabla, mal) =>
        {
            Cuantos(a, 1, 3, "LISTA", mal);
            Condicion(a, 2, "LISTA", mal);
            return new Resumen(FormatoValor.Texto, tabla ?? throw mal("LISTA necesita un campo de una tabla, como Linea.Codigo"), filas =>
                string.Join(a.Count > 1 && filas.Count > 0 ? filas[0].Texto(a[1]) : ", ",
                    filas.Where(f => a.Count < 3 || a[2].Calcular(f) is true).Select(f => f.Texto(a[0])).Where(t => !string.IsNullOrWhiteSpace(t)).Distinct(StringComparer.Ordinal)));
        }),
    ];

    private static readonly Dictionary<string, Definicion> PorNombre = Todas.ToDictionary(f => Clave(f.Nombre), StringComparer.Ordinal);

    /// <summary>Todas, con su explicación, en el orden en que se enseñan.</summary>
    public static IReadOnlyList<FuncionFormula> Fichas { get; } = Todas.ConvertAll(f => f.Ficha);

    internal static Definicion? Buscar(string nombre) => PorNombre.GetValueOrDefault(Clave(nombre));

    internal static bool EstaVacio(object? valor) => valor is null || (valor is string t && string.IsNullOrWhiteSpace(t));

    private static string Clave(string nombre) => TextoPlano.SinAcentos(nombre).ToUpperInvariant();

    private static Definicion De(string grupo, string sintaxis, string descripcion, string ejemplo, Constructor construir) =>
        new(new FuncionFormula(sintaxis[..sintaxis.IndexOf('(', StringComparison.Ordinal)], grupo, sintaxis, descripcion, ejemplo), construir);

    private static Definicion DeFilas(string sintaxis, string descripcion, string ejemplo, Constructor construir) => De(Filas, sintaxis, descripcion, ejemplo, construir) with { Resume = true };

    private static void Cuantos(IReadOnlyList<Nodo> a, int minimo, int maximo, string funcion, Func<string, Exception> mal)
    {
        if (a.Count < minimo || a.Count > maximo)
        {
            throw mal($"{funcion} se escribe así: {Buscar(funcion)!.Ficha.Sintaxis}");
        }
    }

    private static void Pide(Nodo nodo, TipoValor tipo, string mensaje, Func<string, Exception> mal)
    {
        if (nodo.Tipo != tipo)
        {
            throw mal(mensaje);
        }
    }

    private static void Pide(IReadOnlyList<Nodo> a, TipoValor tipo, string funcion, Func<string, Exception> mal)
    {
        foreach (var nodo in a)
        {
            Pide(nodo, tipo, tipo == TipoValor.Numero ? $"{funcion} solo admite números" : $"{funcion} solo admite condiciones", mal);
        }
    }

    private static void Condicion(IReadOnlyList<Nodo> a, int cual, string funcion, Func<string, Exception> mal)
    {
        if (a.Count > cual)
        {
            Pide(a[cual], TipoValor.Logico, $"El último dato de {funcion} es una condición, como Linea.Cantidad > 0", mal);
        }
    }

    private static Calculado Varias(IReadOnlyList<Nodo> a, string funcion, Func<string, Exception> mal, Func<Calculo, bool> como, int maximo = int.MaxValue)
    {
        Cuantos(a, 1, maximo, funcion, mal);
        Pide(a, TipoValor.Logico, funcion, mal);
        return new Calculado(FormatoValor.Logico, c => como(c));
    }

    private static Calculado DeNumero(IReadOnlyList<Nodo> a, string funcion, Func<string, Exception> mal, FormatoValor? formato, Func<decimal, decimal> como)
    {
        Cuantos(a, 1, 1, funcion, mal);
        Pide(a, TipoValor.Numero, funcion, mal);
        return new Calculado(formato ?? a[0].Formato, c => a[0].Calcular(c) is decimal n ? como(n) : null);
    }

    private static Calculado Entre(IReadOnlyList<Nodo> a, string funcion, Func<string, Exception> mal, Func<IEnumerable<decimal>, decimal> como)
    {
        Cuantos(a, 1, int.MaxValue, funcion, mal);
        Pide(a, TipoValor.Numero, funcion, mal);
        var formato = a.FirstOrDefault(n => n is not Constante)?.Formato ?? FormatoValor.Numero;
        return new Calculado(formato, c => a.Select(n => n.Calcular(c)).OfType<decimal>().ToList() is { Count: > 0 } valores ? como(valores) : null);
    }

    private static Calculado DeTexto(IReadOnlyList<Nodo> a, string funcion, Func<string, Exception> mal, Func<string, string> como)
    {
        Cuantos(a, 1, 1, funcion, mal);
        return new Calculado(FormatoValor.Texto, c => como(c.Texto(a[0])));
    }

    private static Calculado Trozo(IReadOnlyList<Nodo> a, string funcion, Func<string, Exception> mal, Func<string, int, string> como)
    {
        Cuantos(a, 2, 2, funcion, mal);
        Pide(a[1], TipoValor.Numero, $"El segundo dato de {funcion} es un número", mal);
        return new Calculado(FormatoValor.Texto, c =>
        {
            var texto = c.Texto(a[0]);
            return como(texto, Math.Min(Cuantas(a[1], c), texto.Length));
        });
    }

    private static Calculado DeFecha(IReadOnlyList<Nodo> a, string funcion, Func<string, Exception> mal, FormatoValor formato, Func<DateOnly, IIdiomaFormula, object?> como)
    {
        Cuantos(a, 1, 1, funcion, mal);
        Pide(a[0], TipoValor.Fecha, $"{funcion} necesita una fecha", mal);
        return new Calculado(formato, c => a[0].Calcular(c) is DateOnly dia ? como(dia, c.Idioma) : null);
    }

    private static Resumen Resumir(IReadOnlyList<Nodo> a, string? tabla, string funcion, Func<string, Exception> mal, FormatoValor formato, Func<List<decimal>, object?> como)
    {
        Cuantos(a, 1, 2, funcion, mal);
        Pide(a[0], TipoValor.Numero, $"{funcion} solo admite números", mal);
        Condicion(a, 1, funcion, mal);
        return new Resumen(formato, tabla ?? throw mal($"{funcion} necesita un campo de una tabla, como Linea.Cantidad"),
            filas => como(filas.Where(f => a.Count == 1 || a[1].Calcular(f) is true).Select(f => a[0].Calcular(f)).OfType<decimal>().ToList()));
    }

    private static Resumen Extremo(IReadOnlyList<Nodo> a, string? tabla, string funcion, Func<string, Exception> mal, int sentido)
    {
        Cuantos(a, 1, 2, funcion, mal);
        if (a[0].Tipo == TipoValor.Logico)
        {
            throw mal($"{funcion} compara números, textos o fechas");
        }

        Condicion(a, 1, funcion, mal);
        return new Resumen(a[0].Formato, tabla ?? throw mal($"{funcion} necesita un campo de una tabla, como Linea.Precio"), filas => filas.Where(f => a.Count == 1 || a[1].Calcular(f) is true)
            .Select(f => a[0].Calcular(f)).Where(v => !EstaVacio(v)).Aggregate((object?)null, (mejor, v) => mejor is null || Operaciones.Compara(a[0].Tipo, v, mejor) * sentido > 0 ? v : mejor));
    }

    private static int Decimales(IReadOnlyList<Nodo> a, Calculo c) => a.Count > 1 ? Math.Min(Cuantas(a[1], c), 10) : 0;

    /// <summary>Un número de letras o de decimales: entero, y nunca negativo.</summary>
    private static int Cuantas(Nodo nodo, Calculo c) => (int)Math.Clamp(nodo.Calcular(c) as decimal? ?? 0m, 0m, 100_000m);
}

/// <summary>Los formatos que se escriben a mano en TEXTO.</summary>
internal static class Patron
{
    private static readonly HashSet<string> DeFecha = new(StringComparer.Ordinal) { "d", "dd", "ddd", "dddd", "m", "mm", "mmm", "mmmm", "aa", "aaaa", "yy", "yyyy" };

    public static bool Vale(string patron, TipoValor tipo) => tipo == TipoValor.Fecha ? Trozos(patron).Any(DeFecha.Contains) : Cifras(patron) is not null;

    public static string? Aplicar(object? valor, string patron, IIdiomaFormula idioma) => valor switch
    {
        decimal n when Cifras(patron) is { } c => Numero(n, patron, c.Desde, c.Hasta, idioma),
        DateOnly d => string.Concat(Trozos(patron.Replace("\"", string.Empty, StringComparison.Ordinal)).Select(t => t switch
        {
            "d" => d.Day.ToString(CultureInfo.InvariantCulture),
            "dd" => d.Day.ToString("00", CultureInfo.InvariantCulture),
            "ddd" => Corto(idioma.Dia(d.DayOfWeek)),
            "dddd" => idioma.Dia(d.DayOfWeek),
            "m" => d.Month.ToString(CultureInfo.InvariantCulture),
            "mm" => d.Month.ToString("00", CultureInfo.InvariantCulture),
            "mmm" => Corto(idioma.Mes(d.Month)),
            "mmmm" => idioma.Mes(d.Month),
            "aa" or "yy" => (d.Year % 100).ToString("00", CultureInfo.InvariantCulture),
            "aaaa" or "yyyy" => d.Year.ToString("0000", CultureInfo.InvariantCulture),
            _ => t,
        })),
        _ => null,
    };

    private static string Corto(string nombre) => nombre.Length > 3 ? nombre[..3] : nombre;

    private static string Numero(decimal valor, string patron, int desde, int hasta, IIdiomaFormula idioma)
    {
        // En la fórmula, los miles van con punto y los decimales con coma, como en España; al escribirlo, como en el idioma del documento.
        var cifras = patron[desde..hasta];
        var coma = cifras.IndexOf(',', StringComparison.Ordinal);
        var entero = coma < 0 ? cifras : cifras[..coma];
        var formato = (entero.Contains('.', StringComparison.Ordinal) ? "#,#" : "#") + new string('0', entero.Count(c => c == '0')) + (coma < 0 ? string.Empty : "." + cifras[(coma + 1)..]);
        return patron[..desde] + valor.ToString(formato, idioma.Numeros) + patron[hasta..];
    }

    /// <summary>Dónde empieza y dónde acaba lo que son cifras. Null = no las lleva, o están mal puestas.</summary>
    private static (int Desde, int Hasta)? Cifras(string patron)
    {
        static bool EsCifra(char c) => c is '#' or '0' or '.' or ',';
        var desde = patron.AsSpan().IndexOfAny('#', '0');
        if (desde < 0)
        {
            return null;
        }

        var hasta = desde;
        while (hasta < patron.Length && EsCifra(patron[hasta]))
        {
            hasta++;
        }

        // Un punto o una coma del final son del texto que sigue.
        while (patron[hasta - 1] is '.' or ',')
        {
            hasta--;
        }

        var cifras = patron[desde..hasta];
        var coma = cifras.IndexOf(',', StringComparison.Ordinal);
        return (coma >= 0 && (cifras.LastIndexOf(',') != coma || cifras.IndexOf('.', coma) >= 0)) || patron.AsSpan(hasta).IndexOfAny('#', '0') >= 0 ? null : (desde, hasta);
    }

    /// <summary>El formato de una fecha en trozos: cada grupo de letras seguidas y cada signo. Lo que no es de la fecha («de») se escribe como está.</summary>
    private static IEnumerable<string> Trozos(string patron)
    {
        for (var i = 0; i < patron.Length;)
        {
            var fin = i + 1;
            while (char.IsLetter(patron[i]) && fin < patron.Length && char.IsLetter(patron[fin]))
            {
                fin++;
            }

            var trozo = patron[i..fin];
            yield return DeFecha.Contains(trozo.ToLowerInvariant()) ? trozo.ToLowerInvariant() : trozo;
            i = fin;
        }
    }
}
