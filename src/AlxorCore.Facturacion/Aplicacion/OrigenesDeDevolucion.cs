using AlxorCore.Catalogo.Aplicacion;
using AlxorCore.Facturacion.Dominio;
using AlxorCore.Nucleo.Aplicacion;
using AlxorCore.Nucleo.Tiempo;

namespace AlxorCore.Facturacion.Aplicacion;

/// <summary>Una línea de una factura como está hoy, y con qué línea se facturó por primera vez.</summary>
/// <param name="Origen">La de la factura con la que salió, aunque después otra haya ocupado su lugar.</param>
/// <param name="DeOrigen">La factura que lleva esa línea.</param>
internal sealed record LineaFacturada(FacturaVigente Factura, LineaVigente Linea, LineaFactura Origen, Factura DeOrigen);

/// <summary>Unas facturas como están hoy: siguiendo las que han ocupado el lugar de otras y con lo que les han corregido.</summary>
internal sealed class FacturasDeHoy
{
    private readonly Dictionary<Guid, Factura> _todas;

    /// <param name="facturas">Las facturas, las que ocupan su lugar y aquellas cuyo lugar ocupan.</param>
    /// <param name="diferencias">Las rectificativas por diferencias que corrigen alguna.</param>
    public FacturasDeHoy(IReadOnlyCollection<Factura> facturas, IReadOnlyCollection<Factura> diferencias)
    {
        _todas = facturas.ToDictionary(f => f.Id);
        var valen = facturas.Where(f => f.Estado == EstadoFactura.Emitida && f.MetodoRectificacion != MetodoRectificacion.Diferencias)
            .OrderBy(f => f.FechaEmision).ThenBy(f => f.CreadoEn).Select(f => new FacturaVigente(f, diferencias)).ToList();
        Lineas = valen.SelectMany(f => f.Lineas.Select(l => DeDonde(f, l))).ToList();
    }

    /// <summary>Todas sus líneas, de la factura más antigua a la más reciente.</summary>
    public IReadOnlyList<LineaFacturada> Lineas { get; }

    /// <summary>La primera de la que viene una factura: con ella salió la mercancía, y con su número se apuntó.</summary>
    public Factura Primera(Factura factura)
    {
        var vistas = new HashSet<Guid>();
        while (vistas.Add(factura.Id) && factura.RectificaFacturaId is { } anterior && _todas.TryGetValue(anterior, out var antes))
        {
            factura = antes;
        }

        return factura;
    }

    /// <summary>Lo facturado de una línea de un albarán.</summary>
    public IEnumerable<LineaFacturada> De(AlbaranVenta albaran, LineaAlbaranVenta linea) => Lineas.Where(l => LineaDe(albaran, l.Origen) == linea.Id);

    /// <summary>Cuál de las líneas del albarán es la de una factura. Las facturas de antes no lo dicen: se busca por el artículo.</summary>
    internal static Guid? LineaDe(AlbaranVenta albaran, LineaFactura linea)
    {
        if (linea.AlbaranId != albaran.Id || linea.LineaAlbaranId is not null)
        {
            return linea.AlbaranId == albaran.Id ? linea.LineaAlbaranId : null;
        }

        var delArticulo = albaran.Lineas.Where(l => l.ProductoId == linea.ProductoId).ToList();
        return (delArticulo.Find(l => l.Descripcion == linea.Descripcion) ?? (linea.ProductoId is null ? null : delArticulo.FirstOrDefault()))?.Id;
    }

    private LineaFacturada DeDonde(FacturaVigente vigente, LineaVigente hoy)
    {
        var (linea, factura) = (vigente.Factura.Lineas.FirstOrDefault(l => l.Id == hoy.Id) ?? vigente.Correcciones.SelectMany(c => c.Lineas).First(l => l.Id == hoy.Id), vigente.Factura);
        var vistas = new HashSet<Guid>();
        while (vistas.Add(factura.Id) && factura.RectificaFacturaId is { } anterior && _todas.TryGetValue(anterior, out var antes))
        {
            var suya = linea.RectificaLineaId is { } id ? antes.Lineas.FirstOrDefault(l => l.Id == id)
                : linea.ProductoId is { } articulo && antes.Lineas.Where(l => l.ProductoId == articulo).ToList() is [var unica] ? unica : null;
            if (suya is null)
            {
                break;
            }

            (linea, factura) = (suya, antes);
        }

        return new LineaFacturada(vigente, hoy, linea, factura);
    }
}

