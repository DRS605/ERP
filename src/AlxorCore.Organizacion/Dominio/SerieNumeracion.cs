using AlxorCore.Nucleo.Aplicacion;
using AlxorCore.Nucleo.Dominio;
using AlxorCore.Nucleo.Resultados;
using AlxorCore.Nucleo.Tiempo;
using AlxorCore.Organizacion.Dominio.Eventos;

namespace AlxorCore.Organizacion.Dominio;

/// <summary>Por qué número empieza una serie un año.</summary>
public sealed record InicioSerie(int Ejercicio, long PrimerNumero);

/// <summary>
/// Serie con la que se numeran los documentos de un tipo. Cada una lleva su cuenta de cada año, y el número lo da el módulo del documento al guardarlo, mirando
/// el último que hay: aquí solo se dice cómo se cuenta.
/// </summary>
public sealed class SerieNumeracion : RaizAgregadoEmpresa<Guid>
{
    public const int LongitudMaximaPrefijo = 10;
    public const int LongitudMaximaNombre = 80;
    public const int EjercicioMinimo = 2000;
    public const int EjercicioMaximo = 2100;
    public const long NumeroMaximo = 9_999_999;

    private SerieNumeracion(Guid id)
        : base(id, Guid.Empty)
    {
        Prefijo = null!;
        Nombre = null!;
    }

    private SerieNumeracion(Guid id, Guid empresaId, TipoDocumento tipoDocumento, string prefijo, string nombre, DateTimeOffset ahora)
        : base(id, empresaId)
    {
        TipoDocumento = tipoDocumento;
        Prefijo = prefijo;
        Nombre = nombre;
        ReiniciaCadaAnio = true;
        SeElige = true;
        Activa = true;
        CreadoEn = ahora;
    }

    public TipoDocumento TipoDocumento { get; private set; }

    /// <summary>Lo que va delante del año en el número: «FA» en FA2026/000012. Vacío en los pedidos y albaranes que solo llevan el número.</summary>
    public string Prefijo { get; private set; }

    /// <summary>Para qué es: «Facturas de la tienda».</summary>
    public string Nombre { get; private set; }

    /// <summary>Si cada año vuelve al 1. Si no, sigue por donde acabó el anterior.</summary>
    public bool ReiniciaCadaAnio { get; private set; }

    /// <summary>Si se puede elegir al hacer un documento. Si no, solo la llevan los de quien la tiene asignada.</summary>
    public bool SeElige { get; private set; }

    public bool Activa { get; private set; }

    public DateTimeOffset CreadoEn { get; private set; }

    /// <summary>Los años que no empiezan por donde les tocaría.</summary>
    public IReadOnlyList<InicioSerie> Inicios { get; private set; } = [];

    public static Resultado<SerieNumeracion> Crear(Guid empresaId, TipoDocumento tipoDocumento, string? prefijo, string? nombre, IReloj reloj)
    {
        ArgumentNullException.ThrowIfNull(reloj);
        if (!Enum.IsDefined(tipoDocumento))
        {
            return Resultado.Fallo<SerieNumeracion>(Error.Validacion("serie.tipo_no_valido", "Indica el tipo de documento de la serie."));
        }

        var limpio = Limpiar(prefijo);
        if (PrefijoNoValido(tipoDocumento, limpio) is { } no)
        {
            return Resultado.Fallo<SerieNumeracion>(no);
        }

        var serie = new SerieNumeracion(Guid.NewGuid(), empresaId, tipoDocumento, limpio, string.Empty, reloj.AhoraUtc);
        if (serie.CambiarNombre(nombre) is { EsFallo: true } sinNombre)
        {
            return Resultado.Fallo<SerieNumeracion>(sinNombre.Error);
        }

        serie.RegistrarEvento(new SerieCreada(serie.Id, empresaId, limpio, tipoDocumento, reloj.AhoraUtc));
        return Resultado.Ok(serie);
    }

    /// <summary>Las que tiene una empresa desde el primer día, una por cada documento.</summary>
    public static IReadOnlyList<SerieNumeracion> PorDefecto(Guid empresaId, IReloj reloj) =>
        DocumentosDeSerie.Todos.Select(d => Crear(empresaId, d.Tipo, d.Prefijo, d.NombreSerie, reloj).Valor).ToList();

    public static string Limpiar(string? prefijo) => (prefijo ?? string.Empty).Trim().ToUpperInvariant();

