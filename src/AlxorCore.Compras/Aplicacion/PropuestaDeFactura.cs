using AlxorCore.Compras.Dominio;
using AlxorCore.Gastos.Aplicacion;
using AlxorCore.Nucleo.Aplicacion;
using AlxorCore.Nucleo.Comun;
using AlxorCore.Nucleo.Resultados;
using AlxorCore.Nucleo.Tiempo;
using AlxorCore.Terceros.Aplicacion;

namespace AlxorCore.Compras.Aplicacion;

/// <summary>Una línea de un albarán o de un pedido que se quiere facturar.</summary>
/// <param name="Cantidad">Null = todo lo que queda por facturar.</param>
public sealed record LineaPorFacturarComando(Guid? LineaAlbaranId = null, Guid? LineaPedidoId = null, decimal? Cantidad = null);

/// <summary>Los documentos que se quieren facturar: enteros, o solo algunas de sus líneas.</summary>
public sealed record PedirLineasDeFactura(IReadOnlyList<Guid>? Albaranes = null, IReadOnlyList<Guid>? Pedidos = null, IReadOnlyList<LineaPorFacturarComando>? Lineas = null);

/// <summary>Una línea lista para ponerla en la factura.</summary>
/// <param name="CodigoIva">Null = el que le toque por el proveedor y el artículo.</param>
/// <param name="Documento">El número del albarán o del pedido del que viene.</param>
public sealed record LineaParaFacturaDto(Guid? ProductoId, string Descripcion, string? ReferenciaProveedor, decimal Cantidad, string? Unidad, decimal PrecioUnitario, decimal Descuento, decimal Descuento2, decimal Importe,
    string? CodigoIva, string? Cuenta, string Documento)
{
    public Guid? LineaAlbaranId { get; init; }

    public Guid? LineaPedidoId { get; init; }

    public Guid? ConceptoId { get; init; }

    /// <summary>Es un concepto de importe fijo: se factura una sola vez, aunque de su documento se facturen más líneas después.</summary>
    public bool Fijo { get; init; }

    internal static LineaParaFacturaDto De(LineaFacturaCompraComando l) => new(l.ProductoId, l.Descripcion ?? string.Empty, l.ReferenciaProveedor, l.Cantidad, l.Unidad, l.PrecioUnitario, l.Descuento, l.Descuento2,
        OrigenesDeFacturaCompra.ImporteDe(l), l.CodigoIva, l.Cuenta, l.Origen?.Documento ?? string.Empty) { LineaAlbaranId = l.LineaAlbaranId, LineaPedidoId = l.LineaPedidoId, ConceptoId = l.ConceptoId };
}

/// <summary>Las líneas que se facturan de unos albaranes y pedidos, y lo que sus documentos dicen de la factura.</summary>
/// <param name="Cambio">Las unidades por un euro, si se acordó el mismo en todos. Null = el de la fecha de la factura.</param>
/// <param name="FormaPago">La de sus pedidos, si es la misma en todos.</param>
public sealed record LineasParaFactura(Guid? ProveedorId, string? ProveedorTexto, string Divisa, decimal? Cambio, Guid? CentroCosteId, DeMaestro FormaPago, IReadOnlyList<LineaParaFacturaDto> Lineas);

/// <summary>
/// Prepara las líneas de una factura con lo que queda por facturar de unos albaranes y pedidos, y los conceptos adicionales que les tocan. De un pedido se factura lo recibido, desde sus
/// albaranes, o todo si no se ha recibido nada.
/// </summary>
public sealed class PrepararLineasDeFactura
{
    private readonly IRepositorioAlbaranes _albaranes;
    private readonly IRepositorioPedidos _pedidos;
    private readonly OrigenesDeFacturaCompra _origenes;
    private readonly CabecerasDePedido _cabeceras;

    public PrepararLineasDeFactura(IRepositorioAlbaranes albaranes, IRepositorioPedidos pedidos, OrigenesDeFacturaCompra origenes, CabecerasDePedido cabeceras) =>
        (_albaranes, _pedidos, _origenes, _cabeceras) = (albaranes, pedidos, origenes, cabeceras);

