using AlxorCore.Compras.Dominio;
using AlxorCore.Nucleo.Aplicacion;
using AlxorCore.Nucleo.Comun;
using AlxorCore.Nucleo.Resultados;
using AlxorCore.Nucleo.Tiempo;
using AlxorCore.Terceros.Aplicacion;

namespace AlxorCore.Compras.Aplicacion;

/// <summary>Un concepto adicional de un pedido o de un albarán de compra: portes, seguro, envases, descuento de campaña…</summary>
/// <param name="Valor">El importe, el tanto por ciento o lo que se cobra por cada kilo, unidad, bulto o palé, en la moneda del documento.</param>
/// <param name="CodigoIva">El de su línea en la factura, si va aparte. Null = el que tenía o, si es nuevo, el de su línea o el que corresponde al proveedor.</param>
/// <param name="EsAbono">Resta en lugar de sumar.</param>
/// <param name="Destino">En línea aparte, dentro del precio de la mercancía o solo en su coste, porque lo factura otro.</param>
/// <param name="Cuenta">La cuenta de gasto de su línea, si va aparte. Null = la que digan las reglas de contabilización.</param>
/// <param name="AcreedorId">Si es solo coste, el proveedor que lo factura. Null = sin indicar.</param>
/// <param name="EnCoste">Va aparte, pero es parte de lo que cuesta la mercancía: entra con ella en el almacén.</param>
public sealed record ConceptoCompraComando(string? Concepto, decimal Valor, string? CodigoIva = null, bool EsAbono = false, CalculoCargo Calculo = CalculoCargo.Importe, DestinoCargo Destino = DestinoCargo.Aparte,
    RepartoCargo Reparto = RepartoCargo.PorImporte, BaseCargo Base = BaseCargo.Neto, bool PorDefecto = false, string? Cuenta = null, Guid? AcreedorId = null, bool EnCoste = false)
{
    /// <summary>El que ya está en el documento. Null = se añade. En uno nuevo no cuenta.</summary>
    public Guid? Id { get; init; }

    /// <summary>El número de la línea sobre la que se calcula, desde 1 y en el orden en que se mandan con él. Null = todo el documento.</summary>
    public int? Linea { get; init; }

    /// <summary>En lugar de uno escrito, los que la empresa añade siempre al artículo de esa línea. Es lo único que se lee de él.</summary>
    public bool DelArticulo { get; init; }

    /// <summary>Lo escrito, comprobado por sí solo. El IVA, la cuenta y el acreedor se comprueban después.</summary>
    internal Resultado<DatosCargo> Datos(IReadOnlyList<DatosLineaCompra> lineas)
    {
        if (Linea is < 1 || Linea > lineas.Count)
        {
            return Resultado.Fallo<DatosCargo>(DatosCargo.SinSuLinea(Concepto));
        }

        var datos = DatosCargo.Crear(Concepto, Valor, CodigoIva, Calculo, EsAbono, Destino, Reparto, Base, PorDefecto);
        if (datos.EsCorrecto)
        {
            // Lo que factura el mismo proveedor no tiene otro acreedor.
            var acreedor = Destino == DestinoCargo.SoloCoste && AcreedorId is { } id && id != Guid.Empty ? new AcreedorCargo(id, string.Empty) : null;
            datos = datos.Valor.Con(new DetalleCargo(Cuenta, acreedor) { EnCoste = EnCoste });
        }

        return datos.EsFallo || Linea is not { } n ? datos : datos.Valor.EnLinea(lineas[n - 1].SuId);
    }
}

/// <summary>Un concepto adicional de un pedido o de un albarán de compra, con lo que suma.</summary>
public sealed record ConceptoPedidoDto(Guid Id, string Concepto, decimal Valor, string CodigoIva, bool EsAbono, CalculoCargo Calculo, DestinoCargo Destino, RepartoCargo Reparto, BaseCargo Base, bool PorDefecto)
{
    /// <summary>Los kilos, unidades, bultos o palés por los que se cobra, si va aparte. Uno si es un importe o un tanto por ciento.</summary>
    public decimal Cantidad { get; init; } = 1m;

    /// <summary>Lo que suma al documento o, si es solo coste, a lo que cuesta la mercancía. Con signo menos si resta.</summary>
    public decimal Importe { get; init; }

    public string? Cuenta { get; init; }

    public Guid? AcreedorId { get; init; }

    public string? AcreedorNombre { get; init; }

    public bool EnCoste { get; init; }

