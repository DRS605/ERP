using AlxorCore.Nucleo.Comun;
using AlxorCore.Nucleo.Dominio;
using AlxorCore.Nucleo.Resultados;
using AlxorCore.Nucleo.Tiempo;

namespace AlxorCore.Facturacion.Dominio;

/// <summary>Por dónde va un albarán de venta.</summary>
public enum EstadoAlbaranVenta
{
    /// <summary>Entregado con alguna línea sin precio: hasta fijarlo no se puede facturar.</summary>
    PendienteValorar = 1,

    /// <summary>Entregado y con todos sus precios: falta facturarlo.</summary>
    PendienteFacturar = 2,

    /// <summary>Se ha facturado una parte.</summary>
    FacturadoParcial = 3,

    /// <summary>Facturado del todo.</summary>
    Facturado = 4,

    /// <summary>Cerrado sin facturar lo que quedaba (muestras, garantía…), con su motivo. Se puede reabrir.</summary>
    SinFactura = 5,

    /// <summary>Anulado: la mercancía volvió al almacén. Conserva su número.</summary>
    Anulado = 6,
}

/// <summary>Los datos de una línea nueva de albarán.</summary>
/// <param name="PrecioUnitario">Null = por fijar: se entrega ahora y se valora después.</param>
/// <param name="CosteUnitario">El coste del artículo el día de la entrega, para el margen. Null = no se conoce.</param>
/// <param name="PedidoId">El pedido del que sale, si sale de uno.</param>
/// <param name="LineaPedidoId">La línea de ese pedido.</param>
public sealed record NuevaLineaAlbaran(Guid? ProductoId, string Descripcion, decimal Cantidad, decimal? PrecioUnitario, decimal PorcentajeDescuento, string CodigoIva,
    decimal? CosteUnitario = null, Guid? PedidoId = null, Guid? LineaPedidoId = null, InstantaneaDeLinea? Instantanea = null);

/// <summary>El precio de una línea del albarán.</summary>
/// <param name="PrecioUnitario">Null = por fijar.</param>
public sealed record PrecioDeLineaAlbaran(Guid LineaId, decimal? PrecioUnitario, decimal PorcentajeDescuento, string CodigoIva);

/// <summary>Línea de un albarán de venta: lo entregado, a qué precio y cuánto de ello se ha facturado ya.</summary>
public sealed class LineaAlbaranVenta
{
    private LineaAlbaranVenta()
    {
        Descripcion = null!;
        CodigoIva = null!;
    }

    internal LineaAlbaranVenta(Guid id, int orden, NuevaLineaAlbaran datos)
    {
        Id = id;
        Orden = orden;
        PedidoId = datos.PedidoId;
        LineaPedidoId = datos.LineaPedidoId;
        ProductoId = datos.ProductoId;
        Descripcion = datos.Descripcion?.Trim() ?? string.Empty;
        Cantidad = datos.Cantidad;
        CosteUnitario = datos.CosteUnitario;
        CodigoIva = null!;
        FijarPrecio(datos.PrecioUnitario, datos.PorcentajeDescuento, datos.CodigoIva);
        (Kit, ReferenciaCliente) = datos.Instantanea ?? new InstantaneaDeLinea();
    }

    public Guid Id { get; private set; }

    /// <summary>Puesto de la línea en el albarán, desde 1. Cero en los que se guardaron sin él.</summary>
    public int Orden { get; private set; }

    /// <summary>El pedido del que sale la línea. Null si no sale de ninguno.</summary>
    public Guid? PedidoId { get; private set; }

    public Guid? LineaPedidoId { get; private set; }

    public Guid? ProductoId { get; private set; }

    public string Descripcion { get; private set; }

    public decimal Cantidad { get; private set; }

    /// <summary>Precio de una unidad, sin IVA. Null = por fijar.</summary>
    public decimal? PrecioUnitario { get; private set; }

    public decimal PorcentajeDescuento { get; private set; }

    public string CodigoIva { get; private set; }

    /// <summary>El coste del artículo el día de la entrega. Null si no se conoce.</summary>
    public decimal? CosteUnitario { get; private set; }

    public decimal CantidadFacturada { get; private set; }

    /// <summary>Lo entregado que aún no se ha facturado.</summary>
    public decimal PendienteFacturar => Math.Max(0m, Cantidad - CantidadFacturada);

