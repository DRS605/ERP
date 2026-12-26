using AlxorCore.Compras.Dominio;
using AlxorCore.Gastos.Aplicacion;
using AlxorCore.Nucleo.Aplicacion;
using AlxorCore.Nucleo.Comun;
using AlxorCore.Nucleo.Resultados;

namespace AlxorCore.Compras.Aplicacion;

/// <summary>
/// Registra una factura de compra. Sus líneas pueden venir de varios albaranes y pedidos del mismo proveedor, junto con otras sueltas: lo que facturan de cada documento queda anotado
/// en él. El precio y los impuestos son los que trae la factura.
/// </summary>
public sealed class RegistrarFacturaCompra
{
    private readonly RegistrarGasto _registrar;
    private readonly OrigenesDeFacturaCompra _origenes;
    private readonly ImputacionesDeFactura _imputaciones;
    private readonly ValoracionDesdeFactura _valoracion;
    private readonly CosteDeAlbaranes _coste;
    private readonly DevueltoDeAlbaranes _devuelto;
    private readonly AbonosDeDevolucion _abonos;
    private readonly IUnidadDeTrabajoCompras _unidad;

    public RegistrarFacturaCompra(RegistrarGasto registrar, OrigenesDeFacturaCompra origenes, ImputacionesDeFactura imputaciones, ValoracionDesdeFactura valoracion, CosteDeAlbaranes coste, DevueltoDeAlbaranes devuelto,
        AbonosDeDevolucion abonos, IUnidadDeTrabajoCompras unidad) =>
        (_registrar, _origenes, _imputaciones, _valoracion, _coste, _devuelto, _abonos, _unidad) = (registrar, origenes, imputaciones, valoracion, coste, devuelto, abonos, unidad);

    /// <param name="solicitante">Quien la registra: si supera lo que se puede registrar sin aprobación, la pide en su nombre.</param>
    public async Task<Resultado<GastoDto>> EjecutarAsync(Guid empresaId, RegistrarGastoComando comando, Guid solicitante, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(comando);
        var conOrigen = comando.Lineas?.Any(OrigenesDeFacturaCompra.ConOrigen) == true;
        if (!conOrigen && comando.Rectifica is null && comando.Lineas?.Any(l => ImputacionesDeFactura.Imputa(l) || l.LineaDevolucionId is not null) != true)
        {
            return await _registrar.EjecutarAsync(empresaId, comando, solicitante, ct).ConfigureAwait(false);
        }

        // Antes de leer los documentos: lo mismo no se puede facturar dos veces a la vez.
        await _unidad.BloquearAsync(Turnos.Compras(empresaId), ct).ConfigureAwait(false);
        var imputada = await _imputaciones.ResolverAsync(empresaId, comando, null, ct).ConfigureAwait(false);
        if (imputada.EsFallo)
        {
            return Resultado.Fallo<GastoDto>(imputada.Error);
        }

        var pedida = imputada.Valor;
        var valorados = await _valoracion.ValorarAsync(empresaId, pedida.Lineas ?? [], ct).ConfigureAwait(false);
        if (valorados.EsFallo)
        {
            return Resultado.Fallo<GastoDto>(valorados.Error);
        }

        var resueltos = conOrigen ? await _origenes.ResolverAsync(empresaId, pedida.ProveedorId, pedida.Lineas!, ct).ConfigureAwait(false) : null;
        if (resueltos is { EsFallo: true })
        {
            return Resultado.Fallo<GastoDto>(resueltos.Error);
        }

        var abonos = await _abonos.ResolverAsync(empresaId, pedida, null, ct).ConfigureAwait(false);
        if (abonos.EsFallo)
        {
            return Resultado.Fallo<GastoDto>(abonos.Error);
        }

        var documentos = resueltos?.Valor;
        var conDevuelto = ValoracionDesdeFactura.ConDevuelto(documentos?.Albaranes ?? [], valorados.Valor);
        var factura = documentos is null ? await _registrar.EjecutarAsync(empresaId, pedida, solicitante, ct).ConfigureAwait(false)
            : await _registrar.EjecutarAsync(empresaId, ConSusDocumentos(pedida, documentos) with { CentroCosteId = pedida.CentroCosteId ?? documentos.CentroCosteId }, solicitante, documentos.DeCada, ct).ConfigureAwait(false);
        if (factura.EsFallo)
        {
            return factura;
        }

        if (documentos?.Facturar(factura.Valor.Id) is { EsFallo: true } no)
        {
            return Resultado.Fallo<GastoDto>(no.Error);
        }

        // La factura ya está registrada: sus documentos tienen que saberlo aunque quien lo pidió haya dejado de esperar.
        foreach (var albaran in documentos?.Albaranes ?? [])
        {
            await _devuelto.PonerAlDiaAsync(albaran, null, CancellationToken.None).ConfigureAwait(false);
        }

        AbonosDeDevolucion.Anotar(abonos.Valor, factura.Valor);
        await _coste.AjustarAsync(empresaId, factura.Valor, documentos?.Albaranes ?? [], CancellationToken.None).ConfigureAwait(false);
        await _valoracion.GuardarAsync(empresaId, [.. valorados.Valor, .. conDevuelto], CancellationToken.None).ConfigureAwait(false);
        return factura;
    }

