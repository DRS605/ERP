using AlxorCore.Compras.Dominio;
using AlxorCore.Gastos.Aplicacion;
using AlxorCore.Gastos.Dominio;
using AlxorCore.Nucleo.Aplicacion;
using AlxorCore.Nucleo.Comun;
using AlxorCore.Nucleo.Resultados;
using AlxorCore.Nucleo.Tiempo;
using AlxorCore.Organizacion.Aplicacion.Puertos;
using AlxorCore.Organizacion.Dominio;

namespace AlxorCore.Compras.Aplicacion;

/// <summary>Lo que falta por abonar de una línea devuelta, con la línea de la factura en la que se cobró.</summary>
/// <param name="FacturaId">Null = no se sabe con qué factura se cobró.</param>
/// <param name="Cantidad">La que falta por abonar, en positivo.</param>
public sealed record LineaPorAbonar(Guid LineaDevolucionId, Guid? FacturaId, Guid? LineaFacturaId, Guid? ProductoId, string? ReferenciaProveedor, string Descripcion, decimal Cantidad, string? Unidad, decimal PrecioUnitario,
    decimal Descuento, decimal Descuento2, string? CodigoIva);

/// <summary>Con qué se empieza la factura rectificativa que abona una devolución.</summary>
public sealed record AbonoDeDevolucion(Guid DevolucionId, string NumeroCompleto, Guid? ProveedorId, string ProveedorTexto, string Divisa, CausaRectificacionCompra Causa, IReadOnlyList<LineaPorAbonar> Lineas);

/// <summary>Lo que una línea de una rectificativa abona de una devolución.</summary>
/// <param name="Puesto">El de la línea en la rectificativa. Null = se vinculó entera, sin decir qué línea.</param>
internal sealed record AbonoPrevisto(DevolucionCompra Devolucion, Guid LineaId, decimal Cantidad, int? Puesto);

/// <summary>Relaciona las devoluciones a proveedor con las facturas rectificativas que las abonan.</summary>
public sealed class AbonosDeDevolucion
{
    private readonly IRepositorioDevolucionesCompra _devoluciones;
    private readonly DevueltoDeAlbaranes _devuelto;
    private readonly IConsultaGastos _gastos;
    private readonly ObtenerDevolucionCompra _obtener;
    private readonly IUnidadDeTrabajoCompras _unidad;

    public AbonosDeDevolucion(IRepositorioDevolucionesCompra devoluciones, DevueltoDeAlbaranes devuelto, IConsultaGastos gastos, ObtenerDevolucionCompra obtener, IUnidadDeTrabajoCompras unidad) =>
        (_devoluciones, _devuelto, _gastos, _obtener, _unidad) = (devoluciones, devuelto, gastos, obtener, unidad);

