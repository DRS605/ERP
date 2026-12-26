using AlxorCore.Nucleo.Comun;
using AlxorCore.Nucleo.Resultados;

namespace AlxorCore.Compras.Dominio;

/// <summary>Por dónde va la oferta que se le ha pedido a un proveedor.</summary>
public enum EstadoOferta
{
    /// <summary>Aún no se le ha mandado la petición.</summary>
    SinEnviar = 1,

    Enviada = 2,

    /// <summary>Ha contestado con sus precios.</summary>
    Recibida = 3,

    /// <summary>No va a ofertar.</summary>
    Declinada = 4,
}

/// <summary>Un proveedor al que se le pide oferta. Puede no tener ficha todavía.</summary>
/// <param name="Email">A dónde se le manda. Null = a las direcciones de su ficha para pedidos.</param>
public sealed record DatosInvitado(Guid? ProveedorId, string Nombre, string? Email = null)
{
    /// <summary>El que ya estaba en la petición. Null = se añade.</summary>
    public Guid? OfertaId { get; init; }
}

/// <summary>Lo que un proveedor ofrece por una línea de la petición.</summary>
/// <param name="Precio">Por la unidad en la que se le pide, en la moneda de la oferta, antes de los descuentos y sin impuestos.</param>
/// <param name="PlazoDias">Lo que tarda en servirla. Null = lo que diga la oferta.</param>
/// <param name="CantidadMinima">Lo mínimo que sirve a ese precio.</param>
public sealed record DatosPrecioOferta(Guid LineaId, decimal Precio, decimal Descuento = 0m, decimal Descuento2 = 0m, int? PlazoDias = null, decimal? CantidadMinima = null, string? Observaciones = null);

/// <summary>La oferta de un proveedor. Lo que no oferta no lleva precio.</summary>
/// <param name="Portes">Lo que cobra por los portes y otros gastos, en la moneda de la oferta y sin impuestos.</param>
/// <param name="PlazoDias">Lo que tarda en servir.</param>
public sealed record DatosOferta(DateOnly Fecha, MonedaDocumento Moneda, IReadOnlyList<DatosPrecioOferta> Precios, string? Referencia = null, DateOnly? ValidaHasta = null, int? PlazoDias = null,
    Guid? FormaPagoId = null, string? FormaPagoNombre = null, string? Incoterm = null, decimal Portes = 0m, string? Observaciones = null);

/// <summary>El precio de un proveedor para una línea de la petición.</summary>
public sealed class PrecioDeOferta
{
    private PrecioDeOferta()
    {
    }

    internal PrecioDeOferta(DatosPrecioOferta d)
    {
        (Id, LineaId, Precio) = (Guid.NewGuid(), d.LineaId, Redondeo.PrecioLinea(d.Precio));
        (Descuento, Descuento2, PlazoDias) = (d.Descuento, d.Descuento2, d.PlazoDias);
        CantidadMinima = d.CantidadMinima is > 0m and var minima ? Math.Round(minima, 3, MidpointRounding.AwayFromZero) : null;
        Observaciones = Texto.Limpio(d.Observaciones);
    }

    public Guid Id { get; private set; }

    /// <summary>La de la petición.</summary>
    public Guid LineaId { get; private set; }

    public decimal Precio { get; private set; }

    public decimal Descuento { get; private set; }

    public decimal Descuento2 { get; private set; }

    public int? PlazoDias { get; private set; }

    public decimal? CantidadMinima { get; private set; }

    public string? Observaciones { get; private set; }

    /// <summary>Con los descuentos, en la moneda de la oferta.</summary>
    public decimal Neto => Redondeo.PrecioLinea(Precio * (1m - (Descuento / 100m)) * (1m - (Descuento2 / 100m)));
}

/// <summary>La oferta que se le pide a un proveedor en una petición, y lo que contesta.</summary>
public sealed class OfertaDeProveedor
{
    private readonly List<PrecioDeOferta> _precios = new();

    private OfertaDeProveedor() => (Nombre, Divisa, Cambio) = (null!, DivisasConocidas.Euro, 1m);

    internal OfertaDeProveedor(int orden, DatosInvitado datos)
        : this()
    {
        Id = Guid.NewGuid();
        Estado = EstadoOferta.SinEnviar;
        Cambiar(orden, datos);
    }

    public Guid Id { get; private set; }

    public int Orden { get; private set; }

    /// <summary>Null = no tiene ficha.</summary>
    public Guid? ProveedorId { get; private set; }

