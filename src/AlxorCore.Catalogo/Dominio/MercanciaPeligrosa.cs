using System.Text.RegularExpressions;
using AlxorCore.Nucleo.Dominio;
using AlxorCore.Nucleo.Resultados;
using AlxorCore.Nucleo.Tiempo;

namespace AlxorCore.Catalogo.Dominio;

/// <summary>Peligrosidad de la materia y resistencia que pide su embalaje: I la más alta, III la más baja.</summary>
public enum GrupoEmbalaje
{
    I = 1,
    II = 2,
    III = 3,
}

/// <summary>En qué se mide la cantidad que se transporta de una mercancía peligrosa.</summary>
public enum MedidaAdr
{
    /// <summary>Los líquidos, y la capacidad del recipiente en los gases comprimidos.</summary>
    Litros = 1,

    /// <summary>Kilos netos en los sólidos y los gases licuados; en los objetos, lo que pesan sin su embalaje.</summary>
    Kilos = 2,
}

/// <summary>Datos de una mercancía peligrosa.</summary>
/// <param name="NumeroOnu">«3082», «UN 3082» o «ONU 3082».</param>
/// <param name="Etiquetas">Modelos de etiqueta («6.1+3»). Sin ellos, los de su clase.</param>
/// <param name="CategoriaTransporte">De 0 a 4. Null = no tiene o no se sabe.</param>
/// <param name="CodigoTunel">«D/E», «E»… «-» = sin restricción. Null = no se sabe.</param>
/// <param name="CantidadLimitada">Máximo por envase interior («5 L»); «0» = no se admite.</param>
/// <param name="Medida">Null = la que le corresponda por lo que es.</param>
public sealed record DatosMercanciaPeligrosa(string? NumeroOnu, string? Designacion, string? Clase, string? CodigoClasificacion = null, GrupoEmbalaje? GrupoEmbalaje = null, string? Etiquetas = null,
    int? CategoriaTransporte = null, string? CodigoTunel = null, string? CantidadLimitada = null, string? DisposicionesEspeciales = null, string? NumeroPeligro = null, MedidaAdr? Medida = null,
    string? Observaciones = null, bool Activa = true);

/// <summary>
/// <b>Mercancía peligrosa</b>: una entrada de la lista del ADR (el acuerdo sobre transporte de mercancías peligrosas por carretera), con
/// lo que hace falta para la carta de porte: número ONU, designación, etiquetas, grupo de embalaje, túneles y categoría de transporte.
/// Un número ONU tiene varias si cambia algo de eso. La comparten las empresas del grupo.
/// </summary>
public sealed partial class MercanciaPeligrosa : RaizAgregadoGrupo<Guid>
{
    public const int LongitudMaximaDesignacion = 600;
    public const int LongitudMaximaObservaciones = 1000;
    public const int LongitudMaximaCorta = 20;
    public const int LongitudMaximaDisposiciones = 200;
    public const int LongitudMaximaBusqueda = LongitudMaximaDesignacion + 40;

    private static readonly string[] Clases = ["1", "2", "3", "4.1", "4.2", "4.3", "5.1", "5.2", "6.1", "6.2", "7", "8", "9"];

    private static readonly char[] EntreEtiquetas = ['+', '(', ')', ';', ' ', '\n'];
    private static readonly char[] EntreDisposiciones = [' ', ',', ';'];

    // Los códigos de clasificación de materias líquidas, además de toda la clase 3.
    private static readonly HashSet<string> CodigosLiquidos = new(StringComparer.Ordinal)
    {
        "C1", "C3", "C5", "C7", "C9", "CF1", "CS1", "CW1", "CO1", "CT1", "CFT", "T1", "T4", "T6", "TF1", "TF2", "TW1", "TO1", "TC1", "TC3", "O1", "OC1", "OT1", "S1", "S3", "SC1", "SC3", "ST1", "ST3", "W1", "WC1", "WT1", "M6",
    };

    private MercanciaPeligrosa(Guid id)
        : base(id, Guid.Empty)
    {
        NumeroOnu = null!;
        Designacion = null!;
        Clase = null!;
        Etiquetas = null!;
        Busqueda = null!;
    }