    /// <summary>Lo que vale la línea sin IVA, con su descuento. Cero si le falta el precio.</summary>
    public decimal Base => BaseDe(Cantidad);

    /// <summary>Lo que valen esas unidades, redondeado como en la factura.</summary>
    public decimal BaseDe(decimal unidades) => Redondeo.Dos(unidades * (PrecioUnitario ?? 0m) * (1m - (PorcentajeDescuento / 100m)));

    /// <summary>Lo que llevaba el kit al pedirlo, si el artículo es un kit: es lo que se ha entregado.</summary>
    public KitDeLinea? Kit { get; private set; }

    /// <summary>El código que le da el cliente al artículo.</summary>
    public string? ReferenciaCliente { get; private set; }

    public InstantaneaDeLinea Instantanea() => new(Kit, ReferenciaCliente);

    /// <summary>El plástico que lleva cada unidad, para el impuesto sobre los envases. Vacío si no lleva.</summary>
    public IReadOnlyList<PlasticoDeLinea> Plastico { get; private set; } = [];

    internal void FijarPlastico(IReadOnlyList<PlasticoDeLinea> plastico) => Plastico = plastico;

    internal void FijarPrecio(decimal? precio, decimal descuento, string? codigoIva)
    {
        PrecioUnitario = precio is { } p ? Redondeo.PrecioLinea(p) : null;
        PorcentajeDescuento = descuento;
        CodigoIva = string.IsNullOrWhiteSpace(codigoIva) ? Impuesto.IvaGeneral.Codigo : codigoIva.Trim();
    }

    internal void Facturar(decimal cantidad) => CantidadFacturada = Math.Max(0m, Math.Round(CantidadFacturada + cantidad, 3, MidpointRounding.AwayFromZero));

    /// <summary>Lo que ha salido del almacén: el artículo o, si es un kit, sus componentes.</summary>
    public IEnumerable<(Guid ProductoId, decimal Cantidad)> Mercancia => MercanciaDeLinea.De(ProductoId, Kit, Cantidad);
}

/// <summary>Lo que una factura facturó de una línea del albarán. Si se anula, el albarán deshace exactamente esto.</summary>
public sealed class FacturacionAlbaranVenta
{
    private FacturacionAlbaranVenta()
    {
    }

    internal FacturacionAlbaranVenta(Guid id, int orden, Guid facturaId, Guid lineaAlbaranId, decimal cantidad)
    {
        Id = id;
        Orden = orden;
        FacturaId = facturaId;
        LineaAlbaranId = lineaAlbaranId;
        Cantidad = cantidad;
    }

    public Guid Id { get; private set; }

    /// <summary>Número de orden de la factura dentro del albarán (1 = la primera); igual en todas sus líneas.</summary>
    public int Orden { get; private set; }

    public Guid FacturaId { get; private set; }

    public Guid LineaAlbaranId { get; private set; }

    public decimal Cantidad { get; private set; }
}

/// <summary>
/// Albarán de venta: lo que se ha entregado a un cliente, a qué precio y qué falta por facturar. Es la salida real del almacén
/// —la factura que se haga de él ya no lo descuenta— y de él, solo o con otros del mismo cliente, sale la factura.
/// </summary>
public sealed class AlbaranVenta : RaizAgregadoEmpresa<Guid>
{
    private readonly List<LineaAlbaranVenta> _lineas = new();
    private readonly List<FacturacionAlbaranVenta> _facturaciones = new();

    private AlbaranVenta(Guid id)
        : base(id, Guid.Empty)
    {
        ClienteNombre = null!;
    }

    private AlbaranVenta(Guid id, Guid empresaId, Guid clienteId, string clienteNombre, int numero, DateOnly fecha, string? referencia, string? serie, DateTimeOffset ahora)
        : base(id, empresaId)
    {
        ContableId = id;
        ClienteId = clienteId;
        ClienteNombre = clienteNombre;
        Numero = numero;
        Fecha = fecha;
        Referencia = Recortar(referencia, LongitudMaximaReferencia);
        Serie = string.IsNullOrWhiteSpace(serie) ? null : serie.Trim().ToUpperInvariant();
        CreadoEn = ahora;
    }

    /// <summary>El pedido del que sale, cuando sale de uno solo. Null si es de varios o de ninguno.</summary>
    public Guid? PedidoId { get; private set; }

    public Guid ClienteId { get; private set; }

    public string ClienteNombre { get; private set; }

    public int Numero { get; private set; }

    public DateOnly Fecha { get; private set; }

