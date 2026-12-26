using AlxorCore.Compras.Dominio;
using AlxorCore.Nucleo.Aplicacion;
using AlxorCore.Nucleo.Comun;
using AlxorCore.Nucleo.Resultados;
using AlxorCore.Nucleo.Tiempo;
using AlxorCore.Terceros.Aplicacion;

namespace AlxorCore.Compras.Aplicacion;

/// <summary>Un albarán de compra con todo lo que se ve en su ficha: sus pedidos, lo que falta por recibir de ellos y los totales con IVA.</summary>
public sealed class ObtenerAlbaranCompra
{
    private readonly IRepositorioAlbaranes _albaranes;
    private readonly IRepositorioPedidos _pedidos;
    private readonly CabecerasDePedido _cabeceras;
    private readonly IvaDePedido _iva;
    private readonly PreciosAlRecibirPedido _precios;
    private readonly IRepositorioDevolucionesCompra _devoluciones;

    public ObtenerAlbaranCompra(IRepositorioAlbaranes albaranes, IRepositorioPedidos pedidos, CabecerasDePedido cabeceras, IvaDePedido iva, PreciosAlRecibirPedido precios, IRepositorioDevolucionesCompra devoluciones)
    {
        _devoluciones = devoluciones;
        _albaranes = albaranes;
        _pedidos = pedidos;
        _cabeceras = cabeceras;
        _iva = iva;
        _precios = precios;
    }

    internal static Error NoExiste() => Error.NoEncontrado("albaran.no_encontrado", "No se encontró el albarán.");

    public async Task<Resultado<AlbaranDto>> EjecutarAsync(Guid empresaId, Guid id, CancellationToken ct = default) =>
        await _albaranes.ObtenerAsync(empresaId, id, ct).ConfigureAwait(false) is { } albaran ? Resultado.Ok(await CompletarAsync(albaran, ct).ConfigureAwait(false)) : Resultado.Fallo<AlbaranDto>(NoExiste());

    internal async Task<AlbaranDto> CompletarAsync(AlbaranCompra albaran, CancellationToken ct)
    {
        var dto = AlbaranDto.Desde(albaran);
        var suyas = albaran.Lineas.Select(l => l.LineaPedidoId).OfType<Guid>().Distinct().ToList();
        var pedidos = suyas.Count == 0 ? [] : await _pedidos.DeLineasAsync(albaran.EmpresaId, suyas, ct).ConfigureAwait(false);
        var numeros = pedidos.ToDictionary(p => p.Id, p => p.NumeroCompleto);
        var pedidas = pedidos.SelectMany(p => p.Lineas).ToDictionary(l => l.Id);
        var proveedor = await _cabeceras.ProveedorAsync(albaran.ProveedorId, ct).ConfigureAwait(false);
        return dto with
        {
            Pedidos = albaran.PedidoIds.Select(p => new PedidoDeAlbaranDto(p, numeros.GetValueOrDefault(p, string.Empty))).ToList(),
            Lineas = dto.Lineas.Select(l => l.LineaPedidoId is { } id && pedidas.TryGetValue(id, out var pedida) ? l with
            {
                PedidoNumero = numeros.GetValueOrDefault(l.PedidoId ?? Guid.Empty), PendientePedido = pedida.PendienteRecibir,
                PrecioPedido = l.SinPrecio || l.PrecioSinConceptos != pedida.PrecioUnitario || l.Descuento != pedida.Descuento || l.Descuento2 != pedida.Descuento2 ? pedida.PrecioUnitario : null,
            } : l).ToList(),
            Totales = await TotalesAsync(albaran, proveedor, dto.Conceptos, ct).ConfigureAwait(false),
            Devoluciones = (await _devoluciones.DeAlbaranesAsync(albaran.EmpresaId, [albaran.Id], ct).ConfigureAwait(false)).OrderBy(d => d.Fecha).ThenBy(d => d.Numero)
                .Select(d => new DevolucionDeAlbaranDto(d.Id, d.NumeroCompleto, d.Estado)).ToList(),
            ActualizarPrecios = await _precios.SeActualizanAsync(albaran.EmpresaId, ct).ConfigureAwait(false),
            FormaPagoProveedor = proveedor is null ? null : (await _cabeceras.FormaPagoHabitualAsync(albaran.EmpresaId, proveedor, ct).ConfigureAwait(false)).Nombre,
        };
    }

    internal Task<TotalesPedidoDto> TotalesAsync(AlbaranCompra albaran, ProveedorDto? proveedor, IReadOnlyList<ConceptoPedidoDto> conceptos, CancellationToken ct) =>
        _iva.TotalesAsync(albaran.EmpresaId, proveedor, albaran.Lineas.Select(l => (l.CodigoIva, l.ProductoId, l.Importe)).ToList(), conceptos, ct);
}