    public string Nombre { get; private set; }

    public string? Email { get; private set; }

    public EstadoOferta Estado { get; private set; }

    public DateTimeOffset? EnviadaEn { get; private set; }

    public ViaEnvioPedido? EnviadaPor { get; private set; }

    /// <summary>Las direcciones a las que se mandó, si fue por correo.</summary>
    public string? EnviadaA { get; private set; }

    /// <summary>El día de la oferta.</summary>
    public DateOnly? Fecha { get; private set; }

    /// <summary>El número que le da el proveedor.</summary>
    public string? Referencia { get; private set; }

    public DateOnly? ValidaHasta { get; private set; }

    public int? PlazoDias { get; private set; }

    public string Divisa { get; private set; }

    /// <summary>Los euros que vale cada unidad.</summary>
    public decimal Cambio { get; private set; }

    public bool CambioPactado { get; private set; }

    public MonedaDocumento Moneda => new(Divisa, Cambio, CambioPactado);

    public Guid? FormaPagoId { get; private set; }

    public string? FormaPagoNombre { get; private set; }

    public string? Incoterm { get; private set; }

    /// <summary>Portes y otros gastos, en su moneda.</summary>
    public decimal Portes { get; private set; }

    public string? Observaciones { get; private set; }

    /// <summary>Por qué no oferta.</summary>
    public string? MotivoDeclinada { get; private set; }

    public IReadOnlyList<PrecioDeOferta> Precios => _precios;

    public PrecioDeOferta? De(Guid lineaId) => _precios.Find(p => p.LineaId == lineaId);

    /// <summary>El precio neto de una línea en euros. Null = no la oferta.</summary>
    public decimal? NetoEnEuros(Guid lineaId) => De(lineaId) is { } precio ? Moneda.PrecioAEuros(precio.Neto) : null;

    public bool Caducada(DateOnly hoy) => Estado is EstadoOferta.Recibida && ValidaHasta < hoy;

    internal void Cambiar(int orden, DatosInvitado d) => (Orden, ProveedorId, Nombre, Email) = (orden, d.ProveedorId, d.Nombre.Trim(), Texto.Limpio(d.Email));

    internal void MarcarEnviada(ViaEnvioPedido por, string? destino, DateTimeOffset en)
    {
        (EnviadaEn, EnviadaPor, EnviadaA) = (en, por, Texto.Limpio(destino));
        Estado = Estado is EstadoOferta.SinEnviar ? EstadoOferta.Enviada : Estado;
    }

    internal void Registrar(DatosOferta d)
    {
        (Estado, MotivoDeclinada) = (EstadoOferta.Recibida, null);
        (Fecha, Referencia, ValidaHasta, PlazoDias) = (d.Fecha, Texto.Limpio(d.Referencia), d.ValidaHasta, d.PlazoDias);
        (Divisa, Cambio, CambioPactado) = (d.Moneda.Divisa, d.Moneda.Tasa, d.Moneda.Pactado);
        (FormaPagoId, FormaPagoNombre, Incoterm) = (d.FormaPagoId, Texto.Limpio(d.FormaPagoNombre), Texto.Limpio(d.Incoterm)?.ToUpperInvariant());
        (Portes, Observaciones) = (Redondeo.Dos(d.Portes), Texto.Limpio(d.Observaciones));
        _precios.Clear();
        _precios.AddRange(d.Precios.Select(p => new PrecioDeOferta(p)));
    }

    internal void Declinar(string? motivo)
    {
        QuitarRespuesta();
        (Estado, MotivoDeclinada) = (EstadoOferta.Declinada, Texto.Limpio(motivo));
    }

    /// <summary>Vuelve a esperar su oferta.</summary>
    internal void QuitarRespuesta()
    {
        Estado = EnviadaEn is null ? EstadoOferta.SinEnviar : EstadoOferta.Enviada;
        (Fecha, Referencia, ValidaHasta, PlazoDias) = (null, null, null, null);
        (Divisa, Cambio, CambioPactado) = (DivisasConocidas.Euro, 1m, false);
        (FormaPagoId, FormaPagoNombre, Incoterm, Portes, Observaciones, MotivoDeclinada) = (null, null, null, 0m, null, null);
        _precios.Clear();
    }

    internal void QuitarLinea(Guid lineaId) => _precios.RemoveAll(p => p.LineaId == lineaId);
}

internal static class Texto
{
    public static string? Limpio(string? texto) => string.IsNullOrWhiteSpace(texto) ? null : texto.Trim();
}