    public string? Serie { get; private set; }

    public string NumeroCompleto => Serie is { Length: > 0 } ? $"{Serie}{Fecha.Year}/{Numero:D5}" : Numero.ToString(System.Globalization.CultureInfo.InvariantCulture);

    /// <summary>Referencia libre del albarán: el número de pedido que da el cliente, por ejemplo.</summary>
    public string? Referencia { get; private set; }

    public DateTimeOffset CreadoEn { get; private set; }

    public EstadoAlbaranVenta Estado { get; private set; } = EstadoAlbaranVenta.PendienteFacturar;

    /// <summary>Por qué se anuló o por qué no se factura lo que quedaba.</summary>
    public string? MotivoCierre { get; private set; }

    /// <summary>Cuándo se anuló o se cerró sin factura.</summary>
    public DateTimeOffset? CerradoEn { get; private set; }

    /// <summary>
    /// Con qué identificador va a Contabilidad. Empieza siendo el del albarán y cambia cada vez que hay que contabilizarlo de nuevo, porque
    /// Contabilidad admite cada documento una sola vez.
    /// </summary>
    public Guid ContableId { get; private set; }

    // ----------------------------------------------------------------- Cabecera de gestión
    // El albarán es el documento de entrega: lleva su propia cabecera comercial y logística, que la
    // factura hereda al facturarse. Son dimensiones informativas (no alteran importes ni stock).
    public const int LongitudMaximaTexto = 120;
    public const int LongitudMaximaReferencia = 200;
    public const int LongitudMaximaMotivo = 300;
    public const int LongitudMaximaDireccionEnvio = 300;
    public const int LongitudMaximaObservaciones = 1000;

    /// <summary>Comercial/agente al que se atribuye la entrega (snapshot). Null = sin comercial.</summary>
    public Guid? ComercialId { get; private set; }

    /// <summary>Nombre del comercial en el momento de la entrega (para el documento y los listados).</summary>
    public string? ComercialNombre { get; private set; }

    /// <summary>Almacén de salida de la mercancía entregada (dimensión logística). Null = sin almacén.</summary>
    public Guid? AlmacenId { get; private set; }

    /// <summary>Nombre del almacén de salida (para el documento y los listados). Null = sin almacén.</summary>
    public string? AlmacenNombre { get; private set; }

    /// <summary>
    /// Dirección de envío (lugar de entrega) cuando difiere de la dirección fiscal del cliente. Texto libre;
    /// si está vacío, la entrega se hace en la dirección fiscal.
    /// </summary>
    public string? DireccionEnvio { get; private set; }

    /// <summary>Condición de entrega (Incoterms 2020, p. ej. «EXW», «CIF»). Null = sin indicar.</summary>
    public string? Incoterm { get; private set; }

    /// <summary>Transportista de la expedición (snapshot). Null = sin transportista.</summary>
    public Guid? TransportistaId { get; private set; }

    /// <summary>Nombre del transportista (para el documento y los listados). Null = sin transportista.</summary>
    public string? TransportistaNombre { get; private set; }

    /// <summary>Condición de portes (quién paga el transporte). Informativa.</summary>
    public PortesFactura Portes { get; private set; }

    /// <summary>Matrícula del vehículo de la expedición. Null = sin indicar.</summary>
    public string? Matricula { get; private set; }

    /// <summary>Nombre del conductor de la expedición. Null = sin indicar.</summary>
    public string? Conductor { get; private set; }

    /// <summary>Fecha de salida de la mercancía del almacén. Null = sin indicar.</summary>
    public DateOnly? FechaSalida { get; private set; }

    /// <summary>Fecha de llegada prevista/real al destino. Null = sin indicar.</summary>
    public DateOnly? FechaLlegada { get; private set; }

    /// <summary>Centro de coste al que se imputa la entrega (dimensión analítica). Null = sin centro.</summary>
    public Guid? CentroCosteId { get; private set; }

    /// <summary>Observaciones del albarán, que se imprimen en el documento. Opcional.</summary>
    public string? Observaciones { get; private set; }

    /// <summary>Notas para la casa: no se imprimen ni las ve el cliente.</summary>
    public string? NotasInternas { get; private set; }

    /// <summary>Bultos de la expedición. Null = sin indicar.</summary>
    public int? Bultos { get; private set; }

    /// <summary>Peso bruto de la expedición, en kilos. Null = sin indicar.</summary>
    public decimal? PesoKg { get; private set; }

