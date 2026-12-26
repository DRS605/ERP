using AlxorCore.Catalogo.Aplicacion;
using AlxorCore.Facturacion.Dominio;
using AlxorCore.Nucleo.Aplicacion;
using AlxorCore.Nucleo.Comun;
using AlxorCore.Nucleo.Resultados;
using AlxorCore.Terceros.Aplicacion;

namespace AlxorCore.Facturacion.Aplicacion;

/// <summary>Un cargo o abono de un documento de venta: portes, seguro, envases, comisión, descuento de campaña… Un abono resta.</summary>
/// <param name="Valor">El importe, el tanto por ciento o lo que se cobra por cada kilo, unidad, bulto o palé.</param>
/// <param name="CodigoIva">El de su línea, si va aparte. Null = el general.</param>
/// <param name="Porcentaje">Si no se dice <paramref name="Calculo"/>: con él es un tanto por ciento y, sin él, un importe.</param>
/// <param name="PorDefecto">Es de los que la empresa aplica siempre.</param>
/// <param name="Cuenta">La cuenta contable de su línea, si va aparte. Null = la que digan las reglas de contabilización.</param>
/// <param name="AcreedorId">El proveedor al que se lo paga la empresa: el transportista, la aseguradora, un agente… Null = a nadie.</param>
/// <param name="SinComision">No cuenta para la comisión del comercial.</param>
public sealed record CargoComando(string? Concepto, decimal Valor, string? CodigoIva = null, bool Porcentaje = false, bool EsAbono = false, CalculoCargo? Calculo = null,
    DestinoCargo Destino = DestinoCargo.Aparte, RepartoCargo Reparto = RepartoCargo.PorImporte, BaseCargo Base = BaseCargo.Neto, bool PorDefecto = false,
    string? Cuenta = null, Guid? AcreedorId = null, bool SinComision = false)
{
    /// <summary>Cómo se llama ese proveedor. Solo para enseñarlo: al guardar se toma el de su ficha.</summary>
    public string? AcreedorNombre { get; init; }

    /// <summary>La factura o el recibo a nombre del cliente, si es un suplido.</summary>
    public string? Justificante { get; init; }

    /// <summary>El número de la línea sobre la que se calcula, desde 1 y en el orden en que se mandan con él. Null = todo el documento.</summary>
    public int? Linea { get; init; }

    /// <summary>En lugar de uno escrito, los que la empresa aplica siempre al artículo de esa línea. Es lo único que se lee de él.</summary>
    public bool DelArticulo { get; init; }

    /// <summary>Lo mismo cuando ya se sabe cuál es, porque el documento ya lo tenía. No se admite de fuera.</summary>
    internal Guid? LineaId { get; init; }

    /// <summary>El mismo diciendo su línea por el puesto que ocupa entre esas, para guardarlo o enseñarlo con ellas.</summary>
    internal static CargoComando ConSuPuesto(DatosCargo c, IReadOnlyList<Guid> lineas) =>
        De(c) with { Linea = c.LineaId is { } id && lineas.Select((l, i) => (l, Puesto: i + 1)).FirstOrDefault(l => l.l == id) is { Puesto: > 0 and var puesto } ? puesto : null };

    internal static CargoComando De(DatosCargo c) => new(c.Concepto, c.Valor, c.CodigoIva, c.Calculo == CalculoCargo.Porcentaje, c.EsAbono, c.Calculo, c.Destino, c.Reparto, c.Base, c.PorDefecto,
        c.Detalle.Cuenta, c.Detalle.Acreedor?.Id, c.Detalle.SinComision) { AcreedorNombre = c.Detalle.Acreedor?.Nombre, Justificante = c.Detalle.Justificante, LineaId = c.LineaId };

    /// <summary>Lo escrito, comprobado por sí solo. La cuenta y el acreedor los comprueba <see cref="DetallesDeCargos"/>.</summary>
    /// <param name="lineas">Las del documento, en el orden en que se han escrito. Uno de una línea que no dice su IVA lleva el de ella.</param>
    internal Resultado<DatosCargo> Datos(IReadOnlyList<LineaConIva>? lineas = null)
    {
        var suya = SuLinea(lineas);
        if (suya is null && (LineaId is not null || Linea is not null))
        {
            return Resultado.Fallo<DatosCargo>(DatosCargo.SinSuLinea(Concepto));
        }

        var datos = DatosCargo.Crear(Concepto, Valor, string.IsNullOrWhiteSpace(CodigoIva) ? suya?.CodigoIva : CodigoIva, Calculo ?? (Porcentaje ? CalculoCargo.Porcentaje : CalculoCargo.Importe), EsAbono, Destino, Reparto,
            Base, PorDefecto);
        if (datos.EsCorrecto)
        {
            datos = datos.Valor.Con(new DetalleCargo(Cuenta, AcreedorId is { } acreedor && acreedor != Guid.Empty ? new AcreedorCargo(acreedor, string.Empty) : null, SinComision) { Justificante = Justificante });
        }

        return datos.EsFallo || suya is null ? datos : datos.Valor.EnLinea(suya.Id);
    }

    /// <summary>Aquella sobre la que se calcula. Null = todo el documento, o una que no está.</summary>
    internal LineaConIva? SuLinea(IReadOnlyList<LineaConIva>? lineas) =>
        LineaId is { } id ? lineas?.FirstOrDefault(l => l.Id == id) : Linea is { } n && n >= 1 && n <= lineas?.Count ? lineas[n - 1] : null;
}

