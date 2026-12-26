using AlxorCore.Compras.Dominio;
using AlxorCore.Nucleo.Aplicacion;
using AlxorCore.Nucleo.Comun;
using AlxorCore.Nucleo.Resultados;

namespace AlxorCore.Compras.Aplicacion;

/// <summary>Una línea de una devolución a proveedor.</summary>
/// <param name="SinPrecio">Se recibió sin precio y el proveedor aún no lo ha dicho.</param>
public sealed record LineaDevolucionCompraDto(Guid Id, int Orden, Guid? ProductoId, string? ReferenciaProveedor, string Descripcion, decimal Cantidad, string? Unidad, decimal FactorUnidad, decimal PrecioUnitario,
    decimal Descuento, decimal Descuento2, decimal Importe, string? CodigoIva, bool SinPrecio, IReadOnlyList<LoteDevuelto> Lotes)
{
    /// <summary>Si no es la de la devolución entera.</summary>
    public CausaDevolucionCompra? Causa { get; init; }

    public Guid? AlbaranId { get; init; }

    public Guid? LineaAlbaranId { get; init; }

    public string? AlbaranNumero { get; init; }

    public DateOnly? AlbaranFecha { get; init; }

    public string? AlbaranReferencia { get; init; }

    public Guid? AlmacenId { get; init; }

    public string? AlmacenNombre { get; init; }

    /// <summary>Lo que el proveedor no había facturado.</summary>
    public decimal CantidadDescontada { get; init; }

    public decimal CantidadAbonada { get; init; }

    public decimal CantidadRepuesta { get; init; }

    /// <summary>Lo que falta por abonar o por reponer.</summary>
    public decimal PorCompensar { get; init; }

    internal static LineaDevolucionCompraDto De(LineaDevolucionCompra l, bool pendiente) => new(l.Id, l.Orden, l.ProductoId, l.ReferenciaProveedor, l.Descripcion, l.Cantidad, l.Unidad, l.FactorUnidad, l.PrecioUnitario,
        l.Descuento, l.Descuento2, l.Importe, l.CodigoIva, l.SinValorar, l.Lotes)
    {
        Causa = l.Causa, AlbaranId = l.AlbaranId, LineaAlbaranId = l.LineaAlbaranId, AlbaranNumero = l.AlbaranNumero, AlbaranFecha = l.AlbaranFecha, AlbaranReferencia = l.AlbaranReferencia, AlmacenId = l.AlmacenId,
        AlmacenNombre = l.AlmacenNombre, CantidadDescontada = l.CantidadDescontada, CantidadAbonada = l.CantidadAbonada, CantidadRepuesta = l.CantidadRepuesta, PorCompensar = pendiente ? l.PorCompensar : 0m,
    };
}

/// <summary>Un documento que tiene que ver con una devolución: el albarán con el que se recibió, la rectificativa que la abona o el albarán que la repone.</summary>
/// <param name="Estado">Solo al leer una devolución.</param>
public sealed record DocumentoDeDevolucion(Guid Id, string NumeroCompleto, string? Estado = null, string? Referencia = null, DateOnly? Fecha = null);