    /// <summary>Fija el comercial de la entrega (id y nombre). Null/vacío = sin comercial.</summary>
    public void EstablecerComercial(Guid? comercialId, string? nombre)
    {
        if (comercialId is { } c && c != Guid.Empty)
        {
            ComercialId = c;
            ComercialNombre = Recortar(nombre, LongitudMaximaTexto);
        }
        else
        {
            ComercialId = null;
            ComercialNombre = null;
        }
    }

    /// <summary>Fija el almacén de salida (id y nombre) y la dirección de envío de la entrega.</summary>
    public void EstablecerEnvio(Guid? almacenId, string? almacenNombre, string? direccionEnvio)
    {
        if (almacenId is { } a && a != Guid.Empty)
        {
            AlmacenId = a;
            AlmacenNombre = Recortar(almacenNombre, LongitudMaximaTexto);
        }
        else
        {
            AlmacenId = null;
            AlmacenNombre = null;
        }

        DireccionEnvio = Recortar(direccionEnvio, LongitudMaximaDireccionEnvio);
    }

    /// <summary>Fija la condición de entrega: Incoterm, transportista de la expedición y condición de portes.</summary>
    public void EstablecerExpedicion(string? incoterm, Guid? transportistaId, string? transportistaNombre, PortesFactura portes)
    {
        var codigo = incoterm?.Trim().ToUpperInvariant();
        Incoterm = !string.IsNullOrWhiteSpace(codigo) && Factura.IncotermsValidos.Contains(codigo) ? codigo : null;

        if (transportistaId is { } t && t != Guid.Empty)
        {
            TransportistaId = t;
            TransportistaNombre = Recortar(transportistaNombre, LongitudMaximaTexto);
        }
        else
        {
            TransportistaId = null;
            TransportistaNombre = null;
        }

        Portes = portes;
    }

    /// <summary>Fija los datos físicos del transporte: matrícula, conductor y fechas de salida/llegada.</summary>
    public void EstablecerTransporte(string? matricula, string? conductor, DateOnly? fechaSalida, DateOnly? fechaLlegada)
    {
        Matricula = Recortar(matricula, LongitudMaximaTexto);
        Conductor = Recortar(conductor, LongitudMaximaTexto);
        FechaSalida = fechaSalida;
        FechaLlegada = fechaLlegada;
    }

    /// <summary>Imputa la entrega a un centro de coste. Null/vacío = sin centro.</summary>
    public void EstablecerCentroCoste(Guid? centroCosteId) =>
        CentroCosteId = centroCosteId is { } c && c != Guid.Empty ? c : null;

    /// <summary>Fija las observaciones del albarán (se recortan a su longitud máxima).</summary>
    public void EstablecerObservaciones(string? observaciones) =>
        Observaciones = Recortar(observaciones, LongitudMaximaObservaciones);

    public void EstablecerNotasInternas(string? notas) => NotasInternas = Recortar(notas, LongitudMaximaObservaciones);

    public void EstablecerReferencia(string? referencia) => Referencia = Recortar(referencia, LongitudMaximaReferencia);

    /// <summary>Fija los bultos y el peso bruto de la expedición. Cero o menos = sin indicar.</summary>
    public void EstablecerBultos(int? bultos, decimal? pesoKg)
    {
        Bultos = bultos > 0 ? bultos : null;
        PesoKg = pesoKg > 0m ? Math.Round(pesoKg.Value, 3, MidpointRounding.AwayFromZero) : null;
    }

    /// <summary>Lo que el albarán dice del impuesto sobre los envases de plástico. Null = nada que decir.</summary>
    public string? MencionPlastico { get; private set; }

    /// <summary>Fija el plástico de cada línea, en su orden, y lo que se dice de él.</summary>
    public void EstablecerPlastico(IReadOnlyList<IReadOnlyList<PlasticoDeLinea>> plastico, string? mencion)
    {
        ArgumentNullException.ThrowIfNull(plastico);
        foreach (var (linea, suyo) in Lineas.Zip(plastico))
        {
            linea.FijarPlastico(suyo);
        }

        MencionPlastico = Recortar(mencion, Factura.LongitudMaximaMencionPlastico);
    }

    private static string? Recortar(string? valor, int max)
    {
        if (string.IsNullOrWhiteSpace(valor))
        {
            return null;
        }

        var limpio = valor.Trim();
        return limpio.Length > max ? limpio[..max] : limpio;
    }

