using AlxorCore.Catalogo.Aplicacion;
using AlxorCore.Facturacion.Dominio;
using AlxorCore.Nucleo.Aplicacion;
using AlxorCore.Nucleo.Comun;
using AlxorCore.Nucleo.Resultados;
using AlxorCore.Organizacion.Aplicacion.Puertos;
using AlxorCore.Organizacion.Dominio;
using AlxorCore.Terceros.Aplicacion;
using AlxorCore.Terceros.Dominio;

namespace AlxorCore.Facturacion.Aplicacion;

/// <summary>Un pedido como ha de quedar: toda su cabecera y sus líneas.</summary>
/// <param name="Fecha">Null = la que tiene.</param>
/// <param name="Lineas">Las que lleven su identificador se cambian, las demás se añaden y las que falten se quitan. Null = se quedan como están.</param>
/// <param name="AlmacenId">De dónde saldrá. Null = sin decir.</param>
/// <param name="FormaPagoId">Null = como diga la ficha del cliente.</param>
/// <param name="Cargos">Null = los cargos y abonos que tiene.</param>
/// <param name="Confirmar">Si está en borrador, queda ya confirmado y con la mercancía reservada. Si no se puede confirmar, no se guarda.</param>
public sealed record ModificarPedidoVentaComando(DateOnly? Fecha = null, DateOnly? FechaEntrega = null, string? Referencia = null, Guid? ComercialId = null, Guid? TransportistaId = null,
    Guid? AlmacenId = null, string? DireccionEnvio = null, string? Incoterm = null, PortesFactura Portes = PortesFactura.NoAplica, Guid? CentroCosteId = null, Guid? FormaPagoId = null,
    string? SolicitadoPor = null, ViaPedido? Via = null, bool Urgente = false, string? Observaciones = null, string? NotasInternas = null, IReadOnlyList<LineaPedidoVentaComando>? Lineas = null,
    IReadOnlyList<CargoComando>? Cargos = null, bool Confirmar = false);

/// <summary>Con qué se empieza un pedido de un cliente: lo habitual en él.</summary>
/// <param name="Abiertos">Sus pedidos en curso, los últimos primero: para no repetir uno que ya está.</param>
public sealed record ParaPedidoDto(PropuestaCabecera Propuesta, IReadOnlyList<PedidoVentaResumen> Abiertos);

/// <summary>Lo que hace falta para empezar un pedido y cambiarlo después: su cabecera, sus líneas, sus cargos y abonos y lo que tiene reservado.</summary>
public sealed class EdicionPedidosVenta
{
    private readonly IRepositorioPedidosVenta _pedidos;
    private readonly IRepositorioAlbaranesVenta _albaranes;
    private readonly IUnidadDeTrabajoFacturacion _unidad;
    private readonly IConsultaClientes _clientes;
    private readonly IConsultaProductos _productos;
    private readonly IConsultaAlmacenes _almacenes;
    private readonly IIvaPorClase _ivaPorClase;
    private readonly LineasDeVenta _lineasDeVenta;
    private readonly CargosDeVenta _cargos;
    private readonly CabecerasDeVenta _cabeceras;
    private readonly ImputacionCentros _centros;
    private readonly ControlBloqueosTercero _bloqueos;
    private readonly DecidirPedidoVenta _decidir;
    private readonly IAvisosPeticion _avisos;

    public EdicionPedidosVenta(IRepositorioPedidosVenta pedidos, IRepositorioAlbaranesVenta albaranes, IUnidadDeTrabajoFacturacion unidad, IConsultaClientes clientes, IConsultaProductos productos,
        IConsultaAlmacenes almacenes, IIvaPorClase ivaPorClase, LineasDeVenta lineasDeVenta, CargosDeVenta cargos, CabecerasDeVenta cabeceras, ImputacionCentros centros, ControlBloqueosTercero bloqueos,
        DecidirPedidoVenta decidir, IAvisosPeticion avisos)
    {
        _pedidos = pedidos;
        _albaranes = albaranes;
        _unidad = unidad;
        _clientes = clientes;
        _productos = productos;
        _almacenes = almacenes;
        _ivaPorClase = ivaPorClase;
        _lineasDeVenta = lineasDeVenta;
        _cargos = cargos;
        _cabeceras = cabeceras;
        _centros = centros;
        _bloqueos = bloqueos;
        _decidir = decidir;
        _avisos = avisos;
    }