    /// <summary>Vacío = el de sus documentos.</summary>
    public Resultado CambiarNombre(string? nombre)
    {
        var limpio = string.IsNullOrWhiteSpace(nombre) ? DocumentosDeSerie.De(TipoDocumento).NombreSerie : nombre.Trim();
        if (limpio.Length > LongitudMaximaNombre)
        {
            return Resultado.Fallo(Error.Validacion("serie.nombre_largo", $"El nombre de la serie no puede pasar de {LongitudMaximaNombre} caracteres."));
        }

        Nombre = limpio;
        return Resultado.Ok();
    }

    /// <summary>Le cambia el prefijo o los documentos. Solo mientras no haya numerado nada: después sus números dejarían de ser suyos.</summary>
    public Resultado CambiarPrefijo(TipoDocumento tipoDocumento, string? prefijo)
    {
        var limpio = Limpiar(prefijo);
        if (PrefijoNoValido(tipoDocumento, limpio) is { } no)
        {
            return Resultado.Fallo(no);
        }

        (TipoDocumento, Prefijo) = (tipoDocumento, limpio);
        return Resultado.Ok();
    }

    public void Configurar(bool reiniciaCadaAnio, bool seElige, bool activa) => (ReiniciaCadaAnio, SeElige, Activa) = (reiniciaCadaAnio, seElige, activa);

    /// <summary>Por qué número empieza cada año. Los que no se dicen empiezan por donde les toca.</summary>
    /// <param name="primeros">El primer número que ya lleva un documento, de los años que tienen alguno: no puede empezar después.</param>
    public Resultado EstablecerInicios(IReadOnlyList<InicioSerie> inicios, IReadOnlyDictionary<int, long> primeros)
    {
        ArgumentNullException.ThrowIfNull(inicios);
        ArgumentNullException.ThrowIfNull(primeros);
        if (inicios.Any(i => i.Ejercicio is < EjercicioMinimo or > EjercicioMaximo) || inicios.Select(i => i.Ejercicio).Distinct().Count() != inicios.Count)
        {
            return Resultado.Fallo(Error.Validacion("serie.ejercicio_invalido", "Indica una sola vez el número inicial de cada año, con el año completo."));
        }

        if (inicios.Any(i => i.PrimerNumero is < 1 or > NumeroMaximo))
        {
            return Resultado.Fallo(Error.Validacion("serie.primer_numero", "El primer número va del 1 al 9.999.999."));
        }

        if (inicios.FirstOrDefault(i => primeros.TryGetValue(i.Ejercicio, out var primero) && i.PrimerNumero > primero) is { } tarde)
        {
            return Resultado.Fallo(Error.Conflicto("serie.ya_empezada",
                $"La serie ya tiene el {Numero(tarde.Ejercicio, primeros[tarde.Ejercicio])}: ese año no puede empezar por un número mayor."));
        }

        Inicios = inicios.OrderBy(i => i.Ejercicio).ToList();
        return Resultado.Ok();
    }

    /// <summary>Cómo numera los documentos de ese año.</summary>
    public NumeracionSerie Numeracion(int ejercicio) => new(Prefijo, ejercicio, ReiniciaCadaAnio, Inicios.FirstOrDefault(i => i.Ejercicio == ejercicio)?.PrimerNumero);

    /// <summary>Cómo se lee un número suyo.</summary>
    public string Numero(int ejercicio, long numero) => DocumentosDeSerie.De(TipoDocumento).Numero(Prefijo, ejercicio, numero);

    private static Error? PrefijoNoValido(TipoDocumento tipo, string prefijo)
    {
        if (prefijo.Length == 0)
        {
            return DocumentosDeSerie.De(tipo).PuedeIrSinPrefijo ? null : Error.Validacion("serie.prefijo_vacio", "El prefijo de la serie es obligatorio.");
        }

        if (prefijo.Length > LongitudMaximaPrefijo)
        {
            return Error.Validacion("serie.prefijo_largo", $"El prefijo de la serie no puede pasar de {LongitudMaximaPrefijo} caracteres.");
        }

        // Va en el número de la factura, que también se manda a Hacienda: nada que no se lea igual en todas partes.
        return prefijo.All(c => char.IsAsciiLetterUpper(c) || char.IsAsciiDigit(c) || c is '-' or '.' or '_') ? null
            : Error.Validacion("serie.prefijo_no_valido", "El prefijo admite letras sin acento, números, guiones y puntos, sin espacios.");
    }
}