    public IReadOnlyList<LineaAlbaranVenta> Lineas => _lineas.OrderBy(l => l.Orden).ToList();

    /// <summary>Lo que cada factura facturó de cada línea (un albarán puede facturarse en varias veces).</summary>
    public IReadOnlyList<FacturacionAlbaranVenta> Facturaciones => _facturaciones;

    /// <summary>Las facturas en las que va, sin repetir y en orden.</summary>
    public IReadOnlyList<Guid> FacturaIds => _facturaciones.OrderBy(f => f.Orden).Select(f => f.FacturaId).Distinct().ToList();

    /// <summary>Los pedidos de los que sale, en el orden de sus líneas.</summary>
    public IReadOnlyList<Guid> PedidoIds => Lineas.Select(l => l.PedidoId).OfType<Guid>().Distinct().ToList();

    /// <summary>Lo que vale lo entregado, sin IVA.</summary>
    public decimal Base => Redondeo.Dos(_lineas.Sum(l => l.Base));

    /// <summary>Lo que vale lo entregado y sin facturar, sin IVA. Cero si ya no se va a facturar.</summary>
    public decimal BasePendiente => AdmiteFactura ? Redondeo.Dos(_lineas.Sum(l => l.BaseDe(l.PendienteFacturar))) : 0m;

    /// <summary>Le queda algo por facturar, tenga o no todos sus precios.</summary>
    public bool AdmiteFactura => Estado is EstadoAlbaranVenta.PendienteValorar or EstadoAlbaranVenta.PendienteFacturar or EstadoAlbaranVenta.FacturadoParcial;

    public static Resultado<AlbaranVenta> Crear(Guid empresaId, Guid clienteId, string clienteNombre, int numero, DateOnly fecha, string? referencia,
        IReadOnlyList<NuevaLineaAlbaran> lineas, IReloj reloj, string? serie = null)
    {
        ArgumentNullException.ThrowIfNull(reloj);
        ArgumentNullException.ThrowIfNull(lineas);
        if (lineas.Count == 0)
        {
            return Resultado.Fallo<AlbaranVenta>(Error.Validacion("albaranventa.sin_lineas", "El albarán necesita al menos una línea entregada."));
        }

        foreach (var l in lineas)
        {
            if (l.Cantidad <= 0m)
            {
                return Resultado.Fallo<AlbaranVenta>(Error.Validacion("albaranventa.cantidad", $"La cantidad de «{l.Descripcion}» debe ser mayor que cero."));
            }

            if (PrecioNoValido(l.PrecioUnitario, l.PorcentajeDescuento, l.Descripcion) is { } noVale)
            {
                return Resultado.Fallo<AlbaranVenta>(noVale);
            }
        }

        var albaran = new AlbaranVenta(Guid.NewGuid(), empresaId, clienteId, clienteNombre?.Trim() ?? string.Empty, numero, fecha, referencia, serie, reloj.AhoraUtc);
        foreach (var l in lineas)
        {
            albaran._lineas.Add(new LineaAlbaranVenta(Guid.NewGuid(), albaran._lineas.Count + 1, l));
        }

        albaran.PedidoId = albaran.PedidoIds is [var unico] && albaran._lineas.All(l => l.PedidoId is not null) ? unico : null;
        albaran.RecalcularEstado();
        return Resultado.Ok(albaran);
    }

    private static Error? PrecioNoValido(decimal? precio, decimal descuento, string descripcion) =>
        precio < 0m ? Error.Validacion("albaranventa.precio", $"El precio de «{descripcion}» no puede ser negativo.")
        : descuento is < 0m or > 100m ? Error.Validacion("albaranventa.descuento", $"El descuento de «{descripcion}» ha de estar entre 0 y 100.")
        : null;

    /// <summary>¿Se pueden cambiar sus datos? Lo facturado, lo anulado y lo cerrado sin factura ya no se tocan.</summary>
    public Resultado PuedeCambiarse() => Estado switch
    {
        EstadoAlbaranVenta.Facturado => Resultado.Fallo(Error.Conflicto("albaranventa.facturado", "El albarán ya está facturado: para cambiarlo hay que anular antes su factura.")),
        EstadoAlbaranVenta.Anulado => Resultado.Fallo(Error.Conflicto("albaranventa.anulado", "El albarán está anulado.")),
        EstadoAlbaranVenta.SinFactura => Resultado.Fallo(Error.Conflicto("albaranventa.cerrado", "El albarán está cerrado sin factura: ábrelo antes de cambiarlo.")),
        _ => Resultado.Ok(),
    };