    public async Task<Resultado<ParaPedidoDto>> EmpezarAsync(Guid empresaId, Guid clienteId, CancellationToken ct = default) =>
        await _clientes.ObtenerAsync(clienteId, ct).ConfigureAwait(false) is not { } cliente
            ? Resultado.Fallo<ParaPedidoDto>(Error.NoEncontrado("cliente.no_encontrado", "El cliente no existe."))
            : Resultado.Ok(new ParaPedidoDto(await _cabeceras.DelClienteAsync(empresaId, cliente, ct).ConfigureAwait(false),
                (await _pedidos.ListarAbiertosAsync(empresaId, clienteId, ct).ConfigureAwait(false)).Where(p => !p.ServidoCompleto).Reverse().Select(PedidoVentaResumen.De).ToList()));

    public async Task<Resultado<PedidoVentaDto>> ModificarAsync(Guid empresaId, Guid id, ModificarPedidoVentaComando d, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(d);

        // Que nadie lo esté entregando ni facturando a la vez.
        await _albaranes.BloquearAsync(empresaId, ct).ConfigureAwait(false);
        if (await _pedidos.ObtenerPorIdAsync(id, ct).ConfigureAwait(false) is not { } pedido)
        {
            return No(DecidirPedidoVenta.NoExiste());
        }

        if (pedido.PuedeCambiarse() is { EsFallo: true } cerrado)
        {
            return No(cerrado.Error);
        }

        var fecha = d.Fecha ?? pedido.Fecha;
        if (d.FechaEntrega < fecha)
        {
            return No(PedidoVenta.EntregaAntesDelPedido());
        }

        var comercial = await _cabeceras.ComercialAsync(DocumentoConCabecera.Pedido, d.ComercialId, pedido.ComercialId, pedido.ComercialNombre, ct).ConfigureAwait(false);
        var transportista = await _cabeceras.TransportistaAsync(DocumentoConCabecera.Pedido, d.TransportistaId, pedido.TransportistaId, pedido.TransportistaNombre, ct).ConfigureAwait(false);
        var formaPago = await _cabeceras.FormaPagoAsync(d.FormaPagoId, pedido.FormaPagoId, pedido.FormaPagoNombre, ct).ConfigureAwait(false);
        if (comercial.EsFallo || transportista.EsFallo || formaPago.EsFallo)
        {
            return No(comercial.EsFallo ? comercial.Error : transportista.EsFallo ? transportista.Error : formaPago.Error);
        }

        if (await _centros.ComprobarAsync(empresaId, d.CentroCosteId, pedido.CentroCosteId, ct).ConfigureAwait(false) is { } centroNoValido)
        {
            return No(centroNoValido);
        }

        var almacenId = d.AlmacenId is { } elegido && elegido != Guid.Empty ? elegido : (Guid?)null;
        var otroAlmacen = almacenId != pedido.AlmacenId;
        var almacen = otroAlmacen && almacenId is { } nuevo ? await _almacenes.ParaServirAsync(nuevo, ct).ConfigureAwait(false) : Resultado.Ok(pedido.AlmacenNombre ?? string.Empty);
        if (almacen.EsFallo)
        {
            return No(almacen.Error);
        }

        var cliente = await _clientes.ObtenerAsync(pedido.ClienteId, ct).ConfigureAwait(false);
        LineasDePedido? lineas = null;
        if (d.Lineas is not null || d.Cargos is not null)
        {
            var preparadas = await LineasAsync(empresaId, pedido, cliente, fecha, d.Lineas ?? pedido.Lineas.Select(l => new LineaPedidoVentaComando(null, l.Cantidad, Id: l.Id)).ToList(), d.Cargos, ct).ConfigureAwait(false);
            if (preparadas.EsFallo)
            {
                return No(preparadas.Error);
            }

            lineas = preparadas.Valor;
        }

        // Pedirle algo más es como hacerle otro pedido.
        var antes = pedido.Lineas.ToDictionary(l => l.Id, l => l.Cantidad);
        if (lineas?.Lineas.Any(l => l.LineaId is not { } suya || l.Cantidad > antes[suya]) == true && await ClienteNoValidoAsync(cliente, pedido.ClienteId, fecha, ct).ConfigureAwait(false) is { } noVale)
        {
            return No(noVale);
        }

        // Lo que ya sumaba al riesgo y lo que tenía por entregar, antes de tocarlo.
        var enBorrador = pedido.Estado is EstadoPedidoVenta.Borrador;
        var sumaba = enBorrador ? 0m : await _decidir.ImporteAsync(pedido, ct).ConfigureAwait(false);
        var faltaba = DecidirPedidoVenta.Pendiente(pedido);
        if (Cambiar(pedido, d, fecha, lineas) is { EsFallo: true } no)
        {
            return No(no.Error);
        }

        pedido.EstablecerComercial(comercial.Valor.Id, comercial.Valor.Nombre);
        pedido.EstablecerEnvio(almacenId, almacen.Valor, d.DireccionEnvio);
        pedido.EstablecerExpedicion(d.Incoterm, transportista.Valor.Id, transportista.Valor.Nombre, d.Portes);
        pedido.EstablecerCentroCoste(d.CentroCosteId);
        pedido.EstablecerFormaPago(formaPago.Valor.Id, formaPago.Valor.Nombre);
        pedido.EstablecerSolicitud(d.SolicitadoPor, d.Via, d.Urgente);
        pedido.EstablecerObservaciones(d.Observaciones);
        pedido.EstablecerNotasInternas(d.NotasInternas);

        var confirma = enBorrador && d.Confirmar;
        var riesgo = confirma ? await _decidir.ConfirmarSinGuardarAsync(pedido, ct).ConfigureAwait(false)
            : enBorrador ? Resultado.Ok<string?>(null)
            : await _decidir.RiesgoAsync(pedido, sumaba, ct).ConfigureAwait(false);
        if (riesgo.EsFallo)
        {
            return No(riesgo.Error);
        }

        if (await RepetidoAsync(_pedidos, pedido, ct).ConfigureAwait(false) is { } repetido)
        {
            _avisos.Avisar(repetido);
        }

        await _unidad.GuardarCambiosAsync(ct).ConfigureAwait(false);
        if (confirma)
        {
            await _decidir.ReservarAsync(pedido, ct).ConfigureAwait(false);
        }
        else if (!enBorrador)
        {
            await _decidir.AjustarReservasAsync(pedido, faltaba, otroAlmacen, ct).ConfigureAwait(false);
        }

        return Resultado.Ok(PedidoVentaDto.Desde(pedido) with { AvisoRiesgo = riesgo.Valor });
    }