    /// <summary>Propone la rectificativa que abona lo que falta de una devolución, a partir de las facturas en las que se cobró.</summary>
    public async Task<Resultado<AbonoDeDevolucion>> ProponerAsync(Guid empresaId, Guid id, CancellationToken ct = default)
    {
        if (await _devoluciones.ObtenerAsync(empresaId, id, ct).ConfigureAwait(false) is not { } devolucion)
        {
            return Resultado.Fallo<AbonoDeDevolucion>(ObtenerDevolucionCompra.NoExiste);
        }

        if (devolucion.PuedeCompensarse(CompensacionDevolucion.Abono) is { EsFallo: true } no)
        {
            return Resultado.Fallo<AbonoDeDevolucion>(no.Error);
        }

        var albaranes = await _devuelto.AlbaranesDeAsync(devolucion, ct).ConfigureAwait(false);
        var recibidas = albaranes.SelectMany(a => a.Lineas).ToDictionary(l => l.Id);
        var cobradas = await CobradasAsync(empresaId, albaranes.SelectMany(a => a.GastoIds).Distinct().ToList(), ct).ConfigureAwait(false);
        var lineas = new List<LineaPorAbonar>();
        foreach (var l in devolucion.Lineas.Where(l => l.PorCompensar > 0m))
        {
            var falta = l.PorCompensar;
            foreach (var cobrada in l.LineaAlbaranId is { } origen && recibidas.TryGetValue(origen, out var recibida) ? cobradas.Where(c => EsDeLaLinea(c.Linea.Origen!, recibida)) : [])
            {
                var abona = Math.Min(falta, cobrada.Queda);
                if (abona <= 0m)
                {
                    continue;
                }

                var f = cobrada.Linea;
                lineas.Add(new LineaPorAbonar(l.Id, cobrada.FacturaId, f.Id, f.ProductoId, f.ReferenciaProveedor, f.Descripcion, abona, f.Unidad, f.PrecioUnitario, f.Descuento, f.Descuento2, f.CodigoIva));
                (falta, cobrada.Queda) = (falta - abona, cobrada.Queda - abona);
            }

            if (falta > 0m)
            {
                lineas.Add(new LineaPorAbonar(l.Id, null, null, l.ProductoId, l.ReferenciaProveedor, l.Descripcion, falta, l.Unidad, l.PrecioUnitario, l.Descuento, l.Descuento2, l.CodigoIva));
            }
        }

        var causa = devolucion.Causa == CausaDevolucionCompra.Envases ? CausaRectificacionCompra.DevolucionEnvases : CausaRectificacionCompra.DevolucionMercancia;
        return Resultado.Ok(new AbonoDeDevolucion(devolucion.Id, devolucion.NumeroCompleto, devolucion.ProveedorId, devolucion.ProveedorTexto, devolucion.Divisa, causa, lineas));
    }

    private static bool EsDeLaLinea(OrigenLineaGasto origen, LineaAlbaran recibida) =>
        origen.LineaAlbaranId is { } suya ? suya == recibida.Id : origen.ConceptoId is null && origen.LineaPedidoId is { } pedida && pedida == recibida.LineaPedidoId;

    /// <summary>Las líneas de mercancía de esas facturas, con lo que aún no les han abonado otras rectificativas. Primero las de la última.</summary>
    private async Task<List<LineaCobrada>> CobradasAsync(Guid empresaId, IReadOnlyCollection<Guid> ids, CancellationToken ct)
    {
        var facturas = await LeerAsync(ids, ct).ConfigureAwait(false);
        var rectificativas = ids.Count == 0 ? [] : await _gastos.RectificativasDeAsync(empresaId, ids, ct).ConfigureAwait(false);
        var abonadas = (await LeerAsync(rectificativas.Select(r => r.Id).Distinct().ToList(), ct).ConfigureAwait(false)).SelectMany(f => f.Lineas).Where(l => l is { Rectifica.LineaId: not null, Cantidad: < 0m })
            .GroupBy(l => l.Rectifica!.LineaId!.Value).ToDictionary(g => g.Key, g => -g.Sum(l => l.Cantidad));
        return facturas.OrderByDescending(f => f.Fecha).ThenByDescending(f => f.CreadoEn)
            .SelectMany(f => f.Lineas.Where(l => l.Origen is not null).Select(l => new LineaCobrada(f.Id, l) { Queda = l.Cantidad - abonadas.GetValueOrDefault(l.Id) })).ToList();
    }

    private async Task<List<GastoDto>> LeerAsync(IReadOnlyCollection<Guid> ids, CancellationToken ct)
    {
        var facturas = new List<GastoDto>(ids.Count);
        foreach (var id in ids)
        {
            if (await _gastos.ObtenerAsync(id, ct).ConfigureAwait(false) is { } factura && factura.Estado != nameof(EstadoGasto.Anulado))
            {
                facturas.Add(factura);
            }
        }

        return facturas;
    }

    private sealed class LineaCobrada(Guid facturaId, LineaGastoDto linea)
    {
        public Guid FacturaId { get; } = facturaId;

        public LineaGastoDto Linea { get; } = linea;

        public decimal Queda { get; set; }
    }

