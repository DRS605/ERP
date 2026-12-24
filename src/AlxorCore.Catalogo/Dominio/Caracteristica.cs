using System.Globalization;
using AlxorCore.Nucleo.Comun;
using AlxorCore.Nucleo.Dominio;
using AlxorCore.Nucleo.Resultados;
using AlxorCore.Nucleo.Tiempo;

namespace AlxorCore.Catalogo.Dominio;

/// <summary>Qué clase de dato es una característica.</summary>
public enum TipoCaracteristica
{
    /// <summary>Un valor de una lista (Color, Talla, Categoría). Es la única que puede distinguir variantes.</summary>
    Lista = 1,
    Texto = 2,
    Numero = 3,
    SiNo = 4,
    Fecha = 5,
}

/// <summary>Cómo es una característica: su nombre, qué dato admite y con qué límites.</summary>
/// <param name="Valores">Los de una lista, en su orden.</param>
/// <param name="AdmiteValoresNuevos">En una lista, un valor que no está se añade al usarlo en vez de rechazarse.</param>
/// <param name="Unidad">En la que se mide un número (mm, °Brix, kg/cm²).</param>
/// <param name="Decimales">Los que admite un número.</param>
public sealed record DefinicionCaracteristica(
    string? Nombre,
    TipoCaracteristica Tipo = TipoCaracteristica.Lista,
    IReadOnlyList<string>? Valores = null,
    bool AdmiteValoresNuevos = false,
    string? Unidad = null,
    int Decimales = 2,
    decimal? Minimo = null,
    decimal? Maximo = null,
    string? Observaciones = null);

/// <summary>
/// <b>Característica</b> del catálogo: un dato de los artículos definido una sola vez (Color, Calibre, Grados Brix, Certificado),
/// con su tipo y sus valores admitidos. Las familias dicen cuáles llevan sus artículos; las de tipo lista sirven además para
/// distinguir las variantes de un artículo. Es un maestro del grupo.
/// </summary>
public sealed class Caracteristica : RaizAgregadoGrupo<Guid>
{
    public const int LongitudMaximaNombre = 60;
    public const int LongitudMaximaValor = 80;
    public const int LongitudMaximaTexto = 200;
    public const int LongitudMaximaUnidad = 15;
    public const int LongitudMaximaObservaciones = 500;
    public const int MaximoValores = 500;
    public const int MaximoDecimales = 6;

    /// <summary>Cómo se guarda una fecha: ordenable como texto.</summary>
    public const string FormatoFecha = "yyyy-MM-dd";

    private static readonly string[] FormatosFecha = [FormatoFecha, "d/M/yyyy", "d-M-yyyy", "d.M.yyyy"];

    // Coma decimal y punto de miles, sin depender de que esté instalada la cultura es-ES (globalización invariante).
    private static readonly NumberFormatInfo Lectura = new() { NumberDecimalSeparator = ",", NumberGroupSeparator = "." };

    private Caracteristica(Guid id)
        : base(id, Guid.Empty)
    {
        Nombre = null!;
    }

    private Caracteristica(Guid id, Guid grupoId, DateTimeOffset ahora)
        : base(id, grupoId)
    {
        Nombre = null!;
        CreadoEn = ahora;
        ActualizadoEn = ahora;
    }

    public string Nombre { get; private set; }

    public TipoCaracteristica Tipo { get; private set; } = TipoCaracteristica.Lista;

    /// <summary>Valores admitidos de una lista, en su orden. Vacía en los demás tipos.</summary>
    public List<string> Valores { get; private set; } = [];

    public bool AdmiteValoresNuevos { get; private set; }

    public string? Unidad { get; private set; }

    public int Decimales { get; private set; } = 2;

    public decimal? Minimo { get; private set; }

    public decimal? Maximo { get; private set; }

    public string? Observaciones { get; private set; }

    public bool Activa { get; private set; } = true;

    public DateTimeOffset CreadoEn { get; private set; }

    public DateTimeOffset ActualizadoEn { get; private set; }