/// <summary>Los documentos con los que salió lo que se devuelve, como están hoy.</summary>
/// <param name="Recibidas">Las devoluciones que ya han llegado de lo que salió con esas facturas, sin albarán.</param>
internal sealed record DocumentosDevueltos(IReadOnlyList<AlbaranVenta> Albaranes, FacturasDeHoy Facturas, IReadOnlyList<DevolucionVenta> Recibidas)
{
    /// <summary>
    /// Lo que puede devolver todavía de una línea de un albarán: ni más de lo que se le entregó y no ha devuelto, ni lo que ya se le ha quitado de la factura sin
    /// que mediara una devolución.
    /// </summary>
    public decimal Maximo(AlbaranVenta albaran, LineaAlbaranVenta linea) => albaran.Estado is EstadoAlbaranVenta.Anulado ? 0m
        : Math.Max(0m, Math.Min(linea.Cantidad - linea.CantidadDevuelta,
            linea.Cantidad - linea.CantidadFacturada + Facturas.De(albaran, linea).Sum(f => f.Linea.Cantidad) - (linea.CantidadDevuelta - linea.CantidadAbonada)));

    /// <summary>Lo que puede devolver todavía de una línea de una factura o de un ticket con los que salió la mercancía.</summary>
    public decimal Maximo(LineaFacturada linea) => Math.Max(0m, linea.Linea.Cantidad - Recibidas.SelectMany(d => d.Lineas).Where(l => l.LineaFacturaId == linea.Origen.Id).Sum(l => l.PorAbonar));

    /// <summary>Las líneas de factura con las que salió un artículo, sin albarán.</summary>
    public IEnumerable<LineaFacturada> SinAlbaran() => Facturas.Lineas.Where(l => l.Origen is { AlbaranId: null, ProductoId: not null, EsImpuestoPlastico: false } && l.Linea is { Cantidad: > 0m, Linea.PrecioDocumento: >= 0m });

    public (AlbaranVenta Albaran, LineaAlbaranVenta Linea)? LineaDeAlbaran(Guid lineaId) =>
        Albaranes.SelectMany(a => a.Lineas.Select(l => (Albaran: a, Linea: l))).FirstOrDefault(x => x.Linea.Id == lineaId) is { Linea: not null } suya ? suya : null;
}

/// <summary>Lo que se le entregó a un cliente y lo que se le facturó sin albarán, según lo que se haya buscado.</summary>
/// <param name="EnFacturas">Las líneas que no salen de ningún albarán: mercancía, servicios y cargos.</param>
/// <param name="HayMas">Hay más documentos de los que se han leído.</param>
internal sealed record Entregado(DocumentosDevueltos Documentos, IReadOnlyList<(AlbaranVenta Albaran, LineaAlbaranVenta Linea)> EnAlbaranes, IReadOnlyList<LineaFacturada> EnFacturas, bool HayMas);

/// <summary>De qué documentos sale una devolución.</summary>
public sealed record OrigenesPedidos(IReadOnlyCollection<Guid> Albaranes, IReadOnlyCollection<Guid> Facturas);

/// <summary>
/// Lee los documentos con los que salió lo que se devuelve y las facturas en las que va, y las reserva: mientras se devuelve o se abona, nadie más las corrige,
/// las anula ni factura esos albaranes.
/// </summary>
public sealed class OrigenesDeDevolucion
{
    private readonly IRepositorioAlbaranesVenta _albaranes;
    private readonly IRepositorioFacturas _facturas;
    private readonly IRepositorioDevolucionesVenta _devoluciones;
    private readonly IConsultaDevolucionesVenta _consulta;
    private readonly IUnidadDeTrabajoFacturacion _unidad;
    private readonly IReloj _reloj;

    public OrigenesDeDevolucion(IRepositorioAlbaranesVenta albaranes, IRepositorioFacturas facturas, IRepositorioDevolucionesVenta devoluciones, IConsultaDevolucionesVenta consulta,
        IUnidadDeTrabajoFacturacion unidad, IReloj reloj)
    {
        _albaranes = albaranes;
        _facturas = facturas;
        _devoluciones = devoluciones;
        _consulta = consulta;
        _unidad = unidad;
        _reloj = reloj;
    }