/// <summary>Una devolución a un proveedor.</summary>
/// <param name="Cambio">Las unidades de su moneda que se dan por un euro.</param>
/// <param name="Total">Sin IVA y en su moneda, igual que lo que falta por compensar.</param>
public sealed record DevolucionCompraDto(Guid Id, string NumeroCompleto, DateOnly Fecha, Guid? ProveedorId, string ProveedorTexto, EstadoDevolucionCompra Estado, CompensacionDevolucion Compensacion, CausaDevolucionCompra Causa,
    string Divisa, decimal Cambio, decimal Total, decimal PorCompensar, IReadOnlyList<LineaDevolucionCompraDto> Lineas)
{
    public string Serie { get; init; } = DevolucionCompra.SeriePorDefecto;

    public int Ejercicio { get; init; }

    public string? ProveedorNif { get; init; }

    public string? ProveedorDomicilio { get; init; }

    /// <summary>El idioma en el que el proveedor recibe sus documentos. Null = en español. Solo al consultar una.</summary>
    public string? Idioma { get; init; }

    public DateOnly? FechaSalida { get; init; }

    public string? Explicacion { get; init; }

    /// <summary>El número con el que el proveedor la autoriza (RMA).</summary>
    public string? Autorizacion { get; init; }

    public string? Referencia { get; init; }

    public DeMaestro Almacen { get; init; } = DeMaestro.Ninguno;

    public DeMaestro Transportista { get; init; } = DeMaestro.Ninguno;

    public PortesCompra Portes { get; init; }

    public string? Matricula { get; init; }

    public int? Bultos { get; init; }

    public decimal? PesoKg { get; init; }

    public string? Observaciones { get; init; }

    public string? NotasInternas { get; init; }

    /// <summary>Por qué se anuló o se cerró sin compensación.</summary>
    public string? MotivoCierre { get; init; }

    public DateTimeOffset? CerradaEn { get; init; }

    public DateTimeOffset CreadoEn { get; init; }

    /// <summary>Los albaranes con los que se recibió.</summary>
    public IReadOnlyList<DocumentoDeDevolucion> Albaranes { get; init; } = [];

    /// <summary>Las facturas rectificativas que la abonan.</summary>
    public IReadOnlyList<DocumentoDeDevolucion> Abonos { get; init; } = [];

    /// <summary>Los albaranes que la reponen.</summary>
    public IReadOnlyList<DocumentoDeDevolucion> Reposiciones { get; init; } = [];

    public static DevolucionCompraDto De(DevolucionCompra d)
    {
        ArgumentNullException.ThrowIfNull(d);
        return new(d.Id, d.NumeroCompleto, d.Fecha, d.ProveedorId, d.ProveedorTexto, d.Estado, d.Compensacion, d.Causa, d.Divisa, d.Moneda.PorEuro, d.Total, d.PorCompensar,
            d.Lineas.Select(l => LineaDevolucionCompraDto.De(l, d.Pendiente)).ToList())
        {
            Serie = d.Serie, Ejercicio = d.Ejercicio, ProveedorNif = d.ProveedorNif, ProveedorDomicilio = d.ProveedorDomicilio, FechaSalida = d.FechaSalida, Explicacion = d.Explicacion, Autorizacion = d.Autorizacion,
            Referencia = d.Referencia, Almacen = new(d.AlmacenId, d.AlmacenNombre), Transportista = new(d.TransportistaId, d.TransportistaNombre), Portes = d.Portes, Matricula = d.Matricula, Bultos = d.Bultos, PesoKg = d.PesoKg,
            Observaciones = d.Observaciones, NotasInternas = d.NotasInternas, MotivoCierre = d.MotivoCierre, CerradaEn = d.CerradaEn, CreadoEn = d.CreadoEn,
            Albaranes = d.Lineas.Where(l => l.AlbaranId is not null).DistinctBy(l => l.AlbaranId).Select(l => new DocumentoDeDevolucion(l.AlbaranId!.Value, l.AlbaranNumero!, null, l.AlbaranReferencia, l.AlbaranFecha)).ToList(),
            Abonos = d.Abonos.DistinctBy(a => a.FacturaId).Select(a => new DocumentoDeDevolucion(a.FacturaId, a.FacturaNumero)).ToList(),
            Reposiciones = d.Reposiciones.DistinctBy(r => r.AlbaranId).Select(r => new DocumentoDeDevolucion(r.AlbaranId, r.AlbaranNumero)).ToList(),
        };
    }
}

