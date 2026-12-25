using System.Text;
using AlxorCore.Nucleo.Resultados;

namespace AlxorCore.Nucleo.Formulas;

/// <summary>Lo que comparten las fórmulas de un mismo documento: el idioma y los resúmenes de sus filas, que se calculan una sola vez.</summary>
public sealed class SesionFormulas(IIdiomaFormula idioma)
{
    public IIdiomaFormula Idioma { get; } = idioma;

    private readonly Dictionary<Nodo, object?> _resumidos = [];

    internal Calculo Con(IDatosFormula datos) => new(datos, Idioma, _resumidos);
}

/// <summary>
/// Una fórmula ya comprobada, como las de una hoja de cálculo en español: <c>SI(Total &lt; 0; "A su favor"; "A pagar")</c>, <c>SUMA(Linea.Cantidad)</c>.
/// Solo lee los datos que se le dan: no puede cambiar nada ni llamar a otra cosa.
/// </summary>
public sealed class Formula
{
    public const int LongitudMaxima = 1000;

    private readonly Nodo _nodo;

    private Formula(string texto, Nodo nodo, IReadOnlyCollection<string> campos)
    {
        Texto = texto;
        _nodo = nodo;
        Campos = campos;
    }

    public string Texto { get; }

    /// <summary>Los campos que usa.</summary>
    public IReadOnlyCollection<string> Campos { get; }

    /// <summary>Cómo se escribe su resultado si no se dice otra cosa.</summary>
    public FormatoValor Formato => _nodo.Formato;

    public TipoValor Tipo => _nodo.Tipo;

    /// <param name="fila">La tabla en cuyas filas se va a calcular. Null = con los datos del documento entero.</param>
    public static Resultado<Formula> Leer(string? texto, IDiccionarioFormula campos, string? fila = null)
    {
        ArgumentNullException.ThrowIfNull(campos);
        var escrito = (texto ?? string.Empty).Trim();
        if (escrito.StartsWith('='))
        {
            escrito = escrito[1..].TrimStart();
        }

        if (escrito.Length is 0 or > LongitudMaxima)
        {
            return Resultado.Fallo<Formula>(Error.Validacion("formula.longitud", escrito.Length == 0 ? "La fórmula está vacía." : $"La fórmula no puede superar {LongitudMaxima} caracteres."));
        }

        try
        {
            var lector = new Lector(escrito, campos, fila);
            return Resultado.Ok(new Formula(escrito, lector.Leer(), lector.Usados));
        }
        catch (FormulaMalEscrita mal)
        {
            return Resultado.Fallo<Formula>(Error.Validacion("formula.incorrecta", $"{mal.Message} (carácter {mal.Posicion + 1})."));
        }
    }

    /// <summary>Lo que da: un número, un texto, una fecha o un sí o no. Null = vacío, también si divide entre cero.</summary>
    public object? Calcular(IDatosFormula datos, SesionFormulas sesion)
    {
        ArgumentNullException.ThrowIfNull(datos);
        ArgumentNullException.ThrowIfNull(sesion);
        return _nodo.Calcular(sesion.Con(datos));
    }

    /// <summary>Lo que da, ya escrito.</summary>
    /// <param name="formato">Null = el suyo.</param>
    public string Escribir(IDatosFormula datos, SesionFormulas sesion, FormatoValor? formato = null)
    {
        var valor = Calcular(datos, sesion);
        return valor switch
        {
            null => string.Empty,
            string texto => texto,
            _ => sesion.Idioma.Escribir(valor, formato is { } pedido && Formatos.TipoDe(pedido) == Tipo ? pedido : Formato),
        };
    }
}

/// <summary>Un texto con campos y fórmulas entre llaves: «Factura {Numero} de {Fecha}». Las llaves que se quieren ver se escriben dobles.</summary>
public sealed class Plantilla
{
    public const int LongitudMaxima = 4000;

    private readonly IReadOnlyList<(string? Literal, Formula? Formula)> _partes;

    private Plantilla(IReadOnlyList<(string? Literal, Formula? Formula)> partes)
    {
        _partes = partes;
    }

    /// <summary>Los campos que usa.</summary>
    public IEnumerable<string> Campos => _partes.SelectMany(p => p.Formula?.Campos ?? []).Distinct(StringComparer.OrdinalIgnoreCase);

    /// <summary>Si es una sola fórmula, sin nada alrededor: conserva su clase y su formato.</summary>
    public Formula? Unica => _partes is [{ Formula: { } sola }] ? sola : null;

