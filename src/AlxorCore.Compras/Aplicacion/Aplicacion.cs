using AlxorCore.Compras.Dominio;
using AlxorCore.Gastos.Aplicacion;
using AlxorCore.Nucleo.Aplicacion;
using AlxorCore.Nucleo.Comun;
using AlxorCore.Nucleo.Resultados;
using AlxorCore.Nucleo.Tiempo;
using AlxorCore.Organizacion.Aplicacion.Puertos;
using AlxorCore.Organizacion.Dominio;
using AlxorCore.Recepcion.Aplicacion;
using AlxorCore.Terceros.Aplicacion;
using AlxorCore.Terceros.Dominio;

namespace AlxorCore.Compras.Aplicacion;

// ---------------------------------------------------------------------------- DTOs
public sealed record LineaSolicitudDto(Guid Id, string Descripcion, decimal Cantidad);

public sealed record SolicitudDto(Guid Id, string Estado, string? ProveedorSugerido, string? Notas,
    DateTimeOffset CreadoEn, IReadOnlyList<LineaSolicitudDto> Lineas)
{
    public static SolicitudDto Desde(SolicitudCompra s) => new(s.Id, s.Estado.ToString(), s.ProveedorSugerido, s.Notas,
        s.CreadoEn, s.Lineas.Select(l => new LineaSolicitudDto(l.Id, l.Descripcion, l.Cantidad)).ToList());
}

// ---------------------------------------------------------------------------- Puertos
public interface IRepositorioSolicitudes
{
    Task<SolicitudCompra?> ObtenerPorIdAsync(Guid id, CancellationToken ct = default);
    void Agregar(SolicitudCompra solicitud);
    Task<IReadOnlyList<SolicitudDto>> ListarAsync(Guid empresaId, CancellationToken ct = default);
    Task<SolicitudDto?> ObtenerDtoAsync(Guid id, CancellationToken ct = default);
}

/// <summary>Un artículo que un proveedor suele suministrar (aprendido del histórico de pedidos). El último precio, con sus descuentos y en euros.</summary>
public sealed record SugerenciaArticuloCompra(Guid ProductoId, string Descripcion, int Veces, decimal UltimoPrecio, DateOnly UltimaFecha, string? Unidad = null);

/// <summary>Un proveedor al que se suele comprar un artículo (aprendido del histórico de pedidos). El último precio, con sus descuentos y en euros.</summary>
public sealed record SugerenciaProveedorCompra(Guid ProveedorId, string ProveedorNombre, int Veces, decimal UltimoPrecio, DateOnly UltimaFecha, string? Unidad = null);

/// <summary>Lo que hay pedido de un artículo para un almacén, en unidades base.</summary>
/// <param name="AlmacenId">Null = el pedido no dice almacén.</param>
/// <param name="PorRecibir">Lo que falta por llegar de pedidos en firme, aunque ya se hayan facturado.</param>
/// <param name="EnBorrador">Lo de pedidos que aún no se han confirmado, o que esperan aprobación.</param>
public sealed record CompraPendiente(Guid ProductoId, Guid? AlmacenId, decimal PorRecibir, decimal EnBorrador);

public interface IRepositorioPedidos
{
    Task<PedidoCompra?> ObtenerPorIdAsync(Guid id, CancellationToken ct = default);

    /// <summary>Pedidos (con seguimiento) que facturó el gasto indicado.</summary>
    Task<IReadOnlyList<PedidoCompra>> ListarPorGastoAsync(Guid gastoId, CancellationToken ct = default);

    void Agregar(PedidoCompra pedido);
    Task<IReadOnlyList<PedidoDto>> ListarAsync(Guid empresaId, CancellationToken ct = default);

    /// <param name="hoy">Para saber cuáles van con retraso.</param>
    Task<ListaPedidosCompra> BuscarAsync(Guid empresaId, FiltroPedidosCompra filtro, DateOnly hoy, CancellationToken ct = default);