    internal static RegistrarGastoComando ConSusDocumentos(RegistrarGastoComando comando, DocumentosDeFactura documentos) => comando with
    {
        Lineas = documentos.Lineas, ProveedorId = documentos.ProveedorId, ProveedorTexto = string.IsNullOrWhiteSpace(comando.ProveedorTexto) ? documentos.ProveedorTexto : comando.ProveedorTexto,
        FormaPagoHabitual = documentos.FormaPagoId,
    };
}

/// <summary>
/// Corrige una factura de compra registrada. Si cambia lo que factura de sus albaranes y pedidos, se vuelve a anotar en ellos. Lo que se recibió después de registrarla ya cuenta con sus
/// cantidades: no se pueden cambiar.
/// </summary>
public sealed class CorregirFacturaCompra
{
    private readonly CorregirGasto _corregir;
    private readonly IConsultaGastos _gastos;
    private readonly OrigenesDeFacturaCompra _origenes;
    private readonly IRepositorioAlbaranes _albaranes;
    private readonly IRepositorioPedidos _pedidos;
    private readonly ImputacionesDeFactura _imputaciones;
    private readonly ValoracionDesdeFactura _valoracion;
    private readonly CosteDeAlbaranes _coste;
    private readonly DevueltoDeAlbaranes _devuelto;
    private readonly AbonosDeDevolucion _abonos;
    private readonly IUnidadDeTrabajoCompras _unidad;

    public CorregirFacturaCompra(CorregirGasto corregir, IConsultaGastos gastos, OrigenesDeFacturaCompra origenes, IRepositorioAlbaranes albaranes, IRepositorioPedidos pedidos, ImputacionesDeFactura imputaciones,
        ValoracionDesdeFactura valoracion, CosteDeAlbaranes coste, DevueltoDeAlbaranes devuelto, AbonosDeDevolucion abonos, IUnidadDeTrabajoCompras unidad)
    {
        (_corregir, _gastos, _origenes, _albaranes, _pedidos, _imputaciones) = (corregir, gastos, origenes, albaranes, pedidos, imputaciones);
        (_valoracion, _coste, _devuelto, _abonos, _unidad) = (valoracion, coste, devuelto, abonos, unidad);
    }

