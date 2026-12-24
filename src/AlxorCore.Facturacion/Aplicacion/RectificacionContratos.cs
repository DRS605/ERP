using System.Text.Json.Serialization;
using AlxorCore.Facturacion.Dominio;
using AlxorCore.Nucleo.Comun;

namespace AlxorCore.Facturacion.Aplicacion;

/// <summary>Datos para emitir una factura rectificativa que ocupa el lugar de otra.</summary>
/// <param name="Motivo">La explicación. Hace falta si no se dice la causa.</param>
/// <param name="Lineas">Cómo debe quedar la factura, entera.</param>
/// <param name="Causa">Por qué se rectifica: decide con qué clave y en qué periodo se declara. Null = otra, que se explica en el motivo.</param>
/// <param name="Tipo">La clave con la que se declara, si no es la que le toca a la causa.</param>
/// <param name="VuelveMercancia">Lo que ahora se vende de menos vuelve al almacén.</param>
public sealed record EmitirRectificativaComando(
    string? Motivo,
    IReadOnlyList<LineaComando> Lineas,
    DateOnly? FechaEmision = null,
    decimal? PorcentajeIrpf = null,
    string? Serie = null,
    CausaRectificacion? Causa = null,
    TipoRectificativa? Tipo = null,
    bool VuelveMercancia = true)
{
    /// <summary>Los suplidos que cambian y los nuevos. Los que no están se quedan como estaban.</summary>
    public IReadOnlyList<SuplidoRectificarComando>? Suplidos { get; init; }
}

/// <summary>Cómo ha de quedar un suplido de las facturas que se corrigen, o uno que no tenían.</summary>
/// <param name="Importe">El que ha de quedar, en la moneda de la factura. Cero lo quita.</param>
/// <param name="SuplidoId">El que se corrige. Null si es nuevo, y entonces la factura se ha de hacer entera.</param>
public sealed record SuplidoRectificarComando(decimal Importe, Guid? SuplidoId = null, string? Concepto = null, string? Justificante = null);

/// <summary>Cómo ha de quedar una línea de las facturas que se corrigen, o una que no tenían.</summary>
/// <param name="Cantidad">La que ha de quedar. Cero la quita.</param>
/// <param name="LineaId">La línea que se corrige. Null si es nueva.</param>
/// <param name="FacturaId">La factura de una línea nueva. Null si solo hay una o si es de todas: un descuento por lo que suman, que se escribe con el precio en negativo.</param>
/// <param name="Descripcion">La de una línea nueva o, si la factura se hace entera otra vez, la buena de una que ya estaba.</param>
/// <param name="PrecioUnitario">En la moneda de la factura. Null = el que tenía.</param>
/// <param name="PrecioEnUnidadPrecio">El precio de la unidad en la que se pactó (€/kg), en lugar del de cada unidad.</param>
/// <param name="Servicio">Una línea nueva sin artículo que es un servicio: no lleva recargo de equivalencia.</param>
public sealed record LineaRectificarComando(
    decimal Cantidad,
    Guid? LineaId = null,
    Guid? FacturaId = null,
    Guid? ProductoId = null,
    string? Descripcion = null,
    decimal? PrecioUnitario = null,
    decimal? PrecioEnUnidadPrecio = null,
    decimal? PorcentajeDescuento = null,
    string? CodigoIva = null,
    bool Servicio = false);