    /// <summary>El número de otro pedido al proveedor, sin cancelar, con la misma referencia. Null si no lo hay.</summary>
    Task<string?> OtroConReferenciaAsync(Guid empresaId, Guid proveedorId, string referencia, Guid salvo, CancellationToken ct = default);

    /// <summary>Pedidos abiertos de la empresa (confirmados, en curso o pendientes de aprobación), de un proveedor si se indica.</summary>
    Task<IReadOnlyList<PedidoCompra>> ListarAbiertosAsync(Guid empresaId, Guid? proveedorId, CancellationToken ct = default);

    Task<PedidoDto?> ObtenerDtoAsync(Guid empresaId, Guid id, CancellationToken ct = default);

    /// <summary>El número que le toca al siguiente de la serie. Queda reservado hasta que se guarda, y si no se guarda lo lleva otro.</summary>
    Task<int> SiguienteNumeroAsync(Guid empresaId, NumeracionSerie serie, CancellationToken ct = default);

    /// <summary>Artículos que este proveedor suele suministrar, por frecuencia y recencia (con su último precio).</summary>
    Task<IReadOnlyList<SugerenciaArticuloCompra>> ArticulosFrecuentesDeProveedorAsync(Guid empresaId, Guid proveedorId, int limite, CancellationToken ct = default);

    /// <summary>Proveedores a los que se suele comprar este artículo, por frecuencia y recencia (con su último precio).</summary>
    Task<IReadOnlyList<SugerenciaProveedorCompra>> ProveedoresFrecuentesDeArticuloAsync(Guid empresaId, Guid productoId, int limite, CancellationToken ct = default);

    /// <summary>Con seguimiento: los pedidos de la empresa a los que pertenecen esas líneas.</summary>
    Task<IReadOnlyList<PedidoCompra>> DeLineasAsync(Guid empresaId, IReadOnlyCollection<Guid> lineaIds, CancellationToken ct = default);

    /// <summary>Con seguimiento: los pedidos de la empresa a los que pertenecen esas líneas o esos conceptos adicionales.</summary>
    Task<IReadOnlyList<PedidoCompra>> DeLineasYConceptosAsync(Guid empresaId, IReadOnlyCollection<Guid> lineaIds, IReadOnlyCollection<Guid> conceptoIds, CancellationToken ct = default);

    /// <summary>Los pedidos de un proveedor con algo por recibir, el más antiguo primero. También los facturados antes de llegar la mercancía.</summary>
    Task<IReadOnlyList<PedidoCompra>> PorRecibirAsync(Guid empresaId, Guid proveedorId, CancellationToken ct = default);

    /// <summary>El número de cada uno de esos pedidos.</summary>
    Task<IReadOnlyDictionary<Guid, string>> NumerosAsync(Guid empresaId, IReadOnlyCollection<Guid> ids, CancellationToken ct = default);

    /// <summary>Lo pedido de cada artículo que aún no ha llegado, por almacén de entrega.</summary>
    Task<IReadOnlyList<CompraPendiente>> PendienteRecibirAsync(Guid empresaId, CancellationToken ct = default);
}

public interface IUnidadDeTrabajoCompras : IUnidadDeTrabajo;

/// <summary>Cómo se llevan los lotes de un artículo que se va a recibir.</summary>
/// <param name="Trazabilidad">Ninguna, Lote o Serie.</param>
/// <param name="VidaUtilDias">Días que dura: con ellos sale la caducidad que no se indique.</param>
/// <param name="DiasMinimosVida">Días que le tienen que quedar para poder servirlo después.</param>
/// <param name="Unidad">La unidad en que se lleva su stock.</param>
public sealed record ReglasRecepcion(string Trazabilidad, int? VidaUtilDias, int? DiasMinimosVida, string? Unidad);