    public static Resultado<Plantilla> Leer(string? texto, IDiccionarioFormula campos, string? fila = null)
    {
        ArgumentNullException.ThrowIfNull(campos);
        var escrito = texto ?? string.Empty;
        if (escrito.Length > LongitudMaxima)
        {
            return Resultado.Fallo<Plantilla>(Error.Validacion("formula.longitud", $"El texto no puede superar {LongitudMaxima} caracteres."));
        }

        var partes = new List<(string?, Formula?)>();
        var literal = new StringBuilder();
        for (var i = 0; i < escrito.Length; i++)
        {
            var c = escrito[i];
            if (c is '{' or '}' && i + 1 < escrito.Length && escrito[i + 1] == c)
            {
                literal.Append(c);
                i++;
                continue;
            }

            if (c == '}')
            {
                return Resultado.Fallo<Plantilla>(Error.Validacion("formula.llaves", $"Hay una llave de cierre sin su apertura (carácter {i + 1})."));
            }

            if (c != '{')
            {
                literal.Append(c);
                continue;
            }

            if (Cierre(escrito, i) is not { } fin)
            {
                return Resultado.Fallo<Plantilla>(Error.Validacion("formula.llaves", $"Falta la llave de cierre de «{Recorte(escrito[i..])}»."));
            }

            var formula = Formula.Leer(escrito[(i + 1)..fin], campos, fila);
            if (formula.EsFallo)
            {
                return Resultado.Fallo<Plantilla>(Error.Validacion(formula.Error.Codigo, $"En «{Recorte(escrito[i..(fin + 1)])}»: {formula.Error.Mensaje}"));
            }

            if (literal.Length > 0)
            {
                partes.Add((literal.ToString(), null));
                literal.Clear();
            }

            partes.Add((null, formula.Valor));
            i = fin;
        }

        if (literal.Length > 0)
        {
            partes.Add((literal.ToString(), null));
        }

        return Resultado.Ok(new Plantilla(partes));
    }

    /// <summary>El texto con sus valores. Un renglón cuyos campos están todos vacíos no se escribe.</summary>
    public string Escribir(IDatosFormula datos, SesionFormulas sesion)
    {
        var escrito = new StringBuilder();
        var renglon = new StringBuilder();
        var (conCampos, conValor, primero) = (false, false, true);

        void Cerrar()
        {
            if (!conCampos || conValor)
            {
                escrito.Append(primero ? string.Empty : "\n").Append(renglon);
                primero = false;
            }

            renglon.Clear();
            (conCampos, conValor) = (false, false);
        }

        foreach (var (literal, formula) in _partes)
        {
            if (formula is not null)
            {
                var valor = formula.Escribir(datos, sesion);
                conCampos = true;
                conValor |= !string.IsNullOrWhiteSpace(valor);
                renglon.Append(valor);
                continue;
            }

            var trozos = literal!.Split('\n');
            for (var i = 0; i < trozos.Length; i++)
            {
                if (i > 0)
                {
                    Cerrar();
                }

                renglon.Append(trozos[i]);
            }
        }

        Cerrar();
        return escrito.ToString();
    }

    /// <summary>
    /// La frase con un hueco numerado en el sitio de cada campo, para buscarla en una tabla de textos: «Página {Pagina} de {Paginas}» es «Página {0} de {1}».
    /// Null si las llaves no casan.
    /// </summary>
    public static (string Frase, IReadOnlyList<string> Huecos)? ConHuecos(string texto)
    {
        ArgumentNullException.ThrowIfNull(texto);
        var (frase, huecos) = (new StringBuilder(), new List<string>());
        for (var i = 0; i < texto.Length; i++)
        {
            if (texto[i] == '}')
            {
                return null;
            }

            if (texto[i] != '{')
            {
                frase.Append(texto[i]);
                continue;
            }

            if (Cierre(texto, i) is not { } fin || fin == i + 1 || texto[i + 1] == '{')
            {
                return null;
            }

            frase.Append('{').Append(huecos.Count).Append('}');
            huecos.Add(texto[i..(fin + 1)]);
            i = fin;
        }

        return (frase.ToString(), huecos);
    }

    /// <summary>La llave que cierra la que se abre en esa posición, sin contar las que van dentro de un texto entre comillas.</summary>
    private static int? Cierre(string texto, int abre)
    {
        var entreComillas = false;
        for (var i = abre + 1; i < texto.Length; i++)
        {
            if (texto[i] == '"')
            {
                entreComillas = !entreComillas;
            }
            else if (texto[i] == '}' && !entreComillas)
            {
                return i;
            }
        }

        return null;
    }

    private static string Recorte(string texto) => texto.Length > 40 ? texto[..40] + "…" : texto;
}
