using System.Text.Json.Serialization;
using AlxorCore.Compras.Dominio;
using AlxorCore.Nucleo.Aplicacion;
using AlxorCore.Nucleo.Comun;
using AlxorCore.Nucleo.Resultados;
using AlxorCore.Nucleo.Tiempo;
using AlxorCore.Organizacion.Aplicacion.Puertos;
using AlxorCore.Organizacion.Dominio;
using AlxorCore.Terceros.Aplicacion;

namespace AlxorCore.Compras.Aplicacion;

/// <summary>
/// Línea de un pedido de compra. La cantidad y el precio van en la <paramref name="Unidad"/> (una de las del artículo); sin
/// indicarla, en la que usa el proveedor para ese artículo o, si no tiene condiciones, en la unidad de compra de su ficha.
/// </summary>
/// <param name="Descripcion">Null = la del artículo o, si ya estaba en el pedido, la que tenía.</param>
/// <param name="PrecioUnitario">Antes de los descuentos y en la moneda del pedido. Null = el del proveedor para esa cantidad ese día, con sus descuentos, o el de la ficha; si ya estaba en el pedido, el que tenía.</param>
/// <param name="Descuento">En %. Null = ninguno, salvo que el precio sea el propuesto o el que tenía.</param>
/// <param name="ReferenciaProveedor">Null = la que tiene el artículo con ese proveedor; vacía, ninguna.</param>
public sealed record LineaPedidoComando(string? Descripcion, decimal Cantidad, decimal? PrecioUnitario = null, Guid? ProductoId = null, string? Unidad = null,
    decimal? Descuento = null, decimal? Descuento2 = null, string? ReferenciaProveedor = null)
{
    /// <summary>La que ya está en el pedido. Null = se añade.</summary>
    public Guid? Id { get; init; }

    /// <summary>Null = el que tenía o, si es nueva, el que le toca por el proveedor y el artículo.</summary>
    public string? CodigoIva { get; init; }

    /// <summary>En el que ha de entrar. Null = el del pedido.</summary>
    public Guid? AlmacenId { get; init; }

    /// <summary>Cuándo se espera. Null = el día del pedido.</summary>
    public DateOnly? FechaPrevista { get; init; }

    /// <summary>La línea de una solicitud de compra aprobada que se pide con ella.</summary>
    public Guid? LineaSolicitudId { get; init; }

    /// <summary>La oferta de un proveedor que se acepta con ella.</summary>
    [JsonIgnore]
    public LineaDeOferta? Adjudicada { get; init; }

    /// <summary>Lo que se estimó en su solicitud, en euros: vale si no se sabe a cuánto se compra.</summary>
    [JsonIgnore]
    public decimal? PrecioEstimado { get; init; }
}

/// <summary>Un pedido nuevo. Lo que se deja sin decir (null) lo pone la ficha del proveedor; una cadena vacía o un identificador vacío dejan el pedido sin ello.</summary>
/// <param name="SolicitudOrigenId">La solicitud de compra que se pide: cada línea que no lo diga se liga a la suya por el artículo o la descripción.</param>
public sealed record CrearPedidoComando(string? ProveedorTexto, IReadOnlyList<LineaPedidoComando> Lineas,
    Guid? ProveedorId = null, DateOnly? Fecha = null, Guid? SolicitudOrigenId = null,
    Guid? AlmacenId = null, string? AlmacenNombre = null,
    string? Incoterm = null, Guid? TransportistaId = null, string? TransportistaNombre = null, PortesCompra Portes = PortesCompra.NoAplica,
    Guid? CentroCosteId = null, string? Observaciones = null)
{
    /// <summary>El prefijo de la serie con la que se numera. Null = la del proveedor, la del centro o la general de la empresa.</summary>
    public string? Serie { get; init; }

    /// <summary>Cuándo se espera. Null = según el plazo del proveedor en los artículos o en su ficha.</summary>
    public DateOnly? FechaPrevista { get; init; }

    /// <summary>A dónde se ha de llevar, si no es al almacén.</summary>
    public string? DireccionEntrega { get; init; }

    /// <summary>Quién lo compra. Null = quien hace el pedido.</summary>
    public Guid? CompradorId { get; init; }

    /// <summary>La persona del proveedor a la que se dirige.</summary>
    public string? AtencionDe { get; init; }

    /// <summary>El número de la oferta o del pedido en el proveedor.</summary>
    public string? Referencia { get; init; }

    /// <summary>Null = como diga la ficha del proveedor.</summary>
    public Guid? FormaPagoId { get; init; }

    public string? NotasInternas { get; init; }

    /// <summary>En qué moneda va, con su código ISO 4217. Null = la del proveedor.</summary>
    public string? Divisa { get; init; }

    /// <summary>Las unidades que se dan por un euro, si se ha acordado. Null = el cambio del día.</summary>
    public decimal? Cambio { get; init; }

    /// <summary>Los conceptos adicionales: portes, envases, descuentos… Null = los que la empresa añade siempre a ese proveedor; una lista vacía, ninguno.</summary>
    public IReadOnlyList<ConceptoCompraComando>? Conceptos { get; init; }

    /// <summary>Queda ya confirmado, o pendiente de aprobación si su importe la requiere.</summary>
    public bool Confirmar { get; init; }
}