    public async Task<Resultado<LineasParaFactura>> EjecutarAsync(Guid empresaId, PedirLineasDeFactura d, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(d);
        var pedidas = await QueSeFacturaAsync(empresaId, d, ct).ConfigureAwait(false);
        if (pedidas.EsFallo)
        {
            return Fallo(pedidas.Error);
        }

        var resueltos = await _origenes.ResolverAsync(empresaId, null, pedidas.Valor, ct).ConfigureAwait(false);
        if (resueltos.EsFallo)
        {
            return Fallo(resueltos.Error);
        }

        var documentos = resueltos.Valor;
        var monedas = documentos.DeCada.Select(x => x.Moneda).ToList();
        if (monedas.Select(m => m.Divisa).Distinct(StringComparer.Ordinal).Count() > 1)
        {
            return Fallo(Error.Conflicto("gasto.varias_divisas",
                $"Los documentos están en monedas distintas ({string.Join(", ", documentos.DeCada.Select(x => $"{x.NumeroCompleto}: {x.Moneda.Divisa}"))}): regístralos en facturas separadas."));
        }

        // Los conceptos adicionales se calculan sobre lo que se factura ahora.
        var deCada = documentos.Albaranes.Where(a => documentos.DeAlbaran.ContainsKey(a.Id)).SelectMany(a => a.ConceptosAFacturar(documentos.DeAlbaran[a.Id]))
            .Concat(documentos.Pedidos.Where(p => documentos.DePedido.ContainsKey(p.Id)).SelectMany(p => p.ConceptosAFacturar(documentos.DePedido[p.Id])))
            .ToList();
        var fijos = deCada.Where(c => c.Concepto.Datos().EsFijo).Select(c => c.Concepto.Id).ToHashSet();
        var conceptos = deCada.ConvertAll(c => new LineaFacturaCompraComando(c.Concepto.Concepto, 1m, c.Importe, c.Concepto.CodigoIva) { ConceptoId = c.Concepto.Id });
        if (conceptos.Count > 0)
        {
            var conConceptos = await _origenes.ResolverAsync(empresaId, null, [.. pedidas.Valor, .. conceptos], ct).ConfigureAwait(false);
            if (conConceptos.EsFallo)
            {
                return Fallo(conConceptos.Error);
            }

            documentos = conConceptos.Valor;
        }

        return Resultado.Ok(new LineasParaFactura(documentos.ProveedorId, documentos.ProveedorTexto, monedas.Count == 0 ? DivisasConocidas.Euro : monedas[0].Divisa,
            monedas.Count > 0 && !monedas[0].EsEuro && monedas.TrueForAll(m => m.Pactado && m.Tasa == monedas[0].Tasa) ? monedas[0].PorEuro : null, documentos.CentroCosteId,
            await _cabeceras.NombreFormaPagoAsync(documentos.FormaPagoId, ct).ConfigureAwait(false), documentos.Lineas.Select(l => LineaParaFacturaDto.De(l) with { Fijo = l.ConceptoId is { } c && fijos.Contains(c) }).ToList()));
    }

    private async Task<Resultado<IReadOnlyList<LineaFacturaCompraComando>>> QueSeFacturaAsync(Guid empresaId, PedirLineasDeFactura d, CancellationToken ct)
    {
        var lineas = new List<LineaFacturaCompraComando>();
        foreach (var id in (d.Albaranes ?? []).Distinct())
        {
            if (await _albaranes.ObtenerAsync(empresaId, id, ct).ConfigureAwait(false) is not { } albaran)
            {
                return No(ObtenerAlbaranCompra.NoExiste());
            }

            var pendientes = albaran.Lineas.Where(l => l.PendienteFacturar > 0m).ToList();
            if (albaran.Estado == EstadoAlbaranCompra.Facturado || pendientes.Count == 0)
            {
                return No(Error.Conflicto("albaran.facturado", $"El albarán {albaran.NumeroCompleto} ya está facturado."));
            }

            lineas.AddRange(pendientes.Select(l => De(l, l.PendienteFacturar)));
        }

        foreach (var id in (d.Pedidos ?? []).Distinct())
        {
            if (await _pedidos.ObtenerPorIdAsync(id, ct).ConfigureAwait(false) is not { } pedido || pedido.EmpresaId != empresaId)
            {
                return No(Error.NoEncontrado("pedido.no_encontrado", "No se encontró el pedido."));
            }

            var preparada = pedido.PrepararFactura();
            var repartida = preparada.EsFallo ? preparada : FacturacionDeAlbaranes.Repartir(preparada.Valor, await _albaranes.DePedidosAsync(empresaId, [id], ct).ConfigureAwait(false));
            if (repartida.EsFallo)
            {
                return No(repartida.Error);
            }

            foreach (var l in repartida.Valor)
            {
                lineas.AddRange(l.Recibido.Select(r => De(r.Linea, r.Cantidad)));
                if (l.Cantidad - l.Recibido.Sum(r => r.Cantidad) is > 0m and var resto)
                {
                    lineas.Add(De(l.Linea, resto));
                }
            }
        }

        var sueltas = d.Lineas ?? [];
        var deAlbaran = (await _albaranes.DeLineasAsync(empresaId, sueltas.Select(l => l.LineaAlbaranId).OfType<Guid>().ToList(), [], ct).ConfigureAwait(false)).SelectMany(a => a.Lineas).ToDictionary(l => l.Id);
        var dePedido = (await _pedidos.DeLineasAsync(empresaId, sueltas.Select(l => l.LineaPedidoId).OfType<Guid>().ToList(), ct).ConfigureAwait(false)).SelectMany(p => p.Lineas).ToDictionary(l => l.Id);
        foreach (var l in sueltas)
        {
            // Una desconocida la rechaza después la comprobación de los orígenes.
            lineas.Add(l.LineaAlbaranId is { } a && deAlbaran.TryGetValue(a, out var suya) ? De(suya, l.Cantidad ?? suya.PendienteFacturar)
                : l.LineaPedidoId is { } p && dePedido.TryGetValue(p, out var pedida) ? De(pedida, l.Cantidad ?? pedida.PendienteFacturar)
                : new LineaFacturaCompraComando(null, l.Cantidad ?? 1m, 0m) { LineaAlbaranId = l.LineaAlbaranId, LineaPedidoId = l.LineaPedidoId });
        }

        // Una línea puede venir en su documento entero y suelta: solo cuenta una vez.
        var unicas = lineas.DistinctBy(l => l.LineaAlbaranId ?? l.LineaPedidoId ?? Guid.NewGuid()).ToList();
        return unicas.Count == 0 ? No(Error.Validacion("gasto.sin_documentos", "Selecciona los albaranes o los pedidos que se facturan.")) : Resultado.Ok<IReadOnlyList<LineaFacturaCompraComando>>(unicas);
    }