/// <summary>Una línea que se recibe y tiene que entrar en el almacén, con los lotes que se han indicado.</summary>
/// <param name="Cantidad">En la unidad del pedido, que contiene <paramref name="FactorUnidad"/> unidades del stock.</param>
/// <param name="AlmacenId">En el que entra. Null = el de por defecto, si el artículo lleva control de stock.</param>
public sealed record EntradaCompra(Guid ProductoId, decimal Cantidad, decimal FactorUnidad, IReadOnlyList<LoteRecibidoComando> Lotes, Guid? AlmacenId)
{
    /// <summary>Los que ya tenía, en unidades del stock, si no se dicen otros.</summary>
    public IReadOnlyList<LoteAlbaran> DeAntes { get; init; } = [];
}

/// <summary>Lo que entra en el almacén con una línea de un albarán.</summary>
/// <param name="Cantidad">En la unidad de la línea, que contiene <paramref name="FactorUnidad"/> unidades del stock.</param>
/// <param name="AlmacenId">Null = el de por defecto, si el artículo lleva control de stock.</param>
/// <param name="Lotes">Los que devolvió <see cref="IEntradaInventarioCompras.PrepararAsync"/>.</param>
/// <param name="Coste">Lo que cuesta cada unidad de la línea, en euros. Null = aún no se sabe: entra con lo que vale el artículo.</param>
/// <param name="Origen">De quién viene, para la ficha del lote.</param>
public sealed record EntradaDeAlbaran(Guid ProductoId, decimal Cantidad, decimal FactorUnidad, Guid? AlmacenId, Guid? ProveedorId, string Referencia, DateOnly Fecha, IReadOnlyList<LoteAlbaran> Lotes, decimal? Coste, string? Origen);

/// <summary>
/// Puerto para la entrada automática en el almacén al recibir un albarán. Lo implementa la
/// infraestructura sobre el módulo Inventario (resuelve la ubicación por defecto por proveedor+almacén
/// o solo almacén). Mantiene el proyecto de aplicación de Compras sin dependencia del módulo Inventario.
/// </summary>
public interface IEntradaInventarioCompras
{
    /// <summary>
    /// Registra la entrada de lo recibido en una línea. Sin almacén entra en el de por defecto, pero solo si el artículo lleva control de stock.
    /// </summary>
    /// <returns>Si ha entrado algo.</returns>
    Task<Resultado<bool>> RegistrarEntradaAsync(Guid empresaId, Guid albaranId, EntradaDeAlbaran entrada, CancellationToken ct = default);

    /// <summary>Deja lo que entró con un albarán como dice ahora. Falla, sin tocar nada, si hay que quitar mercancía que ya no está donde entró.</summary>
    /// <returns>Los artículos cuya existencia o cuyo coste han cambiado.</returns>
    Task<Resultado<IReadOnlyCollection<Guid>>> RehacerAsync(Guid empresaId, Guid albaranId, IReadOnlyList<EntradaDeAlbaran> ahora, CancellationToken ct = default);

    /// <summary>Corrige lo que cuesta lo que entró con un albarán, sin mover la mercancía: ya se sabe lo que ha facturado cada uno.</summary>
    Task CorregirCostesAsync(Guid empresaId, Guid albaranId, IReadOnlyList<EntradaDeAlbaran> ahora, CancellationToken ct = default);

    /// <summary>Saca del almacén lo que entró con un albarán que se anula. Falla, sin tocar nada, si ya no está donde entró.</summary>
    Task<Resultado<IReadOnlyCollection<Guid>>> AnularAsync(Guid empresaId, Guid albaranId, CancellationToken ct = default);

    /// <summary>
    /// Comprueba que lo recibido podrá entrar (lote de los artículos que lo llevan, un número de serie por unidad, cantidades
    /// que cuadran) antes de guardar el albarán, y devuelve los lotes de cada línea con su cantidad en unidades del stock y su
    /// caducidad, en el mismo orden.
    /// </summary>
    /// <param name="albaranId">El que se corrige: sus números de serie ya están en el almacén. Null si es nuevo.</param>
    Task<Resultado<IReadOnlyList<IReadOnlyList<LoteAlbaran>>>> PrepararAsync(Guid empresaId, DateOnly fecha, IReadOnlyList<EntradaCompra> lineas, Guid? albaranId = null, CancellationToken ct = default);