/// <summary>Datos para corregir una o varias facturas del mismo cliente.</summary>
/// <param name="Metodo">La factura entera como debe quedar (de una sola) o solo lo que cambia.</param>
/// <param name="Lineas">Las que cambian y las nuevas. Las que no están se quedan como estaban.</param>
/// <param name="PorcentajeIrpf">La retención que ha de llevar la factura entera. Lo que solo cambia lleva la de las facturas que corrige.</param>
/// <param name="VuelveMercancia">Lo que se vende de menos vuelve al almacén.</param>
public sealed record RectificarFacturasComando(
    IReadOnlyList<Guid> FacturaIds,
    MetodoRectificacion Metodo,
    IReadOnlyList<LineaRectificarComando> Lineas,
    CausaRectificacion? Causa = null,
    TipoRectificativa? Tipo = null,
    string? Motivo = null,
    DateOnly? FechaEmision = null,
    string? Serie = null,
    decimal? PorcentajeIrpf = null,
    bool VuelveMercancia = true)
{
    /// <summary>Los suplidos que cambian y los nuevos. Los que no están se quedan como estaban.</summary>
    public IReadOnlyList<SuplidoRectificarComando>? Suplidos { get; init; }
}

/// <summary>Una rectificativa que corrige a una factura, y en cuánto, en la moneda de la factura.</summary>
/// <param name="Cambia">Null si la sustituye entera.</param>
public sealed record CorreccionDeFactura(Guid Id, string Numero, DateOnly Fecha, MetodoRectificacion Metodo, ImportesFactura? Cambia)
{
    /// <summary>No corrige la venta: recupera su IVA porque el cliente no paga, o lo vuelve a repercutir.</summary>
    public bool DeImpago { get; init; }

    /// <summary>Si corrige a un ticket, la factura en la que se le ha dicho al cliente que se cambió por una. Null si no está en ninguna.</summary>
    public string? FacturaNumero { get; init; }

    public Guid? FacturaId { get; init; }

    public static CorreccionDeFactura De(Factura rectificativa, Guid facturaId)
    {
        ArgumentNullException.ThrowIfNull(rectificativa);
        var suya = rectificativa.Rectificadas.First(r => r.Id == facturaId);
        return new CorreccionDeFactura(rectificativa.Id, rectificativa.NumeroCompleto, rectificativa.FechaEmision, rectificativa.MetodoRectificacion ?? MetodoRectificacion.Sustitucion,
            suya.CambiaEnDivisa ?? suya.Cambia)
        {
            DeImpago = rectificativa.EsDeImpago,
            FacturaNumero = rectificativa.CanjeadaEnNumero,
            FacturaId = rectificativa.CanjeadaEnId,
        };
    }
}

/// <summary>Una línea de una factura como está hoy, para decir cómo ha de quedar. Los importes, en la moneda de la factura.</summary>
/// <param name="Facturada">La cantidad con la que se facturó, antes de corregirla.</param>
/// <param name="Cantidad">La que queda después de las rectificativas que ya tiene.</param>
public sealed record LineaPorRectificar(Guid Id, Guid? ProductoId, string Descripcion, decimal Facturada, decimal Cantidad, decimal PrecioUnitario, string? UnidadPrecio, decimal? PrecioEnUnidadPrecio,
    decimal FactorPrecio, decimal PorcentajeDescuento, string CodigoIva, decimal PorcentajeIva, decimal Base, string? AlbaranNumero, string? EntregadoANombre);

/// <summary>Una factura que se va a corregir, como está hoy.</summary>
/// <param name="Importes">Lo que suma con lo que ya le han corregido, en su moneda.</param>
public sealed record FacturaPorRectificar(Guid Id, string Numero, string Tipo, DateOnly FechaEmision, ImportesFactura Emitida, ImportesFactura Importes, bool ImpuestoPlasticoAparte,
    IReadOnlyList<CorreccionDeFactura> Correcciones, IReadOnlyList<LineaPorRectificar> Lineas)
{
    internal static FacturaPorRectificar De(FacturaVigente v) => new(v.Factura.Id, v.Factura.NumeroCompleto, v.Factura.TipoFactura.ToString(), v.Factura.FechaEmision,
        v.Factura.ImportesDivisa ?? v.Factura.Importes, v.ImportesDocumento, v.Factura.ImpuestoPlasticoAparte, v.Correcciones.Select(c => CorreccionDeFactura.De(c, v.Factura.Id)).ToList(),
        v.Lineas.Select(l => new LineaPorRectificar(l.Id, l.Linea.ProductoId, l.Linea.Descripcion, v.Factura.Lineas.FirstOrDefault(o => o.Id == l.Id)?.Cantidad ?? 0m, l.Cantidad, l.Linea.PrecioDocumento,
            l.Linea.UnidadPrecio, l.Linea.PrecioEnUnidadPrecio, l.Linea.FactorPrecio, l.Linea.PorcentajeDescuento, l.Linea.CodigoIva, l.Linea.PorcentajeIva, l.Base,
            v.Factura.Lineas.FirstOrDefault(o => o.Id == l.Id)?.AlbaranNumero, l.Linea.EntregadoANombre)).ToList())
    {
        Suplidos = v.Suplidos.Select(s => new SuplidoPorRectificar(s.Suplido.Id, s.Suplido.Concepto, s.Suplido.Justificante, s.Suplido.ImporteDocumento, s.Importe)).ToList(),
    };

    /// <summary>Lo que se pagó por cuenta del cliente.</summary>
    public IReadOnlyList<SuplidoPorRectificar> Suplidos { get; init; } = [];
}