/// <summary>Un pedido con mercancía por recibir.</summary>
/// <param name="Referencia">El número que le da el proveedor.</param>
public sealed record PedidoPorRecibirDto(Guid Id, string NumeroCompleto, DateOnly Fecha, string? Referencia, string Divisa, IReadOnlyList<LineaPorRecibirDto> Lineas)
{
    /// <summary>Las unidades de su moneda que se dan por un euro.</summary>
    public decimal Cambio { get; init; } = 1m;

    /// <summary>El cambio se acordó con el proveedor: no es el del día.</summary>
    public bool CambioPactado { get; init; }

    public DateOnly? FechaPrevista { get; init; }

    public DeMaestro Almacen { get; init; } = DeMaestro.Ninguno;

    public string? Incoterm { get; init; }

    public PortesCompra Portes { get; init; }

    public DeMaestro Transportista { get; init; } = DeMaestro.Ninguno;

    /// <summary>Ninguna = la del proveedor.</summary>
    public DeMaestro FormaPago { get; init; } = DeMaestro.Ninguno;

    public Guid? CentroCosteId { get; init; }

    public string? Observaciones { get; init; }

    internal static PedidoPorRecibirDto De(PedidoCompra p, IReadOnlyList<LineaPorRecibirDto> lineas) => new(p.Id, p.NumeroCompleto, p.Fecha, p.Referencia, p.Divisa, lineas)
    {
        Cambio = p.Moneda.PorEuro, CambioPactado = p.CambioPactado, FechaPrevista = p.FechaPrevista, Almacen = new(p.AlmacenId, p.AlmacenNombre), Incoterm = p.Incoterm, Portes = p.Portes, Transportista = new(p.TransportistaId, p.TransportistaNombre),
        FormaPago = new(p.FormaPagoId, p.FormaPagoNombre), CentroCosteId = p.CentroCosteId, Observaciones = p.Observaciones,
    };
}

/// <summary>Con qué se empieza un albarán de un proveedor: lo habitual en él y lo que le falta por servir.</summary>
/// <param name="Aviso">Por qué no se le puede recibir mercancía, si no se puede.</param>
/// <param name="ActualizarPrecios">Si la empresa guarda los precios recibidos como los del proveedor cuando no se dice otra cosa.</param>
public sealed record InicioAlbaranCompra(PropuestaPedidoCompra Propuesta, IReadOnlyList<PedidoPorRecibirDto> Pedidos, string? Aviso, bool ActualizarPrecios);

/// <summary>Lo que hace falta para hacer un albarán: la propuesta del proveedor y sus pedidos con mercancía por recibir.</summary>
public sealed class EmpezarAlbaranCompra
{
    private readonly IRepositorioPedidos _pedidos;
    private readonly CabecerasDePedido _cabeceras;
    private readonly ReglasDeAlbaranCompra _reglas;
    private readonly ConsultarPorRecibir _porRecibir;
    private readonly PreciosAlRecibirPedido _precios;
    private readonly IReloj _reloj;

    public EmpezarAlbaranCompra(IRepositorioPedidos pedidos, CabecerasDePedido cabeceras, ReglasDeAlbaranCompra reglas, ConsultarPorRecibir porRecibir, PreciosAlRecibirPedido precios, IReloj reloj)
    {
        _pedidos = pedidos;
        _cabeceras = cabeceras;
        _reglas = reglas;
        _porRecibir = porRecibir;
        _precios = precios;
        _reloj = reloj;
    }

    public async Task<Resultado<InicioAlbaranCompra>> EjecutarAsync(Guid empresaId, Guid proveedorId, DateOnly? fecha, CancellationToken ct = default)
    {
        var dia = fecha ?? _reloj.Hoy;
        if (await _cabeceras.ProveedorAsync(proveedorId, ct).ConfigureAwait(false) is not { } proveedor)
        {
            return Resultado.Fallo<InicioAlbaranCompra>(Error.NoEncontrado("proveedor.no_encontrado", "El proveedor no existe."));
        }

        var pedidos = await _pedidos.PorRecibirAsync(empresaId, proveedorId, ct).ConfigureAwait(false);
        var lineas = await _porRecibir.LineasAsync(pedidos, ct).ConfigureAwait(false);
        var noSePuede = await _reglas.NoSeLeRecibeAsync(empresaId, proveedorId, proveedor, dia, conPedido: pedidos.Count > 0, ct).ConfigureAwait(false);
        return Resultado.Ok(new InicioAlbaranCompra(await _cabeceras.DelProveedorAsync(empresaId, proveedor, dia, ct).ConfigureAwait(false),
            pedidos.Zip(lineas, PedidoPorRecibirDto.De).ToList(), noSePuede?.Mensaje, await _precios.SeActualizanAsync(empresaId, ct).ConfigureAwait(false)));
    }
}