    /// <summary>El nombre del almacén, si se puede pedir para él: existe, está de alta y no es de tránsito. Si está bloqueado, sí: ya se desbloqueará.</summary>
    Task<Resultado<string>> AlmacenParaPedirAsync(Guid almacenId, CancellationToken ct = default);

    /// <summary>Cómo se llevan los lotes de esos artículos.</summary>
    Task<IReadOnlyDictionary<Guid, ReglasRecepcion>> ReglasAsync(IReadOnlyCollection<Guid> productoIds, CancellationToken ct = default);
}

// ---------------------------------------------------------------------------- Comandos
public sealed record LineaSolicitudComando(string Descripcion, decimal Cantidad);
public sealed record CrearSolicitudComando(IReadOnlyList<LineaSolicitudComando> Lineas, string? ProveedorSugerido = null, string? Notas = null);

/// <summary>Un lote de lo recibido en una línea, o un número de serie.</summary>
/// <param name="Cantidad">En la unidad del pedido. Null con un solo lote (toda la línea) y con números de serie (una unidad cada uno).</param>
/// <param name="Caducidad">Null = la que salga de la vida útil del artículo.</param>
/// <param name="LoteProveedor">El código que le da el proveedor, si aquí se usa otro.</param>
public sealed record LoteRecibidoComando(string Codigo, decimal? Cantidad = null, DateOnly? Caducidad = null, DateOnly? FechaFabricacion = null, string? LoteProveedor = null);

/// <param name="Lote">El lote, si toda la línea es de uno.</param>
/// <param name="Lotes">Los lotes, si hay más de uno, o los números de serie.</param>
public sealed record RecepcionLineaComando(Guid LineaPedidoId, decimal Cantidad, string? Lote = null, DateOnly? Caducidad = null, DateOnly? FechaFabricacion = null,
    IReadOnlyList<LoteRecibidoComando>? Lotes = null)
{
    /// <summary>En el que entra. Null = el de la recepción, el de la línea del pedido o el del pedido.</summary>
    public Guid? AlmacenId { get; init; }

    /// <summary>Los lotes que trae la línea, vengan como vengan.</summary>
    internal IReadOnlyList<LoteRecibidoComando> LotesIndicados => Lotes is { Count: > 0 } ? Lotes
        : string.IsNullOrWhiteSpace(Lote) ? [] : [new LoteRecibidoComando(Lote, null, Caducidad, FechaFabricacion)];
}

/// <summary>
/// Recepción de mercancía contra un pedido. Las líneas con artículo del catálogo generan una entrada
/// automática de inventario en el almacén indicado o, si no se indica, en el de su línea o el del pedido (ubicación
/// por defecto por proveedor+almacén o solo almacén). Sin almacén en ninguno, entran en el
/// almacén por defecto de la empresa los artículos con control de stock.
/// </summary>
/// <param name="ActualizarPrecios">
/// Si los precios del pedido que no son los del proveedor pasan a serlo. Null = lo que tenga puesto la empresa en sus ajustes.
/// </param>
public sealed record RecibirMercanciaComando(IReadOnlyList<RecepcionLineaComando> Lineas, DateOnly? Fecha = null,
    string? Referencia = null, Guid? AlmacenId = null, string? AlmacenNombre = null,
    string? Incoterm = null, Guid? TransportistaId = null, string? TransportistaNombre = null, PortesCompra Portes = PortesCompra.NoAplica,
    string? Matricula = null, string? Conductor = null, DateOnly? FechaSalida = null, DateOnly? FechaLlegada = null,
    Guid? CentroCosteId = null, string? Observaciones = null, bool? ActualizarPrecios = null)
{
    /// <summary>El prefijo de la serie con la que se numera. Null = la del proveedor, la del centro o la general de la empresa.</summary>
    public string? Serie { get; init; }
}