/// <summary>Una línea de un documento, para los cargos y abonos que son solo de ella.</summary>
/// <param name="ProductoId">Su artículo, para los que la empresa aplica siempre a él o a su familia.</param>
internal sealed record LineaConIva(Guid Id, string? CodigoIva, Guid? ProductoId = null);

/// <summary>Un cargo o abono de un presupuesto, un pedido o un albarán.</summary>
/// <param name="Porcentaje">Es un tanto por ciento.</param>
public sealed record CargoVentaDto(Guid Id, string Concepto, decimal Valor, string CodigoIva, bool Porcentaje, bool EsAbono, CalculoCargo Calculo, DestinoCargo Destino, RepartoCargo Reparto,
    BaseCargo Base, bool PorDefecto)
{
    /// <summary>El de su IVA. Null si el documento no lo guarda.</summary>
    public decimal? PorcentajeIva { get; init; }

    /// <summary>Los kilos, unidades, bultos o palés por los que se cobra, si va aparte. Uno si es un importe o un tanto por ciento.</summary>
    public decimal Cantidad { get; init; } = 1m;

    /// <summary>La cuenta contable de su línea, si va aparte. Null = la que digan las reglas de contabilización.</summary>
    public string? Cuenta { get; init; }

    /// <summary>El proveedor al que se lo paga la empresa. Null = a nadie.</summary>
    public Guid? AcreedorId { get; init; }

    public string? AcreedorNombre { get; init; }

    /// <summary>No cuenta para la comisión del comercial.</summary>
    public bool SinComision { get; init; }

    /// <summary>La factura o el recibo a nombre del cliente, si es un suplido.</summary>
    public string? Justificante { get; init; }

    /// <summary>Lo que suma al documento, o a su coste si es solo coste. Con signo menos si es un abono.</summary>
    public decimal Importe { get; init; }

    /// <summary>La línea del documento sobre la que se calcula. Null = todo el documento.</summary>
    public Guid? LineaId { get; init; }

    internal static IReadOnlyList<CargoVentaDto> De(IDocumentoConCargos documento, IReadOnlyList<CargoAparte> aparte, IEnumerable<(decimal Cantidad, decimal Descuento, IReadOnlyList<CargoDeLinea> Cargos)> lineas) =>
        De(documento.Cargos.Select(c => (c.Id, c.Orden, c.Datos(), c.PorcentajeIva)), aparte, lineas);

    /// <param name="cargos">Con el orden con el que figuran en las líneas en las que han entrado.</param>
    /// <param name="aparte">Los que van aparte, ya calculados, con su puesto entre ellos.</param>
    internal static IReadOnlyList<CargoVentaDto> De(IEnumerable<(Guid Id, int Orden, DatosCargo Datos, decimal? PorcentajeIva)> cargos, IReadOnlyList<CargoAparte> aparte,
        IEnumerable<(decimal Cantidad, decimal Descuento, IReadOnlyList<CargoDeLinea> Cargos)> lineas)
    {
        var (sueltos, enLineas) = (aparte.ToDictionary(c => c.Orden), lineas.ToList());
        return cargos.Select((x, i) =>
        {
            var (id, orden, c, iva) = x;
            var dto = new CargoVentaDto(id, c.Concepto, c.Valor, c.CodigoIva, c.Calculo == CalculoCargo.Porcentaje, c.EsAbono, c.Calculo, c.Destino, c.Reparto, c.Base, c.PorDefecto)
            {
                PorcentajeIva = iva, Cuenta = c.Detalle.Cuenta, AcreedorId = c.Detalle.Acreedor?.Id, AcreedorNombre = c.Detalle.Acreedor?.Nombre, SinComision = c.Detalle.SinComision,
                Justificante = c.Detalle.Justificante, LineaId = c.LineaId,
            };
            return c.VaAparte && sueltos.TryGetValue(i + 1, out var suelto) ? dto with { Cantidad = suelto.Cantidad, Importe = suelto.Importe }
                : dto with { Importe = Redondeo.Dos(enLineas.Sum(l => l.Cantidad * CalculoCargos.DeUnCargo(l.Cargos, orden) * (c.Destino == DestinoCargo.EnElPrecio ? 1m - (l.Descuento / 100m) : 1m))) };
        }).ToList();
    }
}

