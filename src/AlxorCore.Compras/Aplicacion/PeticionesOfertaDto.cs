using AlxorCore.Compras.Dominio;
using AlxorCore.Nucleo.Aplicacion;

namespace AlxorCore.Compras.Aplicacion;

/// <summary>Una línea de una petición de oferta como se escribe.</summary>
/// <param name="Descripcion">Null = la del artículo.</param>
/// <param name="Unidad">Null = la de compra del artículo.</param>
/// <param name="PrecioReferencia">En euros por unidad, sin impuestos. Null = el del proveedor habitual o el de la ficha.</param>
/// <param name="LineaSolicitudId">La línea de una solicitud de compra aprobada para la que se pide.</param>
public sealed record LineaPeticionComando(decimal Cantidad, Guid? ProductoId = null, string? Descripcion = null, string? Unidad = null, decimal? PrecioReferencia = null, DateOnly? FechaNecesaria = null,
    string? Especificaciones = null, Guid? LineaSolicitudId = null)
{
    /// <summary>La que ya está en la petición. Null = se añade.</summary>
    public Guid? Id { get; init; }
}

/// <summary>Un proveedor al que se le pide oferta: el de una ficha o, sin ella, su nombre.</summary>
public sealed record InvitadoComando(Guid? ProveedorId = null, string? Nombre = null, string? Email = null)
{
    /// <summary>El que ya está en la petición. Null = se añade.</summary>
    public Guid? Id { get; init; }
}

/// <summary>Una petición de oferta como ha de quedar, entera.</summary>
/// <param name="Fecha">Null = hoy. Solo al hacerla.</param>
/// <param name="Serie">Null = la que corresponda. Solo al hacerla.</param>
/// <param name="CompradorId">Null = quien la hace.</param>
public sealed record PeticionOfertaComando(IReadOnlyList<LineaPeticionComando>? Lineas, IReadOnlyList<InvitadoComando>? Proveedores = null, DateOnly? Fecha = null, string? Serie = null, string? Asunto = null,
    DateOnly? FechaLimite = null, DateOnly? FechaNecesaria = null, Guid? AlmacenId = null, string? DireccionEntrega = null, Guid? CentroCosteId = null, Guid? CompradorId = null, string? Observaciones = null,
    string? NotasInternas = null);

/// <param name="Precio">Null = no la oferta.</param>
public sealed record PrecioOfertaComando(Guid LineaId, decimal? Precio, decimal Descuento = 0m, decimal Descuento2 = 0m, int? PlazoDias = null, decimal? CantidadMinima = null, string? Observaciones = null);

/// <summary>Lo que contesta un proveedor.</summary>
/// <param name="Fecha">Null = hoy.</param>
/// <param name="Divisa">Null = la del proveedor.</param>
/// <param name="Cambio">Las unidades que se dan por un euro. Null = el cambio del día.</param>
/// <param name="FormaPagoId">Null = la habitual del proveedor.</param>
public sealed record OfertaComando(IReadOnlyList<PrecioOfertaComando>? Precios, DateOnly? Fecha = null, string? Referencia = null, DateOnly? ValidaHasta = null, int? PlazoDias = null, string? Divisa = null,
    decimal? Cambio = null, Guid? FormaPagoId = null, string? Incoterm = null, decimal Portes = 0m, string? Observaciones = null);

/// <param name="Cantidad">Null = todo lo que falte por adjudicar.</param>
public sealed record AdjudicacionComando(Guid LineaId, Guid OfertaId, decimal? Cantidad = null);

/// <summary>A quién se le compra cada línea.</summary>
/// <param name="Confirmar">Los pedidos quedan confirmados o, si su importe la requiere, pendientes de aprobación.</param>
/// <param name="GuardarPrecios">Los precios adjudicados quedan como los del proveedor en cada artículo, hasta que acabe la validez de la oferta.</param>
public sealed record AdjudicarComando(IReadOnlyList<AdjudicacionComando>? Lineas, bool Confirmar = false, bool GuardarPrecios = false);

/// <summary>Lo que un pedido lleva de una línea de una petición, en unidades de stock.</summary>
public sealed record PedidoDePeticion(Guid LineaPeticionId, Guid? OfertaId, Guid PedidoId, string Numero, string Situacion, string Proveedor, decimal EnStock);