    /// <summary>Otro pedido del mismo cliente con el número que él le da a este: casi siempre es que se ha apuntado dos veces.</summary>
    internal static async Task<string?> RepetidoAsync(IRepositorioPedidosVenta pedidos, PedidoVenta pedido, CancellationToken ct) =>
        pedido.Referencia is { } suya && await pedidos.OtroConReferenciaAsync(pedido.EmpresaId, pedido.ClienteId, suya, pedido.Id, ct).ConfigureAwait(false) is { } otro
            ? $"El pedido {otro} de {pedido.ClienteNombre} ya lleva la referencia «{suya}»: comprueba que no esté repetido." : null;

    private static Resultado Cambiar(PedidoVenta pedido, ModificarPedidoVentaComando d, DateOnly fecha, LineasDePedido? lineas) =>
        pedido.CambiarFecha(fecha) is { EsFallo: true } otraFecha ? otraFecha
        : lineas is not null && pedido.CambiarLineas(lineas.Lineas) is { EsFallo: true } otrasLineas ? otrasLineas
        : lineas?.Cargos is { } cargos && pedido.EstablecerCargos(cargos) is { EsFallo: true } otrosCargos ? otrosCargos
        : pedido.EstablecerFechaEntrega(d.FechaEntrega) is { EsFallo: true } otraEntrega ? otraEntrega
        : pedido.EstablecerReferencia(d.Referencia);

    private async Task<Error?> ClienteNoValidoAsync(ClienteDto? cliente, Guid clienteId, DateOnly fecha, CancellationToken ct) => cliente switch
    {
        null => Error.NoEncontrado("cliente.no_encontrado", "El cliente no existe."),
        { Activo: false } => TerceroDeBaja.Cliente(cliente.Nombre),
        { EsPotencial: true } => CondicionesVentaCliente.ErrorPotencial(cliente),
        _ => await _bloqueos.ClienteAsync(clienteId, ProcesoBloqueado.PedidosVenta, fecha, ct).ConfigureAwait(false),
    };

    // ------------------------------------------------------------------------- Las líneas

    /// <param name="Cargos">Null = los que tiene.</param>
    private sealed record LineasDePedido(IReadOnlyList<LineaDePedido> Lineas, IReadOnlyList<DatosCargo>? Cargos);