/// <summary>Las líneas de un documento con los cargos y abonos que entran en su precio o en su coste, y todos los del documento.</summary>
internal sealed record LineasConCargos(List<NuevaLinea> Lineas, IReadOnlyList<CargoConIva> Cargos);

/// <param name="PorLinea">Lo que le toca a cada línea.</param>
/// <param name="Cargos">Los del documento, en el mismo orden.</param>
/// <param name="Avisos">Lo que no se ha podido aplicar.</param>
internal sealed record RepartoDeCargos(IReadOnlyList<IReadOnlyList<CargoDeLinea>> PorLinea, IReadOnlyList<CargoConIva> Cargos, IReadOnlyList<string> Avisos)
{
    /// <summary>Los que la empresa aplica siempre y no han entrado en ninguna línea no se apuntan en el documento.</summary>
    public RepartoDeCargos SinLosQueNoEntran()
    {
        var usados = PorLinea.SelectMany(l => l).Select(c => c.Orden).ToHashSet();
        var quedan = Cargos.Select((c, i) => (Cargo: c, Orden: i + 1)).Where(c => !c.Cargo.Datos.PorDefecto || c.Cargo.Datos.VaAparte || usados.Contains(c.Orden)).ToList();
        var ordenes = quedan.Select((c, i) => (c.Orden, Nuevo: i + 1)).ToDictionary(c => c.Orden, c => c.Nuevo);
        return quedan.Count == Cargos.Count ? this
            : this with { PorLinea = PorLinea.Select(l => (IReadOnlyList<CargoDeLinea>)l.Select(c => c with { Orden = ordenes[c.Orden] }).ToList()).ToList(), Cargos = quedan.ConvertAll(c => c.Cargo) };
    }
}

/// <summary>
/// Los cargos y abonos de un documento de venta: los que se piden y los que la empresa aplica siempre. Los que entran en el precio o en el coste se
/// reparten aquí entre las líneas, igual en presupuestos, pedidos, albaranes y facturas.
/// </summary>
public sealed class CargosDeVenta
{
    private readonly IRepositorioCargosDefecto _defecto;
    private readonly IConsultaProductos _productos;
    private readonly IResolverIvaEmpresa _resolverIva;
    private readonly IAvisosPeticion _avisos;
    private readonly DetallesDeCargos _detalles;