/// <summary>Una petición de oferta en la que está una línea de una solicitud.</summary>
public sealed record PeticionDeSolicitud(Guid LineaSolicitudId, Guid Id, string Numero, DateOnly Fecha);

public sealed record AdjuntoOfertaDto(Guid Id, Guid OfertaId, string Nombre, string Tipo, int Tamano, string Usuario, DateTimeOffset CreadoEn);

public sealed record FicheroDeOferta(string Nombre, string Tipo, byte[] Contenido);

/// <summary>Un pedido en el que está una línea de una petición.</summary>
/// <param name="Cantidad">Lo que lleva de ella, en la unidad de la petición.</param>
public sealed record PedidoAdjudicadoDto(Guid Id, string Numero, string Situacion, string Proveedor, decimal Cantidad, Guid? OfertaId);

/// <summary>Una línea de una petición de oferta. Las cantidades, en su <paramref name="Unidad"/>.</summary>
/// <param name="PrecioReferencia">Lo que se paga ahora o lo que se estimó, en euros y sin impuestos.</param>
/// <param name="MejorPrecio">El neto más bajo que se ha ofertado, en euros. Las ofertas caducadas no cuentan.</param>
public sealed record LineaPeticionDto(Guid Id, Guid? ProductoId, string Descripcion, decimal Cantidad, string? Unidad, decimal FactorUnidad, decimal? PrecioReferencia, DateOnly? FechaNecesaria, string? Especificaciones,
    Guid? LineaSolicitudId, decimal Pendiente, decimal? MejorPrecio, IReadOnlyList<PedidoAdjudicadoDto> Pedidos)
{
    /// <summary>La solicitud de compra para la que se pide.</summary>
    public DocumentoDeFacturaDto? Solicitud { get; init; }
}

/// <summary>El precio de un proveedor para una línea.</summary>
/// <param name="Precio">En la moneda de la oferta, antes de los descuentos.</param>
/// <param name="NetoEuros">Con los descuentos, en euros.</param>
/// <param name="Importe">El de toda la línea, en la moneda de la oferta.</param>
/// <param name="Diferencia">Cuánto más caro es que el mejor, en %. Cero = es el mejor. Null = la oferta está caducada.</param>
public sealed record PrecioDeOfertaDto(Guid LineaId, decimal Precio, decimal Descuento, decimal Descuento2, decimal PrecioNeto, int? PlazoDias, decimal? CantidadMinima, string? Observaciones, decimal NetoEuros, decimal Importe,
    decimal ImporteEuros, decimal? Diferencia);

/// <summary>Un proveedor en una petición de oferta, con lo que ha contestado.</summary>
/// <param name="Desactualizada">La petición ha cambiado desde que se le mandó.</param>
/// <param name="Cambio">Las unidades que se dan por un euro.</param>
/// <param name="Total">Todas sus líneas y los portes, en su moneda y sin impuestos.</param>
/// <param name="Completa">Oferta todas las líneas.</param>
/// <param name="ConPedidos">Ya se le ha pedido algo con ella.</param>
public sealed record OfertaDto(Guid Id, Guid? ProveedorId, string Proveedor, string? Email, EstadoOferta Estado, DateTimeOffset? EnviadaEn, ViaEnvioPedido? EnviadaPor, string? EnviadaA, bool Desactualizada, DateOnly? Fecha,
    string? Referencia, DateOnly? ValidaHasta, bool Caducada, int? PlazoDias, string Divisa, decimal Cambio, bool CambioPactado, Guid? FormaPagoId, string? FormaPago, string? Incoterm, decimal Portes, string? Observaciones,
    string? MotivoDeclinada, IReadOnlyList<PrecioDeOfertaDto> Precios, decimal Total, decimal TotalEuros, bool Completa, bool ConPedidos, IReadOnlyList<AdjuntoOfertaDto> Adjuntos)
{
    internal static OfertaDto De(PeticionOferta p, OfertaDeProveedor o, DateOnly hoy, bool conPedidos, IReadOnlyList<AdjuntoOfertaDto> adjuntos)
    {
        var caducada = o.Caducada(hoy);
        var precios = p.Lineas.Where(l => o.De(l.Id) is not null).Select(l => Precio(l, o, o.De(l.Id)!, caducada ? null : p.MejorPrecio(l.Id, hoy))).ToList();
        var total = precios.Sum(x => x.Importe) + o.Portes;
        return new(o.Id, o.ProveedorId, o.Nombre, o.Email, o.Estado, o.EnviadaEn, o.EnviadaPor, o.EnviadaA, p.Desactualizada(o), o.Fecha, o.Referencia, o.ValidaHasta, caducada, o.PlazoDias, o.Divisa, o.Moneda.PorEuro,
            o.CambioPactado, o.FormaPagoId, o.FormaPagoNombre, o.Incoterm, o.Portes, o.Observaciones, o.MotivoDeclinada, precios, total, precios.Sum(x => x.ImporteEuros) + o.Moneda.AEuros(o.Portes), precios.Count == p.Lineas.Count,
            conPedidos, adjuntos.Where(a => a.OfertaId == o.Id).ToList());
    }

    private static PrecioDeOfertaDto Precio(LineaPeticion l, OfertaDeProveedor o, PrecioDeOferta x, decimal? mejor)
    {
        var neto = o.NetoEnEuros(l.Id)!.Value;
        var importe = Nucleo.Comun.Redondeo.Dos(l.Cantidad * x.Neto);
        return new(l.Id, x.Precio, x.Descuento, x.Descuento2, x.Neto, x.PlazoDias, x.CantidadMinima, x.Observaciones, neto, importe, o.Moneda.AEuros(importe),
            mejor switch { null => null, 0m => neto == 0m ? 0m : 100m, var m => Nucleo.Comun.Redondeo.Dos((neto / m.Value * 100m) - 100m) });
    }
}

