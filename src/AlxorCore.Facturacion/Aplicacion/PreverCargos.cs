using AlxorCore.Catalogo.Aplicacion;
using AlxorCore.Facturacion.Dominio;
using AlxorCore.Nucleo.Comun;
using AlxorCore.Nucleo.Resultados;
using AlxorCore.Nucleo.Tiempo;
using AlxorCore.Terceros.Aplicacion;

namespace AlxorCore.Facturacion.Aplicacion;

/// <summary>Una línea del documento que se está escribiendo.</summary>
/// <param name="PrecioUnitario">Sin los cargos y abonos del documento. Null = el que le toca al cliente.</param>
/// <param name="DeOtroDocumento">Viene de un pedido o de un presupuesto: los cargos que la empresa aplica siempre ya le entraron allí.</param>
/// <param name="SinPrecio">Se le pondrá después.</param>
/// <param name="PrecioFijo">Ya se entregó a ese precio: ningún cargo entra en él.</param>
public sealed record LineaPorCalcular(decimal Cantidad, string? Descripcion = null, decimal? PrecioUnitario = null, string? CodigoIva = null, decimal? PorcentajeDescuento = null, Guid? ProductoId = null,
    bool DeOtroDocumento = false, bool SinPrecio = false, bool PrecioFijo = false);

/// <summary>Lo que se lleva escrito de un documento de venta.</summary>
/// <param name="RecargoEquivalencia">Se le factura con recargo aunque no lo diga su ficha.</param>
/// <param name="FacturarAId">A quién se le facturará. Null = a quien diga la ficha del cliente; vacío, a él mismo.</param>
/// <param name="Divisa">En qué moneda se escribe. Null = en euros.</param>
/// <param name="Cambio">Las unidades de esa moneda que se dan por un euro. Null = el cambio de ese día.</param>
public sealed record PreverCargosComando(Guid ClienteId, IReadOnlyList<LineaPorCalcular>? Lineas, IReadOnlyList<CargoComando>? Cargos = null, DateOnly? Fecha = null, bool RecargoEquivalencia = false,
    Guid? FacturarAId = null, string? Divisa = null, decimal? Cambio = null);

/// <summary>Cómo queda una línea.</summary>
/// <param name="PrecioUnitario">Con los cargos y abonos que entran en el precio. Null = por fijar.</param>
/// <param name="Coste">Lo que suman a cada unidad los que solo son coste.</param>
public sealed record LineaCalculada(decimal? PrecioUnitario, decimal Base, decimal Coste, IReadOnlyList<CargoDeLinea> Cargos);

/// <summary>Cómo queda el documento.</summary>
/// <param name="Cargos">Los pedidos, en su orden, con lo que suma cada uno.</param>
/// <param name="NetoLineas">Lo que suman las líneas, sin los que van aparte.</param>
/// <param name="Avisos">Lo que no se ha podido aplicar.</param>
public sealed record CargosPrevistos(IReadOnlyList<LineaCalculada> Lineas, IReadOnlyList<CargoVentaDto> Cargos, decimal NetoLineas, TotalesVenta Totales, IReadOnlyList<string> Avisos);

/// <summary>Los cargos y abonos de un documento que aún no se ha guardado: los que la empresa pone siempre a ese cliente y cómo quedan las líneas y el total con los que lleve.</summary>
public sealed class PreverCargos
{
    private readonly CargosDeVenta _cargos;
    private readonly LineasDeVenta _lineas;
    private readonly IConsultaClientes _clientes;
    private readonly IIvaPorClase _ivaPorClase;
    private readonly MonedasDeVenta _monedas;
    private readonly IReloj _reloj;

    public PreverCargos(CargosDeVenta cargos, LineasDeVenta lineas, IConsultaClientes clientes, IIvaPorClase ivaPorClase, MonedasDeVenta monedas, IReloj reloj)
    {
        _monedas = monedas;
        _cargos = cargos;
        _lineas = lineas;
        _clientes = clientes;
        _ivaPorClase = ivaPorClase;
        _reloj = reloj;
    }

    /// <summary>Los que la empresa pone siempre a un cliente. Los que van aparte se añaden al facturar; los demás, en el primer documento.</summary>
    /// <param name="divisa">En qué moneda se quieren sus importes. Null = en euros.</param>
    /// <param name="cambio">Las unidades de esa moneda que se dan por un euro. Null = el cambio de hoy.</param>
    public async Task<Resultado<IReadOnlyList<CargoComando>>> DeClienteAsync(Guid empresaId, Guid clienteId, string? divisa = null, decimal? cambio = null, CancellationToken ct = default)
    {
        if (await _clientes.ObtenerAsync(clienteId, ct).ConfigureAwait(false) is not { } cliente)
        {
            return Resultado.Fallo<IReadOnlyList<CargoComando>>(NoExiste());
        }

        var moneda = await _monedas.ParaCalcularAsync(empresaId, divisa, cambio, _reloj.Hoy, ct).ConfigureAwait(false);
        return moneda.EsFallo ? Resultado.Fallo<IReadOnlyList<CargoComando>>(moneda.Error)
            : Resultado.Ok<IReadOnlyList<CargoComando>>((await _cargos.PorDefectoAsync(empresaId, cliente, moneda.Valor, ct).ConfigureAwait(false)).Select(CargoComando.De).ToList());
    }