    /// <summary>Cambia el precio, el descuento o el IVA de las líneas que aún no se han facturado.</summary>
    /// <returns>Si ha cambiado algo.</returns>
    public Resultado<bool> CambiarPrecios(IReadOnlyList<PrecioDeLineaAlbaran> precios)
    {
        ArgumentNullException.ThrowIfNull(precios);
        if (PuedeCambiarse() is { EsFallo: true } no)
        {
            return Resultado.Fallo<bool>(no.Error);
        }

        var cambios = new List<(LineaAlbaranVenta Linea, PrecioDeLineaAlbaran Precio)>();
        foreach (var p in precios)
        {
            var linea = _lineas.SingleOrDefault(l => l.Id == p.LineaId);
            if (linea is null)
            {
                return Resultado.Fallo<bool>(Error.Validacion("albaranventa.linea_desconocida", "Una de las líneas no es de este albarán."));
            }

            if (PrecioNoValido(p.PrecioUnitario, p.PorcentajeDescuento, linea.Descripcion) is { } noVale)
            {
                return Resultado.Fallo<bool>(noVale);
            }

            var igual = (p.PrecioUnitario is { } x ? Redondeo.PrecioLinea(x) : (decimal?)null) == linea.PrecioUnitario && p.PorcentajeDescuento == linea.PorcentajeDescuento
                && (string.IsNullOrWhiteSpace(p.CodigoIva) || string.Equals(p.CodigoIva.Trim(), linea.CodigoIva, StringComparison.OrdinalIgnoreCase));
            if (igual)
            {
                continue;
            }

            if (linea.CantidadFacturada > 0m)
            {
                return Resultado.Fallo<bool>(Error.Conflicto("albaranventa.linea_facturada", $"«{linea.Descripcion}» ya se ha facturado en parte: su precio no se puede cambiar."));
            }

            cambios.Add((linea, p));
        }

        foreach (var (linea, p) in cambios)
        {
            linea.FijarPrecio(p.PrecioUnitario, p.PorcentajeDescuento, string.IsNullOrWhiteSpace(p.CodigoIva) ? linea.CodigoIva : p.CodigoIva);
        }

        RecalcularEstado();
        return Resultado.Ok(cambios.Count > 0);
    }

    /// <summary>Comprueba que se puede facturar: que le queda algo y que ya tiene todos sus precios.</summary>
    public Resultado PuedeFacturarse() => Estado switch
    {
        EstadoAlbaranVenta.PendienteFacturar or EstadoAlbaranVenta.FacturadoParcial when _lineas.All(l => l.PrecioUnitario is not null) => Resultado.Ok(),
        EstadoAlbaranVenta.Facturado => Resultado.Fallo(Error.Conflicto("albaranventa.facturado", $"El albarán {NumeroCompleto} ya está facturado.")),
        EstadoAlbaranVenta.Anulado => Resultado.Fallo(Error.Conflicto("albaranventa.anulado", $"El albarán {NumeroCompleto} está anulado.")),
        EstadoAlbaranVenta.SinFactura => Resultado.Fallo(Error.Conflicto("albaranventa.cerrado", $"El albarán {NumeroCompleto} está cerrado sin factura: ábrelo si hay que facturarlo.")),
        _ => Resultado.Fallo(Error.Conflicto("albaranventa.sin_valorar", $"El albarán {NumeroCompleto} tiene líneas sin precio: ponlo antes de facturarlo.")),
    };

    /// <summary>Anota lo que una factura ha facturado de sus líneas.</summary>
    public Resultado Facturar(Guid facturaId, IReadOnlyList<(Guid LineaId, decimal Cantidad)> lineas)
    {
        ArgumentNullException.ThrowIfNull(lineas);
        if (PuedeFacturarse() is { EsFallo: true } no)
        {
            return no;
        }

        foreach (var (lineaId, cantidad) in lineas)
        {
            var linea = _lineas.SingleOrDefault(l => l.Id == lineaId);
            if (linea is null || cantidad <= 0m || cantidad > linea.PendienteFacturar)
            {
                return Resultado.Fallo(Error.Validacion("albaranventa.factura_invalida", $"Lo que se quiere facturar no cuadra con lo pendiente del albarán {NumeroCompleto}."));
            }
        }

        var orden = _facturaciones.Count == 0 ? 1 : _facturaciones.Max(f => f.Orden) + 1;
        foreach (var (lineaId, cantidad) in lineas)
        {
            _lineas.Single(l => l.Id == lineaId).Facturar(cantidad);
            _facturaciones.Add(new FacturacionAlbaranVenta(Guid.NewGuid(), orden, facturaId, lineaId, cantidad));
        }

        RecalcularEstado();
        return Resultado.Ok();
    }