/// <summary>Una petición de oferta con las respuestas de sus proveedores.</summary>
/// <param name="Vencida">Ha pasado la fecha límite y falta que conteste alguno.</param>
/// <param name="MejorTotal">Comprando cada línea al más barato, en euros y sin portes.</param>
public sealed record PeticionOfertaDto(Guid Id, string Numero, string Serie, DateOnly Fecha, SituacionPeticion Situacion, bool Vencida, string? Asunto, DateOnly? FechaLimite, DateOnly? FechaNecesaria, Guid? AlmacenId, string? Almacen,
    string? DireccionEntrega, Guid? CentroCosteId, string? CentroCoste, Guid? CompradorId, string? Comprador, string? Observaciones, string? NotasInternas, string? Motivo, DateTimeOffset CreadoEn, DateTimeOffset ModificadoEn,
    IReadOnlyList<LineaPeticionDto> Lineas, IReadOnlyList<OfertaDto> Ofertas, decimal MejorTotal)
{
    internal static PeticionOfertaDto Desde(PeticionOferta p, DateOnly hoy, ILookup<Guid, PedidoDePeticion> pedidos, IReadOnlyList<AdjuntoOfertaDto> adjuntos, IReadOnlyDictionary<Guid, DocumentoDeFacturaDto> solicitudes, string? centro)
    {
        var pedidas = p.Lineas.ToDictionary(l => l.Id, l => pedidos[l.Id].Sum(x => x.EnStock));
        var situacion = p.Situacion(pedidas);
        var conPedidos = p.Lineas.SelectMany(l => pedidos[l.Id]).Select(x => x.OfertaId).ToHashSet();
        var lineas = p.Lineas.Select(l => new LineaPeticionDto(l.Id, l.ProductoId, l.Descripcion, l.Cantidad, l.Unidad, l.FactorUnidad, l.PrecioReferencia, l.FechaNecesaria, l.Especificaciones, l.LineaSolicitudId,
            p.Estado is EstadoPeticion.Abierta ? l.Pendiente(pedidas[l.Id]) : 0m, p.MejorPrecio(l.Id, hoy),
            pedidos[l.Id].Where(x => x.EnStock > 0m).Select(x => new PedidoAdjudicadoDto(x.PedidoId, x.Numero, x.Situacion, x.Proveedor, l.EnSuUnidad(x.EnStock), x.OfertaId)).ToList())
        {
            Solicitud = l.LineaSolicitudId is { } id ? solicitudes.GetValueOrDefault(id) : null,
        }).ToList();
        return new(p.Id, p.NumeroCompleto, p.Serie, p.Fecha, situacion, situacion is SituacionPeticion.Enviada && p.FechaLimite < hoy, p.Asunto, p.FechaLimite, p.FechaNecesaria, p.AlmacenId, p.AlmacenNombre, p.DireccionEntrega,
            p.CentroCosteId, centro, p.CompradorId, p.CompradorNombre, p.Observaciones, p.NotasInternas, p.Motivo, p.CreadoEn, p.ModificadoEn, lineas,
            p.Ofertas.Select(o => OfertaDto.De(p, o, hoy, conPedidos.Contains(o.Id), adjuntos)).ToList(), lineas.Sum(l => Nucleo.Comun.Redondeo.Dos(l.Cantidad * (l.MejorPrecio ?? 0m))));
    }
}