    /// <summary>
    /// Espera a que termine quien esté con esos documentos y no deja empezar a otro hasta que se guarde. Primero las facturas, por su orden, y después los
    /// albaranes, como quien rectifica o anula. Va antes de leer nada para cambiarlo.
    /// </summary>
    /// <param name="cuales">De dónde sale la devolución. Se vuelve a mirar cada vez, porque puede haber cambiado mientras se esperaba.</param>
    internal async Task ReservarAsync(Guid empresaId, Func<Task<OrigenesPedidos>> cuales, CancellationToken ct)
    {
        var reservadas = new HashSet<Guid>();
        var conAlbaranes = false;
        while (true)
        {
            var (_, facturas) = await TodosAsync(empresaId, await cuales().ConfigureAwait(false), ct).ConfigureAwait(false);
            var nuevas = facturas.Where(id => !reservadas.Contains(id)).Order().ToList();
            foreach (var id in nuevas)
            {
                await _unidad.BloquearAsync(Turnos.De("rectificar", id), ct).ConfigureAwait(false);
                reservadas.Add(id);
            }

            if (nuevas.Count > 0)
            {
                continue;
            }

            if (conAlbaranes)
            {
                return;
            }

            await _albaranes.BloquearAsync(empresaId, ct).ConfigureAwait(false);
            conAlbaranes = true;
        }
    }

    /// <summary>
    /// Lo que se le entregó con un albarán, lo que lleva una factura o un ticket —también lo de los albaranes que factura— o lo último que se llevó un cliente.
    /// </summary>
    /// <param name="todo">También lo que ya ha devuelto entero y lo que se le facturó sin ser un artículo.</param>
    internal async Task<Entregado> BuscarAsync(Guid empresaId, FiltroDevolvible filtro, bool todo, CancellationToken ct)
    {
        var deCliente = filtro.AlbaranId is null && filtro.FacturaId is null;
        var cuales = filtro.AlbaranId is { } albaranId ? new OrigenesPedidos([albaranId], [])
            : filtro.FacturaId is { } facturaId ? new OrigenesPedidos([], [facturaId])
            : await _consulta.EntregasDeClienteAsync(empresaId, filtro.ClienteId!.Value, filtro.Desde, string.IsNullOrWhiteSpace(filtro.Texto) ? null : filtro.Texto.Trim(), todo, ct).ConfigureAwait(false);
        var documentos = await LeerAsync(empresaId, cuales, ct).ConfigureAwait(false);

        // De un albarán, solo lo suyo, aunque su factura lleve también otros.
        var suyos = (filtro.FacturaId is null ? documentos.Albaranes.Where(a => cuales.Albaranes.Contains(a.Id)) : documentos.Albaranes)
            .SelectMany(a => a.Lineas.Where(l => l.PrecioUnitario is null or >= 0m).Select(l => (Albaran: a, Linea: l))).ToList();
        var facturas = cuales.Facturas.Count == 0 ? [] : (await _consulta.CadenaDeFacturasAsync(empresaId, cuales.Facturas, ct).ConfigureAwait(false)).ToHashSet();
        if (filtro.FacturaId is not null)
        {
            // Lo que va en esa factura, no lo demás de sus albaranes.
            var enElla = documentos.Facturas.Lineas.Where(l => facturas.Contains(l.DeOrigen.Id)).SelectMany(l => documentos.Albaranes.Select(a => FacturasDeHoy.LineaDe(a, l.Origen))).OfType<Guid>().ToHashSet();
            suyos.RemoveAll(x => !enElla.Contains(x.Linea.Id));
        }

        return new Entregado(documentos, suyos,
            documentos.Facturas.Lineas.Where(l => facturas.Contains(l.DeOrigen.Id) && l.Origen is { AlbaranId: null, EsImpuestoPlastico: false } && l.Linea is { Cantidad: > 0m, Linea.PrecioDocumento: >= 0m }).ToList(),
            deCliente && cuales.Albaranes.Count + cuales.Facturas.Count >= FiltroDevolvible.Maximo);
    }

    internal async Task<DocumentosDevueltos> LeerAsync(Guid empresaId, OrigenesPedidos cuales, CancellationToken ct)
    {
        var (albaranes, facturas) = await TodosAsync(empresaId, cuales, ct).ConfigureAwait(false);
        return new DocumentosDevueltos(
            albaranes.Count == 0 ? [] : await _albaranes.ListarPorIdsAsync(empresaId, albaranes, ct).ConfigureAwait(false),
            new FacturasDeHoy(await _facturas.ListarPorIdsAsync(empresaId, facturas, ct).ConfigureAwait(false), await _facturas.ListarDiferenciasAsync(empresaId, facturas, ct).ConfigureAwait(false)),
            facturas.Count == 0 ? [] : await _devoluciones.RecibidasDeFacturasAsync(empresaId, facturas, ct).ConfigureAwait(false));
    }