    /// <summary>
    /// Deshace una factura anulada: lo que facturó vuelve a estar pendiente. Si el resto se había cerrado sin factura, hay que reabrirlo antes.
    /// </summary>
    public bool LiberarFactura(Guid facturaId)
    {
        var suyas = _facturaciones.Where(f => f.FacturaId == facturaId).ToList();
        foreach (var f in suyas)
        {
            _lineas.SingleOrDefault(l => l.Id == f.LineaAlbaranId)?.Facturar(-f.Cantidad);
            _facturaciones.Remove(f);
        }

        if (suyas.Count > 0)
        {
            RecalcularEstado();
        }

        return suyas.Count > 0;
    }

    /// <summary>Da por cerrado lo que queda sin facturar: no se va a cobrar.</summary>
    public Resultado CerrarSinFactura(string? motivo, DateTimeOffset ahora)
    {
        if (PuedeCambiarse() is { EsFallo: true } no)
        {
            return no;
        }

        if (string.IsNullOrWhiteSpace(motivo))
        {
            return Resultado.Fallo(Error.Validacion("albaranventa.sin_motivo", "Indica por qué no se factura."));
        }

        Estado = EstadoAlbaranVenta.SinFactura;
        MotivoCierre = Recortar(motivo, LongitudMaximaMotivo);
        CerradoEn = ahora;
        return Resultado.Ok();
    }

    /// <summary>Vuelve a dejar pendiente de facturar lo que se había cerrado sin factura.</summary>
    public Resultado Reabrir()
    {
        if (Estado is not EstadoAlbaranVenta.SinFactura)
        {
            return Resultado.Fallo(Error.Conflicto("albaranventa.no_cerrado", "El albarán no está cerrado sin factura."));
        }

        Estado = EstadoAlbaranVenta.PendienteFacturar;
        MotivoCierre = null;
        CerradoEn = null;
        RecalcularEstado();
        return Resultado.Ok();
    }

    /// <summary>Anula el albarán. No se puede si alguna de sus líneas ya va en una factura.</summary>
    public Resultado Anular(string? motivo, DateTimeOffset ahora)
    {
        if (Estado is EstadoAlbaranVenta.Anulado)
        {
            return Resultado.Fallo(Error.Conflicto("albaranventa.anulado", "El albarán ya está anulado."));
        }

        if (_lineas.Any(l => l.CantidadFacturada > 0m))
        {
            return Resultado.Fallo(Error.Conflicto("albaranventa.facturado", "El albarán tiene líneas facturadas: anula antes su factura."));
        }

        if (string.IsNullOrWhiteSpace(motivo))
        {
            return Resultado.Fallo(Error.Validacion("albaranventa.sin_motivo", "Indica por qué se anula."));
        }

        Estado = EstadoAlbaranVenta.Anulado;
        MotivoCierre = Recortar(motivo, LongitudMaximaMotivo);
        CerradoEn = ahora;
        return Resultado.Ok();
    }

    /// <summary>Le da otro identificador contable, para volver a contabilizarlo con lo que vale ahora.</summary>
    /// <returns>El que tenía: el asiento que hay que deshacer.</returns>
    public Guid RenovarContable()
    {
        var anterior = ContableId;
        ContableId = Guid.NewGuid();
        return anterior;
    }

    private void RecalcularEstado()
    {
        if (Estado is EstadoAlbaranVenta.Anulado or EstadoAlbaranVenta.SinFactura)
        {
            return;
        }

        Estado = _lineas.All(l => l.PendienteFacturar <= 0m) ? EstadoAlbaranVenta.Facturado
            : _lineas.Any(l => l.PrecioUnitario is null) ? EstadoAlbaranVenta.PendienteValorar
            : _lineas.Any(l => l.CantidadFacturada > 0m) ? EstadoAlbaranVenta.FacturadoParcial
            : EstadoAlbaranVenta.PendienteFacturar;
    }
}
