using AlxorCore.Nucleo.Comun;
using AlxorCore.Nucleo.Dominio;
using AlxorCore.Nucleo.Resultados;
using AlxorCore.Nucleo.Tiempo;

namespace AlxorCore.Catalogo.Dominio;

/// <summary>Datos de un código de mercancía.</summary>
/// <param name="VigenteHasta">Último día en que vale. La nomenclatura cambia cada 1 de enero. Null = sigue vigente.</param>
public sealed record DatosCodigoMercancia(string? Codigo, string? Descripcion = null, string? UnidadSuplementaria = null, DateOnly? VigenteHasta = null, string? Observaciones = null);

/// <summary>
/// <b>Código de mercancía</b>: el de la nomenclatura combinada (NC, 8 cifras) o el TARIC (10) con el que se declara un artículo
/// en Intrastat y en la aduana, con la unidad suplementaria que pide. Lo comparten las empresas del grupo.
/// </summary>
public sealed class CodigoMercancia : RaizAgregadoGrupo<Guid>
{
    public const int LongitudMaximaDescripcion = 1000;
    public const int LongitudMaximaObservaciones = 1000;
    public const int LongitudMaximaUnidad = 20;

    /// <summary>Decimales de las unidades suplementarias que lleva cada unidad del artículo.</summary>
    public const int DecimalesFactor = 6;

    private CodigoMercancia(Guid id)
        : base(id, Guid.Empty)
    {
        Codigo = null!;
        Busqueda = null!;
    }

    private CodigoMercancia(Guid id, Guid grupoId, DateTimeOffset ahora)
        : base(id, grupoId)
    {
        Codigo = null!;
        Busqueda = null!;
        CreadoEn = ahora;
        ActualizadoEn = ahora;
    }

    /// <summary>Las 8 o 10 cifras, sin espacios. Único en el grupo.</summary>
    public string Codigo { get; private set; }

    /// <summary>Null = todavía no se ha puesto (se dio de alta al escribirlo en un artículo).</summary>
    public string? Descripcion { get; private set; }

    /// <summary>Unidad suplementaria que pide (<see cref="UnidadesSuplementarias"/>). Null = solo se declaran los kilos.</summary>
    public string? UnidadSuplementaria { get; private set; }

    /// <summary>Último día en que vale. Null = sigue vigente.</summary>
    public DateOnly? VigenteHasta { get; private set; }

    public string? Observaciones { get; private set; }

    /// <summary>El código y la descripción sin acentos ni mayúsculas, para buscar.</summary>
    public string Busqueda { get; private set; }

    public DateTimeOffset CreadoEn { get; private set; }

    public DateTimeOffset ActualizadoEn { get; private set; }

    public bool Caducado(DateOnly dia) => VigenteHasta is { } hasta && hasta < dia;

    /// <summary>Quita los espacios y los puntos con los que se suele escribir («2002 90 31», «2002.90.31»). Null = sin código.</summary>
    public static string? Limpiar(string? codigo)
    {
        var limpio = new string((codigo ?? string.Empty).Where(c => !char.IsWhiteSpace(c) && c != '.').ToArray());
        return limpio.Length == 0 ? null : limpio;
    }

    public static bool EsValido(string? codigo) => codigo is { Length: 8 or 10 } && codigo.All(char.IsAsciiDigit);

    /// <summary>
    /// El código de una celda de una hoja de cálculo, que le quita el cero de delante a los guardados como número: «1012100» es
    /// el 01012100. Lo que no es un código sale limpio, como esté.
    /// </summary>
    public static string? DeHojaDeCalculo(string? texto) =>
        Limpiar(texto) is not { } limpio ? null : limpio.Length is 7 or 9 && limpio.All(char.IsAsciiDigit) ? "0" + limpio : limpio;

    public static Error ErrorDeFormato(string? codigo) =>
        Error.Validacion("mercancia.codigo_no_valido", $"«{codigo?.Trim()}» no es un código de mercancía: tiene 8 cifras (nomenclatura combinada) o 10 (TARIC).");