    public static Resultado<Caracteristica> Crear(Guid grupoId, DefinicionCaracteristica definicion, IReloj reloj)
    {
        ArgumentNullException.ThrowIfNull(reloj);
        var nueva = new Caracteristica(Guid.NewGuid(), grupoId, reloj.AhoraUtc);
        var r = nueva.Actualizar(definicion, reloj);
        return r.EsFallo ? Resultado.Fallo<Caracteristica>(r.Error) : Resultado.Ok(nueva);
    }

    /// <summary>Cambia la definición. Si algo no vale, no cambia nada. Que un valor o el tipo estén en uso lo mira el caso de uso.</summary>
    public Resultado Actualizar(DefinicionCaracteristica definicion, IReloj reloj)
    {
        ArgumentNullException.ThrowIfNull(definicion);
        ArgumentNullException.ThrowIfNull(reloj);
        var nombre = Limpio(definicion.Nombre);
        if (nombre is null)
        {
            return Fallo("nombre_vacio", "El nombre de la característica es obligatorio.");
        }

        if (nombre.Length > LongitudMaximaNombre)
        {
            return Fallo("nombre_largo", $"El nombre de la característica admite {LongitudMaximaNombre} caracteres.");
        }

        if (!Enum.IsDefined(definicion.Tipo))
        {
            return Fallo("tipo_no_valido", "Selecciona el tipo de dato de la característica.");
        }

        var esLista = definicion.Tipo == TipoCaracteristica.Lista;
        var esNumero = definicion.Tipo == TipoCaracteristica.Numero;
        var valores = new List<string>();
        foreach (var valor in esLista ? definicion.Valores ?? [] : [])
        {
            if (Limpio(valor) is not { } limpio)
            {
                continue;
            }

            if (limpio.Length > LongitudMaximaValor)
            {
                return Fallo("valor_largo", $"«{limpio[..20]}…» es demasiado largo: cada valor admite {LongitudMaximaValor} caracteres.");
            }

            if (Buscar(valores, limpio) is null)
            {
                valores.Add(limpio);
            }
        }

        if (valores.Count > MaximoValores)
        {
            return Fallo("demasiados_valores", $"Una lista admite {MaximoValores} valores.");
        }

        var unidad = esNumero ? Limpio(definicion.Unidad) : null;
        if (unidad?.Length > LongitudMaximaUnidad)
        {
            return Fallo("unidad_larga", $"La unidad admite {LongitudMaximaUnidad} caracteres.");
        }

        if (esNumero && definicion.Decimales is < 0 or > MaximoDecimales)
        {
            return Fallo("decimales_no_validos", $"Los decimales van de 0 a {MaximoDecimales}.");
        }

        if (esNumero && definicion.Minimo > definicion.Maximo)
        {
            return Fallo("limites_no_validos", "El mínimo no puede ser mayor que el máximo.");
        }

        var observaciones = Limpio(definicion.Observaciones);
        if (observaciones?.Length > LongitudMaximaObservaciones)
        {
            return Fallo("observaciones_largas", $"Las observaciones admiten {LongitudMaximaObservaciones} caracteres.");
        }

        Nombre = nombre;
        Tipo = definicion.Tipo;
        Valores = valores;
        AdmiteValoresNuevos = esLista && definicion.AdmiteValoresNuevos;
        Unidad = unidad;
        Decimales = esNumero ? definicion.Decimales : 0;
        Minimo = esNumero ? definicion.Minimo : null;
        Maximo = esNumero ? definicion.Maximo : null;
        Observaciones = observaciones;
        ActualizadoEn = reloj.AhoraUtc;
        return Resultado.Ok();
    }

    public void CambiarEstado(bool activa, IReloj reloj)
    {
        ArgumentNullException.ThrowIfNull(reloj);
        Activa = activa;
        ActualizadoEn = reloj.AhoraUtc;
    }

    /// <summary>
    /// Lee un valor escrito por alguien o llegado de un fichero y lo da como se guarda: el de la lista tal como está en ella, el
    /// número y la fecha en su forma única. Un valor nuevo de una lista abierta se da tal cual: lo añade <see cref="AnadirValor"/>.
    /// </summary>
    public Resultado<ValorCaracteristica> Leer(string? texto) => Leer(texto, conLimites: true);