    /// <summary>
    /// Qué abona de las devoluciones una rectificativa que se registra o se corrige. Al corregirla deshace lo que abonaba: hay que volver a anotarlo con <see cref="Anotar"/>.
    /// </summary>
    /// <param name="actual">La que se corrige. Null si es nueva.</param>
    internal async Task<Resultado<IReadOnlyList<AbonoPrevisto>>> ResolverAsync(Guid empresaId, RegistrarGastoComando comando, GastoDto? actual, CancellationToken ct)
    {
        var (lineas, abonos) = (comando.Lineas ?? [], new List<AbonoPrevisto>());
        var deAntes = new Dictionary<Guid, (DevolucionCompra Devolucion, Guid LineaId)>();
        if (actual is not null)
        {
            foreach (var devolucion in await _devoluciones.DeFacturaAsync(empresaId, actual.Id, ct).ConfigureAwait(false))
            {
                foreach (var abono in devolucion.DeshacerAbono(actual.Id))
                {
                    if (abono.LineaFacturaId is { } suya && comando.Lineas is not null)
                    {
                        deAntes[suya] = (devolucion, abono.LineaId);
                    }
                    else
                    {
                        abonos.Add(new AbonoPrevisto(devolucion, abono.LineaId, abono.Cantidad, abono.LineaFacturaId is { } de && actual.Lineas.ToList().FindIndex(l => l.Id == de) is var puesto and >= 0 ? puesto : null));
                    }
                }
            }
        }

        var indicadas = lineas.Select(l => l.LineaDevolucionId).OfType<Guid>().Distinct().ToList();
        var deCada = (indicadas.Count == 0 ? [] : await _devoluciones.DeLineasAsync(empresaId, indicadas, ct).ConfigureAwait(false)).SelectMany(d => d.Lineas.Select(l => (l.Id, Devolucion: d))).ToDictionary(x => x.Id, x => x.Devolucion);
        for (var i = 0; i < lineas.Count; i++)
        {
            var l = lineas[i];
            if (l.LineaDevolucionId is { } id)
            {
                if (!deCada.TryGetValue(id, out var devolucion))
                {
                    return No(ObtenerDevolucionCompra.NoExiste);
                }

                abonos.Add(new AbonoPrevisto(devolucion, id, Abona(l), i));
            }
            else if (l.Id is { } suya && deAntes.TryGetValue(suya, out var antes))
            {
                abonos.Add(new AbonoPrevisto(antes.Devolucion, antes.LineaId, Abona(l), i));
            }
        }

        if (abonos.Count == 0)
        {
            return Resultado.Ok<IReadOnlyList<AbonoPrevisto>>([]);
        }

        if ((comando.Rectifica?.Metodo ?? actual?.Rectificacion?.Metodo) is not MetodoRectificacionCompra.Diferencias)
        {
            return No(Error.Validacion("devolucion_compra.sin_rectificativa", $"La devolución {abonos[0].Devolucion.NumeroCompleto} se abona con una factura rectificativa por diferencias."));
        }

        if (abonos.Find(a => a.Cantidad <= 0m) is { } noResta)
        {
            return No(Error.Validacion("devolucion_compra.abono_sin_cantidad", $"La línea que abona la devolución {noResta.Devolucion.NumeroCompleto} requiere una cantidad negativa."));
        }

        // Una rectificativa que no dice su proveedor es del de la factura que rectifica.
        var proveedor = comando.ProveedorId ?? actual?.ProveedorId
            ?? (comando.Rectifica?.Facturas?.Select(f => f.FacturaId).OfType<Guid>().Cast<Guid?>().FirstOrDefault() is { } rectificada ? (await _gastos.ObtenerAsync(rectificada, ct).ConfigureAwait(false))?.ProveedorId : null);
        foreach (var suyos in abonos.GroupBy(a => a.Devolucion))
        {
            if (NoEsDe(suyos.Key, proveedor) is { } deOtro)
            {
                return No(deOtro);
            }

            if (suyos.Key.PuedeAbonarse(suyos.Select(a => (a.LineaId, a.Cantidad)).ToList()) is { EsFallo: true } no)
            {
                return No(no.Error);
            }
        }

        return Resultado.Ok<IReadOnlyList<AbonoPrevisto>>(abonos);

        static decimal Abona(LineaFacturaCompraComando l) => l.PrecioUnitario < 0m ? l.Cantidad : -l.Cantidad;

        static Resultado<IReadOnlyList<AbonoPrevisto>> No(Error error) => Resultado.Fallo<IReadOnlyList<AbonoPrevisto>>(error);
    }