/// <summary>Un pedido como ha de quedar: toda su cabecera y sus líneas.</summary>
/// <param name="Fecha">Null = la que tiene.</param>
/// <param name="FechaPrevista">Null = sin fecha.</param>
/// <param name="FormaPagoId">Null = como diga la ficha del proveedor.</param>
/// <param name="Divisa">Null = la que tiene. Si cambia, los precios que no se escriban de nuevo se pasan a la nueva. Con algo recibido ya no cambia.</param>
/// <param name="Cambio">Las unidades que se dan por un euro, si se ha acordado. Null = el que tiene o, si no se había acordado y cambia de día, el de ese día; cero = el del día.</param>
/// <param name="Lineas">Las que lleven su identificador se cambian, las demás se añaden y las que falten se quitan. Null = se quedan como están.</param>
/// <param name="Confirmar">Si está en borrador, queda ya confirmado o pendiente de aprobación.</param>
public sealed record ModificarPedidoCompraComando(DateOnly? Fecha = null, DateOnly? FechaPrevista = null, string? DireccionEntrega = null, Guid? AlmacenId = null, string? Incoterm = null, Guid? TransportistaId = null,
    PortesCompra Portes = PortesCompra.NoAplica, Guid? CentroCosteId = null, Guid? FormaPagoId = null, Guid? CompradorId = null, string? AtencionDe = null, string? Referencia = null, string? Observaciones = null,
    string? NotasInternas = null, string? Divisa = null, decimal? Cambio = null, IReadOnlyList<LineaPedidoComando>? Lineas = null, bool Confirmar = false)
{
    /// <summary>Todos los conceptos adicionales con los que ha de quedar: los que lleven su identificador se cambian, los demás se añaden y los que falten se quitan. Null = los que tiene.</summary>
    public IReadOnlyList<ConceptoCompraComando>? Conceptos { get; init; }
}

/// <summary>Con qué se empieza un pedido a un proveedor.</summary>
/// <param name="Abiertos">Sus pedidos sin recibir del todo, los últimos primero: para no repetir uno que ya está.</param>
/// <param name="Aviso">Por qué no se le puede pedir nada. Null = sí se puede.</param>
public sealed record ParaPedidoCompraDto(PropuestaPedidoCompra Propuesta, IReadOnlyList<PedidoCompraResumen> Abiertos, string? Aviso);

/// <summary>Con qué se empieza un pedido a un proveedor: su cabecera habitual y lo que ya se le ha pedido.</summary>
public sealed class EmpezarPedidoCompra
{
    private readonly IRepositorioPedidos _pedidos;
    private readonly CabecerasDePedido _cabeceras;
    private readonly IReloj _reloj;

    public EmpezarPedidoCompra(IRepositorioPedidos pedidos, CabecerasDePedido cabeceras, IReloj reloj)
    {
        _pedidos = pedidos;
        _cabeceras = cabeceras;
        _reloj = reloj;
    }