    /// <param name="comando">La factura entera, como ha de quedar. Una línea con su <c>Id</c> sigue viniendo del mismo documento.</param>
    public async Task<Resultado<GastoDto>> EjecutarAsync(Guid empresaId, Guid facturaId, RegistrarGastoComando comando, Guid solicitante, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(comando);
        await _unidad.BloquearAsync(Turnos.Compras(empresaId), ct).ConfigureAwait(false);
        if (await _gastos.ObtenerAsync(facturaId, ct).ConfigureAwait(false) is not { } actual)
        {
            return Fallo(ObtenerFacturaCompra.NoExiste);
        }

        var imputada = await _imputaciones.ResolverAsync(empresaId, ConSuOrigen(comando, actual), actual, ct).ConfigureAwait(false);
        if (imputada.EsFallo)
        {
            return Fallo(imputada.Error);
        }

        var pedida = imputada.Valor;
        var abonos = await _abonos.ResolverAsync(empresaId, pedida, actual, ct).ConfigureAwait(false);
        if (abonos.EsFallo)
        {
            return Fallo(abonos.Error);
        }

        var albaranes = await _albaranes.ListarPorGastoAsync(empresaId, facturaId, ct).ConfigureAwait(false);
        if (QueFactura(pedida.Lineas ?? []).SetEquals(QueFactura(actual)))
        {
            // Sin el origen, cada línea conserva el que tiene.
            var iguales = pedida.Lineas?.Select(l => l with { LineaAlbaranId = null, LineaPedidoId = null, ConceptoId = null }).ToList();
            var igual = await _corregir.EjecutarAsync(empresaId, facturaId, pedida with { Lineas = iguales }, solicitante, ct: ct).ConfigureAwait(false);
            if (!igual.EsFallo)
            {
                AbonosDeDevolucion.Anotar(abonos.Valor, igual.Valor);
                await AjustarYGuardarAsync(empresaId, igual.Valor, albaranes, []).ConfigureAwait(false);
            }

            return igual;
        }

        var pedidos = (await _pedidos.ListarPorGastoAsync(facturaId, ct).ConfigureAwait(false)).Where(p => p.EmpresaId == empresaId).ToList();
        if (NoSePuedeVolverAAnotar(actual, pedidos, albaranes) is { } impide)
        {
            return Fallo(impide);
        }

        var conDevuelto = ValoracionDesdeFactura.ConDevuelto(albaranes, []);
        pedidos.ForEach(p => p.LiberarGasto(facturaId));
        foreach (var albaran in albaranes)
        {
            PedidosDeAlbaranCompra.Cambiar(albaran, await PedidosDeAlbaranCompra.LeerAsync(_pedidos, albaran, ct).ConfigureAwait(false), () => albaran.LiberarGasto(facturaId));
        }

        var valorados = await _valoracion.ValorarAsync(empresaId, pedida.Lineas ?? [], ct).ConfigureAwait(false);
        if (valorados.EsFallo)
        {
            return Fallo(valorados.Error);
        }

        var resueltos = await _origenes.ResolverAsync(empresaId, pedida.ProveedorId, pedida.Lineas ?? [], ct).ConfigureAwait(false);
        if (resueltos.EsFallo)
        {
            return Fallo(resueltos.Error);
        }

        var documentos = resueltos.Valor;
        conDevuelto = [.. conDevuelto, .. ValoracionDesdeFactura.ConDevuelto(documentos.Albaranes, conDevuelto)];
        var corregida = await _corregir.EjecutarAsync(empresaId, facturaId, documentos.DeCada.Count == 0 ? pedida : RegistrarFacturaCompra.ConSusDocumentos(pedida, documentos), solicitante, documentos.DeCada, ct).ConfigureAwait(false);
        if (corregida.EsFallo)
        {
            return corregida;
        }

        if (documentos.Facturar(facturaId) is { EsFallo: true } no)
        {
            return Fallo(no.Error);
        }

        foreach (var (albaran, _, _) in conDevuelto)
        {
            await _devuelto.PonerAlDiaAsync(albaran, null, CancellationToken.None).ConfigureAwait(false);
        }

        AbonosDeDevolucion.Anotar(abonos.Valor, corregida.Valor);
        await AjustarYGuardarAsync(empresaId, corregida.Valor, albaranes.Concat(documentos.Albaranes),
            [.. valorados.Valor, .. conDevuelto.Where(d => !valorados.Valor.Any(v => v.Albaran.Id == d.Albaran.Id))]).ConfigureAwait(false);
        return corregida;
    }

    // La factura ya está corregida: sus documentos tienen que saberlo aunque quien lo pidió haya dejado de esperar.
    private async Task AjustarYGuardarAsync(Guid empresaId, GastoDto factura, IEnumerable<AlbaranCompra> albaranes, IReadOnlyList<AlbaranValorado> valorados)
    {
        await _coste.AjustarAsync(empresaId, factura, albaranes, CancellationToken.None).ConfigureAwait(false);
        await _valoracion.GuardarAsync(empresaId, valorados, CancellationToken.None).ConfigureAwait(false);
    }

