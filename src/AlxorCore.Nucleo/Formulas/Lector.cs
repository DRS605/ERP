using System.Globalization;
using System.Text;

namespace AlxorCore.Nucleo.Formulas;

/// <summary>Una fórmula mal escrita: qué pasa y en qué letra.</summary>
internal sealed class FormulaMalEscrita(string mensaje, int posicion) : Exception(mensaje)
{
    public int Posicion { get; } = posicion;
}

/// <summary>Pasa el texto de una fórmula a su árbol y comprueba que los campos existen y que cada operación recibe lo que pide.</summary>
internal sealed class Lector
{
    // Una fórmula más honda que esto es un error de quien la escribe, o un intento de tumbar el programa.
    private const int HonduraMaxima = 40;

    private readonly string _texto;
    private readonly IDiccionarioFormula _campos;
    private readonly string? _fila;
    private readonly HashSet<string> _usados = new(StringComparer.OrdinalIgnoreCase);

    private int _pos;
    private int _hondura;
    private bool _enResumen;
    private string? _tablaResumida;

    /// <param name="fila">La tabla en cuyas filas se va a calcular. Null = con los datos del documento entero.</param>
    public Lector(string texto, IDiccionarioFormula campos, string? fila)
    {
        _texto = texto;
        _campos = campos;
        _fila = fila;
    }

    public IReadOnlyCollection<string> Usados => _usados;

    public Nodo Leer()
    {
        var nodo = Expresion();
        Blancos();
        return _pos == _texto.Length ? nodo : throw Mal($"No se esperaba «{_texto[_pos]}»");
    }

    private Nodo Expresion()
    {
        if (++_hondura > HonduraMaxima)
        {
            throw Mal("La fórmula tiene demasiados niveles de paréntesis");
        }

        var izquierda = Union();
        if (Operador("<>", "<=", ">=", "=", "<", ">") is { } signo)
        {
            var donde = _pos;
            izquierda = Operaciones.Comparar(izquierda, signo, Union(), m => new FormulaMalEscrita(m, donde));
        }

        _hondura--;
        return izquierda;
    }

    private Nodo Union()
    {
        var nodo = Suma();
        while (Operador("&") is not null)
        {
            nodo = Operaciones.Unir(nodo, Suma());
        }

        return nodo;
    }

    private Nodo Suma()
    {
        var nodo = Producto();
        while (Operador("+", "-") is { } signo)
        {
            var donde = _pos;
            nodo = Operaciones.Sumar(nodo, signo, Producto(), m => new FormulaMalEscrita(m, donde));
        }

        return nodo;
    }

    private Nodo Producto()
    {
        var nodo = Signo();
        while (Operador("*", "/") is { } signo)
        {
            var donde = _pos;
            nodo = Operaciones.Multiplicar(nodo, signo, Signo(), m => new FormulaMalEscrita(m, donde));
        }

        return nodo;
    }

    private Nodo Signo()
    {
        var cambia = false;
        var donde = _pos;
        while (Operador("-") is not null)
        {
            cambia = !cambia;
        }

        var nodo = Valor();
        return !cambia ? nodo : nodo.Tipo == TipoValor.Numero ? new Calculado(nodo.Formato, c => nodo.Calcular(c) is decimal n ? -n : null)
            : throw new FormulaMalEscrita("El signo menos solo se aplica a números", donde);
    }

    private Nodo Valor()
    {
        Blancos();
        if (_pos == _texto.Length)
        {
            throw Mal("La fórmula está incompleta");
        }

        var c = _texto[_pos];
        if (c == '(')
        {
            _pos++;
            var dentro = Expresion();
            Pide(')');
            return dentro;
        }

        return c == '"' ? new Constante(Texto(), FormatoValor.Texto)
            : char.IsAsciiDigit(c) ? new Constante(Numero(), FormatoValor.Numero)
            : char.IsLetter(c) ? Nombre()
            : throw Mal($"No se esperaba «{c}»");
    }