    /// <summary>Los que entran en las líneas de esos artículos al venderlos a un cliente, por artículo. Los artículos sin ninguno no salen.</summary>
    /// <param name="divisa">En qué moneda se quieren sus importes. Null = en euros.</param>
    /// <param name="cambio">Las unidades de esa moneda que se dan por un euro. Null = el cambio de hoy.</param>
    public async Task<Resultado<IReadOnlyDictionary<Guid, IReadOnlyList<CargoComando>>>> DeArticulosAsync(Guid empresaId, Guid clienteId, IReadOnlyCollection<Guid> articulos, string? divisa = null, decimal? cambio = null,
        CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(articulos);
        if (await _clientes.ObtenerAsync(clienteId, ct).ConfigureAwait(false) is not { } cliente)
        {
            return Resultado.Fallo<IReadOnlyDictionary<Guid, IReadOnlyList<CargoComando>>>(NoExiste());
        }

        var moneda = await _monedas.ParaCalcularAsync(empresaId, divisa, cambio, _reloj.Hoy, ct).ConfigureAwait(false);
        return moneda.EsFallo ? Resultado.Fallo<IReadOnlyDictionary<Guid, IReadOnlyList<CargoComando>>>(moneda.Error)
            : Resultado.Ok<IReadOnlyDictionary<Guid, IReadOnlyList<CargoComando>>>((await _cargos.DeArticulosAsync(empresaId, cliente, articulos, moneda.Valor, ct).ConfigureAwait(false))
                .ToDictionary(a => a.Key, a => (IReadOnlyList<CargoComando>)a.Value.Select(CargoComando.De).ToList()));
    }

    /// <summary>Los que la empresa tiene guardados para elegirlos a mano.</summary>
    /// <param name="divisa">En qué moneda se quieren sus importes. Null = en euros.</param>
    /// <param name="cambio">Las unidades de esa moneda que se dan por un euro. Null = el cambio de hoy.</param>
    public async Task<Resultado<IReadOnlyList<CargoComando>>> GuardadosAsync(Guid empresaId, string? divisa = null, decimal? cambio = null, CancellationToken ct = default)
    {
        var moneda = await _monedas.ParaCalcularAsync(empresaId, divisa, cambio, _reloj.Hoy, ct).ConfigureAwait(false);
        return moneda.EsFallo ? Resultado.Fallo<IReadOnlyList<CargoComando>>(moneda.Error)
            : Resultado.Ok<IReadOnlyList<CargoComando>>((await _cargos.GuardadosAsync(empresaId, moneda.Valor, ct).ConfigureAwait(false)).Select(CargoComando.De).ToList());
    }

