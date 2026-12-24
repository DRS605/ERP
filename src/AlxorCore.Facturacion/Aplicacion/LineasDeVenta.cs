using AlxorCore.Catalogo.Aplicacion;
using AlxorCore.Facturacion.Dominio;
using AlxorCore.Nucleo.Aplicacion;
using AlxorCore.Nucleo.Comun;
using AlxorCore.Nucleo.Resultados;
using AlxorCore.Organizacion.Aplicacion.Puertos;
using AlxorCore.Organizacion.Dominio;

namespace AlxorCore.Facturacion.Aplicacion;

/// <summary>El precio que ya tenía un artículo en el documento que se está cambiando.</summary>
public sealed record PrecioAcordado(Guid ProductoId, decimal Precio, decimal Descuento);

/// <summary>De quién y de qué día son los precios de un documento de venta, y las referencias que da el cliente a los artículos.</summary>
/// <param name="ClienteId">Null = venta sin cliente: la tarifa por defecto.</param>
/// <param name="AMano">
/// Lo escribe una persona: donde su tarifa no deja cambiar el precio, ha de ser el suyo. Falso en lo que sale de otro documento —la
/// factura de un pedido o de un presupuesto, una periódica, una rectificativa—, que lleva el precio que se acordó.
/// </param>
/// <param name="Moneda">La del documento: en ella salen los precios.</param>
/// <param name="Acordados">Los precios que el documento ya tenía: valen aunque la tarifa haya cambiado después.</param>
public sealed record VentaConTarifa(PreciosDeVenta Precios, ReferenciasParaVender Referencias, Guid? ClienteId, DateOnly Fecha, bool AMano, MonedaDocumento Moneda, IReadOnlyCollection<PrecioAcordado>? Acordados = null);

/// <summary>El precio y el descuento de cada línea de un documento de venta: los que trae o los que le tocan al cliente ese día por esa cantidad.</summary>
internal sealed class PreciosDeLineas
{
    // Un precio de cuatro decimales es el mismo que el suyo con seis.
    private const decimal Tolerancia = 0.0001m;

    private readonly LibroPrecios? _libro;
    private readonly VentaConTarifa? _venta;

    private PreciosDeLineas(LibroPrecios? libro, VentaConTarifa? venta)
    {
        _libro = libro;
        _venta = venta;
    }

    /// <summary>Prepara los precios de los artículos de un documento. Sin <paramref name="venta"/>, los de sus fichas.</summary>
    public static async Task<PreciosDeLineas> AbrirAsync(Guid? empresaId, VentaConTarifa? venta, IReadOnlyCollection<ProductoDto> articulos, bool faltaAlguno, CancellationToken ct)
    {
        var libro = venta is not null && empresaId is { } id && articulos.Count > 0 && (faltaAlguno || venta.AMano)
            ? await venta.Precios.DeClienteAsync(id, venta.ClienteId, venta.Fecha, articulos, venta.Moneda.EsEuro ? null : (venta.Moneda.Divisa, venta.Moneda.Tasa), ct).ConfigureAwait(false)
            : null;
        return new PreciosDeLineas(libro, venta);
    }

    /// <summary>
    /// El precio de una unidad base sin el descuento, y el descuento en %. Lo que venga sin precio ni descuento lleva los de su tarifa;
    /// un precio sin descuento va sin él, y un descuento sin precio se aplica al de su tarifa. En la moneda del documento.
    /// </summary>
    public Resultado<(decimal Precio, decimal Descuento)> DeLinea(ProductoDto articulo, decimal cantidad, decimal? precio, decimal? descuento)
    {
        if (_libro is null)
        {
            return Resultado.Ok((precio ?? _venta?.Moneda.PrecioDeEuros(articulo.PrecioUnitario) ?? articulo.PrecioUnitario, descuento ?? 0m));
        }

        var suyo = _libro.Precio(articulo, cantidad).En(_venta!.Moneda.Tasa);
        if (precio is null && descuento is null)
        {
            return Resultado.Ok((suyo.Precio, suyo.Descuento));
        }

        var (puesto, conDescuento) = (precio ?? suyo.Precio, descuento ?? 0m);
        return _venta.AMano && !suyo.PermiteCambiar && Math.Abs((puesto * (1m - (conDescuento / 100m))) - suyo.Neto) > Tolerancia && !YaLoTenia(articulo.Id, puesto, conDescuento)
            ? Resultado.Fallo<(decimal, decimal)>(Error.Validacion("precio.no_se_puede_cambiar",
                $"El precio de «{articulo.Nombre}» no se puede cambiar en el documento: {DeDonde(suyo)} lo deja en {Redondeo.FormatearPrecio(suyo.Neto)} {_venta.Moneda.Simbolo}."))
            : Resultado.Ok((puesto, conDescuento));
    }

    private bool YaLoTenia(Guid articulo, decimal precio, decimal descuento) =>
        _venta!.Acordados?.Any(a => a.ProductoId == articulo && a.Precio == Redondeo.PrecioLinea(precio) && a.Descuento == descuento) == true;

    private static string DeDonde(PrecioVentaResuelto p) => p.Origen switch
    {
        OrigenPrecioVenta.Cliente => "su precio especial",
        OrigenPrecioVenta.TipoCliente => "el precio especial de su tipo de cliente",
        _ => $"la tarifa «{p.TarifaNombre}»",
    };
}

