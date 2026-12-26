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

/// <summary>Lo que se quiere facturar: albaranes y pedidos, enteros o solo algunas de sus líneas, y los conceptos adicionales de otras compras y ventas que cobra el proveedor.</summary>
public sealed record PedirLineasDeFactura(IReadOnlyList<Guid>? Albaranes = null, IReadOnlyList<Guid>? Pedidos = null, IReadOnlyList<LineaPorFacturarComando>? Lineas = null)
{
    /// <summary>El acreedor de los conceptos.</summary>
    public Guid? ProveedorId { get; init; }

    public IReadOnlyList<ConceptoALiquidar>? Conceptos { get; init; }

    /// <summary>Los conceptos iguales, en una sola línea.</summary>
    public bool Agrupar { get; init; }

    /// <summary>La moneda de la factura, para los conceptos. Null = la del proveedor.</summary>
    public string? Divisa { get; init; }

    /// <summary>Las unidades de la moneda por un euro. Null = el cambio del día.</summary>
    public decimal? Cambio { get; init; }
}

/// <summary>Una línea lista para ponerla en la factura.</summary>
/// <param name="CodigoIva">Null = el que le toque por el proveedor y el artículo.</param>
/// <param name="Documento">El número del albarán o del pedido del que viene.</param>
public sealed record LineaParaFacturaDto(Guid? ProductoId, string Descripcion, string? ReferenciaProveedor, decimal Cantidad, string? Unidad, decimal PrecioUnitario, decimal Descuento, decimal Descuento2, decimal Importe,
    string? CodigoIva, string? Cuenta, string Documento)
{
    public Guid? LineaAlbaranId { get; init; }

    public Guid? LineaPedidoId { get; init; }

    public Guid? ConceptoId { get; init; }

    /// <summary>Lo pagó el proveedor por cuenta de la empresa: no lleva impuestos.</summary>
    public bool Suplido { get; init; }

    /// <summary>Los conceptos adicionales de otras compras y ventas que paga.</summary>
    public IReadOnlyList<ConceptoDeAcreedor> Liquida { get; init; } = [];

    /// <summary>Se recibió sin precio: el que se indique en la factura será el de su albarán.</summary>
    public bool SinPrecio { get; init; }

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
    private readonly ConceptosParaFactura _conceptos;
    private readonly CabecerasDePedido _cabeceras;
    private readonly IAvisosPeticion _avisos;

    public PrepararLineasDeFactura(IRepositorioAlbaranes albaranes, IRepositorioPedidos pedidos, OrigenesDeFacturaCompra origenes, ConceptosParaFactura conceptos, CabecerasDePedido cabeceras, IAvisosPeticion avisos) =>
        (_albaranes, _pedidos, _origenes, _conceptos, _cabeceras, _avisos) = (albaranes, pedidos, origenes, conceptos, cabeceras, avisos);

    public async Task<Resultado<LineasParaFactura>> EjecutarAsync(Guid empresaId, PedirLineasDeFactura d, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(d);
        if ((d.Albaranes?.Count ?? 0) + (d.Pedidos?.Count ?? 0) + (d.Lineas?.Count ?? 0) == 0 && d.Conceptos is { Count: > 0 })
        {
            return await _conceptos.EjecutarAsync(empresaId, d, null, ct).ConfigureAwait(false);
        }

        var pedidas = await QueSeFacturaAsync(empresaId, d, ct).ConfigureAwait(false);
        if (pedidas.EsFallo)
        {
            return Fallo(pedidas.Error);
        }

        var resueltos = await _origenes.ResolverAsync(empresaId, null, pedidas.Valor, ct, sinPrecio: true).ConfigureAwait(false);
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
            var conConceptos = await _origenes.ResolverAsync(empresaId, null, [.. pedidas.Valor, .. conceptos], ct, sinPrecio: true).ConfigureAwait(false);
            if (conConceptos.EsFallo)
            {
                return Fallo(conConceptos.Error);
            }

            documentos = conConceptos.Valor;
        }

        var sinPrecio = documentos.Albaranes.SelectMany(a => a.Lineas).Where(l => l.SinValorar).Select(l => l.Id).ToHashSet();
        var suyas = new LineasParaFactura(documentos.ProveedorId, documentos.ProveedorTexto, monedas.Count == 0 ? DivisasConocidas.Euro : monedas[0].Divisa,
            monedas.Count > 0 && !monedas[0].EsEuro && monedas.TrueForAll(m => m.Pactado && m.Tasa == monedas[0].Tasa) ? monedas[0].PorEuro : null, documentos.CentroCosteId,
            await _cabeceras.NombreFormaPagoAsync(documentos.FormaPagoId, ct).ConfigureAwait(false), documentos.Lineas.Select(l => LineaParaFacturaDto.De(l) with { Fijo = l.ConceptoId is { } c && fijos.Contains(c), SinPrecio = l.LineaAlbaranId is { } a && sinPrecio.Contains(a) }).ToList());
        return d.Conceptos is { Count: > 0 } ? await _conceptos.EjecutarAsync(empresaId, d, suyas, ct).ConfigureAwait(false) : Resultado.Ok(suyas);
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

            // Lo ya devuelto solo se factura si lo factura el proveedor, y entonces entero: lo abona después.
            if (albaran.Estado == EstadoAlbaranCompra.Devuelto)
            {
                lineas.AddRange(albaran.Lineas.Where(l => l.SinFacturar > 0m).Select(l => De(l, l.SinFacturar)));
                _avisos.Avisar($"La mercancía del albarán {albaran.NumeroCompleto} se ha devuelto al proveedor: al facturarla, la devolución queda pendiente de abonar.");
                continue;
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
            var repartida = preparada.EsFallo ? preparada : FacturacionDeAlbaranes.Repartir(preparada.Valor, await _albaranes.DePedidosAsync(empresaId, [id], ct).ConfigureAwait(false), sinPrecio: true);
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

/// <summary>Prepara las líneas con las que la factura de un acreedor liquida los conceptos adicionales de otras compras y ventas.</summary>
public sealed class ConceptosParaFactura
{
    private static readonly DocumentoEnMoneda Documento = new("gasto", "la factura");

    private readonly IConceptosDeAcreedor _conceptos;
    private readonly CabecerasDePedido _cabeceras;
    private readonly MonedasDeDocumento _monedas;
    private readonly IReloj _reloj;

    public ConceptosParaFactura(IConceptosDeAcreedor conceptos, CabecerasDePedido cabeceras, MonedasDeDocumento monedas, IReloj reloj) => (_conceptos, _cabeceras, _monedas, _reloj) = (conceptos, cabeceras, monedas, reloj);

    /// <summary>Los que le quedan por facturar de los últimos doce meses.</summary>
    internal async Task<IReadOnlyList<ConceptoDeAcreedor>> PendientesAsync(Guid empresaId, Guid acreedorId, CancellationToken ct) =>
        (await _conceptos.ListarAsync(empresaId, acreedorId, _reloj.Hoy.AddYears(-1), _reloj.Hoy, ct: ct).ConfigureAwait(false)).Where(c => c.Pendiente != 0m).ToList();

    /// <param name="con">Las líneas de sus propios albaranes y pedidos, que van en la misma factura y dicen su moneda.</param>
    internal async Task<Resultado<LineasParaFactura>> EjecutarAsync(Guid empresaId, PedirLineasDeFactura d, LineasParaFactura? con, CancellationToken ct)
    {
        if ((con is null ? d.ProveedorId : con.ProveedorId) is not { } id || await _cabeceras.ProveedorAsync(id, ct).ConfigureAwait(false) is not { } acreedor)
        {
            return Resultado.Fallo<LineasParaFactura>(Error.NoEncontrado("proveedor.no_encontrado", "El proveedor no existe."));
        }

        var moneda = await _monedas.ResolverAsync(Documento, empresaId, con is null ? new MonedaPedida(d.Divisa, d.Cambio) : new MonedaPedida(con.Divisa, con.Cambio), acreedor.Divisa, _reloj.Hoy, null, [], ct).ConfigureAwait(false);
        if (moneda.EsFallo)
        {
            return Resultado.Fallo<LineasParaFactura>(moneda.Error);
        }

        var pedidos = d.Conceptos!.Distinct().ToList();
        var suyos = await _conceptos.ListarAsync(empresaId, id, pedidos.Min(c => c.Fecha), pedidos.Max(c => c.Fecha), ct: ct).ConfigureAwait(false);
        var elegidos = suyos.Where(c => c.Pendiente != 0m && pedidos.Contains(Clave(c))).ToList();
        if (elegidos.Count < pedidos.Count)
        {
            return Resultado.Fallo<LineasParaFactura>(Error.Conflicto("gasto.concepto_liquidado", "Alguno de los conceptos seleccionados ya no está pendiente: actualiza la lista e inténtalo de nuevo."));
        }

        var lineas = elegidos.GroupBy(c => d.Agrupar ? (object)(c.Concepto, c.Destino) : Clave(c)).Select(g => Linea([.. g], moneda.Valor));
        return Resultado.Ok(con is null
            ? new LineasParaFactura(id, acreedor.Nombre, moneda.Valor.Divisa, moneda.Valor.Pactado ? moneda.Valor.PorEuro : null, null, await _cabeceras.FormaPagoHabitualAsync(empresaId, acreedor, ct).ConfigureAwait(false), lineas.ToList())
            : con with { Lineas = [.. con.Lineas, .. lineas] });
    }

    private static LineaParaFacturaDto Linea(List<ConceptoDeAcreedor> conceptos, MonedaDocumento moneda)
    {
        var (primero, importe) = (conceptos[0], Redondeo.Dos(moneda.DeEuros(conceptos.Sum(c => c.Pendiente))));
        var documentos = conceptos.Select(c => c.DocumentoId).Distinct().Count();
        return new LineaParaFacturaDto(null, $"{primero.Concepto} · {(documentos == 1 ? primero.Documento : $"{documentos} documentos")}", null, 1m, null, importe, 0m, 0m, importe, null, null, documentos == 1 ? primero.Documento : string.Empty)
        {
            Suplido = primero.Destino == DestinoCargo.Suplido, Liquida = conceptos,
        };
    }

    private static ConceptoALiquidar Clave(ConceptoDeAcreedor c) => new(c.Origen, c.DocumentoId, c.Fecha, c.Concepto, c.Destino);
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
/// <param name="Conceptos">Lo que se le debe por conceptos adicionales de otras compras y ventas (portes, seguros…) de los últimos doce meses.</param>
public sealed record InicioFacturaCompra(Guid ProveedorId, string Nombre, string? Nif, string Divisa, DeMaestro FormaPago, decimal PorcentajeIrpf, string? ClaveRetencion, string? CodigoIva, string? DocumentoExpedido,
    string? Aviso, IReadOnlyList<DocumentoPorFacturarDto> Albaranes, IReadOnlyList<DocumentoPorFacturarDto> Pedidos, IReadOnlyList<ConceptoDeAcreedor> Conceptos);

public sealed class EmpezarFacturaCompra
{
    private readonly IRepositorioAlbaranes _albaranes;
    private readonly IRepositorioPedidos _pedidos;
    private readonly CabecerasDePedido _cabeceras;
    private readonly ControlBloqueosTercero _bloqueos;
    private readonly IvaDePedido _iva;
    private readonly ConceptosParaFactura _conceptos;
    private readonly IReloj _reloj;

    public EmpezarFacturaCompra(IRepositorioAlbaranes albaranes, IRepositorioPedidos pedidos, CabecerasDePedido cabeceras, ControlBloqueosTercero bloqueos, IvaDePedido iva, ConceptosParaFactura conceptos,
        IReloj reloj) =>
        (_albaranes, _pedidos, _cabeceras, _bloqueos, _iva, _conceptos, _reloj) = (albaranes, pedidos, cabeceras, bloqueos, iva, conceptos, reloj);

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
                p.Lineas.Where(l => l.PendienteFacturar > l.RecibidoSinFacturar).Select(l => De(l, l.PendienteFacturar - l.RecibidoSinFacturar, false, null)).ToList())).Where(p => p.Lineas.Count > 0).Select(ConSuma).ToList(),
            await _conceptos.PendientesAsync(empresaId, proveedor.Id, ct).ConfigureAwait(false)));
    }

    /// <summary>A sus conceptos adicionales se les suma la mercancía.</summary>
    private static DocumentoPorFacturarDto ConSuma(DocumentoPorFacturarDto d) => d with { Importe = Redondeo.Dos(d.Importe + d.Lineas.Sum(l => l.Importe)) };

    private static LineaPorFacturarDto De(LineaDeCompra l, decimal pendiente, bool sinPrecio, string? pedido) =>
        new(l.Id, l.ProductoId, l.Descripcion, l.Cantidad, pendiente, l.Unidad, l.PrecioUnitario, l.Descuento, l.Descuento2, l.ImporteDe(pendiente), sinPrecio, pedido);
}