    /// <summary>Las líneas como han de quedar, con su precio, su IVA y los cargos y abonos que van dentro.</summary>
    private async Task<Resultado<LineasDePedido>> LineasAsync(Guid empresaId, PedidoVenta pedido, ClienteDto? cliente, DateOnly fecha, IReadOnlyList<LineaPedidoVentaComando> pedidas,
        IReadOnlyList<CargoComando>? cargos, CancellationToken ct)
    {
        var suyas = pedido.Lineas.ToDictionary(l => l.Id);
        if (pedidas.Any(l => l.Id is { } id && !suyas.ContainsKey(id)))
        {
            return Fallo(Error.Validacion("pedidoventa.linea_desconocida", "Una de las líneas no es de este pedido."));
        }

        // Con otro artículo es como si fuera nueva: solo conserva su sitio.
        var anteriores = pedidas.Select(l => l.Id is { } id && suyas[id] is var x && (l.ProductoId is null || l.ProductoId == x.ProductoId) ? x : null).ToList();
        if (await ArticuloEnDocumento.ComprobarVentaAsync(_productos, pedidas.Where((_, i) => anteriores[i] is null).Select(l => l.ProductoId), ct).ConfigureAwait(false) is { } noSeVende)
        {
            return Fallo(noSeVende);
        }

        var regimen = cliente is null ? Resultado.Ok<IvaResuelto?>(null) : await RegimenIvaVenta.ResolverAsync(empresaId, cliente, _ivaPorClase, ct).ConfigureAwait(false);
        if (regimen.EsFallo)
        {
            return Fallo(regimen.Error);
        }

        var lineas = new List<NuevaLinea>();
        var porResolver = new List<(int I, LineaComando Linea)>();
        for (var i = 0; i < pedidas.Count; i++)
        {
            var (l, x) = (pedidas[i], anteriores[i]);
            var iva = Limpio(l.CodigoIva) ?? x?.CodigoIva;
            var (precio, descuento) = l.PrecioUnitario is { } puesto ? (puesto, l.PorcentajeDescuento ?? 0m) : (x?.PrecioSinCargos, l.PorcentajeDescuento ?? x?.PorcentajeDescuento);
            var cambiaElPrecio = x is not null && Redondeo.PrecioLinea(precio!.Value) != Redondeo.PrecioLinea(x.PrecioSinCargos);
            var instantanea = cambiaElPrecio ? x!.SinSusCargos().ConOtroPrecio() : x?.SinSusCargos();
            var descripcion = Limpio(l.Descripcion) ?? x?.Descripcion;

            // Lo que no cambia no se vuelve a calcular.
            if (x is null || cambiaElPrecio || descuento != x.PorcentajeDescuento || !string.Equals(iva, x.CodigoIva, StringComparison.OrdinalIgnoreCase))
            {
                porResolver.Add((i, new LineaComando(l.Cantidad, descripcion, precio, iva, descuento, x?.ProductoId ?? l.ProductoId) { Instantanea = instantanea }));
            }

            lineas.Add(new NuevaLinea(descripcion ?? string.Empty, l.Cantidad, precio ?? 0m, iva ?? string.Empty, 0m, descuento ?? 0m, x?.ProductoId ?? l.ProductoId, Instantanea: instantanea));
        }

        if (porResolver.Count > 0)
        {
            // Lo que ya se le puso a un artículo en este pedido siempre vale.
            var acordados = pedido.Lineas.Where(l => l.ProductoId is not null).Select(l => new PrecioAcordado(l.ProductoId!.Value, Redondeo.PrecioLinea(l.PrecioSinCargos), l.PorcentajeDescuento)).ToList();
            var resueltas = await _lineasDeVenta.ResolverAsync(empresaId, porResolver.ConvertAll(p => p.Linea), _lineasDeVenta.Venta(pedido.ClienteId, fecha, aMano: true, acordados), regimen.Valor, ct: ct)
                .ConfigureAwait(false);
            if (resueltas.EsFallo)
            {
                return Fallo(resueltas.Error);
            }

            foreach (var ((i, _), r) in porResolver.Zip(resueltas.Valor))
            {
                lineas[i] = anteriores[i] is null ? r : lineas[i] with { CodigoIva = r.CodigoIva };
            }
        }

        var conCargos = await PonerCargosAsync(empresaId, pedido, cliente, lineas, anteriores, cargos, regimen.Valor, ct).ConfigureAwait(false);
        return conCargos.EsFallo ? Fallo(conCargos.Error)
            : Resultado.Ok(new LineasDePedido(conCargos.Valor.Lineas.Select((l, i) =>
                new LineaDePedido(pedidas[i].Id, l.ProductoId, l.Descripcion, l.Cantidad, l.PrecioUnitario, l.PorcentajeDescuento, l.CodigoIva, l.Instantanea)).ToList(), conCargos.Valor.Cargos));

        static string? Limpio(string? texto) => string.IsNullOrWhiteSpace(texto) ? null : texto.Trim();

        static Resultado<LineasDePedido> Fallo(Error error) => Resultado.Fallo<LineasDePedido>(error);
    }