/// <summary>Un albarán que se está escribiendo.</summary>
/// <param name="AlbaranId">El que se cambia. Null si es nuevo.</param>
/// <param name="Divisa">Null = la del albarán, la de sus pedidos o la del proveedor.</param>
/// <param name="Cambio">Las unidades que se dan por un euro.</param>
public sealed record PreverAlbaranCompraComando(IReadOnlyList<LineaAlbaranCompraComando>? Lineas, IReadOnlyList<ConceptoCompraComando>? Conceptos = null, Guid? ProveedorId = null, Guid? AlbaranId = null, DateOnly? Fecha = null,
    string? Divisa = null, decimal? Cambio = null);

/// <summary>Cómo quedaría un albarán.</summary>
/// <param name="Lineas">En el orden en que se han mandado.</param>
/// <param name="Conceptos">En el orden en que se han mandado, con lo que suma cada uno.</param>
/// <param name="Divisa">En la que va, con su cambio por un euro.</param>
/// <param name="Avisos">Lo que no se ha podido aplicar.</param>
public sealed record AlbaranCompraPrevisto(IReadOnlyList<LineaAlbaranDto> Lineas, IReadOnlyList<ConceptoPedidoDto> Conceptos, decimal NetoLineas, TotalesPedidoDto Totales, string Divisa, decimal Cambio, IReadOnlyList<string> Avisos);

/// <summary>Calcula un albarán de compra sin guardarlo: cómo quedan los precios, los conceptos adicionales y los totales. Con las mismas reglas que al guardarlo.</summary>
public sealed class PreverAlbaranCompra
{
    private readonly IRepositorioAlbaranes _albaranes;
    private readonly CabecerasDePedido _cabeceras;
    private readonly ReglasDeAlbaranCompra _reglas;
    private readonly PreparacionAlbaranCompra _preparacion;
    private readonly MonedasDeDocumento _monedas;
    private readonly ObtenerAlbaranCompra _obtener;
    private readonly IReloj _reloj;

    public PreverAlbaranCompra(IRepositorioAlbaranes albaranes, CabecerasDePedido cabeceras, ReglasDeAlbaranCompra reglas, PreparacionAlbaranCompra preparacion, MonedasDeDocumento monedas, ObtenerAlbaranCompra obtener,
        IReloj reloj)
    {
        _albaranes = albaranes;
        _cabeceras = cabeceras;
        _reglas = reglas;
        _preparacion = preparacion;
        _monedas = monedas;
        _obtener = obtener;
        _reloj = reloj;
    }

    public async Task<Resultado<AlbaranCompraPrevisto>> EjecutarAsync(Guid empresaId, PreverAlbaranCompraComando d, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(d);
        var actual = d.AlbaranId is { } id ? await _albaranes.ObtenerAsync(empresaId, id, ct).ConfigureAwait(false) : null;
        if (d.AlbaranId is not null && actual is null)
        {
            return No(ObtenerAlbaranCompra.NoExiste());
        }

        var suyas = actual?.Lineas.ToDictionary(l => l.Id) ?? [];
        var lineas = (d.Lineas ?? []).Select(l => l.Id is { } suya && suyas.TryGetValue(suya, out var linea) && l.LineaPedidoId is null ? l with { LineaPedidoId = linea.LineaPedidoId } : l).ToList();
        var pedidos = await _reglas.PedidosAsync(empresaId, lineas, actual is null ? d.ProveedorId : actual.ProveedorId, ct).ConfigureAwait(false);
        if (pedidos.EsFallo)
        {
            return No(pedidos.Error);
        }

        var fecha = d.Fecha ?? actual?.Fecha ?? _reloj.Hoy;
        var proveedor = await _cabeceras.ProveedorAsync(actual is null ? d.ProveedorId ?? (pedidos.Valor is [var primero, ..] ? primero.ProveedorId : null) : actual.ProveedorId, ct).ConfigureAwait(false);
        var moneda = actual is not null && d.Divisa is null && d.Cambio is null ? Resultado.Ok(actual.Moneda)
            : await _monedas.ResolverAsync(CrearAlbaranCompra.Documento, empresaId, new MonedaPedida(d.Divisa, d.Cambio), proveedor?.Divisa, fecha, actual is null ? null : (actual.Moneda, actual.Fecha), pedidos.Valor, ct)
                .ConfigureAwait(false);
        if (moneda.EsFallo)
        {
            return No(moneda.Error);
        }

        if (lineas.Count == 0)
        {
            return Resultado.Ok(new AlbaranCompraPrevisto([], (d.Conceptos ?? []).Select(PreverPedidoCompra.SinCalcular).ToList(), 0m, new TotalesPedidoDto(0m, 0m, 0m, 0m, []), moneda.Valor.Divisa, moneda.Valor.PorEuro, []));
        }

        var preparado = await _preparacion.PrepararAsync(empresaId,
            new ContenidoAlbaran(proveedor, moneda.Valor, fecha, lineas, actual is null ? ConceptosDeCompra.DeAlbaranNuevo(d.Conceptos, lineas) : d.Conceptos, null, pedidos.Valor, actual, ParaGuardar: false), ct).ConfigureAwait(false);
        if (preparado.EsFallo)
        {
            return No(preparado.Error);
        }

        // Uno que no se guarda: así suma lo mismo que sumará.
        var visto = AlbaranCompra.Crear(empresaId, new ProveedorDelAlbaran(null, proveedor?.Nombre ?? "—"), fecha, 1, moneda.Valor,
            preparado.Valor.Lineas.Select(l => l with { Linea = l.Linea with { LineaId = null, NuevoId = l.Linea.SuId } }).ToList(), _reloj, conceptos: preparado.Valor.Conceptos.Select(c => c with { Id = null }).ToList());
        if (visto.EsFallo)
        {
            return No(visto.Error);
        }

        var dto = AlbaranDto.Desde(visto.Valor);
        var conceptos = dto.Conceptos.Zip(preparado.Valor.Conceptos, (c, suyo) => suyo.Id is { } deAntes ? c with { Id = deAntes } : c).ToList();
        return Resultado.Ok(new AlbaranCompraPrevisto(dto.Lineas, d.Conceptos is null ? conceptos : PreverPedidoCompra.ComoSeMandaron(d.Conceptos, conceptos), dto.NetoLineas,
            await _obtener.TotalesAsync(visto.Valor, proveedor, dto.Conceptos, ct).ConfigureAwait(false), moneda.Valor.Divisa, moneda.Valor.PorEuro, preparado.Valor.Avisos));
    }