    /// <summary>Lee un valor para buscar por él: un número vale aunque tenga más decimales o se salga de los límites.</summary>
    public Resultado<ValorCaracteristica> LeerParaBuscar(string? texto) => Leer(texto, conLimites: false);

    private Resultado<ValorCaracteristica> Leer(string? texto, bool conLimites)
    {
        if (Limpio(texto) is not { } limpio)
        {
            return Rechazo("valor_vacio", $"Indica un valor para «{Nombre}».");
        }

        switch (Tipo)
        {
            case TipoCaracteristica.Lista:
                if (Buscar(Valores, limpio) is { } deLista)
                {
                    return Resultado.Ok(new ValorCaracteristica(deLista));
                }

                return !AdmiteValoresNuevos
                    ? Rechazo("valor_no_admitido", $"«{limpio}» no es un valor de «{Nombre}»: {Resumen(Valores)}.")
                    : limpio.Length > LongitudMaximaValor
                        ? Rechazo("valor_largo", $"«{Nombre}» admite valores de {LongitudMaximaValor} caracteres.")
                        : Resultado.Ok(new ValorCaracteristica(limpio));
            case TipoCaracteristica.Numero:
                return LeerNumero(limpio, conLimites);
            case TipoCaracteristica.SiNo:
                return TextoPlano.SinAcentos(limpio).ToUpperInvariant() switch
                {
                    "SI" or "S" or "TRUE" or "1" => Resultado.Ok(new ValorCaracteristica("Sí")),
                    "NO" or "N" or "FALSE" or "0" => Resultado.Ok(new ValorCaracteristica("No")),
                    _ => Rechazo("valor_no_admitido", $"«{Nombre}» es sí o no."),
                };
            case TipoCaracteristica.Fecha:
                return DateOnly.TryParseExact(limpio, FormatosFecha, CultureInfo.InvariantCulture, DateTimeStyles.None, out var fecha)
                    ? Resultado.Ok(new ValorCaracteristica(fecha.ToString(FormatoFecha, CultureInfo.InvariantCulture)))
                    : Rechazo("valor_no_admitido", $"«{limpio}» no es una fecha para «{Nombre}»: indícala como 31/12/2026.");
            default:
                return limpio.Length > LongitudMaximaTexto
                    ? Rechazo("valor_largo", $"«{Nombre}» admite {LongitudMaximaTexto} caracteres.")
                    : Resultado.Ok(new ValorCaracteristica(limpio));
        }
    }

    /// <summary>Añade a la lista un valor leído que aún no está. False si ya estaba.</summary>
    public bool AnadirValor(string valor, IReloj reloj)
    {
        ArgumentNullException.ThrowIfNull(reloj);
        if (Tipo != TipoCaracteristica.Lista || Buscar(Valores, valor) is not null || Valores.Count >= MaximoValores)
        {
            return false;
        }

        // Una lista nueva: el cambio se detecta por referencia o por contenido.
        Valores = [.. Valores, valor];
        ActualizadoEn = reloj.AhoraUtc;
        return true;
    }

    /// <summary>
    /// Cambia un valor de la lista por otro. Si el nuevo ya está, los dos quedan en uno. Devuelve cómo queda escrito.
    /// </summary>
    public Resultado<string> CambiarValor(string? de, string? a, IReloj reloj)
    {
        ArgumentNullException.ThrowIfNull(reloj);
        if (Limpio(de) is not { } antes || Buscar(Valores, antes) is not { } actual)
        {
            return Resultado.Fallo<string>(Error.NoEncontrado("caracteristica.valor_no_encontrado", $"«{de}» no es un valor de «{Nombre}»."));
        }

        if (Limpio(a) is not { } nuevo || nuevo.Length > LongitudMaximaValor)
        {
            return Resultado.Fallo<string>(Error.Validacion("caracteristica.valor_vacio", $"Indica el valor nuevo, de hasta {LongitudMaximaValor} caracteres."));
        }

        var otro = Buscar(Valores, nuevo);
        if (otro is not null && otro != actual)
        {
            Valores = Valores.Where(v => v != actual).ToList();
            nuevo = otro;
        }
        else
        {
            Valores = Valores.Select(v => v == actual ? nuevo : v).ToList();
        }

        ActualizadoEn = reloj.AhoraUtc;
        return Resultado.Ok(nuevo);
    }