    /// <summary>Con qué salió del almacén lo que se devuelve en una línea.</summary>
    internal EntregaAnterior Entrega(DocumentosDevueltos documentos, LineaDevolucionVenta linea)
    {
        if (linea.AlbaranId is { } albaranId)
        {
            return EntregaDeAlbaran.De(documentos.Albaranes.First(a => a.Id == albaranId), _reloj);
        }

        return Entrega(documentos, documentos.Facturas.Lineas.First(l => l.Origen.Id == linea.LineaFacturaId));
    }

    internal EntregaAnterior Entrega(DocumentosDevueltos documentos, LineaFacturada linea)
    {
        var primera = documentos.Facturas.Primera(linea.DeOrigen);
        return new EntregaAnterior(primera.NumeroCompleto, _reloj.Zona.Dia(primera.CreadoEn), primera.Id, ConFactura: true);
    }

    /// <summary>Los albaranes y las facturas que hay que mirar: también los albaranes de esas facturas y las demás facturas de esos albaranes.</summary>
    private async Task<(IReadOnlyCollection<Guid> Albaranes, IReadOnlyCollection<Guid> Facturas)> TodosAsync(Guid empresaId, OrigenesPedidos cuales, CancellationToken ct)
    {
        var facturas = cuales.Facturas.Count == 0 ? [] : await _consulta.CadenaDeFacturasAsync(empresaId, cuales.Facturas, ct).ConfigureAwait(false);
        var albaranes = cuales.Albaranes.Concat(facturas.Count == 0 ? [] : await _consulta.AlbaranesDeFacturasAsync(empresaId, facturas, ct).ConfigureAwait(false)).ToHashSet();
        var suyas = albaranes.Count == 0 ? [] : await _consulta.FacturasDeAlbaranesAsync(empresaId, albaranes, ct).ConfigureAwait(false);
        return suyas.All(facturas.Contains) ? (albaranes, facturas) : (albaranes, await _consulta.CadenaDeFacturasAsync(empresaId, facturas.Union(suyas).ToList(), ct).ConfigureAwait(false));
    }
}

/// <summary>
/// Lo que cambia alrededor de un albarán cuando cambia lo que se le ha devuelto, lo que se le ha facturado o sus líneas: lo que se descuenta de lo pendiente de
/// facturar pasa a sus pedidos y a sus devoluciones.
/// </summary>
public sealed class DevolucionesDeAlbaran
{
    private readonly IRepositorioPedidosVenta _pedidos;
    private readonly IRepositorioDevolucionesVenta _devoluciones;

    public DevolucionesDeAlbaran(IRepositorioPedidosVenta pedidos, IRepositorioDevolucionesVenta devoluciones)
    {
        _pedidos = pedidos;
        _devoluciones = devoluciones;
    }

    /// <summary>Lo que se descuenta de cada línea, para decirlo antes de cambiar nada.</summary>
    internal static IReadOnlyDictionary<Guid, decimal> Descontado(AlbaranVenta albaran) => albaran.Lineas.ToDictionary(l => l.Id, l => l.CantidadDescontada);

    /// <param name="antes">Lo que se descontaba, según <see cref="Descontado"/>.</param>
    /// <returns>Si el albarán vale otra cosa: hay que contabilizarlo de nuevo.</returns>
    internal async Task<bool> PonerAlDiaAsync(AlbaranVenta albaran, IReadOnlyDictionary<Guid, decimal> antes, CancellationToken ct)
    {
        if (albaran.DevolucionIds is { Count: > 0 } suyas)
        {
            var devuelto = albaran.LoDevuelto();
            foreach (var devolucion in await _devoluciones.ListarPorIdsAsync(albaran.EmpresaId, suyas, ct).ConfigureAwait(false))
            {
                devolucion.PonerAlDia(devuelto);
            }
        }

        // De uno cerrado sin factura no se factura nada más, se devuelva o no.
        var cambian = albaran.Lineas.Select(l => (Linea: l, Cantidad: l.CantidadDescontada - antes.GetValueOrDefault(l.Id))).Where(l => l.Cantidad != 0m).ToList();
        if (cambian.Count == 0 || albaran.Estado is EstadoAlbaranVenta.SinFactura)
        {
            return false;
        }

        foreach (var pedido in await _pedidos.ListarPorIdsAsync(albaran.EmpresaId, albaran.PedidoIds, ct).ConfigureAwait(false))
        {
            pedido.AnotarSinFactura(cambian.Where(l => l.Linea.PedidoId == pedido.Id && l.Linea.LineaPedidoId is not null).Select(l => (l.Linea.LineaPedidoId!.Value, l.Cantidad)).ToList());
        }

        return true;
    }
}
