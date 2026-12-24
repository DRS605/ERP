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
/// <param name="Cargos">Null = los cargos y abonos que tiene, con los de los presupuestos que se recuperan.</param>
/// <param name="Confirmar">Si está en borrador, queda ya confirmado y con la mercancía reservada. Si no se puede confirmar, no se guarda.</param>
/// <param name="FacturarAId">A quién se factura. Null = a quien se iba a facturar; vacío, al cliente que lo recibe. Con algo entregado ya no cambia.</param>
/// <param name="Divisa">En qué moneda van los precios, con su código ISO 4217. Null = la que tiene. Si cambia, lo que no se escriba de nuevo se pasa a la nueva. Con algo entregado ya no cambia.</param>
/// <param name="Cambio">Las unidades que se dan por un euro, si se ha acordado con el cliente. Null = el que tiene o, si no se había acordado y cambia de día, el de ese día; cero = el del día.</param>
public sealed record ModificarPedidoVentaComando(DateOnly? Fecha = null, DateOnly? FechaEntrega = null, string? Referencia = null, Guid? ComercialId = null, Guid? TransportistaId = null,
    Guid? AlmacenId = null, string? DireccionEnvio = null, string? Incoterm = null, PortesFactura Portes = PortesFactura.NoAplica, Guid? CentroCosteId = null, Guid? FormaPagoId = null,
    string? SolicitadoPor = null, ViaPedido? Via = null, bool Urgente = false, string? Observaciones = null, string? NotasInternas = null, IReadOnlyList<LineaPedidoVentaComando>? Lineas = null,
    IReadOnlyList<CargoComando>? Cargos = null, bool Confirmar = false, Guid? FacturarAId = null, string? Divisa = null, decimal? Cambio = null)
{
    internal MonedaPedida Moneda => new(Divisa, Cambio);
}

/// <summary>Con qué se empieza un pedido de un cliente: lo habitual en él.</summary>
/// <param name="Abiertos">Sus pedidos en curso, los últimos primero: para no repetir uno que ya está.</param>
/// <param name="Documentos">Sus presupuestos con algo que aún no se ha pedido ni entregado, los más antiguos primero.</param>
public sealed record ParaPedidoDto(PropuestaCabecera Propuesta, IReadOnlyList<PedidoVentaResumen> Abiertos, IReadOnlyList<DocumentoRecuperable> Documentos);

/// <summary>Lo que hace falta para empezar un pedido y cambiarlo después: su cabecera, sus líneas, sus cargos y abonos y lo que tiene reservado.</summary>
public sealed class EdicionPedidosVenta
{
    private readonly IRepositorioPedidosVenta _pedidos;
    private readonly IRepositorioAlbaranesVenta _albaranes;
    private readonly IUnidadDeTrabajoFacturacion _unidad;
    private readonly IConsultaClientes _clientes;
    private readonly IConsultaAlmacenes _almacenes;
    private readonly PreparacionPedidos _preparacion;
    private readonly PresupuestosEnPedidos _enPresupuestos;
    private readonly PagadoresDeVenta _pagadores;
    private readonly CabecerasDeVenta _cabeceras;
    private readonly ImputacionCentros _centros;
    private readonly ControlBloqueosTercero _bloqueos;
    private readonly DecidirPedidoVenta _decidir;
    private readonly IAvisosPeticion _avisos;

    public EdicionPedidosVenta(IRepositorioPedidosVenta pedidos, IRepositorioAlbaranesVenta albaranes, IUnidadDeTrabajoFacturacion unidad, IConsultaClientes clientes,
        IConsultaAlmacenes almacenes, PreparacionPedidos preparacion, PresupuestosEnPedidos enPresupuestos, PagadoresDeVenta pagadores, CabecerasDeVenta cabeceras, ImputacionCentros centros, ControlBloqueosTercero bloqueos,
        DecidirPedidoVenta decidir, IAvisosPeticion avisos)
    {
        _pedidos = pedidos;
        _albaranes = albaranes;
        _unidad = unidad;
        _clientes = clientes;
        _almacenes = almacenes;
        _preparacion = preparacion;
        _enPresupuestos = enPresupuestos;
        _pagadores = pagadores;
        _cabeceras = cabeceras;
        _centros = centros;
        _bloqueos = bloqueos;
        _decidir = decidir;
        _avisos = avisos;
    }

