using AlxorCore.Catalogo.Aplicacion;
using AlxorCore.Facturacion.Dominio;
using AlxorCore.Nucleo.Aplicacion;
using AlxorCore.Nucleo.Comun;
using System.Text.Json.Serialization;

namespace AlxorCore.Facturacion.Aplicacion;

// ----------------------------------------------------------------------------- Lo que se enseña

/// <summary>Una línea de una devolución.</summary>
/// <param name="AlbaranId">El albarán con el que se entregó. Null si salió con una factura o un ticket.</param>
/// <param name="FacturaId">La factura o el ticket con el que salió. Con albarán, la factura de la que se quiere abonar antes, si se ha dicho.</param>
/// <param name="CantidadDescontada">Lo que se descuenta de lo que quedaba por facturar del albarán.</param>
/// <param name="PorAbonar">Lo que falta por abonar, una vez recibido.</param>
public sealed record LineaDevolucionVentaDto(Guid Id, Guid? AlbaranId, Guid? LineaAlbaranId, string? AlbaranNumero, DateOnly? AlbaranFecha, Guid? FacturaId, Guid? LineaFacturaId, string? FacturaNumero,
    DateOnly? FacturaFecha, Guid? ProductoId, string Descripcion, decimal Cantidad, DestinoDevolucion Destino, string? Lote, decimal? PrecioUnitario, decimal PorcentajeDescuento, string CodigoIva, decimal Base,
    decimal CantidadDescontada, decimal CantidadAbonada, decimal PorAbonar, KitDeLinea? Kit = null, string? ReferenciaCliente = null, Guid? MotivoId = null, string? MotivoNombre = null);

/// <summary>Una rectificativa que abona una devolución, o parte.</summary>
/// <param name="Total">Con sus impuestos y en su moneda. Negativo.</param>
public sealed record AbonoDeDevolucionDto(Guid Id, string Numero, DateOnly Fecha, decimal Total, string Divisa);

/// <summary>Una devolución de venta. Sus importes, sin IVA y en su moneda.</summary>
public sealed record DevolucionVentaDto(Guid Id, string NumeroCompleto, DateOnly Fecha, EstadoDevolucionVenta Estado, Guid? ClienteId, string ClienteNombre, Guid? FacturarAId, string? FacturarANombre,
    DateOnly? FechaRecepcion, Guid MotivoId, string MotivoNombre, bool EsDeEnvases, string? Explicacion, string? Referencia, Guid? AlmacenId, string? AlmacenNombre,
    Guid? TransportistaId, string? TransportistaNombre, string? Matricula, int? Bultos, string? Observaciones, string? NotasInternas, string? MotivoCierre, DateTimeOffset? CerradaEn, DateTimeOffset CreadaEn,
    string Divisa, decimal Cambio, decimal Base, decimal BasePorAbonar, IReadOnlyList<LineaDevolucionVentaDto> Lineas)
{
    public IReadOnlyList<DocumentoVinculado> Albaranes { get; init; } = [];

    /// <summary>Las facturas y los tickets con los que salió lo que se devuelve.</summary>
    public IReadOnlyList<DocumentoVinculado> Facturas { get; init; } = [];

    public IReadOnlyList<AbonoDeDevolucionDto> Abonos { get; init; } = [];

    /// <summary>No devuelve nada: es algo que no le llegó.</summary>
    public bool EsFalta { get; init; }

    /// <summary>La reclamación que compensa.</summary>
    public DocumentoVinculado? Reclamacion { get; init; }

    /// <summary>El idioma en el que recibe el cliente sus documentos. Null = en español. Solo al consultar una.</summary>
    public string? Idioma { get; init; }

    public static DevolucionVentaDto Desde(DevolucionVenta d)
    {
        ArgumentNullException.ThrowIfNull(d);
        return new(d.Id, d.NumeroCompleto, d.Fecha, d.Estado, d.ClienteId, d.ClienteNombre, d.FacturarAId, d.FacturarANombre, d.FechaRecepcion, d.MotivoId, d.MotivoNombre, d.EsDeEnvases, d.Explicacion,
            d.Referencia, d.AlmacenId, d.AlmacenNombre, d.TransportistaId, d.TransportistaNombre, d.Matricula, d.Bultos, d.Observaciones, d.NotasInternas, d.MotivoCierre, d.CerradaEn, d.CreadoEn,
            d.Divisa, d.Moneda.PorEuro, d.Base, d.BasePorAbonar,
            d.Lineas.Select(l => new LineaDevolucionVentaDto(l.Id, l.AlbaranId, l.LineaAlbaranId, l.AlbaranNumero, l.AlbaranFecha, l.FacturaId, l.LineaFacturaId, l.FacturaNumero, l.FacturaFecha,
                l.ProductoId, l.Descripcion, l.Cantidad, l.Destino, l.Lote, l.PrecioUnitario, l.PorcentajeDescuento, l.CodigoIva, l.Base, l.CantidadDescontada, l.CantidadAbonada,
                d.Recibida ? l.PorAbonar : 0m, l.Kit, l.ReferenciaCliente, l.MotivoId, l.MotivoNombre)).ToList())
        {
            EsFalta = d.EsFalta,
            Reclamacion = d.ReclamacionId is { } reclamacion ? new DocumentoVinculado(reclamacion, d.ReclamacionNumero ?? string.Empty, string.Empty) : null,
        };
    }
}