/// <summary>
/// Las líneas de cualquier documento de venta, resueltas igual en todos: los datos del artículo, cómo lo llama el cliente, el precio y el
/// descuento que le tocan ese día por esa cantidad, y el IVA de la empresa.
/// </summary>
public sealed class LineasDeVenta
{
    private readonly IConsultaProductos _productos;
    private readonly PreciosDeVenta _precios;
    private readonly ReferenciasParaVender _referencias;
    private readonly IResolverIvaEmpresa _resolverIva;
    private readonly IConsultaEmpresas _empresas;
    private readonly IAjustes _ajustes;

    public LineasDeVenta(IConsultaProductos productos, PreciosDeVenta precios, ReferenciasParaVender referencias, IResolverIvaEmpresa resolverIva, IConsultaEmpresas empresas, IAjustes ajustes)
    {
        _productos = productos;
        _precios = precios;
        _referencias = referencias;
        _resolverIva = resolverIva;
        _empresas = empresas;
        _ajustes = ajustes;
    }

    /// <summary>Los precios de un cliente (o de una venta sin cliente) para un documento de ese día.</summary>
    /// <param name="moneda">La del documento: en ella salen los precios.</param>
    public VentaConTarifa Venta(Guid? clienteId, DateOnly fecha, bool aMano, MonedaDocumento moneda, IReadOnlyCollection<PrecioAcordado>? acordados = null) =>
        new(_precios, _referencias, clienteId, fecha, aMano, moneda, acordados);

    /// <summary>Los precios de unos artículos para un cliente un día, en euros.</summary>
    /// <param name="clienteId">Null = venta sin cliente: la tarifa por defecto.</param>
    public Task<LibroPrecios> PreciosAsync(Guid empresaId, Guid? clienteId, DateOnly fecha, IReadOnlyCollection<ProductoDto> articulos, CancellationToken ct = default) =>
        _precios.DeClienteAsync(empresaId, clienteId, fecha, articulos, ct);

    /// <summary>Resuelve las líneas. Las que no llevan IVA ni artículo toman el de por defecto de la empresa (ajuste <c>ventas.iva_defecto</c>).</summary>
    public async Task<Resultado<List<NuevaLinea>>> ResolverAsync(Guid empresaId, IReadOnlyList<LineaComando> lineas, VentaConTarifa venta, IvaResuelto? ivaRegimen = null,
        bool recargoEquivalencia = false, bool preciosConIvaIncluido = false, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(lineas);
        ArgumentNullException.ThrowIfNull(venta);
        var ivaDefecto = lineas.Any(l => l.ProductoId is null && l.CodigoIva is null) ? await IvaDefectoAsync(empresaId, ct).ConfigureAwait(false) : null;
        return await ResolucionLineasFactura.ResolverAsync(lineas, _productos, ct, recargoEquivalencia, empresaId, _resolverIva, preciosConIvaIncluido, venta, ivaDefecto, ivaRegimen).ConfigureAwait(false);
    }

    /// <summary>
    /// Las líneas de un ticket con sus precios sin IVA. El que se escribe en el mostrador es el de la etiqueta, con el IVA que le toca al artículo: al volver a
    /// ponérselo sale el mismo.
    /// </summary>
    public async Task<Resultado<IReadOnlyList<LineaComando>>> SinIvaAsync(Guid empresaId, IReadOnlyList<LineaTicket> lineas, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(lineas);
        var conIva = lineas.Where(l => l.PrecioConIva is not null).ToList();
        var articulos = await _productos.ObtenerVariosAsync(conIva.Select(l => l.ProductoId).OfType<Guid>().Distinct().ToList(), ct).ConfigureAwait(false);
        var ivaDefecto = conIva.Any(l => l.ProductoId is null && l.CodigoIva is null) ? await IvaDefectoAsync(empresaId, ct).ConfigureAwait(false) : null;
        var resueltas = new List<LineaComando>(lineas.Count);
        foreach (var l in lineas)
        {
            var precio = l.PrecioUnitario;
            if (l.PrecioConIva is { } etiqueta)
            {
                var codigo = l.CodigoIva ?? (l.ProductoId is { } id ? articulos.GetValueOrDefault(id)?.CodigoIva : null) ?? (string.IsNullOrWhiteSpace(ivaDefecto) ? Impuesto.IvaGeneral.Codigo : ivaDefecto);
                decimal porcentaje;
                if (await _resolverIva.ResolverAsync(empresaId, codigo, ct).ConfigureAwait(false) is { } iva)
                {
                    porcentaje = iva.PorcentajeRepercutido;
                }
                else if (Impuesto.PorCodigoImpuesto(codigo) is { EsCorrecto: true } estatal)
                {
                    porcentaje = estatal.Valor.Porcentaje;
                }
                else
                {
                    return Resultado.Fallo<IReadOnlyList<LineaComando>>(Impuesto.PorCodigoImpuesto(codigo).Error);
                }

                precio = Redondeo.PrecioLinea(Redondeo.Dos(etiqueta) / (1m + (porcentaje / 100m)));
            }

            resueltas.Add(new LineaComando(l.Cantidad, l.Descripcion, precio, l.CodigoIva, l.PorcentajeDescuento, l.ProductoId, l.CosteUnitario, Servicio: l.Servicio));
        }

        return Resultado.Ok<IReadOnlyList<LineaComando>>(resueltas);
    }

    private async Task<string?> IvaDefectoAsync(Guid empresaId, CancellationToken ct)
    {
        var empresa = await _empresas.ObtenerAsync(empresaId, ct).ConfigureAwait(false);
        return await _ajustes.ObtenerTextoAsync(empresa?.GrupoId ?? Guid.Empty, empresaId, CatalogoAjustes.VentasIvaDefecto, ct).ConfigureAwait(false);
    }
}