    private static RegistrarGastoComando ConSuOrigen(RegistrarGastoComando comando, GastoDto actual)
    {
        var suyas = actual.Lineas.ToDictionary(l => l.Id);
        return comando with
        {
            Lineas = comando.Lineas?.Select(l => l.Id is not { } id || !suyas.TryGetValue(id, out var suya) || suya.Origen is not { } o || OrigenesDeFacturaCompra.ConOrigen(l) ? l : l with
            {
                LineaAlbaranId = o.LineaAlbaranId, ConceptoId = o.ConceptoId, LineaPedidoId = o.LineaAlbaranId is null && o.ConceptoId is null ? o.LineaPedidoId : null, ProductoId = suya.ProductoId, Unidad = suya.Unidad,
                CodigoIva = string.IsNullOrWhiteSpace(l.CodigoIva) ? suya.CodigoIva : l.CodigoIva,
            }).ToList(),
        };
    }

    // De cada línea con origen, cuánto factura de él; de un concepto adicional, su importe.
    private static HashSet<(Guid? Linea, Guid Origen, decimal Cuanto)> QueFactura(IReadOnlyList<LineaFacturaCompraComando> lineas) => lineas.Where(OrigenesDeFacturaCompra.ConOrigen)
        .Select(l => (l.Id, (l.LineaAlbaranId ?? l.ConceptoId ?? l.LineaPedidoId)!.Value, l.ConceptoId is null ? l.Cantidad : OrigenesDeFacturaCompra.ImporteDe(l))).ToHashSet();

    private static HashSet<(Guid? Linea, Guid Origen, decimal Cuanto)> QueFactura(GastoDto factura) => factura.Lineas.Where(l => l.Origen is not null)
        .Select(l => ((Guid?)l.Id, (l.Origen!.LineaAlbaranId ?? l.Origen.ConceptoId ?? l.Origen.LineaPedidoId ?? Guid.Empty), l.Origen.ConceptoId is null ? l.Cantidad : l.Importe)).ToHashSet();

    private static Error? NoSePuedeVolverAAnotar(GastoDto actual, List<PedidoCompra> pedidos, IReadOnlyList<AlbaranCompra> albaranes)
    {
        if (pedidos.Count + albaranes.Count > 0 && !actual.Lineas.Any(l => l.Origen is not null))
        {
            return Error.Conflicto("gasto.sin_origen", $"La factura {actual.NumeroCompleto} no indica qué líneas de sus albaranes y pedidos factura: para cambiarlas, anúlala y regístrala de nuevo.");
        }

        if (albaranes.FirstOrDefault(a => a.Facturaciones.Any(f => f.GastoId == actual.Id && f.Anticipada)) is { } despues)
        {
            return Error.Conflicto("gasto.mercancia_recibida",
                $"La mercancía de la factura {actual.NumeroCompleto} se recibió después, con el albarán {despues.NumeroCompleto}: lo que factura de cada documento no se puede modificar.");
        }

        return albaranes.FirstOrDefault(a => a.Estado is EstadoAlbaranCompra.SinFactura or EstadoAlbaranCompra.Anulado)?.PuedeCambiarse().Error;
    }

    private static Resultado<GastoDto> Fallo(Error error) => Resultado.Fallo<GastoDto>(error);
}

/// <summary>Calcula una factura de compra sin guardarla, con las mismas reglas que al registrarla.</summary>
public sealed class PreverFacturaCompra
{
    private readonly CalcularGasto _calcular;
    private readonly OrigenesDeFacturaCompra _origenes;
    private readonly ImputacionesDeFactura _imputaciones;
    private readonly ValoracionDesdeFactura _valoracion;
    private readonly IConsultaGastos _gastos;