/// <summary>
/// Datos de la factura del proveedor que factura el pedido: su nº (va al gasto, al libro de recibidas
/// y al SII) y su fecha de expedición (hoy si no se indica). Sin <paramref name="CodigoIva"/>, cada línea
/// lleva el suyo (véase <see cref="IvaDePedido"/>); sin <paramref name="PorcentajeIrpf"/>, el del proveedor.
/// </summary>
public sealed record FacturarPedidoComando(
    string? CodigoIva = null, decimal? PorcentajeIrpf = null, string? NumeroFacturaProveedor = null, DateOnly? FechaFactura = null)
{
    /// <summary>Los conceptos adicionales de importe fijo que esta factura no trae. Null = trae todos los que falten.</summary>
    public IReadOnlyList<Guid>? SinConceptos { get; init; }

    /// <summary>La de registro, que dice el periodo en el que se deduce el IVA. Null = la de la factura.</summary>
    public DateOnly? FechaRegistro { get; init; }
}

// ---------------------------------------------------------------------------- Solicitudes
public sealed class CrearSolicitud
{
    private readonly IRepositorioSolicitudes _repo;
    private readonly IUnidadDeTrabajoCompras _unidad;
    private readonly IReloj _reloj;

    public CrearSolicitud(IRepositorioSolicitudes repo, IUnidadDeTrabajoCompras unidad, IReloj reloj)
    {
        _repo = repo; _unidad = unidad; _reloj = reloj;
    }

    public async Task<Resultado<SolicitudDto>> EjecutarAsync(Guid empresaId, CrearSolicitudComando comando, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(comando);
        var lineas = (comando.Lineas ?? Array.Empty<LineaSolicitudComando>()).Select(l => (l.Descripcion, l.Cantidad)).ToList();
        var solicitud = SolicitudCompra.Crear(empresaId, comando.ProveedorSugerido, comando.Notas, lineas, _reloj);
        if (solicitud.EsFallo)
        {
            return Resultado.Fallo<SolicitudDto>(solicitud.Error);
        }

        _repo.Agregar(solicitud.Valor);
        await _unidad.GuardarCambiosAsync(ct).ConfigureAwait(false);
        return Resultado.Ok(SolicitudDto.Desde(solicitud.Valor));
    }
}

public sealed class DecidirSolicitud
{
    private readonly IRepositorioSolicitudes _repo;
    private readonly IUnidadDeTrabajoCompras _unidad;

    public DecidirSolicitud(IRepositorioSolicitudes repo, IUnidadDeTrabajoCompras unidad) { _repo = repo; _unidad = unidad; }

    public async Task<Resultado<SolicitudDto>> AprobarAsync(Guid id, CancellationToken ct = default)
        => await CambiarAsync(id, s => s.Aprobar(), ct).ConfigureAwait(false);

    public async Task<Resultado<SolicitudDto>> RechazarAsync(Guid id, string? motivo, CancellationToken ct = default)
        => await CambiarAsync(id, s => s.Rechazar(motivo), ct).ConfigureAwait(false);

    private async Task<Resultado<SolicitudDto>> CambiarAsync(Guid id, Func<SolicitudCompra, Resultado> accion, CancellationToken ct)
    {
        var solicitud = await _repo.ObtenerPorIdAsync(id, ct).ConfigureAwait(false);
        if (solicitud is null)
        {
            return Resultado.Fallo<SolicitudDto>(Error.NoEncontrado("solicitud.no_encontrada", "No se encontró la solicitud."));
        }

        var r = accion(solicitud);
        if (r.EsFallo)
        {
            return Resultado.Fallo<SolicitudDto>(r.Error);
        }

        await _unidad.GuardarCambiosAsync(ct).ConfigureAwait(false);
        return Resultado.Ok(SolicitudDto.Desde(solicitud));
    }
}

public sealed class ListarSolicitudes
{
    private readonly IRepositorioSolicitudes _repo;
    public ListarSolicitudes(IRepositorioSolicitudes repo) => _repo = repo;
    public Task<IReadOnlyList<SolicitudDto>> EjecutarAsync(Guid empresaId, CancellationToken ct = default) => _repo.ListarAsync(empresaId, ct);
}