    /// <summary>Anota en las devoluciones lo que les abona una rectificativa ya registrada. Quien lo pide guarda los cambios.</summary>
    internal static void Anotar(IReadOnlyList<AbonoPrevisto> abonos, GastoDto factura)
    {
        foreach (var suyos in abonos.GroupBy(a => a.Devolucion))
        {
            suyos.Key.Abonar(factura.Id, factura.NumeroCompleto ?? string.Empty, suyos.Select(a => (a.LineaId, a.Cantidad, a.Puesto is { } i && i < factura.Lineas.Count ? factura.Lineas[i].Id : (Guid?)null)).ToList());
        }
    }

    /// <summary>Relaciona con la devolución una rectificativa que ya estaba registrada.</summary>
    public async Task<Resultado<DevolucionCompraDto>> VincularAsync(Guid empresaId, Guid id, VincularAbonoComando c, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(c);
        await _unidad.BloquearAsync(Turnos.Compras(empresaId), ct).ConfigureAwait(false);
        if (await _devoluciones.ObtenerAsync(empresaId, id, ct).ConfigureAwait(false) is not { } devolucion)
        {
            return No(ObtenerDevolucionCompra.NoExiste);
        }

        if (devolucion.PuedeCompensarse(CompensacionDevolucion.Abono) is { EsFallo: true } noSeAbona)
        {
            return No(noSeAbona.Error);
        }

        if (await _gastos.ObtenerAsync(c.FacturaId, ct).ConfigureAwait(false) is not { } factura)
        {
            return No(ObtenerFacturaCompra.NoExiste);
        }

        if (factura.Rectificacion is null || factura.Estado == nameof(EstadoGasto.Anulado))
        {
            return No(Error.Conflicto("devolucion_compra.sin_rectificativa", $"{factura.NumeroCompleto} no es una factura rectificativa en vigor."));
        }

        if (NoEsDe(devolucion, factura.ProveedorId) is { } deOtro)
        {
            return No(deOtro);
        }

        var lineas = c.Lineas is null ? devolucion.Lineas.Where(l => l.PorCompensar > 0m).Select(l => (l.Id, l.PorCompensar, (Guid?)null)).ToList() : c.Lineas.Select(l => (l.LineaId, l.Cantidad, (Guid?)null)).ToList();
        if (devolucion.Abonar(factura.Id, factura.NumeroCompleto ?? string.Empty, lineas) is { EsFallo: true } no)
        {
            return No(no.Error);
        }

        await _unidad.GuardarCambiosAsync(ct).ConfigureAwait(false);
        return Resultado.Ok(await _obtener.CompletarAsync(devolucion, ct).ConfigureAwait(false));
    }

    /// <summary>Deja de relacionar con la devolución una rectificativa que se había vinculado por error.</summary>
    public async Task<Resultado<DevolucionCompraDto>> DesvincularAsync(Guid empresaId, Guid id, Guid facturaId, CancellationToken ct = default)
    {
        await _unidad.BloquearAsync(Turnos.Compras(empresaId), ct).ConfigureAwait(false);
        if (await _devoluciones.ObtenerAsync(empresaId, id, ct).ConfigureAwait(false) is not { } devolucion)
        {
            return No(ObtenerDevolucionCompra.NoExiste);
        }

        if (devolucion.DeshacerAbono(facturaId).Count == 0)
        {
            return No(Error.NoEncontrado("devolucion_compra.sin_abono", $"Esa factura no abona la devolución {devolucion.NumeroCompleto}."));
        }

        await _unidad.GuardarCambiosAsync(ct).ConfigureAwait(false);
        return Resultado.Ok(await _obtener.CompletarAsync(devolucion, ct).ConfigureAwait(false));
    }

