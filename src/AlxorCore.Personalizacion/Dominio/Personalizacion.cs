using System.Text;
using AlxorCore.Nucleo.Dominio;
using AlxorCore.Nucleo.Resultados;
using AlxorCore.Nucleo.Tiempo;

namespace AlxorCore.Personalizacion.Dominio;

/// <summary>Tipo de dato de un campo personalizado.</summary>
public enum TipoCampo
{
    /// <summary>Texto corto de una línea.</summary>
    Texto,

    /// <summary>Texto largo (varias líneas).</summary>
    TextoLargo,

    /// <summary>Número decimal.</summary>
    Numero,

    /// <summary>Fecha.</summary>
    Fecha,

    /// <summary>Sí / No.</summary>
    Booleano,

    /// <summary>Una opción de una lista cerrada.</summary>
    Lista,
}

/// <summary>Una entidad del ERP a la que se le pueden añadir campos personalizados.</summary>
public sealed record EntidadPersonalizable(string Clave, string Nombre);

/// <summary>
/// Catálogo de entidades que admiten campos personalizados. La idea: que un cliente pueda añadir
/// sus propios campos (p. ej. «nº de socio» en el cliente, «variedad» en el artículo) sin que haya
/// que tocar el código ni la base de datos. Añadir una entidad aquí la habilita en todo el mecanismo.
/// </summary>
public static class EntidadesPersonalizables
{
    public static readonly IReadOnlyList<EntidadPersonalizable> Todas =
    [
        new("cliente", "Clientes"),
        new("proveedor", "Proveedores"),
        new("sujeto", "Sujetos"),
        new("articulo", "Artículos"),
        new("familia", "Familias"),
        new("factura", "Facturas"),
        new("gasto", "Gastos"),
    ];

    public static bool EsValida(string? clave) =>
        !string.IsNullOrWhiteSpace(clave) && Todas.Any(e => string.Equals(e.Clave, clave, StringComparison.OrdinalIgnoreCase));

    public static string? Normalizar(string? clave)
    {
        var c = clave?.Trim().ToLowerInvariant();
        return EsValida(c) ? c : null;
    }
}

/// <summary>
/// <b>Definición</b> de un campo personalizado de una empresa sobre una entidad (p. ej. el campo
/// «nº de socio» de tipo texto en los clientes). La <see cref="Clave"/> es un identificador estable
/// (slug) único por empresa y entidad; la <see cref="Etiqueta"/> es lo que ve el usuario.
/// </summary>
public sealed class CampoPersonalizado : RaizAgregadoEmpresa<Guid>
{
    private CampoPersonalizado(Guid id)
        : base(id, Guid.Empty)
    {
        Entidad = null!;
        Clave = null!;
        Etiqueta = null!;
    }

    private CampoPersonalizado(Guid id, Guid empresaId, string entidad, string clave, string etiqueta,
        TipoCampo tipo, bool obligatorio, int orden, string? opciones, DateTimeOffset ahora)
        : base(id, empresaId)
    {
        Entidad = entidad;
        Clave = clave;
        Etiqueta = etiqueta;
        Tipo = tipo;
        Obligatorio = obligatorio;
        Orden = orden;
        Opciones = opciones;
        Activo = true;
        CreadoEn = ahora;
        ActualizadoEn = ahora;
    }

    /// <summary>Entidad a la que pertenece el campo (clave del catálogo, p. ej. «cliente»).</summary>
    public string Entidad { get; private set; }

    /// <summary>Identificador estable del campo dentro de la entidad (slug, p. ej. «num_socio»).</summary>
    public string Clave { get; private set; }

    /// <summary>Nombre visible del campo (p. ej. «Nº de socio»).</summary>
    public string Etiqueta { get; private set; }

    public TipoCampo Tipo { get; private set; }

    /// <summary>Si el usuario está obligado a rellenarlo.</summary>
    public bool Obligatorio { get; private set; }

    /// <summary>Orden de aparición (menor primero).</summary>
    public int Orden { get; private set; }

