using AlxorCore.Catalogo.Aplicacion;
using AlxorCore.Compras.Dominio;
using AlxorCore.Nucleo.Comun;
using AlxorCore.Nucleo.Multiempresa;
using AlxorCore.Nucleo.Resultados;
using AlxorCore.Terceros.Aplicacion;

namespace AlxorCore.Compras.Aplicacion;

/// <summary>Las líneas de un pedido ya completas.</summary>
/// <param name="PlazoDias">Lo que tarda el artículo que más tarda, según el proveedor. Cero = no se sabe.</param>
internal sealed record LineasPreparadas(IReadOnlyList<DatosLineaCompra> Lineas, int PlazoDias);

/// <summary>El pedido o el albarán que se cambia: lo que ya tenía sigue valiendo aunque ahora no se pudiera elegir.</summary>
/// <param name="Pedido">Null si es un albarán.</param>
internal sealed record DocumentoDeAntes(IReadOnlyList<LineaDeCompra> Lineas, IReadOnlyList<ConceptoDeCompra> Conceptos, MonedaDocumento Moneda, PedidoCompra? Pedido)
{
    public static DocumentoDeAntes? De(PedidoCompra? p) => p is null ? null : new(p.Lineas, p.Conceptos, p.Moneda, p);

    public static DocumentoDeAntes De(AlbaranCompra a) => new(a.Lineas, a.Conceptos, a.Moneda, null);

    public Error LineaDesconocida() => Pedido is null ? Error.Validacion("albaran.linea_desconocida", "Una de las líneas no es de este albarán.") : Error.Validacion("pedido.linea_desconocida", "Una de las líneas no es de este pedido.");
}

/// <summary>Completa las líneas de un pedido o de un albarán de compra con lo que dejan sin decir: unidad, precio, descuentos, referencia del proveedor e IVA.</summary>
public sealed class LineasDePedido
{
    private readonly IConsultaProductos _productos;
    private readonly MaestroUnidades _unidades;
    private readonly PreciosDeCompra _precios;
    private readonly IvaDePedido _iva;
    private readonly CabecerasDePedido _cabeceras;
    private readonly IContextoEmpresa _contexto;

    public LineasDePedido(IConsultaProductos productos, MaestroUnidades unidades, PreciosDeCompra precios, IvaDePedido iva, CabecerasDePedido cabeceras, IContextoEmpresa contexto)
    {
        _productos = productos;
        _unidades = unidades;
        _precios = precios;
        _iva = iva;
        _cabeceras = cabeceras;
        _contexto = contexto;
    }