    public CargosDeVenta(IRepositorioCargosDefecto defecto, IConsultaProductos productos, IResolverIvaEmpresa resolverIva, IAvisosPeticion avisos, DetallesDeCargos detalles)
    {
        _detalles = detalles;
        _defecto = defecto;
        _productos = productos;
        _resolverIva = resolverIva;
        _avisos = avisos;
    }

    /// <summary>Los que la empresa aplica siempre a los documentos de ese cliente, en su orden: los de todos, los de su tipo y los suyos. Sin los que se limitan a unos artículos.</summary>
    /// <param name="moneda">La del documento. La empresa los tiene puestos en euros.</param>
    internal Task<IReadOnlyList<DatosCargo>> PorDefectoAsync(Guid empresaId, ClienteDto cliente, MonedaDocumento moneda, CancellationToken ct) => DeSiempreAsync(empresaId, cliente, [], delDocumento: true, moneda, ct);

    /// <summary>Los que la empresa aplica siempre en las líneas de esos artículos al venderlos a ese cliente, por artículo. Los artículos sin ninguno no salen.</summary>
    /// <param name="moneda">La del documento. La empresa los tiene puestos en euros.</param>
    internal async Task<IReadOnlyDictionary<Guid, IReadOnlyList<DatosCargo>>> DeArticulosAsync(Guid empresaId, ClienteDto cliente, IEnumerable<Guid> articulos, MonedaDocumento moneda, CancellationToken ct)
    {
        var suyos = CargosAbonosAplicables.Resolver(await _defecto.ListarActivosAsync(empresaId, ct).ConfigureAwait(false), cliente.Id, cliente.Tipo);
        return (await ConceptosPorArticulo.DeCadaUnoAsync(_productos, suyos, c => c.Articulos, articulos, ct).ConfigureAwait(false))
            .ToDictionary(a => a.Key, a => (IReadOnlyList<DatosCargo>)a.Value.Select(c => c.Datos().Pasar(MonedaDocumento.Euro, moneda)).ToList());
    }

    /// <summary>Los que se piden por el artículo de su línea en lugar de escritos.</summary>
    internal Task<IReadOnlyList<DatosCargo>> DelArticuloAsync(Guid empresaId, ClienteDto cliente, IReadOnlyList<CargoComando> pedidos, IReadOnlyList<LineaConIva> lineas, MonedaDocumento moneda, CancellationToken ct) =>
        pedidos.Where(c => c.DelArticulo).Select(c => c.SuLinea(lineas)).OfType<LineaConIva>().Distinct().ToList() is { Count: > 0 } marcadas
            ? DeSiempreAsync(empresaId, cliente, marcadas, delDocumento: false, moneda, ct) : Task.FromResult<IReadOnlyList<DatosCargo>>([]);

    /// <summary>Todos los que la empresa aplica siempre a un documento de ese cliente: en cada línea, los de su artículo y su familia y, al final, los de todo el documento.</summary>
    private async Task<IReadOnlyList<DatosCargo>> DeSiempreAsync(Guid empresaId, ClienteDto cliente, IReadOnlyList<LineaConIva> lineas, bool delDocumento, MonedaDocumento moneda, CancellationToken ct)
    {
        var suyos = CargosAbonosAplicables.Resolver(await _defecto.ListarActivosAsync(empresaId, ct).ConfigureAwait(false), cliente.Id, cliente.Tipo);
        var porArticulo = await ConceptosPorArticulo.DeCadaUnoAsync(_productos, suyos, c => c.Articulos, lineas.Select(l => l.ProductoId).OfType<Guid>(), ct).ConfigureAwait(false);
        var deLineas = lineas.SelectMany(l => l.ProductoId is { } articulo && porArticulo.TryGetValue(articulo, out var cuales) ? cuales.Select(c => EnSuLinea(c.Datos().Pasar(MonedaDocumento.Euro, moneda), l)) : []);
        return [.. deLineas, .. suyos.Where(c => delDocumento && !c.Articulos.EsDeLinea).Select(c => c.Datos().Pasar(MonedaDocumento.Euro, moneda))];

        static DatosCargo EnSuLinea(DatosCargo c, LineaConIva l) => c with { LineaId = l.Id, CodigoIva = c.CodigoIva.Length > 0 ? c.CodigoIva : l.CodigoIva ?? Impuesto.IvaGeneral.Codigo };
    }

