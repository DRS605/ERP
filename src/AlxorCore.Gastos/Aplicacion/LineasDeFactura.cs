using AlxorCore.Terceros.Dominio;
using System.Text.Json.Serialization;
using AlxorCore.Catalogo.Aplicacion;
using AlxorCore.Catalogo.Dominio;
using AlxorCore.Gastos.Dominio;
using AlxorCore.Nucleo.Aplicacion;
using AlxorCore.Nucleo.Comun;
using AlxorCore.Nucleo.Resultados;
using AlxorCore.Organizacion.Aplicacion.Puertos;
using AlxorCore.Terceros.Aplicacion;

namespace AlxorCore.Gastos.Aplicacion;

/// <summary>Una línea de una factura de compra, tal como se pide. Los importes, sin IVA y en la moneda de la factura.</summary>
/// <param name="Descripcion">Null = el nombre del artículo.</param>
/// <param name="CodigoIva">Null = el que le toca por el proveedor y el artículo.</param>
public sealed record LineaFacturaCompraComando(string? Descripcion, decimal Cantidad, decimal PrecioUnitario, string? CodigoIva = null)
{
    /// <summary>La línea que ya estaba en la factura. Null = nueva.</summary>
    public Guid? Id { get; init; }

    public Guid? ProductoId { get; init; }

    public string? Unidad { get; init; }

    public string? ReferenciaProveedor { get; init; }

    public decimal Descuento { get; init; }

    public decimal Descuento2 { get; init; }

    /// <summary>Lo que suma la línea, si no es la cantidad por el precio con sus descuentos.</summary>
    public decimal? Importe { get; init; }

    /// <summary>El tipo al que la empresa autoliquida la cuota de una adquisición intracomunitaria o de una inversión del sujeto pasivo. Null = el del artículo o el general.</summary>
    public decimal? PorcentajeAutoliquidado { get; init; }

    /// <summary>Null = toda la cuota, o nada si la empresa está en recargo de equivalencia.</summary>
    public decimal? PorcentajeDeducible { get; init; }

    /// <summary>Lleva recargo de equivalencia. Null = si la empresa está en ese régimen y la línea es de un artículo que no es un servicio.</summary>
    public bool? ConRecargo { get; init; }

    /// <summary>Null = la que digan el artículo, su familia, el proveedor o las reglas de contabilización.</summary>
    public string? Cuenta { get; init; }

    /// <summary>Null = el de la factura o el del artículo.</summary>
    public Guid? CentroCosteId { get; init; }

    /// <summary>En una compra a otro país de la Unión, si es un servicio (clave I del modelo 349) o mercancía (clave A). Null = según el artículo o la cuenta de gasto.</summary>
    public bool? Servicio { get; init; }

    public bool Suplido { get; init; }

    /// <summary>La línea del albarán de compra que factura: el artículo y la unidad son los de ella.</summary>
    public Guid? LineaAlbaranId { get; init; }

    /// <summary>La línea del pedido de compra que factura, de lo que no se ha recibido.</summary>
    public Guid? LineaPedidoId { get; init; }

    /// <summary>El concepto adicional de un albarán o de un pedido de compra que factura.</summary>
    public Guid? ConceptoId { get; init; }

    /// <summary>Los conceptos adicionales de ventas y compras que se le pagan con ella al acreedor. Null = los que ya tuviera la línea.</summary>
    public IReadOnlyList<ConceptoALiquidar>? Liquida { get; init; }

    /// <summary>Los mismos, ya comprobados.</summary>
    [JsonIgnore]
    public IReadOnlyList<ConceptoLiquidado> Liquidados { get; init; } = [];

    /// <summary>Los albaranes de compra a cuyo coste se carga. Null = los que ya tuviera la línea; sin albaranes, a ninguno.</summary>
    public ImputacionCosteComando? Imputa { get; init; }

    /// <summary>La misma, ya comprobada. La pone el módulo de Compras.</summary>
    [JsonIgnore]
    public ImputacionCoste? Imputado { get; init; }

    /// <summary>En una rectificativa, la línea de la factura rectificada que corrige: el artículo es el suyo y, si no se indican, también su impuesto, su cuenta y su centro de coste.</summary>
    public Guid? RectificaLineaId { get; init; }

    /// <summary>En una rectificativa, la línea de la devolución a proveedor que abona. Null al corregirla = la que tuviera.</summary>
    public Guid? LineaDevolucionId { get; init; }

    /// <summary>La misma con su factura, ya comprobada.</summary>
    [JsonIgnore]
    public LineaRectificada? Rectificada { get; init; }