    /// <summary>Un valor guardado, para leerlo: «12,5 °Brix», «31/12/2026».</summary>
    public string Texto(string valor) => Tipo switch
    {
        TipoCaracteristica.Numero when decimal.TryParse(valor, NumberStyles.Number, CultureInfo.InvariantCulture, out var n) =>
            n.ToString("#,##0.######", Lectura) + (Unidad is null ? "" : $" {Unidad}"),
        TipoCaracteristica.Fecha when DateOnly.TryParseExact(valor, FormatoFecha, CultureInfo.InvariantCulture, DateTimeStyles.None, out var f) =>
            f.ToString("dd'/'MM'/'yyyy", CultureInfo.InvariantCulture),
        _ => valor,
    };

    /// <summary>¿Es el mismo nombre? Sin distinguir mayúsculas ni acentos.</summary>
    public bool SeLlama(string? nombre) => Igual(Nombre, nombre);

    /// <summary>¿Son el mismo valor o nombre? Sin distinguir mayúsculas ni acentos.</summary>
    public static bool Igual(string? uno, string? otro) =>
        string.Equals(TextoPlano.SinAcentos(uno?.Trim()), TextoPlano.SinAcentos(otro?.Trim()), StringComparison.OrdinalIgnoreCase);

    private static string? Buscar(List<string> valores, string valor) => valores.Find(v => Igual(v, valor));

    private Resultado<ValorCaracteristica> LeerNumero(string texto, bool conLimites)
    {
        // Con coma decimal («12,5») o con punto («12.5»). Los miles no se escriben.
        if (!decimal.TryParse(texto.Replace(',', '.'), NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var numero))
        {
            return Rechazo("valor_no_admitido", $"«{texto}» no es un número para «{Nombre}».");
        }

        if (!conLimites)
        {
            return Resultado.Ok(new ValorCaracteristica(Guardado(numero), numero));
        }

        if (decimal.Round(numero, Decimales) != numero)
        {
            return Rechazo("demasiados_decimales", Decimales == 0 ? $"«{Nombre}» no admite decimales." : $"«{Nombre}» admite {Decimales} decimales.");
        }

        if (numero < Minimo || numero > Maximo)
        {
            var limites = (Minimo, Maximo) switch
            {
                ({ } min, { } max) => $"va de {Texto(Guardado(min))} a {Texto(Guardado(max))}",
                ({ } min, null) => $"es de {Texto(Guardado(min))} como mínimo",
                _ => $"es de {Texto(Guardado(Maximo!.Value))} como máximo",
            };
            return Rechazo("fuera_de_limites", $"«{Nombre}» {limites}.");
        }

        return Math.Abs(numero) >= 1_000_000_000_000m
            ? Rechazo("fuera_de_limites", $"«{Nombre}» es demasiado grande.")
            : Resultado.Ok(new ValorCaracteristica(Guardado(numero), numero));
    }

    private static string Guardado(decimal numero) => numero.ToString("0.######", CultureInfo.InvariantCulture);

    private static string Resumen(List<string> valores) => valores.Count switch
    {
        0 => "su lista está vacía",
        <= 12 => string.Join(", ", valores),
        _ => string.Join(", ", valores.Take(12)) + "…",
    };

    private static string? Limpio(string? texto) => string.IsNullOrWhiteSpace(texto) ? null : texto.Trim();

    private static Resultado Fallo(string codigo, string mensaje) => Resultado.Fallo(Error.Validacion($"caracteristica.{codigo}", mensaje));

    private static Resultado<ValorCaracteristica> Rechazo(string codigo, string mensaje) =>
        Resultado.Fallo<ValorCaracteristica>(Error.Validacion($"caracteristica.{codigo}", mensaje));
}

/// <summary>Un valor como se guarda; el de un número, también como número, para buscar por rango.</summary>
public sealed record ValorCaracteristica(string Valor, decimal? Numero = null);