    private MercanciaPeligrosa(Guid id, Guid grupoId, DateTimeOffset ahora)
        : base(id, grupoId)
    {
        NumeroOnu = null!;
        Designacion = null!;
        Clase = null!;
        Etiquetas = null!;
        Busqueda = null!;
        CreadoEn = ahora;
        ActualizadoEn = ahora;
    }

    /// <summary>Las cuatro cifras del número ONU.</summary>
    public string NumeroOnu { get; private set; }

    /// <summary>Designación oficial de transporte.</summary>
    public string Designacion { get; private set; }

    public string Clase { get; private set; }

    /// <summary>«F1», «M6», «1.4S»…</summary>
    public string? CodigoClasificacion { get; private set; }

    public GrupoEmbalaje? GrupoEmbalaje { get; private set; }

    /// <summary>Modelos de etiqueta, el del peligro principal primero: «6.1+3».</summary>
    public string Etiquetas { get; private set; }

    /// <summary>De 0 (nunca exenta) a 4 (sin límite); decide cuánto se puede llevar sin cumplir todo el ADR. Null = no tiene.</summary>
    public int? CategoriaTransporte { get; private set; }

    /// <summary>Restricción en túneles, sin paréntesis; «-» = ninguna. Null = no se sabe.</summary>
    public string? CodigoTunel { get; private set; }

    /// <summary>Máximo por envase interior para ir como cantidad limitada; «0» = no se admite. Null = no se sabe.</summary>
    public string? CantidadLimitada { get; private set; }

    /// <summary>Números de las disposiciones especiales, separados por un espacio.</summary>
    public string? DisposicionesEspeciales { get; private set; }

    /// <summary>Número de identificación de peligro del panel naranja, para lo que va a granel o en cisterna.</summary>
    public string? NumeroPeligro { get; private set; }

    public MedidaAdr Medida { get; private set; }

    public string? Observaciones { get; private set; }

    public bool Activa { get; private set; }

    /// <summary>Todo lo que la distingue, sin acentos ni signos. Única en el grupo; sirve también para buscar.</summary>
    public string Busqueda { get; private set; }

    public DateTimeOffset CreadoEn { get; private set; }

    public DateTimeOffset ActualizadoEn { get; private set; }

    /// <summary>Las disposiciones 274 y 318 piden decir qué contiene: «PLAGUICIDA LÍQUIDO TÓXICO, N.E.P. (glifosato)».</summary>
    public bool PideNombreTecnico => TieneDisposicion("274") || TieneDisposicion("318");

    /// <summary>La disposición 375 deja fuera del ADR lo contaminante en envases de hasta 5 litros o 5 kilos.</summary>
    public bool AdmiteExencion375 => TieneDisposicion("375") || NumeroOnu is "3077" or "3082";

    public bool AdmiteCantidadLimitada => CantidadLimitada != "0";

    /// <summary>«UN 1263 · II», para nombrarla en un mensaje.</summary>
    public string Nombre => GrupoEmbalaje is { } g ? $"UN {NumeroOnu} · {g}" : $"UN {NumeroOnu}";

    /// <summary>Las cifras de un número ONU escrito como sea («UN 3082», «ONU-3082», «4»). Null si no lo es.</summary>
    public static string? LimpiarOnu(string? texto)
    {
        var m = FormatoOnu().Match((texto ?? string.Empty).Trim());
        return m.Success ? m.Groups[1].Value.PadLeft(4, '0') : null;
    }

    /// <summary>«2», «II», «GE II» o «Grupo III». Null si no dice ninguno.</summary>
    public static GrupoEmbalaje? LeerGrupo(string? texto) => FormatoGrupo().Match((texto ?? string.Empty).Trim()) is { Success: true } m
        ? m.Groups[1].Value.ToUpperInvariant() switch { "I" or "1" => Dominio.GrupoEmbalaje.I, "II" or "2" => Dominio.GrupoEmbalaje.II, _ => Dominio.GrupoEmbalaje.III }
        : null;

    public static Resultado<MercanciaPeligrosa> Crear(Guid grupoId, DatosMercanciaPeligrosa datos, IReloj reloj)
    {
        ArgumentNullException.ThrowIfNull(reloj);
        var m = new MercanciaPeligrosa(Guid.NewGuid(), grupoId, reloj.AhoraUtc);
        var r = m.Actualizar(datos, reloj);
        return r.EsFallo ? Resultado.Fallo<MercanciaPeligrosa>(r.Error) : Resultado.Ok(m);
    }