    private static Resultado<AlbaranCompraPrevisto> No(Error error) => Resultado.Fallo<AlbaranCompraPrevisto>(error);
}

/// <summary>
/// Reparte lo que se factura de un pedido entre los albaranes con los que entró: los más antiguos primero, y al precio que tiene cada uno.
/// </summary>
internal static class FacturacionDeAlbaranes
{
    /// <param name="albaranes">Los del pedido, el más antiguo primero.</param>
    /// <param name="sinPrecio">Admite lo que se recibió sin precio: se le pondrá en la factura.</param>
    public static Resultado<IReadOnlyList<LineaAFacturarCompra>> Repartir(IReadOnlyList<LineaAFacturarCompra> lineas, IReadOnlyList<AlbaranCompra> albaranes, bool sinPrecio = false)
    {
        var quedan = albaranes.Where(a => !a.PuedeCambiarse().EsFallo).SelectMany(a => a.Lineas.Where(l => l.PendienteFacturar > 0m).Select(l => (Albaran: a, Linea: l))).ToLookup(x => x.Linea.LineaPedidoId);
        var repartidas = new List<LineaAFacturarCompra>(lineas.Count);
        foreach (var l in lineas)
        {
            var suyo = new List<LineaDeAlbaranAFacturar>();
            var falta = l.CantidadRecibida;
            foreach (var (albaran, linea) in quedan[l.Linea.Id])
            {
                if (falta <= 0m)
                {
                    break;
                }

                if (linea.SinValorar && !sinPrecio)
                {
                    return Resultado.Fallo<IReadOnlyList<LineaAFacturarCompra>>(Error.Conflicto("albaran.sin_valorar", $"«{linea.Descripcion}» no tiene precio en el albarán {albaran.NumeroCompleto}: indícalo antes de facturarlo."));
                }

                var cantidad = Math.Min(falta, linea.PendienteFacturar);
                suyo.Add(new LineaDeAlbaranAFacturar(linea, cantidad));
                falta -= cantidad;
            }

            repartidas.Add(l with { Recibido = suyo });
        }

        return Resultado.Ok<IReadOnlyList<LineaAFacturarCompra>>(repartidas);
    }

    /// <summary>Anota en cada albarán lo suyo de un gasto ya registrado.</summary>
    public static Resultado Facturar(Guid gastoId, IReadOnlyList<LineaAFacturarCompra> lineas, IReadOnlyList<AlbaranCompra> albaranes)
    {
        var suyas = lineas.SelectMany(l => l.Recibido).ToList();
        foreach (var albaran in albaranes)
        {
            var delAlbaran = suyas.Where(s => albaran.Lineas.Any(l => l.Id == s.Linea.Id)).ToList();
            if (delAlbaran.Count > 0 && albaran.Facturar(gastoId, delAlbaran) is { EsFallo: true } no)
            {
                return no;
            }
        }

        return Resultado.Ok();
    }
}