    public async Task<Resultado<ParaPedidoCompraDto>> EjecutarAsync(Guid empresaId, Guid proveedorId, DateOnly? fecha, CancellationToken ct = default)
    {
        if (await _cabeceras.ProveedorAsync(proveedorId, ct).ConfigureAwait(false) is not { } proveedor)
        {
            return Resultado.Fallo<ParaPedidoCompraDto>(Error.NoEncontrado("proveedor.no_encontrado", "El proveedor no existe."));
        }

        var dia = fecha ?? _reloj.Hoy;
        var abiertos = (await _pedidos.ListarAbiertosAsync(empresaId, proveedorId, ct).ConfigureAwait(false)).Where(p => !p.RecibidoCompleto).Reverse();
        return Resultado.Ok(new ParaPedidoCompraDto(await _cabeceras.DelProveedorAsync(empresaId, proveedor, dia, ct).ConfigureAwait(false),
            abiertos.Select(p => PedidoCompraResumen.De(p, _reloj.Hoy)).ToList(), (await _cabeceras.NoSeLePideAsync(proveedor, dia, ct).ConfigureAwait(false))?.Mensaje));
    }
}

public sealed class CrearPedido
{
    private readonly IRepositorioPedidos _pedidos;
    private readonly LineasSolicitadas _solicitadas;
    private readonly LineasAdjudicadas _adjudicadas;
    private readonly CabecerasDePedido _cabeceras;
    private readonly LineasDePedido _lineas;
    private readonly ConceptosDeCompra _conceptos;
    private readonly MonedasDeDocumento _monedas;
    private readonly DecidirPedido _decidir;
    private readonly IResolverSerie _resolverSerie;
    private readonly ImputacionCentros _centros;
    private readonly IAvisosPeticion _avisos;
    private readonly IUnidadDeTrabajoCompras _unidad;
    private readonly IReloj _reloj;

    public CrearPedido(IRepositorioPedidos pedidos, LineasSolicitadas solicitadas, LineasAdjudicadas adjudicadas, CabecerasDePedido cabeceras, LineasDePedido lineas, ConceptosDeCompra conceptos, MonedasDeDocumento monedas, DecidirPedido decidir,
        IResolverSerie resolverSerie, ImputacionCentros centros, IAvisosPeticion avisos, IUnidadDeTrabajoCompras unidad, IReloj reloj)
    {
        _conceptos = conceptos;
        _pedidos = pedidos;
        _solicitadas = solicitadas;
        _adjudicadas = adjudicadas;
        _cabeceras = cabeceras;
        _lineas = lineas;
        _monedas = monedas;
        _decidir = decidir;
        _resolverSerie = resolverSerie;
        _centros = centros;
        _avisos = avisos;
        _unidad = unidad;
        _reloj = reloj;
    }