    /// <summary>Los que la empresa tiene guardados para elegirlos al hacer un documento: no se aplican solos a nadie.</summary>
    /// <param name="moneda">La del documento. La empresa los tiene puestos en euros.</param>
    internal async Task<IReadOnlyList<DatosCargo>> GuardadosAsync(Guid empresaId, MonedaDocumento moneda, CancellationToken ct) =>
        (await _defecto.ListarActivosAsync(empresaId, ct).ConfigureAwait(false)).Where(c => c.Ambito == AmbitoCargoAbono.AMano).Select(c => c.Datos().Pasar(MonedaDocumento.Euro, moneda)).ToList();

    /// <summary>Los que quedan con esas líneas: sin los de las que ya no están, primero los de cada una y después los de todo el documento.</summary>
    internal static List<DatosCargo> EnOrden(IEnumerable<DatosCargo> cargos, IReadOnlyList<LineaConIva> lineas)
    {
        var puestos = lineas.Select((l, i) => (l.Id, Puesto: i)).DistinctBy(l => l.Id).ToDictionary(l => l.Id, l => l.Puesto);
        return cargos.Where(c => c.LineaId is not { } id || puestos.ContainsKey(id)).OrderBy(c => c.LineaId is { } id ? puestos[id] : int.MaxValue).ToList();
    }

    /// <summary>¿Se piden otros que los que tenía? No, si solo faltan los de las líneas que se quitan.</summary>
    internal static bool Cambian(IReadOnlyList<CargoComando>? cargos, IEnumerable<DatosCargo> tenia, IReadOnlyList<LineaConIva> lineas)
    {
        if (cargos is null)
        {
            return false;
        }

        var pedidos = cargos.Select(c => c.Datos(lineas)).ToList();
        return pedidos.Exists(c => c.EsFallo) || !EnOrden(pedidos.ConvertAll(c => c.Valor), lineas).Select(SinNombres).SequenceEqual(EnOrden(tenia, lineas).Select(SinNombres));

        // El nombre del acreedor lo pone su ficha: no es algo que se pida.
        static DatosCargo SinNombres(DatosCargo c) => c.Detalle.Acreedor is { } a ? c with { Detalle = c.Detalle with { Acreedor = a with { Nombre = string.Empty } } } : c;
    }

    /// <summary>Los que tenía un documento cuyas líneas se escriben de nuevo: los de una línea siguen en la que ocupa su puesto, si es de lo mismo. Los de las demás, no.</summary>
    internal static List<DatosCargo> EnLasNuevas(IEnumerable<DatosCargo> cargos, IEnumerable<(Guid Id, Guid? ProductoId, string Descripcion)> antes, IEnumerable<(Guid Id, Guid? ProductoId, string Descripcion)> ahora)
    {
        var nuevas = antes.Zip(ahora).Where(p => p.First.ProductoId == p.Second.ProductoId && (p.First.ProductoId is not null || string.Equals(p.First.Descripcion, p.Second.Descripcion.Trim(), StringComparison.OrdinalIgnoreCase)))
            .ToDictionary(p => p.First.Id, p => p.Second.Id);
        return cargos.Where(c => c.LineaId is not { } id || nuevas.ContainsKey(id)).Select(c => c.EnOtra(nuevas)).ToList();
    }