    /// <summary>Opciones de una lista (una por línea). Sólo para <see cref="TipoCampo.Lista"/>.</summary>
    public string? Opciones { get; private set; }

    /// <summary>Si el campo está activo (uno inactivo deja de pedirse pero conserva los valores guardados).</summary>
    public bool Activo { get; private set; }

    public DateTimeOffset CreadoEn { get; private set; }

    public DateTimeOffset ActualizadoEn { get; private set; }

    /// <summary>Opciones de la lista, ya separadas y limpias.</summary>
    public IReadOnlyList<string> ListaOpciones => SepararOpciones(Opciones);

    public static Resultado<CampoPersonalizado> Crear(Guid empresaId, string? entidad, string? clave, string? etiqueta,
        TipoCampo tipo, bool obligatorio, int orden, string? opciones, IReloj reloj)
    {
        ArgumentNullException.ThrowIfNull(reloj);

        var ent = EntidadesPersonalizables.Normalizar(entidad);
        if (ent is null)
        {
            return Resultado.Fallo<CampoPersonalizado>(Error.Validacion("campo.entidad_invalida", "La entidad no admite campos personalizados."));
        }

        var et = etiqueta?.Trim();
        if (string.IsNullOrWhiteSpace(et))
        {
            return Resultado.Fallo<CampoPersonalizado>(Error.Validacion("campo.etiqueta_requerida", "El campo necesita un nombre."));
        }

        var slug = string.IsNullOrWhiteSpace(clave) ? GenerarClave(et) : GenerarClave(clave);
        if (string.IsNullOrWhiteSpace(slug))
        {
            return Resultado.Fallo<CampoPersonalizado>(Error.Validacion("campo.clave_invalida", "No se pudo derivar un identificador del nombre; usa letras o números."));
        }

        var opcionesNormalizadas = NormalizarOpciones(tipo, opciones);
        if (tipo == TipoCampo.Lista && SepararOpciones(opcionesNormalizadas).Length == 0)
        {
            return Resultado.Fallo<CampoPersonalizado>(Error.Validacion("campo.lista_sin_opciones", "Una lista necesita al menos una opción."));
        }

        return Resultado.Ok(new CampoPersonalizado(Guid.NewGuid(), empresaId, ent, slug, et, tipo, obligatorio, orden, opcionesNormalizadas, reloj.AhoraUtc));
    }

    public Resultado Actualizar(string? etiqueta, TipoCampo tipo, bool obligatorio, int orden, string? opciones, bool activo, IReloj reloj)
    {
        ArgumentNullException.ThrowIfNull(reloj);

        var et = etiqueta?.Trim();
        if (string.IsNullOrWhiteSpace(et))
        {
            return Resultado.Fallo(Error.Validacion("campo.etiqueta_requerida", "El campo necesita un nombre."));
        }

        var opcionesNormalizadas = NormalizarOpciones(tipo, opciones);
        if (tipo == TipoCampo.Lista && SepararOpciones(opcionesNormalizadas).Length == 0)
        {
            return Resultado.Fallo(Error.Validacion("campo.lista_sin_opciones", "Una lista necesita al menos una opción."));
        }

        Etiqueta = et;
        Tipo = tipo;
        Obligatorio = obligatorio;
        Orden = orden;
        Opciones = opcionesNormalizadas;
        Activo = activo;
        ActualizadoEn = reloj.AhoraUtc;
        return Resultado.Ok();
    }

    private static string? NormalizarOpciones(TipoCampo tipo, string? opciones)
    {
        if (tipo != TipoCampo.Lista)
        {
            return null;
        }

        var lista = SepararOpciones(opciones);
        return lista.Length == 0 ? null : string.Join('\n', lista);
    }

    private static string[] SepararOpciones(string? opciones) =>
        string.IsNullOrWhiteSpace(opciones)
            ? Array.Empty<string>()
            : opciones.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