    private static LineaFacturaCompraComando De(LineaAlbaran l, decimal cantidad) => De((LineaDeCompra)l, cantidad) with { LineaAlbaranId = l.Id };

    private static LineaFacturaCompraComando De(LineaPedido l, decimal cantidad) => De((LineaDeCompra)l, cantidad) with { LineaPedidoId = l.Id };

    private static LineaFacturaCompraComando De(LineaDeCompra l, decimal cantidad) => new(l.Descripcion, cantidad, l.PrecioUnitario, l.CodigoIva) { Descuento = l.Descuento, Descuento2 = l.Descuento2 };

    private static Resultado<IReadOnlyList<LineaFacturaCompraComando>> No(Error error) => Resultado.Fallo<IReadOnlyList<LineaFacturaCompraComando>>(error);

    private static Resultado<LineasParaFactura> Fallo(Error error) => Resultado.Fallo<LineasParaFactura>(error);
}

/// <summary>Una línea de un documento con algo por facturar. Los importes, en su moneda.</summary>
/// <param name="Importe">El de lo que queda por facturar.</param>
/// <param name="Pedido">El número de su pedido, en la de un albarán.</param>
public sealed record LineaPorFacturarDto(Guid Id, Guid? ProductoId, string Descripcion, decimal Cantidad, decimal Pendiente, string? Unidad, decimal PrecioUnitario, decimal Descuento, decimal Descuento2, decimal Importe,
    bool SinPrecio, string? Pedido);

/// <summary>Un albarán o un pedido con algo por facturar.</summary>
/// <param name="Referencia">El número que le da el proveedor.</param>
public sealed record DocumentoPorFacturarDto(Guid Id, string NumeroCompleto, DateOnly Fecha, string? Referencia, string Divisa, decimal Importe, IReadOnlyList<LineaPorFacturarDto> Lineas);

/// <summary>Con qué se empieza una factura de compra de un proveedor: lo habitual en él y lo que le queda por facturar.</summary>
/// <param name="CodigoIva">El de su régimen, si no es el general: va en todas las líneas. Null = el de cada artículo.</param>
/// <param name="DocumentoExpedido">El que expide la empresa en lugar del proveedor: <c>ReciboCompensacion</c> o <c>Autofactura</c>. Null = la factura es suya.</param>
/// <param name="Aviso">Por qué no se le puede registrar una factura, si no se puede.</param>
/// <param name="Pedidos">De los pedidos, lo que no se ha recibido.</param>
public sealed record InicioFacturaCompra(Guid ProveedorId, string Nombre, string? Nif, string Divisa, DeMaestro FormaPago, decimal PorcentajeIrpf, string? ClaveRetencion, string? CodigoIva, string? DocumentoExpedido,
    string? Aviso, IReadOnlyList<DocumentoPorFacturarDto> Albaranes, IReadOnlyList<DocumentoPorFacturarDto> Pedidos);

public sealed class EmpezarFacturaCompra
{
    private readonly IRepositorioAlbaranes _albaranes;
    private readonly IRepositorioPedidos _pedidos;
    private readonly CabecerasDePedido _cabeceras;
    private readonly ControlBloqueosTercero _bloqueos;
    private readonly IvaDePedido _iva;
    private readonly IReloj _reloj;