    private static Error? NoEsDe(DevolucionCompra devolucion, Guid? proveedorId) => devolucion.ProveedorId is { } suyo && proveedorId != suyo
        ? Error.Conflicto("devolucion_compra.otro_proveedor", $"La devolución {devolucion.NumeroCompleto} es de {devolucion.ProveedorTexto}: su abono corresponde a ese proveedor.") : null;

    private static Resultado<DevolucionCompraDto> No(Error error) => Resultado.Fallo<DevolucionCompraDto>(error);
}

/// <summary>
/// Recibe la mercancía con la que el proveedor repone una devolución: entra con un albarán sin cargo, cerrado sin factura y con el coste de la mercancía a la que sustituye, que es la que
/// el proveedor ya factura.
/// </summary>
public sealed class ReponerDevolucionCompra
{
    private readonly IRepositorioDevolucionesCompra _devoluciones;
    private readonly IRepositorioAlbaranes _albaranes;
    private readonly DevueltoDeAlbaranes _devuelto;
    private readonly PreparacionAlbaranCompra _preparacion;
    private readonly ReglasDeAlbaranCompra _reglas;
    private readonly CabecerasDePedido _cabeceras;
    private readonly AlmacenDeAlbaranesCompra _almacen;
    private readonly IResolverSerie _series;
    private readonly ObtenerAlbaranCompra _obtener;
    private readonly IUnidadDeTrabajoCompras _unidad;
    private readonly IReloj _reloj;

    public ReponerDevolucionCompra(IRepositorioDevolucionesCompra devoluciones, IRepositorioAlbaranes albaranes, DevueltoDeAlbaranes devuelto, PreparacionAlbaranCompra preparacion, ReglasDeAlbaranCompra reglas,
        CabecerasDePedido cabeceras, AlmacenDeAlbaranesCompra almacen, IResolverSerie series, ObtenerAlbaranCompra obtener, IUnidadDeTrabajoCompras unidad, IReloj reloj)
    {
        _devoluciones = devoluciones;
        _albaranes = albaranes;
        _devuelto = devuelto;
        _preparacion = preparacion;
        _reglas = reglas;
        _cabeceras = cabeceras;
        _almacen = almacen;
        _series = series;
        _obtener = obtener;
        _unidad = unidad;
        _reloj = reloj;
    }