    /// <summary>Fija sus datos. Si alguno no es válido no cambia nada.</summary>
    public Resultado Actualizar(DatosMercanciaPeligrosa datos, IReloj reloj)
    {
        ArgumentNullException.ThrowIfNull(datos);
        ArgumentNullException.ThrowIfNull(reloj);

        if (LimpiarOnu(datos.NumeroOnu) is not { } onu)
        {
            return Fallo("numero_no_valido", string.IsNullOrWhiteSpace(datos.NumeroOnu) ? "Falta el número ONU: son cuatro cifras." : $"«{datos.NumeroOnu.Trim()}» no es un número ONU: son cuatro cifras.");
        }

        var designacion = Texto(datos.Designacion);
        if (designacion is null)
        {
            return Fallo("sin_designacion", "Falta la designación oficial de transporte: es lo que se escribe en la carta de porte.");
        }

        var clase = Texto(datos.Clase)?.Replace(',', '.');
        if (clase is null || !Clases.Contains(clase))
        {
            return Fallo("clase_no_valida", clase is null ? "Falta la clase de peligro." : $"«{clase}» no es una clase del ADR: son {string.Join(", ", Clases[..^1])} y {Clases[^1]}.");
        }

        var codigo = Texto(datos.CodigoClasificacion)?.Replace(" ", string.Empty, StringComparison.Ordinal).ToUpperInvariant();
        var etiquetas = LeerEtiquetas(datos.Etiquetas, clase, codigo);
        if (etiquetas is null)
        {
            return Fallo("etiquetas_no_validas", $"«{datos.Etiquetas?.Trim()}» no son modelos de etiqueta: se escriben como «3» o «6.1+3».");
        }

        if (datos.CategoriaTransporte is < 0 or > 4)
        {
            return Fallo("categoria_no_valida", "La categoría de transporte va de 0 a 4.");
        }

        var tunel = LeerTunel(datos.CodigoTunel);
        if (tunel is null && !string.IsNullOrWhiteSpace(datos.CodigoTunel))
        {
            return Fallo("tunel_no_valido", $"«{datos.CodigoTunel.Trim()}» no es un código de restricción en túneles: se escriben como «E», «D/E» o «-».");
        }

        var peligro = Texto(datos.NumeroPeligro)?.ToUpperInvariant();
        if (peligro is not null && !FormatoPeligro().IsMatch(peligro))
        {
            return Fallo("peligro_no_valido", $"«{peligro}» no es un número de identificación de peligro: son dos o tres cifras, con una X delante si no se le puede echar agua.");
        }

        var limitada = Texto(datos.CantidadLimitada);
        var disposiciones = Texto(datos.DisposicionesEspeciales);
        var observaciones = Texto(datos.Observaciones);
        if (designacion.Length > LongitudMaximaDesignacion || codigo is { Length: > LongitudMaximaCorta } || limitada is { Length: > LongitudMaximaCorta } || disposiciones is { Length: > LongitudMaximaDisposiciones }
            || observaciones is { Length: > LongitudMaximaObservaciones })
        {
            return Fallo("texto_largo", $"La designación tiene como mucho {LongitudMaximaDesignacion} caracteres, y las disposiciones especiales, {LongitudMaximaDisposiciones}.");
        }

        if (datos.GrupoEmbalaje is { } grupo && !Enum.IsDefined(grupo) || datos.Medida is { } medida && !Enum.IsDefined(medida))
        {
            return Fallo("grupo_no_valido", "El grupo de embalaje es I, II o III, y la cantidad se mide en litros o en kilos.");
        }

        NumeroOnu = onu;
        Designacion = designacion;
        Clase = clase;
        CodigoClasificacion = codigo;
        GrupoEmbalaje = datos.GrupoEmbalaje;
        Etiquetas = etiquetas;
        CategoriaTransporte = datos.CategoriaTransporte;
        CodigoTunel = tunel;
        CantidadLimitada = limitada;
        DisposicionesEspeciales = disposiciones;
        NumeroPeligro = peligro;
        Medida = datos.Medida ?? MedidaDe(clase, codigo, designacion);
        Observaciones = observaciones;
        Activa = datos.Activa;
        Busqueda = ClaveDe(onu, designacion, codigo, datos.GrupoEmbalaje);
        ActualizadoEn = reloj.AhoraUtc;
        return Resultado.Ok();
    }