/// <summary>Una devolución a proveedor en la lista. Los importes, en euros y sin IVA.</summary>
public sealed record DevolucionCompraResumen(Guid Id, string NumeroCompleto, DateOnly Fecha, DateOnly? FechaSalida, Guid? ProveedorId, string ProveedorTexto, EstadoDevolucionCompra Estado, CompensacionDevolucion Compensacion,
    CausaDevolucionCompra Causa, string? Autorizacion, string? Referencia, decimal Total, decimal PorCompensar, string Articulos, IReadOnlyList<DocumentoDeDevolucion> Albaranes, IReadOnlyList<DocumentoDeDevolucion> Abonos)
{
    /// <summary>La moneda y el total del documento, si no es en euros.</summary>
    public string Divisa { get; init; } = DivisasConocidas.Euro;

    public decimal TotalDivisa { get; init; }

    public static DevolucionCompraResumen De(DevolucionCompra d)
    {
        var dto = DevolucionCompraDto.De(d);
        return new(d.Id, d.NumeroCompleto, d.Fecha, d.FechaSalida, d.ProveedorId, d.ProveedorTexto, d.Estado, d.Compensacion, d.Causa, d.Autorizacion, d.Referencia, d.Moneda.AEuros(d.Total), d.Moneda.AEuros(d.PorCompensar),
            string.Join(", ", d.Lineas.Select(l => l.Descripcion).Distinct(StringComparer.Ordinal)), dto.Albaranes, dto.Abonos)
        {
            Divisa = d.Divisa, TotalDivisa = d.Total,
        };
    }
}

/// <param name="HayMas">Hay más de las que se devuelven: conviene acotar la búsqueda.</param>
public sealed record ListaDevolucionesCompra(IReadOnlyList<DevolucionCompraResumen> Devoluciones, bool HayMas);

/// <param name="Texto">En su número, el proveedor, la autorización, la referencia, los artículos, los lotes o el número de sus albaranes.</param>
/// <param name="Pendientes">Solo las que están sin acabar: por salir, por abonar o por reponer.</param>
public sealed record FiltroDevolucionesCompra(DateOnly? Desde = null, DateOnly? Hasta = null, Guid? ProveedorId = null, EstadoDevolucionCompra? Estado = null, string? Texto = null, bool Pendientes = false)
{
    public const int Maximo = 1000;
}

/// <summary>Un lote de lo que se puede devolver, en unidades del stock.</summary>
/// <param name="Existencias">Lo que hay de él en el almacén en el que entró.</param>
public sealed record LotePorDevolver(string Codigo, decimal Devolvible, decimal Existencias, DateOnly? Caducidad);

/// <summary>Una línea de un albarán de la que se puede devolver mercancía. Las cantidades, en la unidad de la línea salvo donde se dice otra cosa.</summary>
/// <param name="Devuelta">Lo que ya está en otras devoluciones, hayan salido o no.</param>
public sealed record LineaPorDevolver(Guid LineaAlbaranId, Guid? ProductoId, string? ReferenciaProveedor, string Descripcion, string? Unidad, decimal FactorUnidad, decimal Recibida, decimal Facturada, decimal Devuelta,
    decimal Devolvible, decimal PrecioUnitario, decimal Descuento, decimal Descuento2, bool SinPrecio, string? CodigoIva, IReadOnlyList<LotePorDevolver> Lotes)
{
    /// <summary>Lo que queda en el almacén en el que entró, en unidades del stock. Null = no se lleva su stock.</summary>
    public decimal? Existencias { get; init; }

    public string? UnidadStock { get; init; }
}

/// <summary>Un albarán con mercancía que se puede devolver.</summary>
public sealed record AlbaranPorDevolver(Guid Id, string NumeroCompleto, DateOnly Fecha, string? Referencia, Guid? ProveedorId, string ProveedorTexto, string Divisa, IReadOnlyList<LineaPorDevolver> Lineas);

/// <summary>De dónde se devuelve.</summary>
/// <param name="FacturaId">Los albaranes que factura esa factura de compra.</param>
/// <param name="Texto">En el número del albarán, el del proveedor, los artículos o los lotes.</param>
/// <param name="DevolucionId">La que se está cambiando: lo suyo no cuenta como devuelto.</param>
public sealed record FiltroPorDevolver(Guid? ProveedorId = null, IReadOnlyCollection<Guid>? AlbaranIds = null, Guid? FacturaId = null, string? Texto = null, Guid? DevolucionId = null)
{
    public const int Maximo = 50;
}