    /// <summary>
    /// Reparte entre las líneas, que llegan sin ellos, los cargos y abonos del pedido que entran en su precio o en su coste. Con algo ya entregado no se reparten
    /// de nuevo, porque lo que salió lleva los suyos: cada línea se queda con los que tenía, y las que se añaden, sin ninguno.
    /// </summary>
    private async Task<Resultado<(List<NuevaLinea> Lineas, IReadOnlyList<DatosCargo>? Cargos)>> PonerCargosAsync(Guid empresaId, PedidoVenta pedido, ClienteDto? cliente, List<NuevaLinea> lineas,
        List<LineaPedidoVenta?> anteriores, IReadOnlyList<CargoComando>? cargos, IvaResuelto? regimen, CancellationToken ct)
    {
        var tenia = pedido.Cargos.Select(c => c.Datos()).ToList();
        var cambian = cargos is not null && !cargos.Select(c => c.Datos() is { EsCorrecto: true, Valor: var suyo } ? suyo : null).SequenceEqual(tenia);
        if (pedido.ConMovimiento)
        {
            return cambian ? Resultado.Fallo<(List<NuevaLinea>, IReadOnlyList<DatosCargo>?)>(PedidoVenta.CargosYaEntregados())
                : Resultado.Ok<(List<NuevaLinea>, IReadOnlyList<DatosCargo>?)>((lineas.Select((l, i) => CargosDeVenta.ConCargos(l, anteriores[i]?.CargosPropios ?? [])).ToList(), null));
        }

        var quedan = cambian ? await _cargos.ResolverAsync(empresaId, cliente, cargos, deSiempre: false, esFactura: false, regimen, ct).ConfigureAwait(false)
            : Resultado.Ok<IReadOnlyList<CargoConIva>>(tenia.ConvertAll(c => new CargoConIva(c, 0m)));
        if (quedan.EsFallo)
        {
            return Resultado.Fallo<(List<NuevaLinea>, IReadOnlyList<DatosCargo>?)>(quedan.Error);
        }

        if (quedan.Valor.Count == 0)
        {
            return Resultado.Ok<(List<NuevaLinea>, IReadOnlyList<DatosCargo>?)>((lineas, []));
        }

        // Las líneas de documentos antiguos no guardaron lo que pesan y abultan.
        var medidas = await _cargos.MedidasAsync(lineas.Where(l => l.Instantanea?.Medidas is null).Select(l => l.ProductoId).OfType<Guid>(), ct).ConfigureAwait(false);
        var conMedidas = lineas.ConvertAll(l => l is { ProductoId: { } articulo } && l.Instantanea?.Medidas is null && medidas.TryGetValue(articulo, out var suya)
            ? l with { Instantanea = (l.Instantanea ?? new InstantaneaDeLinea()) with { Medidas = suya } } : l);
        var reparto = _cargos.RepartirYAvisar(conMedidas.Select((l, i) => CargosDeVenta.ParaCargos(l, DeAqui(pedido, anteriores[i], tenia))).ToList(), quedan.Valor);
        return reparto.EsFallo ? Resultado.Fallo<(List<NuevaLinea>, IReadOnlyList<DatosCargo>?)>(reparto.Error)
            : Resultado.Ok<(List<NuevaLinea>, IReadOnlyList<DatosCargo>?)>((conMedidas.Select((l, i) => CargosDeVenta.ConCargos(l, reparto.Valor.PorLinea[i])).ToList(), reparto.Valor.Cargos.Select(c => c.Datos).ToList()));
    }

    /// <summary>Los cargos que la empresa aplica siempre no entran en las líneas que vinieron de un presupuesto: allí ya se les pusieron.</summary>
    private static bool DeAqui(PedidoVenta pedido, LineaPedidoVenta? anterior, List<DatosCargo> tenia) => pedido.PresupuestoOrigenId is null || anterior is null
        || anterior.CargosPropios.Any(c => c.Orden >= 1 && c.Orden <= tenia.Count && tenia[c.Orden - 1].PorDefecto);

    private static Resultado<PedidoVentaDto> No(Error error) => Resultado.Fallo<PedidoVentaDto>(error);
}