// ---------------------------------------------------------------------------- Recepción (albarán)
/// <summary>Una línea de un pedido pendiente de recibir, con lo que hay que saber de los lotes de su artículo.</summary>
/// <param name="UnidadStock">Unidad en que se lleva el stock: los números de serie van por estas unidades, no por las del pedido.</param>
public sealed record LineaPorRecibirDto(Guid LineaPedidoId, Guid? ProductoId, string Descripcion, string? Unidad, decimal FactorUnidad, decimal Pendiente,
    string Trazabilidad, int? VidaUtilDias, int? DiasMinimosVida, string? UnidadStock)
{
    /// <summary>En el que ha de entrar: el de la línea o el del pedido.</summary>
    public Guid? AlmacenId { get; init; }

    public string? AlmacenNombre { get; init; }

    public string? ReferenciaProveedor { get; init; }

    public DateOnly? FechaPrevista { get; init; }

    public decimal Pedida { get; init; }

    public decimal Recibida { get; init; }

    /// <summary>En la moneda del pedido y antes de los descuentos.</summary>
    public decimal PrecioUnitario { get; init; }

    public decimal Descuento { get; init; }

    public decimal Descuento2 { get; init; }

    public string? CodigoIva { get; init; }
}

/// <summary>Lo que falta por recibir de un pedido, con las reglas de lote de cada artículo: lo que necesita la pantalla de recepción.</summary>
public sealed class ConsultarPorRecibir
{
    private const string SinTrazabilidad = "Ninguna";
    private readonly IRepositorioPedidos _pedidos;
    private readonly IEntradaInventarioCompras? _inventario;

    public ConsultarPorRecibir(IRepositorioPedidos pedidos, IEntradaInventarioCompras? inventario = null)
    {
        _pedidos = pedidos; _inventario = inventario;
    }

    public async Task<Resultado<IReadOnlyList<LineaPorRecibirDto>>> EjecutarAsync(Guid empresaId, Guid pedidoId, CancellationToken ct = default)
    {
        var pedido = await _pedidos.ObtenerPorIdAsync(pedidoId, ct).ConfigureAwait(false);
        if (pedido is null || pedido.EmpresaId != empresaId)
        {
            return Resultado.Fallo<IReadOnlyList<LineaPorRecibirDto>>(Error.NoEncontrado("pedido.no_encontrado", "No se encontró el pedido."));
        }

        return Resultado.Ok((await LineasAsync([pedido], ct).ConfigureAwait(false))[0]);
    }

    /// <summary>Lo que falta por recibir de cada pedido.</summary>
    internal async Task<IReadOnlyList<IReadOnlyList<LineaPorRecibirDto>>> LineasAsync(IReadOnlyList<PedidoCompra> pedidos, CancellationToken ct)
    {
        var ids = pedidos.SelectMany(p => p.Lineas).Where(l => l.PendienteRecibir > 0m).Select(l => l.ProductoId).OfType<Guid>().Distinct().ToList();
        var reglas = _inventario is null || ids.Count == 0 ? new Dictionary<Guid, ReglasRecepcion>() : await _inventario.ReglasAsync(ids, ct).ConfigureAwait(false);
        return pedidos.Select(pedido => (IReadOnlyList<LineaPorRecibirDto>)pedido.Lineas.Where(l => l.PendienteRecibir > 0m).Select(l =>
        {
            var suyas = l.ProductoId is { } id ? reglas.GetValueOrDefault(id) : null;
            return new LineaPorRecibirDto(l.Id, l.ProductoId, l.Descripcion, l.Unidad, l.FactorUnidad, l.PendienteRecibir,
                suyas?.Trazabilidad ?? SinTrazabilidad, suyas?.VidaUtilDias, suyas?.DiasMinimosVida, suyas?.Unidad)
            {
                AlmacenId = pedido.AlmacenDe(l),
                AlmacenNombre = l.AlmacenId is null ? pedido.AlmacenNombre : l.AlmacenNombre,
                ReferenciaProveedor = l.ReferenciaProveedor,
                FechaPrevista = pedido.FechaPrevistaDe(l),
                Pedida = l.CantidadEnPie,
                Recibida = l.CantidadRecibida,
                PrecioUnitario = l.PrecioUnitario,
                Descuento = l.Descuento,
                Descuento2 = l.Descuento2,
                CodigoIva = l.CodigoIva,
            };
        }).ToList()).ToList();
    }
}