/// <param name="Cantidad">En unidades del stock. Null = la de la línea entera, si solo sale un lote.</param>
public sealed record LoteDevueltoComando(string Codigo, decimal? Cantidad = null);

/// <summary>Una línea que se devuelve: de un albarán, si dice de cuál de sus líneas, o de un artículo del que no hay albarán.</summary>
/// <param name="ProductoId">Solo sin albarán.</param>
/// <param name="PrecioUnitario">Solo sin albarán. Null = el del proveedor.</param>
public sealed record LineaDevolucionCompraComando(decimal Cantidad, Guid? LineaAlbaranId = null, Guid? ProductoId = null, decimal? PrecioUnitario = null)
{
    /// <summary>Con qué lotes o números de serie sale. Null = los que quedan de la línea, si no hay duda.</summary>
    public IReadOnlyList<LoteDevueltoComando>? Lotes { get; init; }

    /// <summary>Del que sale. Null = el de la devolución o aquel en el que entró.</summary>
    public Guid? AlmacenId { get; init; }

    /// <summary>Si no es la de la devolución entera.</summary>
    public CausaDevolucionCompra? Causa { get; init; }
}

/// <summary>Una devolución a proveedor, entera: como ha de quedar.</summary>
/// <param name="Lineas">Null = las que tenía. Cuando ha salido del almacén no se pueden cambiar.</param>
/// <param name="ProveedorId">Solo si ninguna línea viene de un albarán.</param>
public sealed record DevolucionCompraComando(IReadOnlyList<LineaDevolucionCompraComando>? Lineas = null, Guid? ProveedorId = null, DateOnly? Fecha = null, CausaDevolucionCompra Causa = CausaDevolucionCompra.Defectuosa,
    CompensacionDevolucion Compensacion = CompensacionDevolucion.Abono)
{
    public string? Explicacion { get; init; }

    public string? Autorizacion { get; init; }

    public string? Referencia { get; init; }

    public Guid? AlmacenId { get; init; }

    public Guid? TransportistaId { get; init; }

    public PortesCompra Portes { get; init; }

    public string? Matricula { get; init; }

    public int? Bultos { get; init; }

    public decimal? PesoKg { get; init; }

    public string? Observaciones { get; init; }

    public string? NotasInternas { get; init; }

    /// <summary>El prefijo de la serie con la que se numera, al crearla. Null = la del proveedor o la general de la empresa.</summary>
    public string? Serie { get; init; }

    /// <summary>Además, la mercancía sale ya del almacén.</summary>
    public bool Enviar { get; init; }
}

/// <param name="Fecha">Null = hoy.</param>
public sealed record EnviarDevolucionComando(DateOnly? Fecha = null);

public sealed record CompensacionDevolucionComando(CompensacionDevolucion Compensacion);

/// <summary>Lo que llega en lugar de una línea devuelta.</summary>
public sealed record LineaReposicionComando(Guid LineaId, decimal Cantidad)
{
    public IReadOnlyList<LoteRecibidoComando>? Lotes { get; init; }
}

/// <summary>La mercancía con la que el proveedor repone una devolución.</summary>
/// <param name="Referencia">El número de su albarán.</param>
/// <param name="Lineas">Null = todo lo que falta.</param>
public sealed record ReposicionCompraComando(DateOnly? Fecha = null, string? Referencia = null, IReadOnlyList<LineaReposicionComando>? Lineas = null, Guid? AlmacenId = null, string? Observaciones = null, string? Serie = null);

/// <param name="Cantidad">Null = todo lo que falta por abonar.</param>
public sealed record LineaAbonadaComando(Guid LineaId, decimal Cantidad);