/// <summary>Una devolución en la lista. Sus importes, sin IVA y en euros.</summary>
public sealed record DevolucionVentaResumen(Guid Id, string NumeroCompleto, DateOnly Fecha, DateOnly? FechaRecepcion, Guid? ClienteId, string ClienteNombre, string? FacturarANombre, EstadoDevolucionVenta Estado,
    string MotivoNombre, bool EsDeEnvases, string? Referencia, string? AlmacenNombre, string? TransportistaNombre, int Lineas, string Articulos, decimal Base, decimal BasePorAbonar,
    IReadOnlyList<DocumentoVinculado> Albaranes, IReadOnlyList<DocumentoVinculado> Facturas, IReadOnlyList<DocumentoVinculado> Abonos, string Divisa);

/// <param name="HayMas">Hay más de las que se enseñan: conviene acotar la búsqueda.</param>
public sealed record ListaDevolucionesVenta(IReadOnlyList<DevolucionVentaResumen> Devoluciones, bool HayMas);

/// <summary>Qué devoluciones se buscan.</summary>
/// <param name="ClienteId">Las que hace ese cliente y las que se le abonan.</param>
/// <param name="Texto">En el número, la referencia, el cliente, los artículos y los documentos de los que sale.</param>
public sealed record FiltroDevolucionesVenta(DateOnly? Desde = null, DateOnly? Hasta = null, Guid? ClienteId = null, EstadoDevolucionVenta? Estado = null, Guid? MotivoId = null, Guid? AlbaranId = null,
    Guid? FacturaId = null, string? Texto = null)
{
    public const int Maximo = 1000;
}

/// <summary>Algo que un cliente puede devolver: una línea de un albarán o de una factura o un ticket con los que salió mercancía.</summary>
/// <param name="FacturaId">La factura con la que salió. Con albarán, null.</param>
/// <param name="Numero">El del albarán, la factura o el ticket.</param>
/// <param name="Devolvible">Lo que puede devolver: lo entregado menos lo que ya ha devuelto o se le ha abonado.</param>
/// <param name="PorFacturar">De lo que puede devolver, lo que aún no se le ha facturado.</param>
/// <param name="PrecioUnitario">Al que se vendió, sin IVA y en su moneda. Null = se entregó sin precio.</param>
public sealed record LineaDevolvible(Guid? AlbaranId, Guid? LineaAlbaranId, Guid? FacturaId, Guid? LineaFacturaId, string Numero, bool EsTicket, DateOnly Fecha, Guid? ProductoId, string Descripcion,
    string? ReferenciaCliente, decimal Entregada, decimal Devuelta, decimal Devolvible, decimal PorFacturar, decimal? PrecioUnitario, decimal PorcentajeDescuento, string Divisa)
{
    /// <summary>Las facturas en las que va.</summary>
    public IReadOnlyList<string> Facturas { get; init; } = [];

    /// <summary>El cliente al que se factura, si no es el que lo recibió.</summary>
    public string? FacturarANombre { get; init; }
}

