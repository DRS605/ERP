using AlxorCore.Nucleo.Resultados;

namespace AlxorCore.Nucleo.Comun;

/// <summary>Modelo trimestral en el que se ingresan las retenciones de una clave.</summary>
public enum ModeloRetencion
{
    /// <summary>Modelo 111 (resumen anual 190): rendimientos del trabajo y de actividades económicas.</summary>
    Modelo111 = 111,

    /// <summary>Modelo 115 (resumen anual 180): arrendamiento de inmuebles urbanos.</summary>
    Modelo115 = 115,
}

/// <summary>
/// Clave de retención de IRPF de un perceptor: decide en qué modelo se ingresa la retención (111 o 115)
/// y con qué clave y subclave se declara en el resumen anual (190). Va en la ficha del proveedor y se
/// copia en cada gasto con retención, donde se puede cambiar.
/// <list type="bullet">
/// <item><b>G</b>: actividades profesionales. 01 general (15 %, 7 % los primeros años), 02 recaudadores
/// municipales, mediadores de seguros con auxiliares y delegados de Loterías (7 %), 03 tipo del
/// segundo párrafo del art. 101.5.a) LIRPF.</item>
/// <item><b>H</b>: actividades agrícolas, ganaderas y forestales y empresariales en estimación objetiva,
/// con las subclaves del diseño de registro del 190 de la AEAT: 01 agrícolas o ganaderas en general (2 %),
/// 02 engorde de porcino y avicultura (1 %), 03 forestales (2 %), 04 actividades empresariales en
/// estimación objetiva (1 %, art. 95.6.2.º RIRPF).</item>
/// <item><b>ARR</b>: arrendamiento de inmueble urbano (19 %). Va al 115 y al 180, no al 111 ni al 190.</item>
/// </list>
/// </summary>
public sealed class ClaveRetencion
{
    public static readonly ClaveRetencion ProfesionalGeneral = new("G01", "G", "01", ModeloRetencion.Modelo111, "Actividad profesional: tipo general");
    public static readonly ClaveRetencion ProfesionalEspecial = new("G02", "G", "02", ModeloRetencion.Modelo111, "Actividad profesional: recaudadores, mediadores de seguros, delegados de Loterías");
    public static readonly ClaveRetencion ProfesionalSegundoParrafo = new("G03", "G", "03", ModeloRetencion.Modelo111, "Actividad profesional: art. 101.5.a) LIRPF, segundo párrafo");
    public static readonly ClaveRetencion AgricolaGanadera = new("H01", "H", "01", ModeloRetencion.Modelo111, "Actividad agrícola o ganadera (2 %)");
    public static readonly ClaveRetencion PorcinoAvicultura = new("H02", "H", "02", ModeloRetencion.Modelo111, "Engorde de porcino y avicultura (1 %)");
    public static readonly ClaveRetencion Forestal = new("H03", "H", "03", ModeloRetencion.Modelo111, "Actividad forestal (2 %)");
    public static readonly ClaveRetencion EstimacionObjetiva = new("H04", "H", "04", ModeloRetencion.Modelo111, "Actividad empresarial en estimación objetiva (1 %)");
    public static readonly ClaveRetencion Arrendamiento = new("ARR", "ARR", string.Empty, ModeloRetencion.Modelo115, "Arrendamiento de inmueble urbano (modelo 115)");

    /// <summary>Clave que se aplica cuando el proveedor no tiene una indicada.</summary>
    public static ClaveRetencion PorDefecto => ProfesionalGeneral;

    private static readonly ClaveRetencion[] Catalogo =
    [
        ProfesionalGeneral, ProfesionalEspecial, ProfesionalSegundoParrafo,
        AgricolaGanadera, PorcinoAvicultura, Forestal, EstimacionObjetiva, Arrendamiento,
    ];

    private static readonly Dictionary<string, ClaveRetencion> PorCodigo =
        Catalogo.ToDictionary(c => c.Codigo, StringComparer.OrdinalIgnoreCase);

    private ClaveRetencion(string codigo, string clave, string subclave, ModeloRetencion modelo, string nombre)
    {
        Codigo = codigo;
        Clave = clave;
        Subclave = subclave;
        Modelo = modelo;
        Nombre = nombre;
    }

    /// <summary>Código estable: la clave y la subclave del 190 (p. ej. <c>H01</c>).</summary>
    public string Codigo { get; }

    /// <summary>Clave de percepción del modelo 190 (G, H) o <c>ARR</c>.</summary>
    public string Clave { get; }

    /// <summary>Subclave del modelo 190 (dos dígitos); vacía para el arrendamiento.</summary>
    public string Subclave { get; }

    public ModeloRetencion Modelo { get; }

    public string Nombre { get; }

    /// <summary>Todas las claves, en el orden en que se ofrecen.</summary>
    public static IReadOnlyList<ClaveRetencion> Todas => Catalogo;

    /// <summary>Busca una clave por su código (sin distinguir mayúsculas).</summary>
    public static Resultado<ClaveRetencion> PorCodigoClave(string? codigo)
    {
        if (!string.IsNullOrWhiteSpace(codigo) && PorCodigo.TryGetValue(codigo.Trim(), out var clave))
        {
            return Resultado.Ok(clave);
        }

        var validas = string.Join(", ", Catalogo.Select(c => c.Codigo));
        return Resultado.Fallo<ClaveRetencion>(Error.Validacion(
            "retencion.clave_invalida", $"La clave de retención «{codigo}» no existe. Válidas: {validas}."));
    }

    /// <summary>
    /// Normaliza un código opcional: vacío devuelve null y uno desconocido, un error. Sirve para guardar
    /// la clave en mayúsculas sin aceptar valores inventados.
    /// </summary>
    public static Resultado<string?> Normalizar(string? codigo)
    {
        if (string.IsNullOrWhiteSpace(codigo))
        {
            return Resultado.Ok<string?>(null);
        }

        var clave = PorCodigoClave(codigo);
        return clave.EsFallo ? Resultado.Fallo<string?>(clave.Error) : Resultado.Ok<string?>(clave.Valor.Codigo);
    }

    /// <summary>La clave de un código guardado; la de por defecto si está vacío o ya no existe.</summary>
    public static ClaveRetencion DeCodigoOPorDefecto(string? codigo) =>
        !string.IsNullOrWhiteSpace(codigo) && PorCodigo.TryGetValue(codigo.Trim(), out var clave) ? clave : PorDefecto;
}