    public async Task<Resultado<AlbaranDto>> EjecutarAsync(Guid empresaId, Guid id, ReposicionCompraComando c, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(c);
        await _unidad.BloquearAsync(Turnos.Compras(empresaId), ct).ConfigureAwait(false);
        if (await _devoluciones.ObtenerAsync(empresaId, id, ct).ConfigureAwait(false) is not { } devolucion)
        {
            return No(ObtenerDevolucionCompra.NoExiste);
        }

        var fecha = c.Fecha ?? _reloj.Hoy;
        var pedidas = c.Lineas ?? devolucion.Lineas.Where(l => l.PorCompensar > 0m).Select(l => new LineaReposicionComando(l.Id, l.PorCompensar)).ToList();
        if (devolucion.PuedeReponerse(pedidas.Select(l => (l.LineaId, l.Cantidad)).ToList()) is { EsFallo: true } noSeRepone)
        {
            return No(noSeRepone.Error);
        }

        if (await _reglas.PeriodoCerradoAsync(empresaId, fecha, ct).ConfigureAwait(false) is { } cerrado)
        {
            return No(cerrado);
        }

        var proveedor = await _cabeceras.ProveedorAsync(devolucion.ProveedorId, ct).ConfigureAwait(false);
        var devueltas = devolucion.Lineas.ToDictionary(l => l.Id);
        var comandos = pedidas.Select(l => devueltas[l.LineaId] is var d ? new LineaAlbaranCompraComando(l.Cantidad, d.ProductoId, d.Descripcion, 0m, d.Unidad, 0m, 0m, d.ReferenciaProveedor ?? string.Empty, d.CodigoIva) { Lotes = l.Lotes } : null!).ToList();
        var preparado = await _preparacion.PrepararAsync(empresaId, new ContenidoAlbaran(proveedor, devolucion.Moneda, fecha, comandos, [], c.AlmacenId ?? devolucion.AlmacenId, [], null), ct).ConfigureAwait(false);
        if (preparado.EsFallo)
        {
            return No(preparado.Error);
        }

        var serie = await _series.ParaAsync(empresaId, TipoDocumento.AlbaranCompra, fecha.Year, c.Serie, devolucion.ProveedorId, null, ct).ConfigureAwait(false);
        if (serie.EsFallo)
        {
            return No(serie.Error);
        }

        var numero = await _albaranes.SiguienteNumeroAsync(empresaId, serie.Valor, ct).ConfigureAwait(false);
        var creado = AlbaranCompra.Crear(empresaId, new ProveedorDelAlbaran(devolucion.ProveedorId, devolucion.ProveedorTexto, devolucion.ProveedorNif, devolucion.ProveedorDomicilio), fecha, numero, devolucion.Moneda,
            ConSuCoste(preparado.Valor.Lineas, pedidas, await CostesAsync(devolucion, ct).ConfigureAwait(false)), _reloj, serie.Valor.PrefijoONulo);
        if (creado.EsFallo)
        {
            return No(creado.Error);
        }

        var albaran = creado.Valor;
        if (albaran.EstablecerCabecera(new CabeceraAlbaranCompra(c.Referencia, preparado.Valor.Almacen.Id, preparado.Valor.Almacen.Nombre, null, null, null, PortesCompra.NoAplica, null, null, null, null, null, c.Observaciones)) is { EsFallo: true } noVale)
        {
            return No(noVale.Error);
        }

        albaran.Reponer(devolucion.Id, devolucion.NumeroCompleto, _reloj.AhoraUtc);
        if (devolucion.Reponer(albaran.Id, albaran.NumeroCompleto, pedidas.Select(l => (l.LineaId, l.Cantidad)).ToList()) is { EsFallo: true } no)
        {
            return No(no.Error);
        }

        await _reglas.AvisarSiRepetidoAsync(albaran, ct).ConfigureAwait(false);
        _albaranes.Agregar(albaran);
        await _unidad.GuardarCambiosAsync(ct).ConfigureAwait(false);
        var noHanEntrado = await _almacen.EntrarAsync(albaran, CancellationToken.None).ConfigureAwait(false);
        return Resultado.Ok(await _obtener.CompletarAsync(albaran, ct).ConfigureAwait(false) with { Avisos = noHanEntrado.Count > 0 ? noHanEntrado : null });
    }

    /// <summary>Lo que costó cada unidad de lo devuelto, en euros. Null = no se sabe.</summary>
    private async Task<Dictionary<Guid, decimal?>> CostesAsync(DevolucionCompra devolucion, CancellationToken ct)
    {
        var costes = DevueltoDeAlbaranes.Costes(devolucion, await _devuelto.AlbaranesDeAsync(devolucion, ct).ConfigureAwait(false));
        foreach (var l in devolucion.Lineas.Where(l => !costes.ContainsKey(l.Id)))
        {
            costes[l.Id] = l.SinValorar ? null : devolucion.Moneda.PrecioAEuros(l.PrecioNeto);
        }

        return costes;
    }

    private static List<DatosLineaAlbaran> ConSuCoste(IReadOnlyList<DatosLineaAlbaran> lineas, IReadOnlyList<LineaReposicionComando> pedidas, Dictionary<Guid, decimal?> costes) =>
        lineas.Zip(pedidas, (l, p) => costes.GetValueOrDefault(p.LineaId) is { } coste ? l with { SinValorar = false, CosteRepuesto = coste } : l with { SinValorar = true }).ToList();

    private static Resultado<AlbaranDto> No(Error error) => Resultado.Fallo<AlbaranDto>(error);
}