    /// <param name="moneda">En la que ha de quedar el documento: los precios que no se escriban se pasan a ella.</param>
    /// <param name="actual">El que se cambia. Null si es nuevo.</param>
    internal async Task<Resultado<LineasPreparadas>> PrepararAsync(Guid empresaId, ProveedorDto? proveedor, MonedaDocumento moneda, DateOnly fecha, IReadOnlyList<LineaPedidoComando> lineas, DocumentoDeAntes? actual,
        CancellationToken ct)
    {
        // En una compra solo los artículos que se compran y no están de baja. Los que ya tenía siguen valiendo.
        var suyas = actual?.Lineas.ToDictionary(l => l.Id) ?? [];
        var nuevos = lineas.Where(l => !MismoArticulo(l, suyas)).Select(l => l.ProductoId);
        if (await ArticuloEnDocumento.ComprobarCompraAsync(_productos, nuevos, ct).ConfigureAwait(false) is { } articulo)
        {
            return Resultado.Fallo<LineasPreparadas>(articulo);
        }

        var regla = await _iva.ReglaAsync(empresaId, proveedor, null, ct).ConfigureAwait(false);
        if (regla.EsFallo)
        {
            return Resultado.Fallo<LineasPreparadas>(regla.Error);
        }

        // Lo que pesa y abulta cada artículo, para los conceptos adicionales. Una línea que ya estaba se queda con lo que decía la ficha al pedirla.
        var medidas = await _productos.MedidasAsync(lineas.Select(l => l.ProductoId ?? (l.Id is { } i ? suyas.GetValueOrDefault(i)?.ProductoId : null)).OfType<Guid>().Distinct().ToList(), ct).ConfigureAwait(false);
        var preparadas = new List<DatosLineaCompra>(lineas.Count);
        var plazo = 0;
        foreach (var l in lineas)
        {
            var suya = l.Id is { } id ? suyas.GetValueOrDefault(id) : null;
            if (l.Id is not null && suya is null)
            {
                return Resultado.Fallo<LineasPreparadas>(actual?.LineaDesconocida() ?? Error.Validacion("pedido.linea_desconocida", "Una de las líneas no es de este pedido."));
            }

            var producto = (l.ProductoId ?? suya?.ProductoId) is { } p ? await _productos.ObtenerAsync(p, ct).ConfigureAwait(false) : null;
            var datos = suya is not null && EsLaMisma(l, suya) ? Resultado.Ok<(DatosLineaCompra Datos, int Plazo)>((DeLaSuya(l, suya, moneda, actual!.Moneda), 0))
                : await NuevaAsync(empresaId, proveedor?.Id, moneda, fecha, l, suya, producto, ct).ConfigureAwait(false);
            if (datos.EsFallo)
            {
                return Resultado.Fallo<LineasPreparadas>(datos.Error);
            }

            var iva = await _iva.CodigoAsync(empresaId, regla.Valor, l.CodigoIva, suya?.CodigoIva, producto, l.Descripcion ?? suya?.Descripcion, ct).ConfigureAwait(false);
            var almacen = iva.EsFallo ? null : await _cabeceras.AlmacenAsync(l.AlmacenId, new DeMaestro(suya?.AlmacenId, suya?.AlmacenNombre), ct).ConfigureAwait(false);
            if (iva.EsFallo || almacen!.EsFallo)
            {
                return Resultado.Fallo<LineasPreparadas>(iva.EsFallo ? iva.Error : almacen!.Error);
            }

            if (l.FechaPrevista < fecha)
            {
                return Resultado.Fallo<LineasPreparadas>(Error.Validacion("pedido.entrega_anterior", $"La fecha de entrega de «{datos.Valor.Datos.Descripcion}» no puede ser anterior a la del pedido."));
            }

            preparadas.Add(datos.Valor.Datos with
            {
                LineaId = l.Id, NuevoId = l.Id is null ? Guid.NewGuid() : null, CodigoIva = iva.Valor, AlmacenId = almacen.Valor.Id, AlmacenNombre = almacen.Valor.Nombre, FechaPrevista = l.FechaPrevista,
                LineaSolicitudId = l.Id is null ? l.LineaSolicitudId : null, Adjudicada = l.Id is null ? l.Adjudicada : null,
                Medidas = datos.Valor.Datos.Medidas ?? (datos.Valor.Datos.ProductoId is { } suArticulo ? PorUnidad(medidas.GetValueOrDefault(suArticulo), datos.Valor.Datos.Factor) : null),
            });
            plazo = Math.Max(plazo, datos.Valor.Plazo);
        }

        return Resultado.Ok(new LineasPreparadas(preparadas, plazo));
    }

    /// <summary>Las mismas líneas con sus precios en otra moneda.</summary>
    internal static IReadOnlyList<DatosLineaCompra> EnOtraMoneda(PedidoCompra pedido, MonedaDocumento moneda) =>
        pedido.Lineas.Select(l => DeLaSuya(new LineaPedidoComando(null, l.Cantidad), l, moneda, pedido.Moneda) with
        {
            LineaId = l.Id, CodigoIva = l.CodigoIva, AlmacenId = l.AlmacenId, AlmacenNombre = l.AlmacenNombre, FechaPrevista = l.FechaPrevista,
        }).ToList();