/// <summary>Una petición de oferta en la lista.</summary>
/// <param name="Texto">Sus primeras líneas.</param>
/// <param name="Respuestas">Cuántos han contestado, oferten o no.</param>
/// <param name="MejorTotal">Comprando cada línea al más barato, en euros y sin portes.</param>
public sealed record PeticionOfertaResumen(Guid Id, string Numero, DateOnly Fecha, SituacionPeticion Situacion, bool Vencida, string? Asunto, DateOnly? FechaLimite, DateOnly? FechaNecesaria, string? Comprador, int Lineas, string Texto,
    IReadOnlyList<string> Proveedores, int Respuestas, decimal MejorTotal, IReadOnlyList<string> Pedidos);

public sealed record ListaPeticionesOferta(IReadOnlyList<PeticionOfertaResumen> Peticiones, bool HayMas);

/// <param name="Texto">En su número, el asunto, las líneas o los proveedores.</param>
/// <param name="Pendientes">Solo las que están sin acabar.</param>
public sealed record FiltroPeticionesOferta(DateOnly? Desde = null, DateOnly? Hasta = null, SituacionPeticion? Situacion = null, bool Pendientes = false, Guid? ProveedorId = null, string? Texto = null)
{
    public const int Maximo = 500;
}

/// <summary>Un proveedor al que se le puede pedir oferta de unos artículos.</summary>
/// <param name="Articulos">De cuántos de ellos tiene condiciones o es el habitual.</param>
public sealed record ProveedorParaOfertaDto(Guid Id, string Nombre, int Articulos, bool Habitual);

public interface IRepositorioPeticionesOferta
{
    /// <summary>Con seguimiento.</summary>
    Task<PeticionOferta?> ObtenerAsync(Guid empresaId, Guid id, CancellationToken ct = default);

    /// <summary>La que se le hizo a un proveedor, por él dentro de la petición.</summary>
    Task<PeticionOferta?> DeOfertaAsync(Guid empresaId, Guid ofertaId, CancellationToken ct = default);

    /// <summary>Las que tienen alguna de esas líneas.</summary>
    Task<IReadOnlyList<PeticionOferta>> DeLineasAsync(Guid empresaId, IReadOnlyCollection<Guid> lineaIds, CancellationToken ct = default);

    void Agregar(PeticionOferta peticion);

    Task<int> SiguienteNumeroAsync(Guid empresaId, NumeracionSerie serie, CancellationToken ct = default);

    /// <summary>Lo que ya se ha pedido de esas líneas. Los pedidos cancelados no cuentan.</summary>
    Task<IReadOnlyList<PedidoDePeticion>> PedidosDeLineasAsync(Guid empresaId, IReadOnlyCollection<Guid> lineaIds, CancellationToken ct = default);

    /// <summary>Las peticiones abiertas en las que están esas líneas de solicitudes de compra.</summary>
    Task<IReadOnlyList<PeticionDeSolicitud>> DeSolicitudesAsync(Guid empresaId, IReadOnlyCollection<Guid> lineaSolicitudIds, CancellationToken ct = default);

    /// <summary>Las últimas primero. Una más de las que caben, para saber si hay más.</summary>
    Task<IReadOnlyList<PeticionOferta>> BuscarAsync(Guid empresaId, FiltroPeticionesOferta filtro, CancellationToken ct = default);

    void Agregar(AdjuntoDeOferta adjunto);

    void Quitar(AdjuntoDeOferta adjunto);

    Task<AdjuntoDeOferta?> AdjuntoAsync(Guid empresaId, Guid peticionId, Guid adjuntoId, CancellationToken ct = default);

    /// <summary>El más antiguo primero, sin su contenido.</summary>
    Task<IReadOnlyList<AdjuntoOfertaDto>> AdjuntosAsync(Guid empresaId, Guid peticionId, CancellationToken ct = default);
}