    public async Task<Resultado<PedidoDto>> EjecutarAsync(Guid empresaId, CrearPedidoComando comando, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(comando);
        if (await _centros.ComprobarAsync(empresaId, comando.CentroCosteId, ct: ct).ConfigureAwait(false) is { } centroNoValido)
        {
            return No(centroNoValido);
        }

        var proveedor = await _cabeceras.ProveedorAsync(comando.ProveedorId, ct).ConfigureAwait(false);
        if (comando.ProveedorId is not null && await _cabeceras.NoSeLePideAsync(proveedor, comando.Fecha, ct).ConfigureAwait(false) is { } noSeLePide)
        {
            return No(noSeLePide);
        }

        var pedidas = await _solicitadas.LigarAsync(empresaId, comando.SolicitudOrigenId, comando.Lineas ?? [], ct).ConfigureAwait(false);
        if (pedidas.EsFallo)
        {
            return No(pedidas.Error);
        }

        if (await _adjudicadas.NoSePidenAsync(empresaId, pedidas.Valor, ct).ConfigureAwait(false) is { } noSeAdjudica)
        {
            return No(noSeAdjudica);
        }

        var fecha = comando.Fecha ?? _reloj.Hoy;
        var serie = await _resolverSerie.ParaAsync(empresaId, TipoDocumento.PedidoCompra, fecha.Year, comando.Serie, comando.ProveedorId, comando.CentroCosteId, ct).ConfigureAwait(false);
        if (serie.EsFallo)
        {
            return No(serie.Error);
        }

        var moneda = await _monedas.ResolverAsync(ModificarPedidoCompra.Documento, empresaId, new MonedaPedida(comando.Divisa, comando.Cambio), proveedor?.Divisa, fecha, null, [], ct).ConfigureAwait(false);
        if (moneda.EsFallo)
        {
            return No(moneda.Error);
        }

        var lineas = await _lineas.PrepararAsync(empresaId, proveedor, moneda.Valor, fecha, pedidas.Valor, null, ct).ConfigureAwait(false);
        if (lineas.EsFallo)
        {
            return No(lineas.Error);
        }

        var conConceptos = await _conceptos.PonerAsync(empresaId, proveedor, lineas.Valor.Lineas, comando.Conceptos, moneda.Valor, null, paraGuardar: true, ct).ConfigureAwait(false);
        if (conConceptos.EsFallo)
        {
            return No(conConceptos.Error);
        }

        var cabecera = await _cabeceras.NuevaAsync(empresaId, comando, proveedor, fecha, lineas.Valor.PlazoDias, ct).ConfigureAwait(false);
        if (cabecera.EsFallo)
        {
            return No(cabecera.Error);
        }

        var numero = await _pedidos.SiguienteNumeroAsync(empresaId, serie.Valor, ct).ConfigureAwait(false);
        var creado = PedidoCompra.Crear(empresaId, comando.ProveedorId, proveedor?.Nombre ?? comando.ProveedorTexto, fecha, numero, conConceptos.Valor.Lineas, _reloj, serie.Valor.PrefijoONulo);
        if (creado.EsFallo)
        {
            return No(creado.Error);
        }

        var pedido = creado.Valor;
        pedido.EstablecerMoneda(moneda.Valor);
        if (pedido.EstablecerConceptos(conConceptos.Valor.Conceptos) is { EsFallo: true } conceptoNoValido)
        {
            return No(conceptoNoValido.Error);
        }

        if (proveedor is not null)
        {
            pedido.EstablecerProveedor(CabecerasDePedido.Retrato(proveedor));
        }

        if (cabecera.Valor.Aplicar(pedido) is { EsFallo: true } noVale)
        {
            return No(noVale.Error);
        }

        var aprobacion = comando.Confirmar ? await _decidir.ConfirmarSinGuardarAsync(pedido, proveedor, ct).ConfigureAwait(false) : Resultado.Ok(false);
        if (aprobacion.EsFallo)
        {
            return No(aprobacion.Error);
        }

        ModificarPedidoCompra.Avisar(_avisos, conConceptos.Valor.Avisos);
        await ModificarPedidoCompra.AvisarSiRepetidoAsync(_pedidos, _avisos, pedido, ct).ConfigureAwait(false);
        _pedidos.Agregar(pedido);
        await _unidad.GuardarCambiosAsync(ct).ConfigureAwait(false);
        if (aprobacion.Valor)
        {
            await _decidir.AbrirSolicitudAsync(pedido, ct).ConfigureAwait(false);
        }

        return Resultado.Ok(PedidoDto.Desde(pedido));
    }

    private static Resultado<PedidoDto> No(Error error) => Resultado.Fallo<PedidoDto>(error);
}

/// <summary>Cambia un pedido de compra. Mientras no se haya facturado del todo se le puede cambiar todo menos lo que ya se ha recibido o facturado.</summary>
public sealed class ModificarPedidoCompra
{
    internal static readonly DocumentoEnMoneda Documento = new("pedido", "un pedido");

    private readonly IRepositorioPedidos _pedidos;
    private readonly CabecerasDePedido _cabeceras;
    private readonly LineasDePedido _lineas;
    private readonly LineasSolicitadas _solicitadas;
    private readonly ConceptosDeCompra _conceptos;
    private readonly MonedasDeDocumento _monedas;
    private readonly DecidirPedido _decidir;
    private readonly ImputacionCentros _centros;
    private readonly CosteDeAlbaranes _coste;
    private readonly IAvisosPeticion _avisos;
    private readonly IUnidadDeTrabajoCompras _unidad;
    private readonly IReloj _reloj;