    /// <summary>La línea sobre la que se calcula. Null = todo el documento.</summary>
    public Guid? LineaId { get; init; }

    /// <summary>Está en alguna factura del proveedor: ya no cambia.</summary>
    public bool Facturado { get; init; }

    /// <summary>Se ha facturado o está repartido en mercancía recibida: ya no se puede cambiar ni quitar.</summary>
    public bool Fijado { get; init; }

    internal static IReadOnlyList<ConceptoPedidoDto> De(PedidoCompra p) =>
        De(p.Conceptos, p.ConceptosAparte, c => p.Lineas.Sum(l => l.CantidadEnPie * l.DeUnConcepto(c)), p.ConceptoFacturado, c => p.YaEnMercancia(c.Datos()));

    internal static IReadOnlyList<ConceptoPedidoDto> De(AlbaranCompra a) =>
        De(a.Conceptos, a.ConceptosAparte, c => a.Lineas.Sum(l => l.Cantidad * l.DeUnConcepto(c)), a.ConceptoFacturado, _ => a.Facturaciones.Count > 0);

    private static List<ConceptoPedidoDto> De(IReadOnlyList<ConceptoDeCompra> conceptos, IReadOnlyList<CargoAparte> vanAparte, Func<ConceptoDeCompra, decimal> enLasLineas, Func<Guid, bool> estaFacturado,
        Func<ConceptoDeCompra, bool> estaFijado)
    {
        var aparte = vanAparte.ToDictionary(c => c.Orden);
        return conceptos.Select((c, i) =>
        {
            var facturado = estaFacturado(c.Id);
            var (cantidad, importe) = aparte.TryGetValue(i + 1, out var suyo) ? (suyo.Cantidad, suyo.Importe) : (1m, Redondeo.Dos(enLasLineas(c)));
            return new ConceptoPedidoDto(c.Id, c.Concepto, c.Valor, c.CodigoIva, c.EsAbono, c.Calculo, c.Destino, c.Reparto, c.Base, c.PorDefecto)
            {
                Cantidad = cantidad, Importe = importe, Cuenta = c.CuentaContable, AcreedorId = c.AcreedorId, AcreedorNombre = c.AcreedorNombre, EnCoste = c.EnCoste, LineaId = c.LineaId, Facturado = facturado,
                Fijado = facturado || estaFijado(c),
            };
        }).ToList();
    }
}

/// <summary>Los conceptos adicionales de un pedido o de un albarán de compra: los comprueba, les pone su IVA y reparte entre las líneas los que entran en su precio o en su coste.</summary>
public sealed class ConceptosDeCompra
{
    private readonly DetallesDeCargos _detalles;
    private readonly IvaDePedido _iva;
    private readonly ConceptosDeLaEmpresa _deLaEmpresa;

    public ConceptosDeCompra(DetallesDeCargos detalles, IvaDePedido iva, ConceptosDeLaEmpresa deLaEmpresa)
    {
        _detalles = detalles;
        _iva = iva;
        _deLaEmpresa = deLaEmpresa;
    }

