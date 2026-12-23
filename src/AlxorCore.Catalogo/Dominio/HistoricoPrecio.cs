using AlxorCore.Nucleo.Dominio;

namespace AlxorCore.Catalogo.Dominio;

/// <summary>
/// Registro histórico de los precios (compra y venta) de un producto en un instante dado. Se añade
/// una fila al crear el producto y cada vez que cambia alguno de sus precios, de modo que se puede
/// consultar la evolución de precios a lo largo del tiempo. Es inmutable: solo se añaden filas.
/// </summary>
public sealed class HistoricoPrecio : RaizAgregadoGrupo<Guid>
{
    private HistoricoPrecio(Guid id)
        : base(id, Guid.Empty)
    {
    }

    private HistoricoPrecio(Guid id, Guid grupoId, Guid productoId, decimal precioVenta, decimal precioCompra, DateTimeOffset registradoEn)
        : base(id, grupoId)
    {
        ProductoId = productoId;
        PrecioVenta = precioVenta;
        PrecioCompra = precioCompra;
        RegistradoEn = registradoEn;
    }

    public Guid ProductoId { get; private set; }

    public decimal PrecioVenta { get; private set; }

    public decimal PrecioCompra { get; private set; }

    public DateTimeOffset RegistradoEn { get; private set; }

    public Guid? UsuarioId { get; private set; }

    /// <summary>Nombre de quien lo cambió, tal como era entonces. Null = un proceso automático.</summary>
    public string? Usuario { get; private set; }

    /// <summary>Cómo se cambió.</summary>
    public ProcesoPrecio Proceso { get; private set; } = ProcesoPrecio.Manual;

    /// <summary>De dónde salió: el albarán, el fichero, cómo se calculó. Null = se escribió en la ficha.</summary>
    public string? Detalle { get; private set; }

    public static HistoricoPrecio Registrar(Guid grupoId, Guid productoId, decimal precioVenta, decimal precioCompra, DateTimeOffset registradoEn) =>
        new(Guid.NewGuid(), grupoId, productoId, precioVenta, precioCompra, registradoEn);

    /// <summary>Los precios que tiene ahora un artículo y con qué proceso se le han puesto.</summary>
    public static HistoricoPrecio De(Producto producto, DateTimeOffset registradoEn, ProcesoPrecio proceso = ProcesoPrecio.Manual, string? detalle = null)
    {
        ArgumentNullException.ThrowIfNull(producto);
        var h = Registrar(producto.GrupoId, producto.Id, producto.PrecioUnitario, producto.PrecioCompra, registradoEn);
        h.Proceso = proceso;
        h.Detalle = detalle is { Length: > CambioPrecioVenta.LongitudMaximaDetalle } largo ? largo[..CambioPrecioVenta.LongitudMaximaDetalle] : detalle;
        return h;
    }

    /// <summary>Apunta quién hizo el cambio.</summary>
    public void Firmar(AutorCambio autor)
    {
        ArgumentNullException.ThrowIfNull(autor);
        UsuarioId = autor.UsuarioId;
        Usuario = autor.Nombre is { Length: > CambioPrecioVenta.LongitudMaximaUsuario } largo ? largo[..CambioPrecioVenta.LongitudMaximaUsuario] : autor.Nombre;
    }
}