    public async Task<Resultado<CargosPrevistos>> EjecutarAsync(Guid empresaId, PreverCargosComando d, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(d);
        if (await _clientes.ObtenerAsync(d.ClienteId, ct).ConfigureAwait(false) is not { } cliente)
        {
            return Resultado.Fallo<CargosPrevistos>(NoExiste());
        }

        var pagador = (d.FacturarAId ?? cliente.FacturarAId) is { } otro && otro != Guid.Empty && otro != cliente.Id ? await _clientes.ObtenerAsync(otro, ct).ConfigureAwait(false) ?? cliente : cliente;
        var regimen = await RegimenIvaVenta.ResolverAsync(empresaId, pagador, _ivaPorClase, ct).ConfigureAwait(false);
        if (regimen.EsFallo)
        {
            return Resultado.Fallo<CargosPrevistos>(regimen.Error);
        }

        var conRecargo = pagador.RecargoEquivalencia || d.RecargoEquivalencia;
        var dia = d.Fecha ?? _reloj.Hoy;
        var enQue = await _monedas.ParaCalcularAsync(empresaId, d.Divisa, d.Cambio, dia, ct).ConfigureAwait(false);
        if (enQue.EsFallo)
        {
            return Resultado.Fallo<CargosPrevistos>(enQue.Error);
        }

        var moneda = enQue.Valor;

        // Si un precio se puede cambiar o no se comprueba al guardar el documento: aquí solo se calcula.
        var pedidas = d.Lineas ?? [];
        var puestos = pedidas.Where(l => l is { ProductoId: not null, PrecioUnitario: not null }).Select(l => new PrecioAcordado(l.ProductoId!.Value, l.PrecioUnitario!.Value, l.PorcentajeDescuento ?? 0m)).ToList();
        var resueltas = pedidas.Count == 0 ? Resultado.Ok(new List<NuevaLinea>())
            : await _lineas.ResolverAsync(empresaId, pedidas.Select(l => new LineaComando(l.Cantidad, l.Descripcion, l.PrecioUnitario ?? (l.SinPrecio ? 0m : null), l.CodigoIva, l.PorcentajeDescuento, l.ProductoId)).ToList(),
                _lineas.Venta(cliente.Id, dia, aMano: true, moneda, puestos), regimen.Valor, conRecargo, ct: ct).ConfigureAwait(false);
        if (resueltas.EsFallo)
        {
            return Resultado.Fallo<CargosPrevistos>(resueltas.Error);
        }

        var conId = resueltas.Valor.ConvertAll(l => l with { Id = Guid.NewGuid() });
        var cargos = await _cargos.ResolverAsync(empresaId, cliente, d.Cargos, CargosDeVenta.ConSuIva(conId), deSiempre: false, esFactura: false, regimen.Valor, moneda, ct).ConfigureAwait(false);
        if (cargos.EsFallo)
        {
            return Resultado.Fallo<CargosPrevistos>(cargos.Error);
        }

        var reparto = CargosDeVenta.Repartir(conId.Select((l, i) => CargosDeVenta.ParaCargos(l, !pedidas[i].DeOtroDocumento) with { PrecioFijo = pedidas[i].PrecioFijo } is var p && pedidas[i].SinPrecio ? p with { Precio = null } : p).ToList(), cargos.Valor);
        if (reparto.EsFallo)
        {
            return Resultado.Fallo<CargosPrevistos>(reparto.Error);
        }

        var lineas = conId.Select((l, i) => CargosDeVenta.ConCargos(l, reparto.Valor.PorLinea[i])).ToList();
        var paraCargos = lineas.ConvertAll(l => CargosDeVenta.ParaCargos(l));
        var todos = CalculoCargos.Aparte(cargos.Valor.Select(c => c.Datos).ToList(), paraCargos);
        var suyos = CargoVentaDto.De(cargos.Valor.Select((c, i) => (Guid.Empty, i + 1, c.Datos, (decimal?)c.PorcentajeIva)), todos,
            lineas.Select((l, i) => (l.Cantidad, l.PorcentajeDescuento, reparto.Valor.PorLinea[i])));

        // Se calculan primero los de cada línea, pero se devuelven como se han mandado.
        var comoVan = (d.Cargos ?? []).Select((c, i) => (Linea: c.Linea ?? int.MaxValue, Puesto: i)).OrderBy(c => c.Linea).Select(c => c.Puesto).Zip(suyos).OrderBy(c => c.First).Select(c => c.Second with { LineaId = null }).ToList();
        var aparte = todos.Where(c => !c.EsSuplido).ToList();

        // El IVA de cada cargo que va aparte, con el recargo si el cliente lo lleva: como lo pondrá la factura.
        var deCargos = await _lineas.ResolverAsync(empresaId, aparte.ConvertAll(c => CargosDeVenta.ComoLinea(c, lineas)),
            _lineas.Venta(cliente.Id, dia, aMano: false, moneda), regimen.Valor, conRecargo, ct: ct).ConfigureAwait(false);
        if (deCargos.EsFallo)
        {
            return Resultado.Fallo<CargosPrevistos>(deCargos.Error);
        }

        return Resultado.Ok(new CargosPrevistos(
            lineas.Select((l, i) => new LineaCalculada(pedidas[i].SinPrecio ? null : l.PrecioUnitario, paraCargos[i].Neto, CalculoCargos.EnElCoste(reparto.Valor.PorLinea[i]), reparto.Valor.PorLinea[i])).ToList(),
            comoVan, paraCargos.Sum(l => l.Neto), Totales(paraCargos.Select(l => l.Neto).Zip(lineas).Concat(aparte.Select(c => c.Importe).Zip(deCargos.Valor)), todos.Where(c => c.EsSuplido).Sum(c => c.Importe)), reparto.Valor.Avisos));
    }

    private static TotalesVenta Totales(IEnumerable<(decimal Base, NuevaLinea Linea)> lineas, decimal suplidos)
    {
        var desglose = lineas.Where(x => x.Base != 0m)
            .Select(x => (x.Base, x.Linea.CodigoIva, x.Linea.PorcentajeIva, x.Linea.PorcentajeRecargo, Cuota: Redondeo.Dos(x.Base * x.Linea.PorcentajeIva / 100m), Recargo: Redondeo.Dos(x.Base * x.Linea.PorcentajeRecargo / 100m)))
            .GroupBy(x => (x.CodigoIva, x.PorcentajeRecargo))
            .Select(g => new IvaDeTotal(g.Key.CodigoIva, g.First().PorcentajeIva, g.Sum(x => x.Base), g.Sum(x => x.Cuota), g.Key.PorcentajeRecargo, g.Sum(x => x.Recargo)))
            .OrderByDescending(i => i.Porcentaje).ThenBy(i => i.CodigoIva, StringComparer.Ordinal).ToList();
        return TotalesVenta.De(desglose, suplidos);
    }

    private static Error NoExiste() => Error.NoEncontrado("cliente.no_encontrado", "El cliente no existe.");
}