    public PreverFacturaCompra(CalcularGasto calcular, OrigenesDeFacturaCompra origenes, ImputacionesDeFactura imputaciones, ValoracionDesdeFactura valoracion, IConsultaGastos gastos) =>
        (_calcular, _origenes, _imputaciones, _valoracion, _gastos) = (calcular, origenes, imputaciones, valoracion, gastos);

    /// <param name="facturaId">La que se corrige. Null = una nueva.</param>
    public async Task<Resultado<GastoCalculado>> EjecutarAsync(Guid empresaId, Guid? facturaId, RegistrarGastoComando comando, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(comando);
        var actual = facturaId is { } suya && comando.Lineas?.Any(l => l.Imputa is not null) == true ? await _gastos.ObtenerAsync(suya, ct).ConfigureAwait(false) : null;
        var imputada = await _imputaciones.ResolverAsync(empresaId, comando, actual, ct).ConfigureAwait(false);
        if (imputada.EsFallo)
        {
            return Resultado.Fallo<GastoCalculado>(imputada.Error);
        }

        comando = imputada.Valor;

        // En una que se corrige, lo que ya factura de cada documento se comprueba al guardar: aquí, solo las líneas que se le añaden.
        var lineas = comando.Lineas ?? [];
        var nuevas = lineas.Where(l => OrigenesDeFacturaCompra.ConOrigen(l) && (facturaId is null || l.Id is null)).ToList();
        if (nuevas.Count == 0)
        {
            return await _calcular.EjecutarAsync(empresaId, facturaId, comando, ct: ct).ConfigureAwait(false);
        }

        if (await _valoracion.ValorarAsync(empresaId, nuevas, ct).ConfigureAwait(false) is { EsFallo: true } noSeValora)
        {
            return Resultado.Fallo<GastoCalculado>(noSeValora.Error);
        }

        var documentos = await _origenes.ResolverAsync(empresaId, comando.ProveedorId, nuevas, ct).ConfigureAwait(false);
        if (documentos.EsFallo)
        {
            return Resultado.Fallo<GastoCalculado>(documentos.Error);
        }

        var completas = new Queue<LineaFacturaCompraComando>(documentos.Valor.Lineas);
        var calculada = RegistrarFacturaCompra.ConSusDocumentos(comando, documentos.Valor) with { Lineas = lineas.Select(l => nuevas.Contains(l) ? completas.Dequeue() : l).ToList() };
        return await _calcular.EjecutarAsync(empresaId, facturaId, calculada, facturaId is null ? documentos.Valor.DeCada : null, ct).ConfigureAwait(false);
    }
}

/// <summary>Un albarán o un pedido que factura una factura de compra.</summary>
public sealed record DocumentoDeFacturaDto(Guid Id, string NumeroCompleto, DateOnly Fecha);

/// <summary>Una factura de compra con todo lo que se ve en su ficha.</summary>
public sealed record FacturaCompraDto(GastoDto Factura, DeMaestro FormaPago, IReadOnlyList<DocumentoDeFacturaDto> Albaranes, IReadOnlyList<DocumentoDeFacturaDto> Pedidos, IReadOnlyList<AdjuntoGastoDto> Adjuntos)
{
    /// <summary>Las que la corrigen, de la primera a la última. También las anuladas y las pendientes de aprobación.</summary>
    public IReadOnlyList<RectificativaDeFactura> Rectificativas { get; init; } = [];

    /// <summary>En una rectificativa, las devoluciones que abona; en las demás, las de la mercancía que factura.</summary>
    public IReadOnlyList<DocumentoDeDevolucion> Devoluciones { get; init; } = [];

    /// <summary>De la factura de una importación, sus declaraciones aduaneras; de una declaración, sus rectificaciones y sus liquidaciones complementarias. También las anuladas.</summary>
    public IReadOnlyList<DuaDeFactura> Declaraciones { get; init; } = [];

    /// <summary>De una declaración aduanera, las facturas del representante que recogen lo que pagó.</summary>
    public IReadOnlyList<FacturaQueLiquida> Liquidaciones { get; init; } = [];
}

public sealed class ObtenerFacturaCompra
{
    internal static readonly Error NoExiste = Error.NoEncontrado("gasto.no_encontrado", "La factura de compra no existe.");