    /// <summary>Convierte un texto en un identificador estable: minúsculas, sin acentos, con guiones bajos.</summary>
    public static string GenerarClave(string texto)
    {
        var sb = new StringBuilder(texto.Length);
        foreach (var c in texto)
        {
            var b = PlegarAcento(c);
            if (b is (>= 'a' and <= 'z') or (>= '0' and <= '9'))
            {
                sb.Append(b);
            }
            else if (b is >= 'A' and <= 'Z')
            {
                sb.Append(char.ToLowerInvariant(b));
            }
            else if (b is ' ' or '-' or '_' or '.')
            {
                sb.Append('_');
            }
        }

        var slug = sb.ToString().Trim('_');
        while (slug.Contains("__", StringComparison.Ordinal))
        {
            slug = slug.Replace("__", "_", StringComparison.Ordinal);
        }

        return slug.Length > 50 ? slug[..50].Trim('_') : slug;
    }

    /// <summary>
    /// Devuelve la letra ASCII base de un carácter acentuado latino (á→a, ñ→n, ç→c…). El resto de
    /// caracteres se devuelven sin tocar. No usa normalización Unicode, que con
    /// <c>InvariantGlobalization</c> no quitaría los acentos.
    /// </summary>
    private static char PlegarAcento(char c) => c switch
    {
        'á' or 'à' or 'ä' or 'â' or 'ã' or 'å' => 'a',
        'é' or 'è' or 'ë' or 'ê' => 'e',
        'í' or 'ì' or 'ï' or 'î' => 'i',
        'ó' or 'ò' or 'ö' or 'ô' or 'õ' => 'o',
        'ú' or 'ù' or 'ü' or 'û' => 'u',
        'ñ' => 'n',
        'ç' => 'c',
        'Á' or 'À' or 'Ä' or 'Â' or 'Ã' or 'Å' => 'A',
        'É' or 'È' or 'Ë' or 'Ê' => 'E',
        'Í' or 'Ì' or 'Ï' or 'Î' => 'I',
        'Ó' or 'Ò' or 'Ö' or 'Ô' or 'Õ' => 'O',
        'Ú' or 'Ù' or 'Ü' or 'Û' => 'U',
        'Ñ' => 'N',
        'Ç' => 'C',
        _ => c,
    };
}

/// <summary>
/// <b>Valor</b> de un campo personalizado para una instancia concreta de una entidad (p. ej. el
/// «nº de socio» = «1234» del cliente X). Todo se guarda como texto; la interpretación según el tipo
/// la hace la capa de aplicación al leer y validar.
/// </summary>
public sealed class ValorCampoPersonalizado : RaizAgregadoEmpresa<Guid>
{
    private ValorCampoPersonalizado(Guid id)
        : base(id, Guid.Empty)
    {
    }

    private ValorCampoPersonalizado(Guid id, Guid empresaId, Guid campoId, Guid entidadId, string? valor, DateTimeOffset ahora)
        : base(id, empresaId)
    {
        CampoId = campoId;
        EntidadId = entidadId;
        Valor = valor;
        ActualizadoEn = ahora;
    }

    /// <summary>Definición del campo al que corresponde este valor.</summary>
    public Guid CampoId { get; private set; }

    /// <summary>Identificador de la instancia de la entidad (p. ej. el id del cliente).</summary>
    public Guid EntidadId { get; private set; }

    /// <summary>Valor en texto (null o vacío = sin valor).</summary>
    public string? Valor { get; private set; }

    public DateTimeOffset ActualizadoEn { get; private set; }

    public static ValorCampoPersonalizado Crear(Guid empresaId, Guid campoId, Guid entidadId, string? valor, IReloj reloj)
    {
        ArgumentNullException.ThrowIfNull(reloj);
        return new ValorCampoPersonalizado(Guid.NewGuid(), empresaId, campoId, entidadId, Limpiar(valor), reloj.AhoraUtc);
    }

    public void Establecer(string? valor, IReloj reloj)
    {
        ArgumentNullException.ThrowIfNull(reloj);
        Valor = Limpiar(valor);
        ActualizadoEn = reloj.AhoraUtc;
    }

    private static string? Limpiar(string? valor)
    {
        var v = valor?.Trim();
        return string.IsNullOrEmpty(v) ? null : v;
    }
}