public sealed class ListarAlbaranesPedido
{
    private readonly IRepositorioAlbaranes _repo;
    public ListarAlbaranesPedido(IRepositorioAlbaranes repo) => _repo = repo;
    public Task<IReadOnlyList<AlbaranDto>> EjecutarAsync(Guid empresaId, Guid pedidoId, CancellationToken ct = default) => _repo.ListarPorPedidoAsync(empresaId, pedidoId, ct);
}

// ---------------------------------------------------------------------------- Facturación del pedido
/// <summary>
/// Factura un pedido de compra: registra la factura del proveedor por <b>lo recibido y aún no facturado</b> —o todo, si no se recibió nada— y lo anota en el pedido y
/// en sus albaranes. Un pedido puede facturarse en varias veces, a medida que llega la mercancía.
/// </summary>
public sealed class FacturarPedido
{
    private readonly IRepositorioPedidos _pedidos;
    private readonly IRepositorioAlbaranes _albaranes;
    private readonly RegistrarGasto _facturas;
    private readonly IvaDePedido _iva;
    private readonly CosteDeAlbaranes _coste;
    private readonly IUnidadDeTrabajoCompras _unidad;
    private readonly IReloj _reloj;

    public FacturarPedido(IRepositorioPedidos pedidos, IRepositorioAlbaranes albaranes, RegistrarGasto facturas, IvaDePedido iva, CosteDeAlbaranes coste, IUnidadDeTrabajoCompras unidad, IReloj reloj)
    {
        _coste = coste;
        _albaranes = albaranes;
        _pedidos = pedidos; _facturas = facturas; _iva = iva; _unidad = unidad; _reloj = reloj;
    }