    /// <summary>Ya no está en la lista: los artículos que la llevan la conservan, pero no se puede poner en otros.</summary>
    public void DarDeBaja(IReloj reloj)
    {
        ArgumentNullException.ThrowIfNull(reloj);
        Activa = false;
        ActualizadoEn = reloj.AhoraUtc;
    }

    /// <summary>
    /// Como hay que escribirla en la carta de porte (ADR 5.4.1.1.1): «UN 2902 PLAGUICIDA LÍQUIDO TÓXICO, N.E.P. (glifosato), 6.1, III, (D/E),
    /// PELIGROSO PARA EL MEDIO AMBIENTE».
    /// </summary>
    /// <param name="aGranel">Va sin bultos: lleva delante el número de identificación de peligro.</param>
    public string EnCartaDePorte(string? nombreTecnico = null, bool contaminante = false, bool aGranel = false)
    {
        var tecnico = Texto(nombreTecnico);
        string?[] partes =
        [
            $"{(aGranel && NumeroPeligro is not null ? NumeroPeligro + ", " : string.Empty)}UN {NumeroOnu} {Designacion}{(tecnico is null ? string.Empty : $" ({tecnico})")}",
            EtiquetasEnCarta(),
            GrupoEmbalaje?.ToString(),
            CodigoTunel is null ? null : $"({CodigoTunel})",
            // Los números 3077 y 3082 ya lo dicen en su designación.
            contaminante && NumeroOnu is not ("3077" or "3082") ? "PELIGROSO PARA EL MEDIO AMBIENTE" : null,
        ];
        return string.Join(", ", partes.OfType<string>());
    }

    // El peligro principal y, entre paréntesis, los otros. De los explosivos se escribe su código de clasificación, y de las
    // pilas de litio (etiqueta 9A), solo la clase.
    private string EtiquetasEnCarta()
    {
        if (Clase == "1")
        {
            return CodigoClasificacion ?? Etiquetas;
        }

        var modelos = Etiquetas.Split('+').Select(e => e == "9A" ? "9" : e).ToList();
        return modelos.Count == 1 ? modelos[0] : $"{modelos[0]} ({string.Join(", ", modelos.Skip(1))})";
    }

    /// <summary>En qué se mide: por la clase y el código de clasificación, que dicen si es líquida; si no, por cómo se llama.</summary>
    public static MedidaAdr MedidaDe(string clase, string? codigo, string designacion)
    {
        ArgumentNullException.ThrowIfNull(designacion);
        return clase switch
        {
            "3" => MedidaAdr.Litros,
            // De los gases, los comprimidos (1), los adsorbidos (9) y los productos a presión (8).
            "2" => codigo is ['1' or '8' or '9', ..] ? MedidaAdr.Litros : MedidaAdr.Kilos,
            "1" or "7" => MedidaAdr.Kilos,
            _ when codigo is not null && CodigosLiquidos.Contains(codigo) => MedidaAdr.Litros,
            _ when codigo is { Length: > 1 } && char.IsAsciiDigit(codigo[^1]) => MedidaAdr.Kilos,
            _ => CodigoMercancia.ParaBuscar(designacion) is var d && (d.Contains("liquid", StringComparison.Ordinal) || d.Contains("solucion", StringComparison.Ordinal)) ? MedidaAdr.Litros : MedidaAdr.Kilos,
        };
    }

    /// <summary>Lo que distingue a una entrada de otra del mismo número.</summary>
    public static string ClaveDe(string onu, string? designacion, string? codigo, GrupoEmbalaje? grupo) => CodigoMercancia.ParaBuscar($"{onu} {designacion} {codigo} {grupo}");

    /// <summary>«D/E», «B1000C», «-» de «(D/E)», «( - )»… Null si no es un código de restricción en túneles.</summary>
    public static string? LeerTunel(string? texto)
    {
        var limpio = new string((texto ?? string.Empty).Where(c => !char.IsWhiteSpace(c) && c is not ('(' or ')')).Select(c => c is '–' or '—' or '−' ? '-' : char.ToUpperInvariant(c)).ToArray());
        return FormatoTunel().IsMatch(limpio) ? limpio : null;
    }