    /// <summary>Uno de los que van aparte como una línea más. El de una línea solo lleva recargo de equivalencia si lo lleva ella.</summary>
    internal static LineaComando ComoLinea(CargoAparte c, IReadOnlyList<NuevaLinea> lineas) =>
        new(c.Cantidad, c.ConceptoConMedida, c.Precio, c.Cargo.CodigoIva, Servicio: c.Cargo.LineaId is { } id && lineas.Any(l => l.Id == id && l.PorcentajeRecargo == 0m));

    /// <summary>Los de un documento, comprobados, en orden y con el IVA que les toca según el régimen del cliente.</summary>
    /// <param name="lineas">Las del documento, en el orden en que se han escrito.</param>
    /// <param name="deSiempre">
    /// Con los que la empresa aplica siempre. Los que van aparte solo se añaden al facturar: el presupuesto, el pedido y el albarán no los llevan.
    /// </param>
    /// <param name="moneda">La del documento.</param>
    internal async Task<Resultado<IReadOnlyList<CargoConIva>>> ResolverAsync(Guid empresaId, ClienteDto? cliente, IReadOnlyList<CargoComando>? pedidos, IReadOnlyList<LineaConIva> lineas, bool deSiempre, bool esFactura,
        IvaResuelto? regimen, MonedaDocumento moneda, CancellationToken ct)
    {
        var datos = new List<DatosCargo>();
        pedidos ??= [];
        foreach (var c in pedidos.Where(c => !c.DelArticulo && (c.LineaId is not { } id || lineas.Any(l => l.Id == id))))
        {
            var suyo = c.Datos(lineas);
            if (suyo.EsFallo)
            {
                return Resultado.Fallo<IReadOnlyList<CargoConIva>>(suyo.Error);
            }

            datos.Add(suyo.Valor);
        }

        var comprobados = await _detalles.ComprobarAsync(empresaId, datos, ct: ct).ConfigureAwait(false);
        if (comprobados.EsFallo)
        {
            return Resultado.Fallo<IReadOnlyList<CargoConIva>>(comprobados.Error);
        }

        datos = EnOrden(comprobados.Valor, lineas);
        if (cliente is not null)
        {
            var suyos = await (deSiempre ? DeSiempreAsync(empresaId, cliente, lineas, delDocumento: true, moneda, ct) : DelArticuloAsync(empresaId, cliente, pedidos, lineas, moneda, ct)).ConfigureAwait(false);
            datos = EnOrden(datos.Concat(suyos.Where(c => esFactura || !c.VaAparte)), lineas);
        }

        if (datos.Count == 0)
        {
            return Resultado.Ok<IReadOnlyList<CargoConIva>>([]);
        }

        if (DatosCargo.Demasiados(datos.Select(c => c.LineaId)) is { } demasiados)
        {
            return Resultado.Fallo<IReadOnlyList<CargoConIva>>(demasiados);
        }

        // El IVA, con las mismas reglas que cualquier línea. Un suplido no lo lleva, sea como sea el cliente.
        var conIva = await ResolucionLineasFactura.ResolverAsync(datos.ConvertAll(c => new LineaComando(1m, c.Concepto, 0m, c.EsSuplido ? null : c.CodigoIva)), _productos, ct, empresaId: empresaId, resolverIva: _resolverIva,
            ivaRegimen: regimen).ConfigureAwait(false);
        return conIva.EsFallo ? Resultado.Fallo<IReadOnlyList<CargoConIva>>(conIva.Error)
            : Resultado.Ok<IReadOnlyList<CargoConIva>>(datos.Zip(conIva.Valor, (c, l) => c.EsSuplido ? new CargoConIva(c, 0m) : new CargoConIva(c with { CodigoIva = l.CodigoIva }, l.PorcentajeIva)).ToList());
    }