    public async Task<Resultado<PedidoDto>> EjecutarAsync(Guid empresaId, Guid pedidoId, FacturarPedidoComando comando, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(comando);

        // Antes de leer el pedido: lo mismo no se puede facturar dos veces a la vez.
        await _unidad.BloquearAsync(Turnos.Compras(empresaId), ct).ConfigureAwait(false);
        var pedido = await _pedidos.ObtenerPorIdAsync(pedidoId, ct).ConfigureAwait(false);
        if (pedido is null || pedido.EmpresaId != empresaId)
        {
            return Resultado.Fallo<PedidoDto>(Error.NoEncontrado("pedido.no_encontrado", "No se encontró el pedido."));
        }

        // Qué se factura: lo recibido y aún no facturado o, si no se recibió nada, todo lo pendiente.
        var preparada = pedido.PrepararFactura();
        if (preparada.EsFallo)
        {
            return Resultado.Fallo<PedidoDto>(preparada.Error);
        }

        if (pedido.NoPuedenQuedarFuera(comando.SinConceptos) is { } noVale)
        {
            return Resultado.Fallo<PedidoDto>(noVale);
        }

        // Lo recibido se factura al precio de su albarán, los más antiguos primero.
        var albaranes = await _albaranes.DePedidosAsync(empresaId, [pedidoId], ct).ConfigureAwait(false);
        var lineas = FacturacionDeAlbaranes.Repartir(preparada.Valor, albaranes);
        if (lineas.EsFallo)
        {
            return Resultado.Fallo<PedidoDto>(lineas.Error);
        }

        var conceptos = pedido.ConceptosAFacturar(lineas.Valor, comando.SinConceptos);
        var reparto = await _iva.RepartirAsync(empresaId, pedido, lineas.Valor, conceptos, comando.CodigoIva, ct: ct).ConfigureAwait(false);
        if (reparto.EsFallo)
        {
            return Resultado.Fallo<PedidoDto>(reparto.Error);
        }

        // En el orden del pedido, y detrás los conceptos adicionales que van aparte.
        var ivaDe = reparto.Valor.SelectMany(g => g.Lineas.Select(l => (l.Linea.Id, g.CodigoIva))).Concat(reparto.Valor.SelectMany(g => g.Conceptos.Select(c => (c.Concepto.Id, g.CodigoIva)))).ToDictionary(x => x.Item1, x => x.CodigoIva);
        var fecha = comando.FechaFactura ?? _reloj.Hoy;
        var factura = await _facturas.EjecutarAsync(empresaId, new RegistrarGastoComando($"Compra a {pedido.ProveedorTexto}", 0m, pedido.ProveedorId, pedido.ProveedorTexto, PorcentajeIrpf: comando.PorcentajeIrpf,
            Fecha: comando.FechaRegistro ?? fecha, CentroCosteId: pedido.CentroCosteId, NumeroFacturaProveedor: comando.NumeroFacturaProveedor)
        {
            FechaFactura = fecha, FormaPagoHabitual = pedido.FormaPagoId,
            Lineas = [.. lineas.Valor.SelectMany(l => LineasDeFactura.De(pedido, l, ivaDe[l.Linea.Id], albaranes)), .. conceptos.Select(c => LineasDeFactura.De(pedido, c, ivaDe[c.Concepto.Id]))],
        }, Guid.Empty, [pedido], ct).ConfigureAwait(false);
        if (factura.EsFallo)
        {
            return Resultado.Fallo<PedidoDto>(factura.Error);
        }

        var anotada = pedido.Facturar(factura.Valor.Id, lineas.Valor, conceptos);
        if (!anotada.EsFallo)
        {
            anotada = FacturacionDeAlbaranes.Facturar(factura.Valor.Id, lineas.Valor, albaranes);
        }

        if (anotada.EsFallo)
        {
            return Resultado.Fallo<PedidoDto>(anotada.Error);
        }

        // La factura ya está registrada: el pedido tiene que saberlo aunque quien lo pidió haya dejado de esperar.
        await _coste.AjustarAsync(empresaId, factura.Valor, albaranes, CancellationToken.None).ConfigureAwait(false);
        await _unidad.GuardarCambiosAsync(CancellationToken.None).ConfigureAwait(false);
        return Resultado.Ok(PedidoDto.Desde(pedido));
    }
}

/// <summary>
/// Caso de uso: sugiere los artículos que un proveedor suele suministrar, aprendidos del histórico de
/// pedidos. Pensado para proponer líneas al dar de alta un pedido o albarán a ese proveedor, en vez de
/// obligar a teclearlo todo.
/// </summary>
public sealed class SugerirArticulosDeProveedor
{
    private readonly IRepositorioPedidos _pedidos;

    public SugerirArticulosDeProveedor(IRepositorioPedidos pedidos) => _pedidos = pedidos;

    public Task<IReadOnlyList<SugerenciaArticuloCompra>> EjecutarAsync(Guid empresaId, Guid proveedorId, int limite, CancellationToken ct = default) =>
        _pedidos.ArticulosFrecuentesDeProveedorAsync(empresaId, proveedorId, Math.Clamp(limite, 1, 50), ct);
}

/// <summary>
/// Caso de uso: sugiere los proveedores a los que se suele comprar un artículo, aprendidos del histórico
/// de pedidos. Pensado para proponer el proveedor habitual (y su último precio) al añadir un artículo.
/// </summary>
public sealed class SugerirProveedoresDeArticulo
{
    private readonly IRepositorioPedidos _pedidos;

    public SugerirProveedoresDeArticulo(IRepositorioPedidos pedidos) => _pedidos = pedidos;

    public Task<IReadOnlyList<SugerenciaProveedorCompra>> EjecutarAsync(Guid empresaId, Guid productoId, int limite, CancellationToken ct = default) =>
        _pedidos.ProveedoresFrecuentesDeArticuloAsync(empresaId, productoId, Math.Clamp(limite, 1, 50), ct);
}