    /// <summary>Las medidas de la ficha son de una unidad de stock; las de la línea, de la unidad en la que se pide.</summary>
    private static MedidasDeLinea? PorUnidad(MedidasDeArticulo? medidas, decimal factor) =>
        medidas is null || factor <= 0m ? null : new(medidas.KilosPorUnidad * factor, medidas.UnidadesPorBulto / factor, medidas.UnidadesPorPale / factor);

    private static bool MismoArticulo(LineaPedidoComando l, Dictionary<Guid, LineaDeCompra> suyas) =>
        l.ProductoId is null || (l.Id is { } id && suyas.TryGetValue(id, out var suya) && suya.ProductoId == l.ProductoId);

    private static bool EsLaMisma(LineaPedidoComando l, LineaDeCompra suya) =>
        (l.ProductoId is null || l.ProductoId == suya.ProductoId)
        && (suya.ProductoId is null || string.IsNullOrWhiteSpace(l.Unidad) || string.Equals(l.Unidad.Trim(), suya.Unidad, StringComparison.OrdinalIgnoreCase));

    private static DatosLineaCompra DeLaSuya(LineaPedidoComando l, LineaDeCompra suya, MonedaDocumento moneda, MonedaDocumento anterior) =>
        new(suya.ProductoId, string.IsNullOrWhiteSpace(l.Descripcion) ? suya.Descripcion : l.Descripcion, l.Cantidad, l.PrecioUnitario ?? moneda.PrecioDesde(suya.PrecioSinConceptos, anterior),
            suya.ProductoId is null && l.Unidad is not null ? l.Unidad : suya.Unidad, suya.FactorUnidad, l.Descuento ?? suya.Descuento, l.Descuento2 ?? suya.Descuento2, l.ReferenciaProveedor ?? suya.ReferenciaProveedor) { Medidas = suya.Medidas };

    private static decimal Estimado(LineaPedidoComando l, MonedaDocumento moneda) => l.PrecioEstimado is { } euros ? moneda.PrecioDeEuros(euros) : 0m;

    // Completa la línea con lo que deja sin decir. Una sin artículo se queda como se escriba.
    private async Task<Resultado<(DatosLineaCompra Datos, int Plazo)>> NuevaAsync(Guid empresaId, Guid? proveedorId, MonedaDocumento moneda, DateOnly fecha, LineaPedidoComando l, LineaDeCompra? suya, ProductoDto? producto,
        CancellationToken ct)
    {
        var texto = string.IsNullOrWhiteSpace(l.Descripcion) ? producto?.Nombre ?? suya?.Descripcion ?? string.Empty : l.Descripcion;
        if (producto is null)
        {
            return Resultado.Ok((new DatosLineaCompra(l.ProductoId, texto, l.Cantidad, l.PrecioUnitario ?? Estimado(l, moneda), l.Unidad, 1m, l.Descuento ?? 0m, l.Descuento2 ?? 0m, l.ReferenciaProveedor), 0));
        }

        var unidad = await UnidadesDePedido.ResolverAsync(_unidades, _contexto.GrupoId, producto, l.Unidad, ct).ConfigureAwait(false);
        if (unidad.EsFallo)
        {
            return Resultado.Fallo<(DatosLineaCompra, int)>(unidad.Error);
        }

        var propuesta = await _precios.ProponerAsync(empresaId, producto, proveedorId, unidad.Valor, l.Cantidad, fecha, moneda, ct).ConfigureAwait(false);
        var propuesto = l.PrecioUnitario is null ? propuesta : null;
        return Resultado.Ok((new DatosLineaCompra(producto.Id, texto, l.Cantidad, l.PrecioUnitario ?? (propuesta.Precio > 0m ? propuesta.Precio : Estimado(l, moneda)), propuesta.Unidad, producto.FactorDe(propuesta.Unidad),
            l.Descuento ?? propuesto?.Descuento ?? 0m, l.Descuento2 ?? propuesto?.Descuento2 ?? 0m, l.ReferenciaProveedor ?? propuesta.Referencia), propuesta.PlazoEntregaDias));
    }
}