    public EmpezarFacturaCompra(IRepositorioAlbaranes albaranes, IRepositorioPedidos pedidos, CabecerasDePedido cabeceras, ControlBloqueosTercero bloqueos, IvaDePedido iva, IReloj reloj) =>
        (_albaranes, _pedidos, _cabeceras, _bloqueos, _iva, _reloj) = (albaranes, pedidos, cabeceras, bloqueos, iva, reloj);

    public async Task<Resultado<InicioFacturaCompra>> EjecutarAsync(Guid empresaId, Guid proveedorId, DateOnly? fecha, CancellationToken ct = default)
    {
        var dia = fecha ?? _reloj.Hoy;
        if (await _cabeceras.ProveedorAsync(proveedorId, ct).ConfigureAwait(false) is not { } proveedor)
        {
            return Resultado.Fallo<InicioFacturaCompra>(Error.NoEncontrado("proveedor.no_encontrado", "El proveedor no existe."));
        }

        var noSePuede = !proveedor.Activo ? TerceroDeBaja.Proveedor(proveedor.Nombre)
            : await _bloqueos.ProveedorAsync(proveedor, Terceros.Dominio.ProcesoBloqueado.FacturasCompra, dia, ct).ConfigureAwait(false);
        var regla = await _iva.ReglaAsync(empresaId, proveedor, null, ct).ConfigureAwait(false);
        var albaranes = await _albaranes.PendientesAsync(empresaId, proveedorId, ct).ConfigureAwait(false);
        var pedidos = (await _pedidos.ListarAbiertosAsync(empresaId, proveedorId, ct).ConfigureAwait(false)).Where(p => p.Estado is EstadoPedido.Confirmado or EstadoPedido.Recibido).ToList();
        var deOtros = albaranes.SelectMany(a => a.PedidoIds).Distinct().ToList();
        var numeros = await _pedidos.NumerosAsync(empresaId, deOtros, ct).ConfigureAwait(false);
        return Resultado.Ok(new InicioFacturaCompra(proveedor.Id, proveedor.Nombre, proveedor.NifFiscal ?? proveedor.NifIva, proveedor.Divisa ?? DivisasConocidas.Euro,
            await _cabeceras.FormaPagoHabitualAsync(empresaId, proveedor, ct).ConfigureAwait(false), proveedor.PorcentajeIrpfDefecto, proveedor.ClaveRetencion, regla.EsFallo ? null : regla.Valor.Comun,
            DocumentosDeCompra.Para(proveedor, dia)?.ToString(), noSePuede?.Mensaje ?? (regla.EsFallo ? regla.Error.Mensaje : null),
            albaranes.Select(a => new DocumentoPorFacturarDto(a.Id, a.NumeroCompleto, a.Fecha, a.Referencia, a.Moneda.Divisa,
                a.ConceptosAFacturar(a.Lineas.Where(l => l.PendienteFacturar > 0m).Select(l => new LineaDeAlbaranAFacturar(l, l.PendienteFacturar)).ToList()).Sum(c => c.Importe),
                a.Lineas.Where(l => l.PendienteFacturar > 0m).Select(l => De(l, l.PendienteFacturar, l.SinValorar, l.PedidoId is { } p ? numeros.GetValueOrDefault(p) : null)).ToList())).Select(ConSuma).ToList(),
            pedidos.OrderBy(p => p.Fecha).ThenBy(p => p.Numero).Select(p => new DocumentoPorFacturarDto(p.Id, p.NumeroCompleto, p.Fecha, p.Referencia, p.Moneda.Divisa,
                p.ConceptosAFacturar(p.Lineas.Where(l => l.PendienteFacturar > l.RecibidoSinFacturar).Select(l => new LineaAFacturarCompra(l, l.PendienteFacturar - l.RecibidoSinFacturar, 0m)).ToList()).Sum(c => c.Importe),
                p.Lineas.Where(l => l.PendienteFacturar > l.RecibidoSinFacturar).Select(l => De(l, l.PendienteFacturar - l.RecibidoSinFacturar, false, null)).ToList())).Where(p => p.Lineas.Count > 0).Select(ConSuma).ToList()));
    }

    /// <summary>A sus conceptos adicionales se les suma la mercancía.</summary>
    private static DocumentoPorFacturarDto ConSuma(DocumentoPorFacturarDto d) => d with { Importe = Redondeo.Dos(d.Importe + d.Lineas.Sum(l => l.Importe)) };

    private static LineaPorFacturarDto De(LineaDeCompra l, decimal pendiente, bool sinPrecio, string? pedido) =>
        new(l.Id, l.ProductoId, l.Descripcion, l.Cantidad, pendiente, l.Unidad, l.PrecioUnitario, l.Descuento, l.Descuento2, l.ImporteDe(pendiente), sinPrecio, pedido);
}