    /// <summary>De qué línea de un albarán o de un pedido viene. Lo pone el módulo de Compras.</summary>
    [JsonIgnore]
    public OrigenLineaGasto? Origen { get; init; }

    /// <summary>En euros: la parte de su base que ya se contabilizó con el albarán. La pone el módulo de Compras.</summary>
    [JsonIgnore]
    public decimal BaseReconocida { get; init; }
}

/// <summary>Los albaranes de compra a cuyo coste se carga una línea.</summary>
/// <param name="Reparto">Con qué se reparte entre sus artículos.</param>
public sealed record ImputacionCosteComando(IReadOnlyList<Guid>? Albaranes, RepartoCargo Reparto = RepartoCargo.PorImporte);

/// <summary>Un plazo de pago, en la moneda de la factura.</summary>
public sealed record VencimientoFacturaCompraComando(DateOnly Fecha, decimal Importe);

/// <summary>Una línea de una factura de compra.</summary>
public sealed record LineaGastoDto(Guid Id, int Orden, Guid? ProductoId, string Descripcion, string? ReferenciaProveedor, decimal Cantidad, string? Unidad, decimal PrecioUnitario, decimal Descuento, decimal Descuento2,
    decimal Importe, decimal Base, string CodigoIva, decimal PorcentajeIva, decimal PorcentajeRecargo, OperacionCompra Operacion, decimal PorcentajeDeducible, decimal NoDeducible, string? Cuenta, Guid? CentroCosteId, bool Suplido)
{
    /// <summary>El albarán o el pedido del que viene.</summary>
    public OrigenLineaGasto? Origen { get; init; }

    /// <summary>En una compra a otro país de la Unión, es un servicio y no mercancía.</summary>
    public bool Servicio { get; init; }

    /// <summary>Los conceptos adicionales de ventas y compras que se le pagan con ella al acreedor.</summary>
    public IReadOnlyList<ConceptoLiquidado> Liquida { get; init; } = [];

    /// <summary>Los albaranes de compra a cuyo coste se carga.</summary>
    public ImputacionCoste? Imputa { get; init; }

    /// <summary>En una rectificativa, la factura y la línea que corrige.</summary>
    public LineaRectificada? Rectifica { get; init; }

    public static LineaGastoDto Desde(LineaGasto l)
    {
        ArgumentNullException.ThrowIfNull(l);
        return new(l.Id, l.Orden, l.ProductoId, l.Descripcion, l.ReferenciaProveedor, l.Cantidad, l.Unidad, l.PrecioUnitario, l.Descuento, l.Descuento2,
            l.Importe, l.Base, l.CodigoIva, l.PorcentajeIva, l.PorcentajeRecargo, l.Operacion, l.PorcentajeDeducible, l.NoDeducible, l.Cuenta, l.CentroCosteId, l.Suplido) { Origen = l.Origen, Servicio = l.Servicio, Liquida = l.Liquida, Imputa = l.Imputa, Rectifica = l.Rectifica };
    }
}

/// <summary>
/// Completa las líneas de una factura de compra: el nombre del artículo, su IVA (el del régimen del proveedor, el de compra del artículo, el que tiene por defecto el
/// proveedor o el general), el tipo al que se autoliquida, el recargo y lo que se deduce.
/// </summary>
public sealed class LineasDeFacturaCompra
{
    private readonly IConsultaProductos _productos;
    private readonly ICatalogoIvaEmpresa _catalogo;
    private readonly IIvaPorClase _porClase;
    private readonly IResolverIvaEmpresa _ivaEmpresa;
    private readonly IResolverIvaBasico _ivaBasico;
    private readonly IConsultaEmpresas _empresas;
    private readonly IConsultaPlanContable _plan;

    public LineasDeFacturaCompra(IConsultaProductos productos, ICatalogoIvaEmpresa catalogo, IIvaPorClase porClase, IResolverIvaEmpresa ivaEmpresa, IResolverIvaBasico ivaBasico,
        IConsultaEmpresas empresas, IConsultaPlanContable plan)
    {
        (_productos, _catalogo, _porClase, _ivaEmpresa, _ivaBasico, _empresas, _plan) = (productos, catalogo, porClase, ivaEmpresa, ivaBasico, empresas, plan);
    }