    private Nodo Nombre()
    {
        var donde = _pos;
        while (_pos < _texto.Length && (char.IsLetterOrDigit(_texto[_pos]) || _texto[_pos] == '_' || (_texto[_pos] == '.' && _pos + 1 < _texto.Length && char.IsLetterOrDigit(_texto[_pos + 1]))))
        {
            _pos++;
        }

        var nombre = _texto[donde.._pos];
        if (Operador("(") is not null)
        {
            return Llamada(nombre, donde);
        }

        if (nombre.Equals("VERDADERO", StringComparison.OrdinalIgnoreCase) || nombre.Equals("FALSO", StringComparison.OrdinalIgnoreCase))
        {
            return new Constante(nombre.Equals("VERDADERO", StringComparison.OrdinalIgnoreCase), FormatoValor.Logico);
        }

        if (_campos.Buscar(nombre) is not { } campo)
        {
            throw new FormulaMalEscrita($"No existe el campo «{nombre}»", donde);
        }

        DondeVale(campo, donde);
        _usados.Add(campo.Clave);
        return new Campo(campo);
    }

    /// <summary>Un campo de una línea solo tiene valor en su línea, o dentro de lo que las resume a todas.</summary>
    private void DondeVale(CampoFormula campo, int donde)
    {
        if (campo.Fila is null)
        {
            return;
        }

        if (!_enResumen)
        {
            if (campo.Fila != _fila)
            {
                throw new FormulaMalEscrita($"El campo «{campo.Clave}» tiene un valor en cada fila de su tabla: fuera de ella se usa dentro de SUMA, CONTAR, LISTA…", donde);
            }

            return;
        }

        _tablaResumida ??= campo.Fila;
        if (_tablaResumida != campo.Fila)
        {
            throw new FormulaMalEscrita($"«{campo.Clave}» es de otra tabla que los demás campos de la función", donde);
        }
    }

    private Nodo Llamada(string nombre, int donde)
    {
        if (Funciones.Buscar(nombre) is not { } funcion)
        {
            throw new FormulaMalEscrita($"No existe la función «{nombre}»", donde);
        }

        if (funcion.Resume && _enResumen)
        {
            throw new FormulaMalEscrita($"{funcion.Nombre} no puede ir dentro de otra función que resume las filas", donde);
        }

        var argumentos = new List<Nodo>();
        if (funcion.Resume)
        {
            (_enResumen, _tablaResumida) = (true, null);
        }

        if (Operador(")") is null)
        {
            do
            {
                argumentos.Add(Expresion());
            }
            while (Operador(";") is not null);
            Blancos();
            if (_pos < _texto.Length && _texto[_pos] == ',')
            {
                throw Mal("Los datos de una función se separan con punto y coma");
            }

            Pide(')');
        }

        var tabla = _tablaResumida;
        if (funcion.Resume)
        {
            (_enResumen, _tablaResumida) = (false, null);
        }

        return funcion.Construir(argumentos, tabla, mensaje => new FormulaMalEscrita(mensaje, donde));
    }

    private string Texto()
    {
        var inicio = _pos++;
        var leido = new StringBuilder();
        while (_pos < _texto.Length)
        {
            if (_texto[_pos] != '"')
            {
                leido.Append(_texto[_pos++]);
            }
            else if (_pos + 1 < _texto.Length && _texto[_pos + 1] == '"')
            {
                leido.Append('"');
                _pos += 2;
            }
            else
            {
                _pos++;
                return leido.ToString();
            }
        }

        throw new FormulaMalEscrita("Faltan las comillas que cierran el texto", inicio);
    }

    private object Numero()
    {
        var inicio = _pos;
        while (_pos < _texto.Length && (char.IsAsciiDigit(_texto[_pos]) || (_texto[_pos] is ',' or '.' && _pos + 1 < _texto.Length && char.IsAsciiDigit(_texto[_pos + 1]))))
        {
            _pos++;
        }

        var escrito = _texto[inicio.._pos];
        return escrito.Count(c => c is ',' or '.') <= 1 && decimal.TryParse(escrito.Replace(',', '.'), NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var numero)
            ? numero : throw new FormulaMalEscrita($"«{escrito}» no es un número: se escribe sin puntos de millar", inicio);
    }

    private string? Operador(params string[] signos)
    {
        Blancos();
        foreach (var signo in signos)
        {
            if (string.CompareOrdinal(_texto, _pos, signo, 0, signo.Length) == 0)
            {
                _pos += signo.Length;
                return signo;
            }
        }

        return null;
    }

    private void Pide(char c)
    {
        Blancos();
        if (_pos >= _texto.Length || _texto[_pos] != c)
        {
            throw Mal($"Falta «{c}»");
        }

        _pos++;
    }

    private void Blancos()
    {
        while (_pos < _texto.Length && char.IsWhiteSpace(_texto[_pos]))
        {
            _pos++;
        }
    }

    private FormulaMalEscrita Mal(string mensaje) => new(mensaje, _pos);
}