    /// <summary>Las líneas y los conceptos con los que ha de quedar un documento.</summary>
    /// <param name="pedidos">Null = los que tiene, sin los de las líneas que se quitan; en uno nuevo, los que la empresa añade siempre a ese proveedor.</param>
    /// <param name="actual">El que se cambia. Null si es nuevo.</param>
    /// <param name="paraGuardar">Sin los que la empresa añade siempre y en este documento no suman nada.</param>
    internal async Task<Resultado<PedidoConConceptos>> PonerAsync(Guid empresaId, ProveedorDto? proveedor, IReadOnlyList<DatosLineaCompra> lineas, IReadOnlyList<ConceptoCompraComando>? pedidos, MonedaDocumento moneda,
        DocumentoDeAntes? actual, bool paraGuardar, CancellationToken ct)
    {
        if (pedidos is null && actual is null)
        {
            pedidos = await _deLaEmpresa.DeSiempreAsync(empresaId, proveedor, moneda, lineas.Select(l => l.ProductoId).ToList(), ct).ConfigureAwait(false);
        }
        else if (pedidos?.Where(p => p.DelArticulo).Select(p => p.Linea).ToHashSet() is { Count: > 0 } marcadas)
        {
            var suyos = await _deLaEmpresa.DeSiempreAsync(empresaId, proveedor, moneda, lineas.Select((l, i) => marcadas.Contains(i + 1) ? l.ProductoId : null).ToList(), ct).ConfigureAwait(false);
            pedidos = [.. pedidos.Where(p => !p.DelArticulo), .. suyos.Where(c => c.Linea is not null)];
        }

        var resueltos = pedidos is null ? Resultado.Ok(LosQueTiene(actual, lineas, moneda)) : await ResolverAsync(empresaId, proveedor, pedidos, lineas, actual, ct).ConfigureAwait(false);
        if (resueltos.EsFallo)
        {
            return Resultado.Fallo<PedidoConConceptos>(resueltos.Error);
        }

        var conceptos = EnOrden(resueltos.Valor, lineas);
        var repartidos = ConceptosDePedido.Repartir(lineas, conceptos, actual?.Pedido);
        if (repartidos.EsFallo)
        {
            return Resultado.Fallo<PedidoConConceptos>(repartidos.Error);
        }

        var avisos = repartidos.Valor.Avisos;
        if (paraGuardar && ConceptosDePedido.QueNoSuman(conceptos, repartidos.Valor.Lineas) is { Count: > 0 } sobran)
        {
            conceptos.RemoveAll(sobran.Contains);
            repartidos = ConceptosDePedido.Repartir(lineas, conceptos, actual?.Pedido);
        }

        return repartidos.EsFallo ? Resultado.Fallo<PedidoConConceptos>(repartidos.Error) : Resultado.Ok(new PedidoConConceptos(repartidos.Valor.Lineas, conceptos, avisos));
    }

    /// <summary>Los de un albarán nuevo del que no se dice nada: con mercancía de un pedido, que ya trae los suyos, solo los del artículo de cada línea que llega sin pedido.</summary>
    internal static IReadOnlyList<ConceptoCompraComando>? DeAlbaranNuevo(IReadOnlyList<ConceptoCompraComando>? conceptos, IReadOnlyList<LineaAlbaranCompraComando> lineas) =>
        conceptos is not null || lineas.All(l => l.LineaPedidoId is null) ? conceptos
            : lineas.Select((l, i) => (l.LineaPedidoId, Puesto: i + 1)).Where(l => l.LineaPedidoId is null).Select(l => new ConceptoCompraComando(null, 0m) { DelArticulo = true, Linea = l.Puesto }).ToList();

    private static List<DatosConceptoCompra> LosQueTiene(DocumentoDeAntes? actual, IReadOnlyList<DatosLineaCompra> lineas, MonedaDocumento moneda)
    {
        var quedan = lineas.Select(l => l.LineaId).OfType<Guid>().ToHashSet();
        return actual is null ? [] : actual.Conceptos.Where(c => c.LineaId is not { } id || quedan.Contains(id)).Select(c => new DatosConceptoCompra(c.Id, c.Datos().Pasar(actual.Moneda, moneda))).ToList();
    }

    /// <summary>Primero los de cada línea, en el orden de las líneas, y después los de todo el pedido.</summary>
    private static List<DatosConceptoCompra> EnOrden(IEnumerable<DatosConceptoCompra> conceptos, IReadOnlyList<DatosLineaCompra> lineas)
    {
        var puestos = lineas.Select((l, i) => (Id: l.SuId, Puesto: i)).ToDictionary(l => l.Id, l => l.Puesto);
        return conceptos.OrderBy(c => c.Datos.LineaId is { } id ? puestos[id] : int.MaxValue).ToList();
    }