    public ModificarPedidoCompra(IRepositorioPedidos pedidos, CabecerasDePedido cabeceras, LineasDePedido lineas, LineasSolicitadas solicitadas, ConceptosDeCompra conceptos, MonedasDeDocumento monedas, DecidirPedido decidir, ImputacionCentros centros,
        CosteDeAlbaranes coste, IAvisosPeticion avisos, IUnidadDeTrabajoCompras unidad, IReloj reloj)
    {
        _coste = coste;
        _solicitadas = solicitadas;
        _conceptos = conceptos;
        _pedidos = pedidos;
        _cabeceras = cabeceras;
        _lineas = lineas;
        _monedas = monedas;
        _decidir = decidir;
        _centros = centros;
        _avisos = avisos;
        _unidad = unidad;
        _reloj = reloj;
    }

    public async Task<Resultado<PedidoDto>> EjecutarAsync(Guid empresaId, Guid id, ModificarPedidoCompraComando d, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(d);

        // Que nadie lo esté recibiendo ni facturando a la vez.
        await _unidad.BloquearAsync(Turnos.Compras(empresaId), ct).ConfigureAwait(false);
        if (await _pedidos.ObtenerPorIdAsync(id, ct).ConfigureAwait(false) is not { } pedido || pedido.EmpresaId != empresaId)
        {
            return No(DecidirPedido.NoExiste());
        }

        if (pedido.PuedeCambiarse() is { EsFallo: true } cerrado)
        {
            return No(cerrado.Error);
        }

        if (await _centros.ComprobarAsync(empresaId, d.CentroCosteId, pedido.CentroCosteId, ct).ConfigureAwait(false) is { } centroNoValido)
        {
            return No(centroNoValido);
        }

        var fecha = d.Fecha ?? pedido.Fecha;
        var proveedor = await _cabeceras.ProveedorAsync(pedido.ProveedorId, ct).ConfigureAwait(false);
        var cabecera = await _cabeceras.CambiadaAsync(empresaId, d, pedido, ct).ConfigureAwait(false);
        if (cabecera.EsFallo)
        {
            return No(cabecera.Error);
        }

        var moneda = await MonedaAsync(empresaId, pedido, proveedor, d, fecha, ct).ConfigureAwait(false);
        if (moneda.EsFallo)
        {
            return No(moneda.Error);
        }

        var pedidas = d.Lineas is null ? null : await _solicitadas.LigarAsync(empresaId, null, d.Lineas, ct).ConfigureAwait(false);
        if (pedidas is { EsFallo: true })
        {
            return No(pedidas.Error);
        }

        var lineas = pedidas is null ? null : await _lineas.PrepararAsync(empresaId, proveedor, moneda.Valor, fecha, pedidas.Valor, DocumentoDeAntes.De(pedido), ct).ConfigureAwait(false);
        if (lineas is { EsFallo: true })
        {
            return No(lineas.Error);
        }

        // Pedirle algo más es como hacerle otro pedido.
        var antes = pedido.Lineas.ToDictionary(l => l.Id, l => l.Cantidad);
        var pideMas = lineas?.Valor.Lineas.Any(l => l.LineaId is not { } suya || l.Cantidad > antes[suya]) == true;
        if (pideMas && pedido.ProveedorId is not null && await _cabeceras.NoSeLePideAsync(proveedor, fecha, ct).ConfigureAwait(false) is { } noSeLePide)
        {
            return No(noSeLePide);
        }

        var quedan = lineas is null && d.Conceptos is null && moneda.Valor.MismaDivisa(pedido.Moneda) ? null
            : await _conceptos.PonerAsync(empresaId, proveedor, lineas?.Valor.Lineas ?? LineasDePedido.EnOtraMoneda(pedido, moneda.Valor), d.Conceptos, moneda.Valor, DocumentoDeAntes.De(pedido), paraGuardar: true, ct).ConfigureAwait(false);
        if (quedan is { EsFallo: true })
        {
            return No(quedan.Error);
        }

        var (enviado, importe) = (pedido.LoQueVeElProveedor(), pedido.TotalEnEuros);
        if ((Cambiar(pedido, fecha, moneda.Valor, quedan?.Valor) is { EsFallo: true } no ? no : cabecera.Valor.Aplicar(pedido)) is { EsFallo: true } noVale)
        {
            return No(noVale.Error);
        }

        var cambia = !string.Equals(enviado, pedido.LoQueVeElProveedor(), StringComparison.Ordinal);
        var aprobacion = await _decidir.TrasCambiarAsync(pedido, proveedor, d.Confirmar, cambia, importe, ct).ConfigureAwait(false);
        if (aprobacion.EsFallo)
        {
            return No(aprobacion.Error);
        }

        if (cambia)
        {
            pedido.AnotarCambio(_reloj);
        }

        Avisar(_avisos, quedan?.Valor.Avisos ?? []);
        await AvisarSiRepetidoAsync(_pedidos, _avisos, pedido, ct).ConfigureAwait(false);
        await _coste.DePedidoAsync(pedido, ct).ConfigureAwait(false);
        await _unidad.GuardarCambiosAsync(ct).ConfigureAwait(false);
        await _decidir.AplicarAsync(aprobacion.Valor, pedido, ct).ConfigureAwait(false);
        return Resultado.Ok(PedidoDto.Desde(pedido));
    }