    /// <summary>Los mismos, para ponerles otra vez el IVA: ahora lo paga un cliente al que no le va igual. Aquellos a los que se les ha puesto otro a mano se quedan con él.</summary>
    /// <param name="antes">Con el IVA que llevaban.</param>
    internal static List<CargoComando> SinIva(IEnumerable<CargoComando> cargos, IReadOnlyCollection<DatosCargo> antes) =>
        cargos.Select(c => antes.Any(a => string.Equals(a.CodigoIva, c.CodigoIva, StringComparison.OrdinalIgnoreCase)) && c.Destino != DestinoCargo.Suplido ? c with { CodigoIva = null } : c).ToList();

    /// <summary>Reparte entre las líneas los que entran en su precio o en su coste, y comprueba que los que van aparte se pueden calcular.</summary>
    internal static Resultado<RepartoDeCargos> Repartir(IReadOnlyList<LineaParaCargos> lineas, IReadOnlyList<CargoConIva> cargos)
    {
        var repartidos = CalculoCargos.Repartir(lineas, cargos.Select(c => c.Datos).ToList());
        if (repartidos.EsFallo)
        {
            return Resultado.Fallo<RepartoDeCargos>(repartidos.Error);
        }

        var avisos = repartidos.Valor.Avisos.ToList();
        foreach (var c in cargos.Select(c => c.Datos))
        {
            if (CalculoCargos.FaltaParaAparte(c, lineas) is { } falta)
            {
                if (!c.PorDefecto)
                {
                    return Resultado.Fallo<RepartoDeCargos>(Error.Validacion("cargo.falta_medida", falta));
                }

                avisos.Add($"{falta} No se ha aplicado.");
            }
        }

        return Resultado.Ok(new RepartoDeCargos(repartidos.Valor.PorLinea, cargos, avisos));
    }

    /// <summary>Lo mismo para guardarlo en un documento: avisa de lo que no se ha podido aplicar.</summary>
    internal Resultado<RepartoDeCargos> RepartirYAvisar(IReadOnlyList<LineaParaCargos> lineas, IReadOnlyList<CargoConIva> cargos)
    {
        var reparto = Repartir(lineas, cargos);
        if (reparto.EsFallo)
        {
            return reparto;
        }

        foreach (var aviso in reparto.Valor.Avisos)
        {
            _avisos.Avisar(aviso);
        }

        return Resultado.Ok(reparto.Valor.SinLosQueNoEntran());
    }

    /// <summary>Lo que pesan y abultan esos artículos, para las líneas de documentos que no lo guardaron.</summary>
    internal async Task<IReadOnlyDictionary<Guid, MedidasDeLinea>> MedidasAsync(IEnumerable<Guid> articulos, CancellationToken ct)
    {
        var faltan = articulos.Distinct().ToList();
        return faltan.Count == 0 ? new Dictionary<Guid, MedidasDeLinea>()
            : (await _productos.MedidasAsync(faltan, ct).ConfigureAwait(false)).ToDictionary(m => m.Key, m => ResolucionLineasFactura.DeCatalogo(m.Value)!);
    }

    /// <param name="lineas">Con su identificador.</param>
    internal static List<LineaConIva> ConSuIva(IEnumerable<NuevaLinea> lineas) => lineas.Select(l => new LineaConIva(l.Id!.Value, l.CodigoIva, l.ProductoId)).ToList();