/// <summary>Lo que se puede devolver de un cliente o de un documento.</summary>
/// <param name="ClienteId">Null si es de un ticket sin cliente.</param>
/// <param name="HayMas">Hay más de lo que se enseña: conviene acotar la búsqueda.</param>
public sealed record LoDevolvible(Guid? ClienteId, string ClienteNombre, IReadOnlyList<LineaDevolvible> Lineas, bool HayMas)
{
    /// <summary>De una factura o de un ticket, lo que lleva y no es mercancía: no se devuelve, se quita con una rectificativa.</summary>
    public IReadOnlyList<string> SinMercancia { get; init; } = [];
}

/// <summary>Los lotes con los que salió una línea de un albarán o de una factura, de los que aún tiene algo el cliente.</summary>
public sealed record LotesDeLinea(Guid LineaId, IReadOnlyList<LoteVendido> Lotes);

/// <summary>Qué se busca para devolver: de un documento o de un cliente.</summary>
/// <param name="Desde">Lo entregado desde ese día, si se busca por el cliente.</param>
/// <param name="Texto">En el artículo y en el número.</param>
public sealed record FiltroDevolvible(Guid? ClienteId = null, Guid? AlbaranId = null, Guid? FacturaId = null, DateOnly? Desde = null, string? Texto = null)
{
    public const int Maximo = 300;
}

/// <summary>Lo que se abonaría de una devolución.</summary>
/// <param name="Rectificativas">Una por cada grupo de facturas que se pueden corregir juntas.</param>
/// <param name="SinFacturar">Las líneas que ya no están en ninguna factura, o no enteras: esa parte no se abona.</param>
public sealed record AbonoPrevisto(IReadOnlyList<RectificativaDeDevolucion> Rectificativas, IReadOnlyList<LineaSinAbonar> SinFacturar);

/// <param name="Facturas">Las que corrige.</param>
public sealed record RectificativaDeDevolucion(IReadOnlyList<string> Facturas, RectificativaPrevista Prevista)
{
    [JsonIgnore]
    public IReadOnlyList<Guid> FacturaIds { get; init; } = [];
}

public sealed record LineaSinAbonar(Guid LineaId, string Descripcion, decimal Cantidad);

/// <summary>Lo que se ha abonado.</summary>
/// <param name="Error">Por qué no se ha podido abonar lo demás. Null si se ha abonado todo lo que se pidió.</param>
public sealed record DevolucionAbonada(DevolucionVentaDto Devolucion, IReadOnlyList<AbonoDeDevolucionDto> Abonos, string? Error);

// ----------------------------------------------------------------------------- Lo que se pide

/// <summary>Cuánto se devuelve de una línea de un albarán, de una factura o de un ticket.</summary>
/// <param name="FacturaId">Con una línea de albarán, la factura de la que se quiere abonar antes. Null = la última en la que vaya.</param>
/// <param name="Destino">Null = lo que diga el motivo.</param>
/// <param name="Lote">Null = el que salió.</param>
/// <param name="MotivoId">Si no es el de toda la devolución.</param>
public sealed record LineaDevolverComando(decimal Cantidad, Guid? AlbaranId = null, Guid? LineaAlbaranId = null, Guid? FacturaId = null, Guid? LineaFacturaId = null, DestinoDevolucion? Destino = null,
    string? Lote = null, Guid? MotivoId = null);

/// <summary>Los datos de una devolución.</summary>
/// <param name="Fecha">Null = hoy.</param>
/// <param name="Lineas">Todas del mismo cliente, facturadas al mismo y en la misma moneda. Null al cambiarla = las que tiene.</param>
/// <param name="Recibida">Ya ha llegado: entra ahora en el almacén. Si no, queda por recibir.</param>
/// <param name="AlmacenId">Donde entra. Null = cada cosa, en el que salió.</param>
/// <param name="Referencia">El número con el que la identifica el cliente.</param>
/// <param name="ReclamacionId">La reclamación que compensa, al hacerla. Con ella vale también su motivo, aunque no sea de devoluciones.</param>
public sealed record DevolucionVentaComando(IReadOnlyList<LineaDevolverComando>? Lineas = null, Guid? MotivoId = null, string? Explicacion = null, DateOnly? Fecha = null, bool Recibida = true,
    Guid? AlmacenId = null, Guid? TransportistaId = null, string? Matricula = null, int? Bultos = null, string? Referencia = null, string? Observaciones = null, string? NotasInternas = null,
    string? Serie = null, Guid? ReclamacionId = null);