    private async Task<Resultado<List<DatosConceptoCompra>>> ResolverAsync(Guid empresaId, ProveedorDto? proveedor, IReadOnlyList<ConceptoCompraComando> pedidos, IReadOnlyList<DatosLineaCompra> lineas, DocumentoDeAntes? actual,
        CancellationToken ct)
    {
        if (DatosCargo.Demasiados(pedidos.Select(p => p.Linea)) is { } demasiados)
        {
            return No(demasiados);
        }

        var escritos = pedidos.Select(p => p.Datos(lineas)).ToList();
        if (escritos.Find(e => e.EsFallo) is { } noVale)
        {
            return No(noVale.Error);
        }

        var comprobados = await _detalles.ComprobarAsync(empresaId, escritos.ConvertAll(e => e.Valor), ct: ct).ConfigureAwait(false);
        if (comprobados.EsFallo)
        {
            return No(comprobados.Error);
        }

        var regla = await _iva.ReglaAsync(empresaId, proveedor, null, ct).ConfigureAwait(false);
        if (regla.EsFallo)
        {
            return No(regla.Error);
        }

        var suyos = actual?.Conceptos.ToDictionary(c => c.Id) ?? [];
        var resueltos = new List<DatosConceptoCompra>(pedidos.Count);
        foreach (var (pedido, datos) in pedidos.Zip(comprobados.Valor))
        {
            // Lo que no va aparte no tiene IVA propio: se queda con el que le tocaría si algún día va.
            var elDeSuLinea = lineas.FirstOrDefault(l => l.SuId == datos.LineaId)?.CodigoIva;
            var suIva = elDeSuLinea ?? regla.Valor.Comun ?? regla.Valor.Defecto;
            if (datos.Destino == DestinoCargo.Aparte)
            {
                var deAntes = pedido.Id is { } id && suyos.GetValueOrDefault(id) is { Destino: DestinoCargo.Aparte } suyo ? suyo.CodigoIva : null;
                var iva = await _iva.CodigoAsync(empresaId, regla.Valor, pedido.CodigoIva, deAntes ?? elDeSuLinea, null, datos.Concepto, ct).ConfigureAwait(false);
                if (iva.EsFallo)
                {
                    return No(iva.Error);
                }

                suIva = iva.Valor;
            }

            resueltos.Add(new DatosConceptoCompra(actual is null ? null : pedido.Id, datos with { CodigoIva = suIva }));
        }

        return Resultado.Ok(resueltos);

        static Resultado<List<DatosConceptoCompra>> No(Error error) => Resultado.Fallo<List<DatosConceptoCompra>>(error);
    }
}

/// <summary>Cómo queda un documento con sus conceptos adicionales.</summary>
/// <param name="Lineas">Ya con los que entran en su precio o en su coste.</param>
/// <param name="Avisos">Lo que no se ha podido aplicar.</param>
internal sealed record PedidoConConceptos(IReadOnlyList<DatosLineaCompra> Lineas, IReadOnlyList<DatosConceptoCompra> Conceptos, IReadOnlyList<string> Avisos);

/// <summary>Un pedido que se está escribiendo.</summary>
/// <param name="PedidoId">El que se cambia. Null si es nuevo.</param>
/// <param name="Divisa">Null = la del pedido o, si es nuevo, la del proveedor.</param>
/// <param name="Cambio">Las unidades que se dan por un euro. Null = el que tiene o el del día.</param>
public sealed record PreverPedidoCompraComando(IReadOnlyList<LineaPedidoComando>? Lineas, IReadOnlyList<ConceptoCompraComando>? Conceptos = null, Guid? ProveedorId = null, Guid? PedidoId = null, DateOnly? Fecha = null,
    string? Divisa = null, decimal? Cambio = null);

/// <summary>Cómo quedaría un pedido.</summary>
/// <param name="Lineas">En el orden en que se han mandado.</param>
/// <param name="Conceptos">En el orden en que se han mandado, con lo que suma cada uno.</param>
/// <param name="NetoLineas">Lo que suman las líneas, sin los conceptos que van aparte.</param>
/// <param name="Avisos">Lo que no se ha podido aplicar.</param>
public sealed record PedidoCompraPrevisto(IReadOnlyList<LineaPedidoDto> Lineas, IReadOnlyList<ConceptoPedidoDto> Conceptos, decimal NetoLineas, TotalesPedidoDto Totales, IReadOnlyList<string> Avisos);

/// <summary>Calcula un pedido de compra sin guardarlo: cómo quedan los precios, los conceptos adicionales y los totales. Con las mismas reglas que al guardarlo.</summary>
public sealed class PreverPedidoCompra
{
    private readonly IRepositorioPedidos _pedidos;
    private readonly CabecerasDePedido _cabeceras;
    private readonly LineasDePedido _lineas;
    private readonly ConceptosDeCompra _conceptos;
    private readonly IvaDePedido _iva;
    private readonly MonedasDeDocumento _monedas;
    private readonly IReloj _reloj;

    public PreverPedidoCompra(IRepositorioPedidos pedidos, CabecerasDePedido cabeceras, LineasDePedido lineas, ConceptosDeCompra conceptos, IvaDePedido iva, MonedasDeDocumento monedas, IReloj reloj)
    {
        _pedidos = pedidos;
        _cabeceras = cabeceras;
        _lineas = lineas;
        _conceptos = conceptos;
        _iva = iva;
        _monedas = monedas;
        _reloj = reloj;
    }