    // Sin decir nada de la moneda y sin cambiar de día, la que tiene: aunque hoy no haya cambio para volver a mirarlo.
    private async Task<Resultado<MonedaDocumento>> MonedaAsync(Guid empresaId, PedidoCompra pedido, ProveedorDto? proveedor, ModificarPedidoCompraComando d, DateOnly fecha, CancellationToken ct) =>
        d.Divisa is null && d.Cambio is null && (pedido.Moneda.EsEuro || fecha == pedido.Fecha) ? Resultado.Ok(pedido.Moneda)
            : await _monedas.ResolverAsync(Documento, empresaId, new MonedaPedida(d.Divisa, d.Cambio), proveedor?.Divisa, fecha, (pedido.Moneda, pedido.Fecha), [], ct).ConfigureAwait(false);

    /// <param name="quedan">Sus líneas y sus conceptos adicionales. Null = los que tiene.</param>
    internal static Resultado Cambiar(PedidoCompra pedido, DateOnly fecha, MonedaDocumento moneda, PedidoConConceptos? quedan) =>
        pedido.CambiarFecha(fecha) is { EsFallo: true } otraFecha ? otraFecha
        : pedido.EstablecerMoneda(moneda) is { EsFallo: true } otraMoneda ? otraMoneda
        : quedan is null ? Resultado.Ok()
        : pedido.CambiarLineas(quedan.Lineas) is { EsFallo: true } otrasLineas ? otrasLineas
        : pedido.EstablecerConceptos(quedan.Conceptos);

    internal static void Avisar(IAvisosPeticion avisos, IEnumerable<string> textos)
    {
        foreach (var texto in textos)
        {
            avisos.Avisar(texto);
        }
    }

    /// <summary>Avisa si otro pedido al mismo proveedor lleva su mismo número: casi siempre es que se ha apuntado dos veces.</summary>
    internal static async Task AvisarSiRepetidoAsync(IRepositorioPedidos pedidos, IAvisosPeticion avisos, PedidoCompra pedido, CancellationToken ct)
    {
        if (pedido is { Referencia: { } suya, ProveedorId: { } proveedorId } && await pedidos.OtroConReferenciaAsync(pedido.EmpresaId, proveedorId, suya, pedido.Id, ct).ConfigureAwait(false) is { } otro)
        {
            avisos.Avisar($"El pedido {otro} a {pedido.ProveedorTexto} ya tiene la referencia «{suya}»: comprueba que no esté duplicado.");
        }
    }

    private static Resultado<PedidoDto> No(Error error) => Resultado.Fallo<PedidoDto>(error);
}