    /// <param name="codigoComun">El IVA de las líneas que no dicen el suyo. Null = el que les toque.</param>
    /// <param name="cuentaProveedor">La cuenta de gasto a la que van las líneas que no dicen la suya.</param>
    public async Task<Resultado<IReadOnlyList<DatosLineaGasto>>> CompletarAsync(Guid empresaId, ProveedorDto? proveedor, string? codigoComun, IReadOnlyList<LineaFacturaCompraComando> lineas,
        string? cuentaProveedor = null, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(lineas);

        // Un artículo dado de baja se puede facturar si ya se pidió o se recibió.
        if (await ArticuloEnDocumento.ComprobarCompraAsync(_productos, lineas.Where(l => l.Origen is null && l.Id is null && l.Rectificada is null).Select(l => l.ProductoId), ct).ConfigureAwait(false) is { } noSeCompra)
        {
            return Resultado.Fallo<IReadOnlyList<DatosLineaGasto>>(noSeCompra);
        }

        var cuentas = lineas.Select(l => l.Cuenta?.Trim()).OfType<string>().Where(c => c.Length > 0).Distinct().ToList();
        if (cuentas.Count > 0 && await _plan.NoAdmitidasAsync(empresaId, cuentas, ct).ConfigureAwait(false) is [var mala, ..])
        {
            return Fallo("gasto.cuenta_inexistente", $"La cuenta «{mala}» no existe en el plan contable ni cuelga de ninguna de sus cuentas.");
        }

        var ids = lineas.Select(l => l.ProductoId).OfType<Guid>().Distinct().ToList();
        var articulos = await _productos.ObtenerVariosAsync(ids, ct).ConfigureAwait(false);
        var enRecargo = (await _empresas.ObtenerAsync(empresaId, ct).ConfigureAwait(false))?.RegimenIva == AlxorCore.Organizacion.Dominio.RegimenIva.RecargoEquivalencia;
        var comun = string.IsNullOrWhiteSpace(codigoComun) ? null : codigoComun.Trim();
        if (comun is null && proveedor is not null && IvaDeCompra.Clase(proveedor.RegimenIva) is not null && lineas.Any(l => !l.Suplido && string.IsNullOrWhiteSpace(l.CodigoIva)))
        {
            var propuesto = await IvaDeCompra.ProponerAsync(empresaId, proveedor, _porClase, _ivaEmpresa, ct).ConfigureAwait(false);
            if (propuesto.EsFallo)
            {
                return Resultado.Fallo<IReadOnlyList<DatosLineaGasto>>(propuesto.Error);
            }

            comun = propuesto.Valor;
        }

        var (catalogo, general) = (await _catalogo.ObtenerAsync(ct).ConfigureAwait(false), await _catalogo.GeneralAsync(ct).ConfigureAwait(false));
        var conMercancia = articulos.Values.Any(a => a.Tipo != TipoProducto.Servicio) || lineas.Any(l => l.Origen is not null);
        var completas = new List<DatosLineaGasto>(lineas.Count);
        foreach (var l in lineas)
        {
            var articulo = l.ProductoId is { } id ? articulos.GetValueOrDefault(id) : null;
            var suyo = articulo is null ? null : catalogo.DeCompra(articulo.CodigoIva, articulo.CodigoIvaCompra);
            var codigo = l.Suplido ? Impuesto.CodigoNoSujeto : string.IsNullOrWhiteSpace(l.CodigoIva) ? comun ?? suyo ?? proveedor?.CodigoIvaDefecto ?? general : l.CodigoIva.Trim();
            var impuesto = await ImpuestoAsync(empresaId, codigo ?? general, l.PorcentajeAutoliquidado, new string?[] { suyo, proveedor?.CodigoIvaDefecto, general }, catalogo,
                l.ConRecargo ?? (enRecargo && articulo is { Tipo: not TipoProducto.Servicio }), ct).ConfigureAwait(false);
            if (impuesto.EsFallo)
            {
                return Resultado.Fallo<IReadOnlyList<DatosLineaGasto>>(impuesto.Error);
            }

            completas.Add(new DatosLineaGasto(string.IsNullOrWhiteSpace(l.Descripcion) ? articulo?.Nombre : l.Descripcion, l.Cantidad, l.PrecioUnitario, impuesto.Valor)
            {
                Id = l.Id, ProductoId = l.ProductoId, Unidad = string.IsNullOrWhiteSpace(l.Unidad) ? articulo?.Unidad : l.Unidad, ReferenciaProveedor = l.ReferenciaProveedor,
                Descuento = l.Descuento, Descuento2 = l.Descuento2, Importe = l.Importe, PorcentajeDeducible = l.PorcentajeDeducible ?? (enRecargo ? 0m : 100m),
                Cuenta = l.Cuenta, CentroCosteId = l.CentroCosteId, Suplido = l.Suplido, Servicio = EsServicio(l, impuesto.Valor.Operacion, proveedor, articulo, conMercancia, cuentaProveedor), Origen = l.Origen, BaseReconocida = l.BaseReconocida, Liquida = l.Liquidados,
                Imputa = l.Imputado, Rectifica = l.Rectificada,
            });
        }

        return Resultado.Ok<IReadOnlyList<DatosLineaGasto>>(completas);
    }