    private static string? LeerEtiquetas(string? texto, string clase, string? codigo)
    {
        if (string.IsNullOrWhiteSpace(texto))
        {
            // La clase 1 lleva la de su división («1.4»); las demás, la de su clase.
            return clase == "1" && codigo is { Length: >= 3 } && codigo.StartsWith("1.", StringComparison.Ordinal) ? codigo[..3] : clase;
        }

        var modelos = texto.Replace(',', '.').ToUpperInvariant().Split(EntreEtiquetas, StringSplitOptions.RemoveEmptyEntries).Select(m => m.Trim('.')).Where(m => m.Length > 0).ToList();
        return modelos.Count is > 0 and <= 4 && modelos.TrueForAll(m => FormatoEtiqueta().IsMatch(m)) ? string.Join('+', modelos.Distinct(StringComparer.Ordinal)) : null;
    }

    private bool TieneDisposicion(string numero) => DisposicionesEspeciales?.Split(EntreDisposiciones, StringSplitOptions.RemoveEmptyEntries).Contains(numero) ?? false;

    private static string? Texto(string? v) => string.IsNullOrWhiteSpace(v) ? null : string.Join(' ', v.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));

    private static Resultado Fallo(string codigo, string mensaje) => Resultado.Fallo(Error.Validacion("peligrosa." + codigo, mensaje));

    [GeneratedRegex(@"^(?:N\.?[ºo°]\s*)?(?:UN|ONU)?[\s.:-]*(\d{1,4})$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex FormatoOnu();

    [GeneratedRegex(@"^(?:GE|G\.\s?E\.?|grupo(?:\s+de\s+embalaje)?)?\s*(III|II|I|[1-3])$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex FormatoGrupo();

    [GeneratedRegex(@"^\d(\.\d)?[A-Z]?$")]
    private static partial Regex FormatoEtiqueta();

    [GeneratedRegex(@"^(-|[A-E](\d{3,4}[A-E])?(/[A-E])?)$")]
    private static partial Regex FormatoTunel();

    [GeneratedRegex(@"^X?\d{2,4}$")]
    private static partial Regex FormatoPeligro();
}

/// <summary>Cuánta mercancía peligrosa hay en un artículo.</summary>
public static class CantidadAdr
{
    /// <summary>Litros o kilos por unidad base, si salen de su unidad (se cuenta en litros o en kilos) o de su peso neto. Null = hay que escribirlos.</summary>
    /// <param name="unidad">La unidad base en el maestro, que dice cuántos litros o kilos es.</param>
    public static decimal? PorUnidadBase(MedidaAdr medida, UnidadMedida? unidad, decimal? pesoNeto) => medida == MedidaAdr.Litros
        ? unidad is { Magnitud: MagnitudUnidad.Volumen } ? unidad.Equivalencia : null
        : unidad is { Magnitud: MagnitudUnidad.Peso } ? unidad.Equivalencia : pesoNeto;
}

/// <summary>
/// La exención por cantidad transportada (ADR 1.1.3.6): si los puntos de lo que lleva el vehículo no pasan de 1000, no hacen falta ni
/// el certificado ADR del conductor ni los paneles naranja.
/// </summary>
public static class ExencionAdr
{
    public const decimal PuntosMaximos = 1000m;

    // Los de categoría 1 que admiten 50 kilos en lugar de 20.
    private static readonly HashSet<string> Cincuenta = new(StringComparer.Ordinal) { "0081", "0082", "0084", "0241", "0331", "0332", "0482", "1005", "1017" };

    /// <summary>Puntos por kilo o litro. Null si con cualquier cantidad hay que cumplir todo el ADR (categoría 0).</summary>
    public static decimal? PuntosPorUnidad(int categoria, string? numeroOnu) => categoria switch
    {
        1 => numeroOnu is not null && Cincuenta.Contains(numeroOnu) ? 20m : 50m,
        2 => 3m,
        3 => 1m,
        4 => 0m,
        _ => null,
    };
}