    public async Task<Resultado<PedidoCompraPrevisto>> EjecutarAsync(Guid empresaId, PreverPedidoCompraComando d, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(d);
        var actual = d.PedidoId is { } id ? await _pedidos.ObtenerPorIdAsync(id, ct).ConfigureAwait(false) : null;
        if (d.PedidoId is not null && actual?.EmpresaId != empresaId)
        {
            return No(DecidirPedido.NoExiste());
        }

        var fecha = d.Fecha ?? actual?.Fecha ?? _reloj.Hoy;
        var proveedor = await _cabeceras.ProveedorAsync(actual is null ? d.ProveedorId : actual.ProveedorId, ct).ConfigureAwait(false);
        var moneda = actual is not null && d.Divisa is null && d.Cambio is null ? Resultado.Ok(actual.Moneda)
            : await _monedas.ResolverAsync(ModificarPedidoCompra.Documento, empresaId, new MonedaPedida(d.Divisa, d.Cambio), proveedor?.Divisa, fecha, actual is null ? null : (actual.Moneda, actual.Fecha), [], ct).ConfigureAwait(false);
        if (moneda.EsFallo)
        {
            return No(moneda.Error);
        }

        var lineas = await _lineas.PrepararAsync(empresaId, proveedor, moneda.Valor, fecha, d.Lineas ?? [], DocumentoDeAntes.De(actual), ct).ConfigureAwait(false);
        if (lineas.EsFallo)
        {
            return No(lineas.Error);
        }

        // Un pedido que se empieza: los conceptos no suman hasta que hay algo sobre lo que calcularlos.
        if (lineas.Valor.Lineas.Count == 0)
        {
            return Resultado.Ok(new PedidoCompraPrevisto([], (d.Conceptos ?? []).Select(SinCalcular).ToList(), 0m, new TotalesPedidoDto(0m, 0m, 0m, 0m, []), []));
        }

        var puestos = await _conceptos.PonerAsync(empresaId, proveedor, lineas.Valor.Lineas, d.Conceptos, moneda.Valor, DocumentoDeAntes.De(actual), paraGuardar: false, ct).ConfigureAwait(false);
        if (puestos.EsFallo)
        {
            return No(puestos.Error);
        }

        // Un pedido que no se guarda: así suma lo mismo que sumará.
        var pedido = actual is null ? PedidoCompra.Crear(empresaId, null, proveedor?.Nombre ?? "—", fecha, 1, puestos.Valor.Lineas, _reloj) : Resultado.Ok(actual);
        if (pedido.EsFallo)
        {
            return No(pedido.Error);
        }

        if (ModificarPedidoCompra.Cambiar(pedido.Valor, fecha, moneda.Valor, puestos.Valor) is { EsFallo: true } noVale)
        {
            return No(noVale.Error);
        }

        var visto = PedidoDto.Desde(pedido.Valor);
        return Resultado.Ok(new PedidoCompraPrevisto(visto.Lineas, d.Conceptos is null ? visto.Conceptos : ComoSeMandaron(d.Conceptos, visto.Conceptos), pedido.Valor.NetoLineas, await _iva.TotalesAsync(empresaId, proveedor, visto.Lineas, visto.Conceptos, ct).ConfigureAwait(false), puestos.Valor.Avisos));
    }

    /// <summary>Se calculan primero los de cada línea, pero se devuelven como se han mandado.</summary>
    internal static IReadOnlyList<ConceptoPedidoDto> ComoSeMandaron(IReadOnlyList<ConceptoCompraComando> mandados, IReadOnlyList<ConceptoPedidoDto> calculados) =>
        mandados.Select((c, i) => (Linea: c.Linea ?? int.MaxValue, Puesto: i)).OrderBy(c => c.Linea).Zip(calculados).OrderBy(c => c.First.Puesto).Select(c => c.Second).ToList();

    internal static ConceptoPedidoDto SinCalcular(ConceptoCompraComando c) =>
        new(c.Id ?? Guid.Empty, c.Concepto ?? string.Empty, c.Valor, c.CodigoIva ?? string.Empty, c.EsAbono, c.Calculo, c.Destino, c.Reparto, c.Base, c.PorDefecto) { Cantidad = 0m, Cuenta = c.Cuenta, AcreedorId = c.AcreedorId, EnCoste = c.EnCoste };

    private static Resultado<PedidoCompraPrevisto> No(Error error) => Resultado.Fallo<PedidoCompraPrevisto>(error);
}