/// <summary>Lo que hace falta para corregir unas facturas.</summary>
/// <param name="NoSePuedeRehacer">Por qué no se puede hacer la factura entera otra vez. Null si se puede.</param>
/// <param name="Cambio">Las unidades que se dan por un euro.</param>
/// <param name="DeTicket">Se corrige con la clave R5.</param>
public sealed record RectificacionPropuesta(Guid? ClienteId, string ClienteNombre, string? ClienteNif, string Divisa, decimal Cambio, decimal PorcentajeIrpf, bool DeTicket, string Serie, string? NoSePuedeRehacer,
    IReadOnlyList<FacturaPorRectificar> Facturas);

/// <summary>Un suplido de una factura que se va a corregir.</summary>
/// <param name="Facturado">El de la factura al emitirla, en su moneda.</param>
/// <param name="Importe">El que queda hoy.</param>
public sealed record SuplidoPorRectificar(Guid Id, string Concepto, string? Justificante, decimal Facturado, decimal Importe);

/// <summary>Una línea de la rectificativa que se está escribiendo.</summary>
/// <param name="FacturaNumero">La factura que corrige, si corrige varias. Null si es de todas.</param>
public sealed record LineaRectificativaPrevista(string Descripcion, decimal Cantidad, decimal PrecioUnitario, string? UnidadPrecio, decimal? PrecioEnUnidadPrecio, decimal PorcentajeDescuento,
    decimal PorcentajeIva, decimal Base, string? FacturaNumero);

/// <summary>Cómo quedaría la rectificativa, en la moneda de las facturas.</summary>
/// <param name="FechaDevengo">En la declaración de ese día va lo que cambia.</param>
/// <param name="Antes">Lo que suman hoy las facturas que corrige.</param>
/// <param name="Despues">Lo que sumarán.</param>
/// <param name="QuitaMercancia">Se vende mercancía de menos: hay que decir si vuelve al almacén.</param>
public sealed record RectificativaPrevista(string Serie, string Tipo, DateOnly FechaEmision, DateOnly FechaOperacion, DateOnly FechaDevengo, IReadOnlyList<LineaRectificativaPrevista> Lineas,
    ImportesFactura Importes, ImportesFactura Antes, ImportesFactura Despues, IReadOnlyList<LineaCuadroImpuestos> Impuestos, bool QuitaMercancia, string Divisa, IReadOnlyList<string> Avisos)
{
    /// <summary>Lo que cambia: negativo si el cliente paga de menos.</summary>
    public ImportesFactura Diferencia => Despues.Menos(Antes);

    /// <summary>Lo pagado por cuenta del cliente que lleva: entero si la rectificativa va entera, o lo que cambia.</summary>
    public IReadOnlyList<SuplidoDto> Suplidos { get; init; } = [];

    [JsonIgnore]
    public bool EnEuros => Divisa == DivisasConocidas.Euro;
}