    /// <summary>Pone en las líneas de un documento los cargos y abonos que entran en su precio o en su coste.</summary>
    /// <param name="deAqui">Si cada línea se ha escrito en este documento o viene de otro, que ya le puso los que la empresa aplica siempre.</param>
    internal async Task<Resultado<LineasConCargos>> PonerAsync(Guid empresaId, ClienteDto cliente, List<NuevaLinea> lineas, IReadOnlyList<bool> deAqui, IReadOnlyList<CargoComando>? cargos, bool deSiempre,
        bool esFactura, IvaResuelto? regimen, MonedaDocumento moneda, CancellationToken ct)
    {
        lineas = lineas.ConvertAll(l => l.Id is null ? l with { Id = Guid.NewGuid() } : l);
        var suyos = await ResolverAsync(empresaId, cliente, cargos, ConSuIva(lineas), deSiempre, esFactura, regimen, moneda, ct).ConfigureAwait(false);
        if (suyos.EsFallo)
        {
            return Resultado.Fallo<LineasConCargos>(suyos.Error);
        }

        if (suyos.Valor.Count == 0)
        {
            return Resultado.Ok(new LineasConCargos(lineas, []));
        }

        var repartidos = RepartirYAvisar(lineas.Select((l, i) => ParaCargos(l, deAqui[i])).ToList(), suyos.Valor);
        return repartidos.EsFallo ? Resultado.Fallo<LineasConCargos>(repartidos.Error)
            : Resultado.Ok(new LineasConCargos(lineas.Select((l, i) => ConCargos(l, repartidos.Valor.PorLinea[i])).ToList(), repartidos.Valor.Cargos));
    }

    /// <summary>
    /// El precio en euros de una unidad de cada artículo con los cargos y abonos que la empresa mete siempre en el precio de ese cliente. Los de importe fijo no
    /// están: dependen de todo lo que lleve el documento.
    /// </summary>
    public async Task<IReadOnlyDictionary<Guid, decimal>> PreciosAsync(Guid empresaId, ClienteDto cliente, IReadOnlyCollection<(Guid ProductoId, string Nombre, decimal Precio)> articulos, MonedaDocumento moneda, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(cliente);
        ArgumentNullException.ThrowIfNull(articulos);
        var deCadaUno = articulos.Select(a => new LineaConIva(a.ProductoId, null, a.ProductoId)).ToList();
        var cargos = (await DeSiempreAsync(empresaId, cliente, deCadaUno, delDocumento: true, moneda, ct).ConfigureAwait(false)).Where(c => c is { Destino: DestinoCargo.EnElPrecio, EsFijo: false }).ToList();
        if (cargos.Count == 0)
        {
            return articulos.ToDictionary(a => a.ProductoId, a => a.Precio);
        }

        var medidas = await MedidasAsync(articulos.Select(a => a.ProductoId), ct).ConfigureAwait(false);
        var lista = articulos.ToList();
        var reparto = CalculoCargos.Repartir(lista.ConvertAll(a => new LineaParaCargos(a.Nombre, 1m, a.Precio, 0m, medidas.GetValueOrDefault(a.ProductoId)) { Id = a.ProductoId }), cargos);
        return lista.Select((a, i) => (a.ProductoId, Precio: a.Precio + (reparto.EsCorrecto ? CalculoCargos.EnElPrecio(reparto.Valor.PorLinea[i]) : 0m))).ToDictionary(a => a.ProductoId, a => a.Precio);
    }

    internal static LineaParaCargos ParaCargos(NuevaLinea l, bool deAqui = true) =>
        new(l.Descripcion, l.Cantidad, Precio(l), l.PorcentajeDescuento, l.Instantanea?.Medidas, deAqui, l.PrecioEnUnidadPrecio is null ? null : l.FactorPrecio, l.Origen?.Albaran is not null) { Id = l.Id };

    private static decimal Precio(NuevaLinea l) => Redondeo.PrecioLinea(l.PrecioEnUnidadPrecio is { } pactado ? pactado * l.FactorPrecio : l.PrecioUnitario);

    internal static NuevaLinea ConCargos(NuevaLinea l, IReadOnlyList<CargoDeLinea> suyos)
    {
        if (suyos.Count == 0)
        {
            return l;
        }

        var precio = Precio(l) + CalculoCargos.EnElPrecio(suyos);
        return l with
        {
            PrecioUnitario = precio,
            PrecioEnUnidadPrecio = l.PrecioEnUnidadPrecio is null ? null : Redondeo.PrecioLinea(precio / l.FactorPrecio),
            Instantanea = (l.Instantanea ?? new InstantaneaDeLinea()) with { Cargos = [.. l.Instantanea?.Cargos ?? [], .. suyos] },
        };
    }
}
