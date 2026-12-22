using AlxorCore.Nucleo.Dominio;

namespace AlxorCore.Catalogo.Dominio;

/// <summary>Quién hace un cambio.</summary>
public sealed record AutorCambio(Guid? UsuarioId, string? Nombre);

/// <summary>Cómo estaba una línea de precios de venta en un momento, para saber qué ha cambiado después.</summary>
public sealed record FotoPrecios(string Unidad, decimal PrecioPor, IReadOnlyList<DatosPrecioVenta> Precios)
{
    public static FotoPrecios Vacia { get; } = new("", 1m, []);

    public static FotoPrecios De(LineaPrecioVenta linea)
    {
        ArgumentNullException.ThrowIfNull(linea);
        return new FotoPrecios(linea.Unidad, linea.PrecioPor, linea.Precios.Select(p => p.Datos).ToList());
    }
}

/// <summary>
/// Un precio de venta puesto, cambiado o quitado: cómo era, cómo queda, quién lo hizo y con qué proceso. Solo se añaden: es el
/// histórico de la tarifa. Lo anterior a null = se puso; lo nuevo a null = se quitó.
/// </summary>
public sealed class CambioPrecioVenta : RaizAgregadoGrupo<Guid>
{
    public const int LongitudMaximaUsuario = 200;
    public const int LongitudMaximaDetalle = 200;

    private CambioPrecioVenta(Guid id)
        : base(id, Guid.Empty)
    {
    }

    private CambioPrecioVenta(LineaPrecioVenta linea, FotoPrecios antes, FotoPrecios ahora, DatosPrecioVenta? anterior, DatosPrecioVenta? nuevo, ProcesoPrecio proceso, AutorCambio autor, DateTimeOffset cuando, string? detalle)
        : base(Guid.NewGuid(), linea.GrupoId)
    {
        var clave = nuevo ?? anterior!;
        TarifaId = linea.TarifaId;
        ProductoId = linea.ProductoId;
        FamiliaId = linea.FamiliaId;
        Desde = clave.Desde;
        Hasta = clave.Hasta;
        CantidadDesde = clave.CantidadDesde;
        if (anterior is not null)
        {
            (PrecioAnterior, VariacionAnterior, DescuentoAnterior) = (anterior.Precio, anterior.Variacion, anterior.Descuento);
            (UnidadAnterior, PrecioPorAnterior) = (antes.Unidad, antes.PrecioPor);
        }

        if (nuevo is not null)
        {
            (PrecioNuevo, VariacionNueva, DescuentoNuevo) = (nuevo.Precio, nuevo.Variacion, nuevo.Descuento);
            (UnidadNueva, PrecioPorNuevo) = (ahora.Unidad, ahora.PrecioPor);
        }

        Proceso = proceso;
        Detalle = Recortar(detalle, LongitudMaximaDetalle);
        UsuarioId = autor.UsuarioId;
        Usuario = Recortar(autor.Nombre, LongitudMaximaUsuario);
        RegistradoEn = cuando;
    }

    public Guid TarifaId { get; private set; }

    public Guid? ProductoId { get; private set; }

    public Guid? FamiliaId { get; private set; }

    /// <summary>Primer día en que vale el precio. Null = desde siempre.</summary>
    public DateOnly? Desde { get; private set; }

    public DateOnly? Hasta { get; private set; }

    public decimal CantidadDesde { get; private set; }

    public decimal? PrecioAnterior { get; private set; }

    public decimal? VariacionAnterior { get; private set; }

    /// <summary>Null = no lo había.</summary>
    public decimal? DescuentoAnterior { get; private set; }

    public string? UnidadAnterior { get; private set; }

    public decimal? PrecioPorAnterior { get; private set; }

    public decimal? PrecioNuevo { get; private set; }

    public decimal? VariacionNueva { get; private set; }

    /// <summary>Null = se ha quitado.</summary>
    public decimal? DescuentoNuevo { get; private set; }

    public string? UnidadNueva { get; private set; }

    public decimal? PrecioPorNuevo { get; private set; }

    public ProcesoPrecio Proceso { get; private set; }

    /// <summary>Cómo se calculó o de qué fichero salió: «Coste con un margen del 30 %», «tarifa-2027.xlsx». Null = a mano.</summary>
    public string? Detalle { get; private set; }

    public Guid? UsuarioId { get; private set; }

    /// <summary>Nombre de quien lo hizo, tal como era entonces.</summary>
    public string? Usuario { get; private set; }

    public DateTimeOffset RegistradoEn { get; private set; }

    /// <summary>Lo que ha cambiado en una línea entre dos momentos: un registro por precio puesto, cambiado o quitado.</summary>
    public static IReadOnlyList<CambioPrecioVenta> Entre(LineaPrecioVenta linea, FotoPrecios antes, FotoPrecios ahora, ProcesoPrecio proceso, AutorCambio autor, DateTimeOffset cuando,
        string? detalle = null)
    {
        ArgumentNullException.ThrowIfNull(linea);
        ArgumentNullException.ThrowIfNull(antes);
        ArgumentNullException.ThrowIfNull(ahora);
        ArgumentNullException.ThrowIfNull(autor);
        var mismaUnidad = antes.Precios.Count == 0 || (antes.Unidad == ahora.Unidad && antes.PrecioPor == ahora.PrecioPor);
        var claves = antes.Precios.Concat(ahora.Precios).Select(p => (p.Desde, p.CantidadDesde)).Distinct();
        return claves
            .Select(c => (Anterior: Buscar(antes, c), Nuevo: Buscar(ahora, c)))
            .Where(c => c.Anterior != c.Nuevo || !mismaUnidad)
            .Select(c => new CambioPrecioVenta(linea, antes, ahora, c.Anterior, c.Nuevo, proceso, autor, cuando, detalle))
            .ToList();
    }

    private static string? Recortar(string? texto, int maximo) => texto is { Length: var n } && n > maximo ? texto[..maximo] : texto;

    private static DatosPrecioVenta? Buscar(FotoPrecios foto, (DateOnly? Desde, decimal CantidadDesde) clave) =>
        foto.Precios.FirstOrDefault(p => p.Desde == clave.Desde && p.CantidadDesde == clave.CantidadDesde);
}
