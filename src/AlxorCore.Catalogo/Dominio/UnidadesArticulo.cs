namespace AlxorCore.Catalogo.Dominio;

/// <summary>
/// Otra unidad en la que se maneja un artículo, además de la base: qué contiene (12 ud, 8 cajas, 5 capas), a cuántas
/// unidades base equivale y cuánto pesa el envase vacío.
/// </summary>
public sealed class UnidadArticulo
{
    private UnidadArticulo() => Unidad = null!;

    internal UnidadArticulo(Guid grupoId, string unidad)
    {
        Id = Guid.NewGuid();
        GrupoId = grupoId;
        Unidad = unidad;
    }

    public Guid Id { get; private set; }

    /// <summary>Grupo del artículo (aísla la tabla por RLS).</summary>
    public Guid GrupoId { get; private set; }

    /// <summary>Código de la unidad en el maestro (<see cref="UnidadMedida"/>).</summary>
    public string Unidad { get; private set; }

    /// <summary>Cuántas <see cref="EnUnidad"/> contiene una de esta unidad.</summary>
    public decimal Cantidad { get; private set; }

    /// <summary>Unidad en la que se expresa <see cref="Cantidad"/>: otra del mismo artículo (palé de 40 cajas) o null, la base.</summary>
    public string? EnUnidad { get; private set; }

    /// <summary>Unidades base que contiene una de esta unidad. Se calcula siguiendo la cadena.</summary>
    public decimal Factor { get; private set; }

    /// <summary>Peso del envase vacío, en kg (la caja de cartón, la tarima). Null = no se sabe.</summary>
    public decimal? Tara { get; private set; }

    /// <summary>Lo que ocupa por fuera, en dm³ (litros). Null = lo que ocupa su contenido.</summary>
    public decimal? Volumen { get; private set; }

    internal void Fijar(decimal cantidad, string? enUnidad, decimal factor, decimal? tara, decimal? volumen)
    {
        Cantidad = cantidad;
        EnUnidad = enUnidad;
        Factor = factor;
        Tara = tara;
        Volumen = volumen;
    }

    internal void Renombrar(string unidad) => Unidad = unidad;

    internal void RenombrarContenido(string? enUnidad) => EnUnidad = enUnidad;
}

/// <summary>Una unidad del artículo tal como se indica en la ficha.</summary>
public sealed record DatosUnidadArticulo(string? Unidad, decimal Cantidad, string? EnUnidad = null, decimal? Tara = null, decimal? Volumen = null);

/// <summary>Un código de barras del artículo tal como se indica en la ficha. Sin tipo, se reconoce por sus cifras.</summary>
public sealed record DatosCodigoBarras(string? Codigo, string? Unidad = null, bool Principal = false, TipoCodigoBarras? Tipo = null);