/// <summary>Cuánto se abona de una línea.</summary>
public sealed record LineaAbonarComando(Guid LineaId, decimal Cantidad);

/// <summary>Cómo se le abona al cliente una devolución.</summary>
/// <param name="Lineas">Null = todo lo que falta.</param>
/// <param name="Gastos">Lo que se le descuenta del abono, sin IVA y en la moneda de la devolución: el porte de vuelta, la reposición, lo que ha perdido de valor…</param>
/// <param name="ConceptoGastos">Cómo se llama en la rectificativa.</param>
public sealed record AbonarDevolucionComando(IReadOnlyList<LineaAbonarComando>? Lineas = null, DateOnly? FechaEmision = null, string? Serie = null, string? Motivo = null, decimal Gastos = 0m,
    string? ConceptoGastos = null);

// ----------------------------------------------------------------------------- Puertos

public interface IRepositorioDevolucionesVenta
{
    void Agregar(DevolucionVenta devolucion);

    /// <summary>El número que le toca a la siguiente de la serie. Queda reservado hasta que se guarda, y si no se guarda lo lleva otra.</summary>
    Task<int> SiguienteNumeroAsync(Guid empresaId, NumeracionSerie serie, CancellationToken ct = default);

    Task<DevolucionVenta?> ObtenerAsync(Guid empresaId, Guid id, CancellationToken ct = default);

    /// <summary>Esas devoluciones, para cambiarlas.</summary>
    Task<IReadOnlyList<DevolucionVenta>> ListarPorIdsAsync(Guid empresaId, IReadOnlyCollection<Guid> ids, CancellationToken ct = default);

    /// <summary>Las que ya han llegado con algo que salió con esas facturas o tickets, sin albarán, para cambiarlas.</summary>
    Task<IReadOnlyList<DevolucionVenta>> RecibidasDeFacturasAsync(Guid empresaId, IReadOnlyCollection<Guid> facturaIds, CancellationToken ct = default);

    /// <summary>De dónde sale lo que devuelve, sin leerla para cambiarla. Null si no existe.</summary>
    Task<OrigenesPedidos?> OrigenesAsync(Guid empresaId, Guid id, CancellationToken ct = default);

    /// <summary>El número de una por abonar con alguno de esos artículos, que se entregó con esos albaranes o salió con esas facturas. Null si no hay ninguna.</summary>
    Task<string?> PorAbonarAsync(Guid empresaId, IReadOnlyCollection<Guid> facturaIds, IReadOnlyCollection<Guid> albaranIds, IReadOnlyCollection<Guid> productoIds, CancellationToken ct = default);
}

public interface IConsultaDevolucionesVenta
{
    Task<DevolucionVentaDto?> ObtenerAsync(Guid empresaId, Guid id, CancellationToken ct = default);

    Task<ListaDevolucionesVenta> ListarAsync(Guid empresaId, FiltroDevolucionesVenta filtro, CancellationToken ct = default);

    /// <summary>Las facturas de esos albaranes, sin las anuladas.</summary>
    Task<IReadOnlyList<Guid>> FacturasDeAlbaranesAsync(Guid empresaId, IReadOnlyCollection<Guid> albaranIds, CancellationToken ct = default);

    /// <summary>Los albaranes de los que facturan algo esas facturas.</summary>
    Task<IReadOnlyList<Guid>> AlbaranesDeFacturasAsync(Guid empresaId, IReadOnlyCollection<Guid> facturaIds, CancellationToken ct = default);

    /// <summary>Esas facturas, las que ocupan su lugar y aquellas cuyo lugar ocupan.</summary>
    Task<IReadOnlyList<Guid>> CadenaDeFacturasAsync(Guid empresaId, IReadOnlyCollection<Guid> facturaIds, CancellationToken ct = default);

    /// <summary>Los albaranes que recibió un cliente y las facturas y los tickets que se llevó sin albarán, los últimos primero.</summary>
    /// <param name="todo">También los que ya ha devuelto enteros y los que no llevan ningún artículo.</param>
    Task<OrigenesPedidos> EntregasDeClienteAsync(Guid empresaId, Guid clienteId, DateOnly? desde, string? texto, bool todo, CancellationToken ct = default);
}