    private readonly IConsultaGastos _gastos;
    private readonly IRepositorioAlbaranes _albaranes;
    private readonly IRepositorioPedidos _pedidos;
    private readonly AdjuntosDeGasto _adjuntos;
    private readonly CabecerasDePedido _cabeceras;
    private readonly IRepositorioDevolucionesCompra _devoluciones;
    private readonly IConsultaDuas _duas;
    private readonly IConsultaConceptosLiquidados _liquidados;

    public ObtenerFacturaCompra(IConsultaGastos gastos, IRepositorioAlbaranes albaranes, IRepositorioPedidos pedidos, AdjuntosDeGasto adjuntos, CabecerasDePedido cabeceras, IRepositorioDevolucionesCompra devoluciones,
        IConsultaDuas duas, IConsultaConceptosLiquidados liquidados) =>
        (_gastos, _albaranes, _pedidos, _adjuntos, _cabeceras, _devoluciones, _duas, _liquidados) = (gastos, albaranes, pedidos, adjuntos, cabeceras, devoluciones, duas, liquidados);

    public async Task<Resultado<FacturaCompraDto>> EjecutarAsync(Guid empresaId, Guid id, CancellationToken ct = default)
    {
        if (await _gastos.ObtenerAsync(id, ct).ConfigureAwait(false) is not { } factura)
        {
            return Resultado.Fallo<FacturaCompraDto>(NoExiste);
        }

        var albaranes = await _albaranes.ListarPorGastoAsync(empresaId, id, ct).ConfigureAwait(false);
        var pedidos = (await _pedidos.ListarPorGastoAsync(id, ct).ConfigureAwait(false)).Where(p => p.EmpresaId == empresaId);
        return Resultado.Ok(new FacturaCompraDto(factura, await _cabeceras.NombreFormaPagoAsync(factura.FormaPagoId, ct).ConfigureAwait(false),
            albaranes.OrderBy(a => a.Fecha).ThenBy(a => a.Numero).Select(a => new DocumentoDeFacturaDto(a.Id, a.NumeroCompleto, a.Fecha)).ToList(),
            pedidos.OrderBy(p => p.Fecha).ThenBy(p => p.Numero).Select(p => new DocumentoDeFacturaDto(p.Id, p.NumeroCompleto, p.Fecha)).ToList(),
            await _adjuntos.ListarAsync(empresaId, id, ct).ConfigureAwait(false))
        {
            Rectificativas = await _gastos.RectificativasDeAsync(empresaId, [id], ct).ConfigureAwait(false),
            Declaraciones = factura.Dua is null ? await _duas.DeFacturasAsync(empresaId, [id], ct).ConfigureAwait(false) : await _duas.PosterioresAsync(empresaId, id, ct).ConfigureAwait(false),
            Liquidaciones = factura.Dua is null ? [] : (await _liquidados.ListarAsync(empresaId, null, [id], ct).ConfigureAwait(false)).Select(l => l.Factura).Distinct().ToList(),
            Devoluciones = (await DevolucionesAsync(empresaId, factura, albaranes, ct).ConfigureAwait(false))
                .Select(d => new DocumentoDeDevolucion(d.Id, d.NumeroCompleto, d.Estado.ToString(), null, d.Fecha)).ToList(),
        });
    }

    private async Task<IEnumerable<DevolucionCompra>> DevolucionesAsync(Guid empresaId, GastoDto factura, IReadOnlyList<AlbaranCompra> albaranes, CancellationToken ct)
    {
        if (factura.Rectificacion is not null)
        {
            return await _devoluciones.DeFacturaAsync(empresaId, factura.Id, ct).ConfigureAwait(false);
        }

        var suyas = factura.Lineas.Select(l => l.Origen?.LineaAlbaranId).OfType<Guid>().ToHashSet();
        return (await _devoluciones.DeAlbaranesAsync(empresaId, albaranes.Select(a => a.Id).ToList(), ct).ConfigureAwait(false))
            .Where(d => d.Lineas.Any(l => l.LineaAlbaranId is { } linea && suyas.Contains(linea)));
    }
}