    public static Resultado<CodigoMercancia> Crear(Guid grupoId, DatosCodigoMercancia datos, IReloj reloj)
    {
        ArgumentNullException.ThrowIfNull(reloj);
        var c = new CodigoMercancia(Guid.NewGuid(), grupoId, reloj.AhoraUtc);
        var r = c.Actualizar(datos, reloj);
        return r.EsFallo ? Resultado.Fallo<CodigoMercancia>(r.Error) : Resultado.Ok(c);
    }

    public Resultado Actualizar(DatosCodigoMercancia datos, IReloj reloj)
    {
        ArgumentNullException.ThrowIfNull(datos);
        ArgumentNullException.ThrowIfNull(reloj);

        var codigo = Limpiar(datos.Codigo);
        if (!EsValido(codigo))
        {
            return Resultado.Fallo(codigo is null ? Error.Validacion("mercancia.sin_codigo", "Falta el código: 8 cifras (nomenclatura combinada) o 10 (TARIC).") : ErrorDeFormato(datos.Codigo));
        }

        var descripcion = Texto(datos.Descripcion);
        var observaciones = Texto(datos.Observaciones);
        if (descripcion is { Length: > LongitudMaximaDescripcion } || observaciones is { Length: > LongitudMaximaObservaciones })
        {
            return Resultado.Fallo(Error.Validacion("mercancia.texto_largo", $"La descripción y las observaciones admiten {LongitudMaximaDescripcion} caracteres como máximo."));
        }

        var unidad = UnidadesSuplementarias.Buscar(datos.UnidadSuplementaria, out var reconocida);
        if (!reconocida)
        {
            return Resultado.Fallo(Error.Validacion("mercancia.unidad_no_valida", $"«{datos.UnidadSuplementaria?.Trim()}» no es una unidad suplementaria de la nomenclatura combinada."));
        }

        Codigo = codigo!;
        Descripcion = descripcion;
        UnidadSuplementaria = unidad?.Codigo;
        VigenteHasta = datos.VigenteHasta;
        Observaciones = observaciones;
        Busqueda = ParaBuscar($"{codigo} {descripcion}");
        ActualizadoEn = reloj.AhoraUtc;
        return Resultado.Ok();
    }

    /// <summary>Lo deja de valer desde el día siguiente a <paramref name="hasta"/>, si no había terminado ya.</summary>
    public void Terminar(DateOnly hasta, IReloj reloj)
    {
        ArgumentNullException.ThrowIfNull(reloj);
        if (VigenteHasta is not { } actual || actual > hasta)
        {
            VigenteHasta = hasta;
            ActualizadoEn = reloj.AhoraUtc;
        }
    }

    /// <summary>Las palabras de un texto sin acentos, mayúsculas ni signos, separadas por un espacio.</summary>
    public static string ParaBuscar(string? texto)
    {
        var limpio = new string(TextoPlano.SinAcentos(texto ?? string.Empty).ToLowerInvariant().Select(c => char.IsLetterOrDigit(c) ? c : ' ').ToArray());
        return string.Join(' ', limpio.Split(' ', StringSplitOptions.RemoveEmptyEntries));
    }

    /// <summary>
    /// Cómo empiezan las palabras que se buscan: en singular, para que «vinos» encuentre «vino» y al revés. Se buscan al principio de
    /// las de la descripción: «vino» no encuentra «bovino».
    /// </summary>
    public static IReadOnlyList<string> PalabrasABuscar(string? texto) =>
        ParaBuscar(texto).Split(' ', StringSplitOptions.RemoveEmptyEntries).Take(8).Select(Singular).ToList();

    private static string Singular(string palabra) =>
        palabra.Length >= 6 && palabra.EndsWith("es", StringComparison.Ordinal) ? palabra[..^2]
        : palabra.Length >= 5 && palabra.EndsWith('s') ? palabra[..^1]
        : palabra;

    private static string? Texto(string? v) => string.IsNullOrWhiteSpace(v) ? null : string.Join(' ', v.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
}