    // Solo hace falta saberlo si se declara en el 349: lo que se compra a un proveedor de otro país de la Unión. Los portes y demás gastos que cobra con su mercancía son parte de la
    // base de ella (LIVA, arts. 78 y 82); los de una factura sin mercancía son un servicio si van a una cuenta de servicios exteriores.
    private static bool EsServicio(LineaFacturaCompraComando l, OperacionCompra operacion, ProveedorDto? proveedor, ProductoDto? articulo, bool conMercancia, string? cuentaProveedor)
    {
        if (operacion != OperacionCompra.Intracomunitaria && (operacion != OperacionCompra.Exenta || proveedor?.RegimenIva != RegimenIvaProveedor.Intracomunitario))
        {
            return false;
        }

        var cuenta = string.IsNullOrWhiteSpace(l.Cuenta) ? cuentaProveedor : l.Cuenta.Trim();
        return l.Servicio ?? (articulo is not null ? articulo.Tipo == TipoProducto.Servicio
            : !conMercancia && (string.IsNullOrWhiteSpace(cuenta) ? proveedor is { EsAcreedor: true } : cuenta.StartsWith("62", StringComparison.Ordinal)));
    }

    private async Task<Resultado<ImpuestoDeLinea>> ImpuestoAsync(Guid empresaId, string codigo, decimal? autoliquidado, string?[] candidatos, CatalogoIva catalogo, bool conRecargo, CancellationToken ct)
    {
        var iva = await ResolucionIva.ResolverAsync(_ivaBasico, empresaId, codigo, conRecargo, ct).ConfigureAwait(false);
        if (iva.EsFallo)
        {
            return Resultado.Fallo<ImpuestoDeLinea>(iva.Error);
        }

        var operacion = Operacion((await _ivaEmpresa.ResolverAsync(empresaId, iva.Valor.Codigo, ct).ConfigureAwait(false))?.Clase ?? catalogo.Buscar(iva.Valor.Codigo)?.Clase, iva.Valor);
        if (!ImpuestoDeLinea.EsAutoliquidada(operacion))
        {
            return Resultado.Ok(new ImpuestoDeLinea(iva.Valor.Codigo, iva.Valor.Porcentaje, iva.Valor.RecargoEquivalencia, operacion));
        }

        // El código de la operación no dice a qué tipo se autoliquida: es el que tendría la compra a un proveedor corriente.
        if (autoliquidado is < 0m or > 100m)
        {
            return Resultado.Fallo<ImpuestoDeLinea>(Error.Validacion("gasto.tipo_autoliquidado", "El tipo al que se autoliquida la cuota ha de estar entre 0 y 100 %."));
        }

        var tipo = autoliquidado ?? candidatos.Select(catalogo.Buscar).FirstOrDefault(t => t is { Clase: ClaseIva.Ordinario or ClaseIva.Igic })?.Porcentaje ?? 0m;
        return Resultado.Ok(new ImpuestoDeLinea(iva.Valor.Codigo, tipo, 0m, operacion));
    }

    /// <summary>Qué operación es una compra con un tipo de esa clase.</summary>
    internal static OperacionCompra Operacion(ClaseIva? clase, IvaBasico iva) => clase switch
    {
        ClaseIva.Exento => OperacionCompra.Exenta,
        ClaseIva.NoSujeto => OperacionCompra.NoSujeta,
        ClaseIva.InversionSujetoPasivo => OperacionCompra.InversionSujetoPasivo,
        ClaseIva.Intracomunitario => OperacionCompra.Intracomunitaria,
        ClaseIva.Importacion => OperacionCompra.Importacion,
        ClaseIva.AgriculturaCompensacion => OperacionCompra.Agricultura,
        null when iva.Porcentaje == 0m => string.Equals(iva.Codigo, Impuesto.CodigoNoSujeto, StringComparison.OrdinalIgnoreCase) ? OperacionCompra.NoSujeta : OperacionCompra.Exenta,
        _ => OperacionCompra.Interior,
    };

    private static Resultado<IReadOnlyList<DatosLineaGasto>> Fallo(string codigo, string mensaje) => Resultado.Fallo<IReadOnlyList<DatosLineaGasto>>(Error.Validacion(codigo, mensaje));
}