    public async Task<Resultado<ParaPedidoDto>> EmpezarAsync(Guid empresaId, Guid clienteId, CancellationToken ct = default)
    {
        if (await _clientes.ObtenerAsync(clienteId, ct).ConfigureAwait(false) is not { } cliente)
        {
            return Resultado.Fallo<ParaPedidoDto>(Error.NoEncontrado("cliente.no_encontrado", "El cliente no existe."));
        }

        var habitual = await _cabeceras.DelClienteAsync(empresaId, cliente, ct).ConfigureAwait(false);
        return Resultado.Ok(new ParaPedidoDto(habitual,
            (await _pedidos.ListarAbiertosAsync(empresaId, clienteId, PapelCliente.Recibe, ct).ConfigureAwait(false)).Where(p => !p.ServidoCompleto).Reverse().Select(PedidoVentaResumen.De).ToList(),
            await _enPresupuestos.RecuperablesAsync(empresaId, clienteId, PapelCliente.Recibe, habitual, ct).ConfigureAwait(false)));
    }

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
        PedidoPreparado? lineas = null;
        var otraMoneda = d.Divisa is not null || d.Cambio is not null || (!pedido.Moneda.EsEuro && fecha != pedido.Fecha);
        if (d.Lineas is not null || d.Cargos is not null || d.FacturarAId is not null || otraMoneda)
        {
            var preparadas = await _preparacion.LineasAsync(empresaId, pedido.ClienteId, cliente, d.FacturarAId, d.Moneda, fecha, d.Lineas ?? pedido.Lineas.Select(l => new LineaPedidoVentaComando(null, l.Cantidad, Id: l.Id)).ToList(),
                d.Cargos, pedido, deSiempre: false, ct).ConfigureAwait(false);
            if (preparadas.EsFallo)
            {
                return No(preparadas.Error);
            }

            lineas = preparadas.Valor;
        }

        // Pedirle algo más es como hacerle otro pedido.
        var antes = pedido.Lineas.ToDictionary(l => l.Id, l => l.Cantidad);
        var pideMas = lineas?.Lineas.Any(l => l.LineaId is not { } suya || l.Cantidad > antes[suya]) == true;
        if (pideMas && await ClienteNoValidoAsync(cliente, pedido.ClienteId, fecha, ct).ConfigureAwait(false) is { } noVale)
        {
            return No(noVale);
        }

        var otroPagador = lineas is not null && lineas.Pagador.Id != pedido.PagadorId;
        if ((pideMas || otroPagador)
            && await _pagadores.NoValidoAsync(lineas!.Pagador, cliente, pedido.ClienteNombre, ProcesoBloqueado.PedidosVenta, fecha, soloLoPedido: !otroPagador, ct).ConfigureAwait(false) is { } noSeLeFactura)
        {
            return No(noSeLeFactura);
        }

        // Lo que ya sumaba al riesgo de quien lo paga, lo que tenía por entregar y lo que tomaba de los presupuestos, antes de tocarlo.
        var enBorrador = pedido.Estado is EstadoPedidoVenta.Borrador;
        var sumaba = enBorrador || otroPagador ? 0m : await _decidir.ImporteAsync(pedido, ct).ConfigureAwait(false);
        var faltaba = DecidirPedidoVenta.Pendiente(pedido);
        var tomaba = pedido.Tomado();
        if (Cambiar(pedido, d, fecha, lineas) is { EsFallo: true } no)
        {
            return No(no.Error);
        }

        if (lineas is not null && _enPresupuestos.Anotar(pedido, tomaba, lineas.Presupuestos) is { EsFallo: true } sinPresupuesto)
        {
            return No(sinPresupuesto.Error);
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
            ? $"El pedido {otro} de {pedido.ClienteNombre} ya tiene la referencia «{suya}»: comprueba que no esté duplicado." : null;

    private static Resultado Cambiar(PedidoVenta pedido, ModificarPedidoVentaComando d, DateOnly fecha, PedidoPreparado? lineas) =>
        pedido.CambiarFecha(fecha) is { EsFallo: true } otraFecha ? otraFecha
        : lineas is not null && pedido.EstablecerMoneda(lineas.Moneda) is { EsFallo: true } enOtra ? enOtra
        : lineas is not null && pedido.CambiarLineas(lineas.Lineas) is { EsFallo: true } otrasLineas ? otrasLineas
        : lineas?.Cargos is { } cargos && pedido.EstablecerCargos(cargos) is { EsFallo: true } otrosCargos ? otrosCargos
        : lineas is not null && pedido.EstablecerFacturarA(lineas.Pagador.Id, lineas.Pagador.Nombre) is { EsFallo: true } otroPagador ? otroPagador
        : pedido.EstablecerFechaEntrega(d.FechaEntrega) is { EsFallo: true } otraEntrega ? otraEntrega
        : pedido.EstablecerReferencia(d.Referencia);

    private async Task<Error?> ClienteNoValidoAsync(ClienteDto? cliente, Guid clienteId, DateOnly fecha, CancellationToken ct) => cliente switch
    {
        null => Error.NoEncontrado("cliente.no_encontrado", "El cliente no existe."),
        { Activo: false } => TerceroDeBaja.Cliente(cliente.Nombre),
        { EsPotencial: true } => CondicionesVentaCliente.ErrorPotencial(cliente),
        _ => await _bloqueos.ClienteAsync(clienteId, ProcesoBloqueado.PedidosVenta, fecha, ct).ConfigureAwait(false),
    };

    private static Resultado<PedidoVentaDto> No(Error error) => Resultado.Fallo<PedidoVentaDto>(error);
}