/// <summary>Una rectificativa ya registrada que abona la devolución.</summary>
/// <param name="Lineas">Null = todo lo que falta por abonar.</param>
public sealed record VincularAbonoComando(Guid FacturaId, IReadOnlyList<LineaAbonadaComando>? Lineas = null);

/// <summary>Devoluciones a proveedor. Las que se devuelven quedan con seguimiento, salvo en la búsqueda.</summary>
public interface IRepositorioDevolucionesCompra
{
    void Agregar(DevolucionCompra devolucion);

    Task<DevolucionCompra?> ObtenerAsync(Guid empresaId, Guid id, CancellationToken ct = default);

    /// <summary>De cada una de esas, su número, su proveedor y la autorización que le dio.</summary>
    Task<IReadOnlyDictionary<Guid, DevolucionApuntada>> ApuntadasAsync(Guid empresaId, IReadOnlyCollection<Guid> ids, CancellationToken ct = default);

    /// <summary>Las de mercancía de esos albaranes, también las anuladas.</summary>
    Task<IReadOnlyList<DevolucionCompra>> DeAlbaranesAsync(Guid empresaId, IReadOnlyCollection<Guid> albaranIds, CancellationToken ct = default);

    /// <summary>Las que tienen alguna de esas líneas.</summary>
    Task<IReadOnlyList<DevolucionCompra>> DeLineasAsync(Guid empresaId, IReadOnlyCollection<Guid> lineaIds, CancellationToken ct = default);

    /// <summary>Las que abona esa factura rectificativa.</summary>
    Task<IReadOnlyList<DevolucionCompra>> DeFacturaAsync(Guid empresaId, Guid facturaId, CancellationToken ct = default);

    Task<ListaDevolucionesCompra> BuscarAsync(Guid empresaId, FiltroDevolucionesCompra filtro, CancellationToken ct = default);

    Task<int> SiguienteNumeroAsync(Guid empresaId, NumeracionSerie serie, CancellationToken ct = default);
}

/// <summary>La devolución con la que salió una mercancía del almacén.</summary>
public sealed record DevolucionApuntada(string NumeroCompleto, Guid? ProveedorId, string Proveedor, string? Autorizacion);

/// <summary>Lo que queda en el almacén de un artículo recibido con un albarán, en unidades del stock.</summary>
/// <param name="PorLote">De cada lote. Vacío si no va por lote.</param>
public sealed record ExistenciasPorDevolver(decimal Total, string? Unidad, IReadOnlyDictionary<string, decimal> PorLote);

/// <summary>Puerto para la salida del almacén de lo que se devuelve a un proveedor. Lo implementa la infraestructura sobre el módulo Inventario.</summary>
public interface ISalidaInventarioCompras
{
    /// <summary>Saca del almacén lo que se devuelve. Si de algo no hay bastante, falla sin tocar nada.</summary>
    /// <param name="costes">De cada línea, lo que costó en euros cada unidad de la línea. Null = no se sabe: sale con lo que vale el artículo.</param>
    Task<Resultado> SacarAsync(DevolucionCompra devolucion, IReadOnlyDictionary<Guid, decimal?> costes, CancellationToken ct = default);

    /// <summary>Vuelve a meter en su sitio lo que salió con una devolución que se anula.</summary>
    Task DeshacerAsync(DevolucionCompra devolucion, CancellationToken ct = default);

    /// <summary>Corrige a cuánto salió cada línea que se indica, sin mover la mercancía.</summary>
    Task CorregirCostesAsync(DevolucionCompra devolucion, IReadOnlyDictionary<Guid, decimal?> costes, CancellationToken ct = default);

    /// <summary>Lo que queda de cada artículo en los almacenes en los que entró con cada albarán. No están los que no pasaron por el almacén.</summary>
    Task<IReadOnlyDictionary<(Guid AlbaranId, Guid ProductoId), ExistenciasPorDevolver>> ExistenciasAsync(Guid empresaId, IReadOnlyCollection<(Guid AlbaranId, Guid ProductoId)> recibido, CancellationToken ct = default);
}
