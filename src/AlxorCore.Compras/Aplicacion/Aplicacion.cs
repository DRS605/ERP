using AlxorCore.Compras.Dominio;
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

/// <param name="PrecioUnitario">Antes de los descuentos.</param>
public sealed record LineaPedidoDto(Guid Id, Guid? ProductoId, string Descripcion, decimal Cantidad, decimal PrecioUnitario,
    decimal Importe, decimal CantidadRecibida, decimal CantidadFacturada, decimal PendienteRecibir, string? Unidad = null, decimal FactorUnidad = 1m,
    decimal Descuento = 0m, decimal Descuento2 = 0m, string? ReferenciaProveedor = null);

public sealed record PedidoDto(Guid Id, string Estado, int Ejercicio, int Numero, string NumeroCompleto, Guid? ProveedorId, string ProveedorTexto, DateOnly Fecha,
    Guid? SolicitudOrigenId, decimal Total, bool RecibidoCompleto,
    Guid? AlmacenId, string? AlmacenNombre, string? Incoterm, Guid? TransportistaId, string? TransportistaNombre, PortesCompra Portes,
    Guid? CentroCosteId, string? Observaciones, IReadOnlyList<LineaPedidoDto> Lineas,
    IReadOnlyList<Guid> GastoIds, bool HayQueFacturar)
{
    public static PedidoDto Desde(PedidoCompra p) => new(p.Id, p.Estado.ToString(), p.Ejercicio, p.Numero, p.NumeroCompleto, p.ProveedorId, p.ProveedorTexto,
        p.Fecha, p.SolicitudOrigenId, p.Total, p.RecibidoCompleto,
        p.AlmacenId, p.AlmacenNombre, p.Incoterm, p.TransportistaId, p.TransportistaNombre, p.Portes,
        p.CentroCosteId, p.Observaciones,
        p.Lineas.Select(l => new LineaPedidoDto(l.Id, l.ProductoId, l.Descripcion, l.Cantidad, l.PrecioUnitario, l.Importe,
            l.CantidadRecibida, l.CantidadFacturada, l.PendienteRecibir, l.Unidad, l.FactorUnidad, l.Descuento, l.Descuento2, l.ReferenciaProveedor)).ToList(),
        p.GastoIds,
        (p.Estado is EstadoPedido.Confirmado or EstadoPedido.Recibido) && p.PendienteDeFacturar().Count > 0);
}

/// <param name="Lotes">Con qué lotes o números de serie entró, con su cantidad en la unidad del stock.</param>
public sealed record LineaAlbaranDto(Guid LineaPedidoId, Guid? ProductoId, string Descripcion, decimal Cantidad, IReadOnlyList<LoteAlbaran> Lotes);

/// <param name="Avisos">Al recibirlo: lo que no ha podido entrar en el almacén, y por qué.</param>
public sealed record AlbaranDto(Guid Id, Guid PedidoId, int Numero, string NumeroCompleto, DateOnly Fecha, string? Referencia,
    Guid? AlmacenId, string? AlmacenNombre, string? Incoterm, Guid? TransportistaId, string? TransportistaNombre, PortesCompra Portes,
    string? Matricula, string? Conductor, DateOnly? FechaSalida, DateOnly? FechaLlegada,
    Guid? CentroCosteId, string? Observaciones, IReadOnlyList<LineaAlbaranDto> Lineas, IReadOnlyList<string>? Avisos = null)
{
    public static AlbaranDto Desde(AlbaranCompra a) => new(a.Id, a.PedidoId, a.Numero, a.NumeroCompleto, a.Fecha, a.Referencia,
        a.AlmacenId, a.AlmacenNombre, a.Incoterm, a.TransportistaId, a.TransportistaNombre, a.Portes,
        a.Matricula, a.Conductor, a.FechaSalida, a.FechaLlegada,
        a.CentroCosteId, a.Observaciones,
        a.Lineas.Select(l => new LineaAlbaranDto(l.LineaPedidoId, l.ProductoId, l.Descripcion, l.Cantidad, l.Lotes)).ToList());
}

// ---------------------------------------------------------------------------- Puertos
public interface IRepositorioSolicitudes
{
    Task<SolicitudCompra?> ObtenerPorIdAsync(Guid id, CancellationToken ct = default);
    void Agregar(SolicitudCompra solicitud);
    Task<IReadOnlyList<SolicitudDto>> ListarAsync(Guid empresaId, CancellationToken ct = default);
    Task<SolicitudDto?> ObtenerDtoAsync(Guid id, CancellationToken ct = default);
}

/// <summary>Un artículo que un proveedor suele suministrar (aprendido del histórico de pedidos). El último precio, con sus descuentos.</summary>
public sealed record SugerenciaArticuloCompra(Guid ProductoId, string Descripcion, int Veces, decimal UltimoPrecio, DateOnly UltimaFecha, string? Unidad = null);

/// <summary>Un proveedor al que se suele comprar un artículo (aprendido del histórico de pedidos). El último precio, con sus descuentos.</summary>
public sealed record SugerenciaProveedorCompra(Guid ProveedorId, string ProveedorNombre, int Veces, decimal UltimoPrecio, DateOnly UltimaFecha, string? Unidad = null);

/// <summary>Lo que hay pedido de un artículo para un almacén, en unidades base.</summary>
/// <param name="AlmacenId">Null = el pedido no dice almacén.</param>
/// <param name="PorRecibir">Lo que falta por llegar de pedidos confirmados o en curso.</param>
/// <param name="EnBorrador">Lo de pedidos que aún no se han confirmado, o que esperan aprobación.</param>
public sealed record CompraPendiente(Guid ProductoId, Guid? AlmacenId, decimal PorRecibir, decimal EnBorrador);

public interface IRepositorioPedidos
{
    Task<PedidoCompra?> ObtenerPorIdAsync(Guid id, CancellationToken ct = default);

    /// <summary>Pedidos (con seguimiento) que facturó el gasto indicado.</summary>
    Task<IReadOnlyList<PedidoCompra>> ListarPorGastoAsync(Guid gastoId, CancellationToken ct = default);

    void Agregar(PedidoCompra pedido);
    Task<IReadOnlyList<PedidoDto>> ListarAsync(Guid empresaId, CancellationToken ct = default);

    /// <summary>Pedidos abiertos de la empresa (confirmados, en curso o pendientes de aprobación), de un proveedor si se indica.</summary>
    Task<IReadOnlyList<PedidoCompra>> ListarAbiertosAsync(Guid empresaId, Guid? proveedorId, CancellationToken ct = default);

    Task<PedidoDto?> ObtenerDtoAsync(Guid id, CancellationToken ct = default);
    /// <summary>El número que le toca al siguiente de la serie. Queda reservado hasta que se guarda, y si no se guarda lo lleva otro.</summary>
    Task<int> SiguienteNumeroAsync(Guid empresaId, NumeracionSerie serie, CancellationToken ct = default);

    /// <summary>Artículos que este proveedor suele suministrar, por frecuencia y recencia (con su último precio).</summary>
    Task<IReadOnlyList<SugerenciaArticuloCompra>> ArticulosFrecuentesDeProveedorAsync(Guid empresaId, Guid proveedorId, int limite, CancellationToken ct = default);

    /// <summary>Proveedores a los que se suele comprar este artículo, por frecuencia y recencia (con su último precio).</summary>
    Task<IReadOnlyList<SugerenciaProveedorCompra>> ProveedoresFrecuentesDeArticuloAsync(Guid empresaId, Guid productoId, int limite, CancellationToken ct = default);

    /// <summary>Lo pedido de cada artículo que aún no ha llegado, por almacén de entrega.</summary>
    Task<IReadOnlyList<CompraPendiente>> PendienteRecibirAsync(Guid empresaId, CancellationToken ct = default);
}

public interface IRepositorioAlbaranes
{
    void Agregar(AlbaranCompra albaran);
    Task<IReadOnlyList<AlbaranDto>> ListarPorPedidoAsync(Guid empresaId, Guid pedidoId, CancellationToken ct = default);
    /// <summary>El número que le toca al siguiente de la serie. Queda reservado hasta que se guarda, y si no se guarda lo lleva otro.</summary>
    Task<int> SiguienteNumeroAsync(Guid empresaId, NumeracionSerie serie, CancellationToken ct = default);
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
public sealed record EntradaCompra(Guid ProductoId, decimal Cantidad, decimal FactorUnidad, IReadOnlyList<LoteRecibidoComando> Lotes);

/// <summary>
/// Puerto para la entrada automática en el almacén al recibir un albarán. Lo implementa la
/// infraestructura sobre el módulo Inventario (resuelve la ubicación por defecto por proveedor+almacén
/// o solo almacén). Mantiene el proyecto de aplicación de Compras sin dependencia del módulo Inventario.
/// </summary>
public interface IEntradaInventarioCompras
{
    /// <summary>
    /// Registra la entrada de lo recibido. Sin <paramref name="almacenId"/> (ni en la recepción ni en el
    /// pedido) entra en el almacén por defecto, pero solo si el artículo lleva control de stock. Devuelve
    /// si ha entrado algo. La <paramref name="cantidad"/> y el coste van en la unidad del pedido, que contiene
    /// <paramref name="factorUnidad"/> unidades base; el stock se lleva siempre en unidades base.
    /// </summary>
    /// <param name="lotes">Los que devolvió <see cref="PrepararAsync"/>.</param>
    /// <param name="origen">De quién viene, para la ficha del lote.</param>
    /// <param name="albaranId">El albarán con el que entra, para llegar a él desde el movimiento.</param>
    Task<Resultado<bool>> RegistrarEntradaAsync(Guid empresaId, Guid productoId, Guid? almacenId, Guid? proveedorId,
        decimal cantidad, decimal factorUnidad, string? referencia, DateOnly fecha, IReadOnlyList<LoteAlbaran> lotes, decimal costeUnitarioCompra, string? origen,
        Guid albaranId, CancellationToken ct = default);

    /// <summary>
    /// Comprueba que lo recibido podrá entrar (lote de los artículos que lo llevan, un número de serie por unidad, cantidades
    /// que cuadran) antes de guardar el albarán, y devuelve los lotes de cada línea con su cantidad en unidades del stock y su
    /// caducidad, en el mismo orden.
    /// </summary>
    Task<Resultado<IReadOnlyList<IReadOnlyList<LoteAlbaran>>>> PrepararAsync(Guid empresaId, Guid? almacenId, DateOnly fecha, IReadOnlyList<EntradaCompra> lineas, CancellationToken ct = default);

    /// <summary>Nombre de un almacén, o null si no existe.</summary>
    Task<string?> NombreAlmacenAsync(Guid almacenId, CancellationToken ct = default);

    /// <summary>El nombre del almacén, si se puede pedir para él: existe, está de alta y no es de tránsito. Si está bloqueado, sí: ya se desbloqueará.</summary>
    Task<Resultado<string>> AlmacenParaPedirAsync(Guid almacenId, CancellationToken ct = default);

    /// <summary>Cómo se llevan los lotes de esos artículos.</summary>
    Task<IReadOnlyDictionary<Guid, ReglasRecepcion>> ReglasAsync(IReadOnlyCollection<Guid> productoIds, CancellationToken ct = default);
}

// ---------------------------------------------------------------------------- Comandos
public sealed record LineaSolicitudComando(string Descripcion, decimal Cantidad);
public sealed record CrearSolicitudComando(IReadOnlyList<LineaSolicitudComando> Lineas, string? ProveedorSugerido = null, string? Notas = null);

/// <summary>
/// Línea de un pedido de compra. La cantidad y el precio van en la <paramref name="Unidad"/> (una de las del artículo); sin
/// indicarla, en la que usa el proveedor para ese artículo o, si no tiene condiciones, en la unidad de compra de su ficha.
/// </summary>
/// <param name="PrecioUnitario">Antes de los descuentos. Null = el del proveedor para esa cantidad ese día, con sus descuentos, o el de la ficha.</param>
/// <param name="Descuento">En %. Null = ninguno, salvo que el precio sea el propuesto.</param>
/// <param name="ReferenciaProveedor">Null = la que tiene el artículo con ese proveedor; vacía, ninguna.</param>
public sealed record LineaPedidoComando(string Descripcion, decimal Cantidad, decimal? PrecioUnitario = null, Guid? ProductoId = null, string? Unidad = null,
    decimal? Descuento = null, decimal? Descuento2 = null, string? ReferenciaProveedor = null);
public sealed record CrearPedidoComando(string? ProveedorTexto, IReadOnlyList<LineaPedidoComando> Lineas,
    Guid? ProveedorId = null, DateOnly? Fecha = null, Guid? SolicitudOrigenId = null,
    Guid? AlmacenId = null, string? AlmacenNombre = null,
    string? Incoterm = null, Guid? TransportistaId = null, string? TransportistaNombre = null, PortesCompra Portes = PortesCompra.NoAplica,
    Guid? CentroCosteId = null, string? Observaciones = null)
{
    /// <summary>El prefijo de la serie con la que se numera. Null = la del proveedor, la del centro o la general de la empresa.</summary>
    public string? Serie { get; init; }
}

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
    /// <summary>Los lotes que trae la línea, vengan como vengan.</summary>
    internal IReadOnlyList<LoteRecibidoComando> LotesIndicados => Lotes is { Count: > 0 } ? Lotes
        : string.IsNullOrWhiteSpace(Lote) ? [] : [new LoteRecibidoComando(Lote, null, Caducidad, FechaFabricacion)];
}

/// <summary>
/// Recepción de mercancía contra un pedido. Las líneas con artículo del catálogo generan una entrada
/// automática de inventario en el almacén indicado o, si no se indica, en el del pedido (ubicación por
/// defecto por proveedor+almacén o solo almacén). Sin almacén en ninguno de los dos, entran en el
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
    string? CodigoIva = null, decimal? PorcentajeIrpf = null, string? NumeroFacturaProveedor = null, DateOnly? FechaFactura = null);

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

// ---------------------------------------------------------------------------- Pedidos
public sealed class CrearPedido
{
    private readonly IRepositorioPedidos _pedidos;
    private readonly IRepositorioSolicitudes _solicitudes;
    private readonly IConsultaProveedores _proveedores;
    private readonly ControlBloqueosTercero _bloqueos;
    private readonly IResolverSerie _resolverSerie;
    private readonly IUnidadDeTrabajoCompras _unidad;
    private readonly IReloj _reloj;

    private readonly IRepositorioTransportistas? _transportistas;
    private readonly AlxorCore.Catalogo.Aplicacion.IConsultaProductos? _productos;
    private readonly AlxorCore.Catalogo.Aplicacion.MaestroUnidades? _unidades;
    private readonly AlxorCore.Nucleo.Multiempresa.IContextoEmpresa? _contexto;
    private readonly AlxorCore.Nucleo.Aplicacion.ImputacionCentros? _centros;
    private readonly AlxorCore.Catalogo.Aplicacion.PreciosDeCompra? _precios;
    private readonly IEntradaInventarioCompras? _inventario;

    public CrearPedido(IRepositorioPedidos pedidos, IRepositorioSolicitudes solicitudes, IConsultaProveedores proveedores, ControlBloqueosTercero bloqueos, IResolverSerie resolverSerie, IUnidadDeTrabajoCompras unidad, IReloj reloj,
        IRepositorioTransportistas? transportistas = null, AlxorCore.Catalogo.Aplicacion.IConsultaProductos? productos = null,
        AlxorCore.Catalogo.Aplicacion.MaestroUnidades? unidades = null, AlxorCore.Nucleo.Multiempresa.IContextoEmpresa? contexto = null,
        AlxorCore.Nucleo.Aplicacion.ImputacionCentros? centros = null, AlxorCore.Catalogo.Aplicacion.PreciosDeCompra? precios = null, IEntradaInventarioCompras? inventario = null)
    {
        _inventario = inventario;
        _precios = precios;
        _centros = centros;
        _pedidos = pedidos; _solicitudes = solicitudes; _proveedores = proveedores; _bloqueos = bloqueos; _resolverSerie = resolverSerie; _unidad = unidad; _reloj = reloj;
        _transportistas = transportistas;
        _productos = productos;
        _unidades = unidades;
        _contexto = contexto;
    }

    public async Task<Resultado<PedidoDto>> EjecutarAsync(Guid empresaId, CrearPedidoComando comando, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(comando);
        // En un pedido de compra solo los artículos que se compran y no están de baja.
        if (_productos is not null
            && await AlxorCore.Catalogo.Aplicacion.ArticuloEnDocumento.ComprobarCompraAsync(_productos, (comando.Lineas ?? []).Select(l => l.ProductoId), ct).ConfigureAwait(false) is { } articulo)
        {
            return Resultado.Fallo<PedidoDto>(articulo);
        }

        if (_centros is not null && await _centros.ComprobarAsync(empresaId, comando.CentroCosteId, ct: ct).ConfigureAwait(false) is { } centroNoValido)
        {
            return Resultado.Fallo<PedidoDto>(centroNoValido);
        }

        var almacen = comando.AlmacenId is { } destino && _inventario is not null ? await _inventario.AlmacenParaPedirAsync(destino, ct).ConfigureAwait(false) : null;
        if (almacen is { EsFallo: true })
        {
            return Resultado.Fallo<PedidoDto>(almacen.Error);
        }

        var proveedorTexto = comando.ProveedorTexto;
        ProveedorDto? ficha = null;
        if (comando.ProveedorId is { } provId)
        {
            var proveedor = await _proveedores.ObtenerAsync(provId, ct).ConfigureAwait(false);
            if (proveedor is null)
            {
                return Resultado.Fallo<PedidoDto>(Error.Validacion("pedido.proveedor_desconocido", "El proveedor indicado no existe."));
            }

            if (!proveedor.Activo)
            {
                return Resultado.Fallo<PedidoDto>(TerceroDeBaja.Proveedor(proveedor.Nombre));
            }

            ficha = proveedor;
            proveedorTexto = proveedor.Nombre;

            // Proveedor bloqueado para pedidos de compra (o para compras) en la empresa activa: no se le pide.
            if (await _bloqueos.ProveedorAsync(proveedor, ProcesoBloqueado.PedidosCompra, comando.Fecha, ct).ConfigureAwait(false) is { } bloqueo)
            {
                return Resultado.Fallo<PedidoDto>(bloqueo);
            }
        }

        SolicitudCompra? solicitud = null;
        if (comando.SolicitudOrigenId is { } solId)
        {
            solicitud = await _solicitudes.ObtenerPorIdAsync(solId, ct).ConfigureAwait(false);
            if (solicitud is null)
            {
                return Resultado.Fallo<PedidoDto>(Error.NoEncontrado("solicitud.no_encontrada", "No se encontró la solicitud de origen."));
            }
        }

        var fecha = comando.Fecha ?? _reloj.Hoy;
        var serie = await _resolverSerie.ParaAsync(empresaId, TipoDocumento.PedidoCompra, fecha.Year, comando.Serie, comando.ProveedorId, comando.CentroCosteId, ct).ConfigureAwait(false);
        if (serie.EsFallo)
        {
            return Resultado.Fallo<PedidoDto>(serie.Error);
        }

        var lineas = new List<DatosLineaPedidoCompra>();
        foreach (var l in comando.Lineas ?? [])
        {
            var linea = await LineaAsync(empresaId, comando.ProveedorId, l, fecha, ct).ConfigureAwait(false);
            if (linea.EsFallo)
            {
                return Resultado.Fallo<PedidoDto>(linea.Error);
            }

            lineas.Add(linea.Valor);
        }

        var numero = await _pedidos.SiguienteNumeroAsync(empresaId, serie.Valor, ct).ConfigureAwait(false);
        var pedido = PedidoCompra.Crear(empresaId, comando.ProveedorId, proveedorTexto, fecha, numero, comando.SolicitudOrigenId, lineas, _reloj, serie.Valor.PrefijoONulo);
        if (pedido.EsFallo)
        {
            return Resultado.Fallo<PedidoDto>(pedido.Error);
        }

        // Cabecera de gestión y logística del pedido (dimensiones informativas; el albarán la hereda). Lo que
        // el comando deja sin indicar (null, o portes «sin indicar») lo pone la ficha del proveedor: Incoterm,
        // portes, transportista habitual y observaciones para sus pedidos. Una cadena vacía deja el pedido sin ello.
        var (transportistaId, transportistaNombre, transportistaDeBaja) = await TransportistaAsync(comando, ficha, ct).ConfigureAwait(false);
        if (transportistaDeBaja is not null)
        {
            return Resultado.Fallo<PedidoDto>(Error.Validacion("pedido.transportista_de_baja",
                $"El transportista «{transportistaDeBaja}» está de baja: selecciona otro o deja el pedido sin transportista."));
        }

        var portes = comando.Portes == PortesCompra.NoAplica && ficha is not null ? (PortesCompra)(int)ficha.Portes : comando.Portes;
        pedido.Valor.EstablecerAlmacen(comando.AlmacenId, almacen?.Valor ?? comando.AlmacenNombre);
        pedido.Valor.EstablecerExpedicion(comando.Incoterm ?? ficha?.Incoterm, transportistaId, transportistaNombre, portes);
        pedido.Valor.EstablecerCentroCoste(comando.CentroCosteId);
        pedido.Valor.EstablecerObservaciones(comando.Observaciones ?? ficha?.ObservacionesDocumentos);

        if (solicitud is not null)
        {
            var conv = solicitud.MarcarConvertida();
            if (conv.EsFallo)
            {
                return Resultado.Fallo<PedidoDto>(conv.Error);
            }
        }

        _pedidos.Agregar(pedido.Valor);
        await _unidad.GuardarCambiosAsync(ct).ConfigureAwait(false);
        return Resultado.Ok(PedidoDto.Desde(pedido.Valor));
    }

    // Completa la línea con lo que deja sin decir: la unidad, el precio y la referencia del proveedor. Una línea sin
    // artículo se queda como se escriba.
    private async Task<Resultado<DatosLineaPedidoCompra>> LineaAsync(Guid empresaId, Guid? proveedorId, LineaPedidoComando l, DateOnly fecha, CancellationToken ct)
    {
        var producto = l.ProductoId is { } id && _productos is not null ? await _productos.ObtenerAsync(id, ct).ConfigureAwait(false) : null;
        if (producto is null)
        {
            return Resultado.Ok(new DatosLineaPedidoCompra(l.ProductoId, l.Descripcion, l.Cantidad, l.PrecioUnitario ?? 0m, l.Unidad, 1m, l.Descuento ?? 0m, l.Descuento2 ?? 0m,
                l.ReferenciaProveedor));
        }

        var unidad = await UnidadesDePedido.ResolverAsync(_unidades, _contexto?.GrupoId, producto, l.Unidad, ct).ConfigureAwait(false);
        if (unidad.EsFallo)
        {
            return Resultado.Fallo<DatosLineaPedidoCompra>(unidad.Error);
        }

        var propuesta = _precios is null ? null : await _precios.ProponerAsync(empresaId, producto, proveedorId, unidad.Valor, l.Cantidad, fecha, ct).ConfigureAwait(false);
        var enUnidad = propuesta?.Unidad ?? unidad.Valor ?? producto.UnidadCompra ?? producto.Unidad;
        var propuesto = l.PrecioUnitario is null ? propuesta : null;
        return Resultado.Ok(new DatosLineaPedidoCompra(l.ProductoId, l.Descripcion, l.Cantidad, l.PrecioUnitario ?? propuesta?.Precio ?? 0m, enUnidad, producto.FactorDe(enUnidad),
            l.Descuento ?? propuesto?.Descuento ?? 0m, l.Descuento2 ?? propuesto?.Descuento2 ?? 0m, l.ReferenciaProveedor ?? propuesta?.Referencia));
    }

    // El transportista del comando (por id o solo por nombre) o, si no indica ninguno, el habitual del proveedor,
    // con su nombre del maestro cuando no viene. El habitual que ya no existe en el maestro, o que está de baja,
    // se descarta; uno indicado que está de baja se devuelve como DeBaja (con su nombre) para rechazar el pedido.
    private async Task<(Guid? Id, string? Nombre, string? DeBaja)> TransportistaAsync(CrearPedidoComando comando, ProveedorDto? ficha, CancellationToken ct)
    {
        var id = comando.TransportistaId is { } t && t != Guid.Empty ? t : (Guid?)null;
        var nombre = string.IsNullOrWhiteSpace(comando.TransportistaNombre) ? null : comando.TransportistaNombre;
        var habitual = false;
        if (id is null && nombre is null && ficha?.TransportistaHabitualId is { } delProveedor)
        {
            id = delProveedor;
            habitual = true;
        }

        if (id is { } tr && _transportistas is not null)
        {
            var transportista = await _transportistas.ObtenerPorIdAsync(tr, ct).ConfigureAwait(false);
            if (transportista is { Activo: false })
            {
                return habitual ? (null, null, null) : (null, null, transportista.Nombre);
            }

            if (nombre is null)
            {
                if (transportista is not null)
                {
                    return (tr, transportista.Nombre, null);
                }

                return habitual ? (null, null, null) : (tr, null, null);
            }
        }

        return (id, nombre, null);
    }
}

public sealed class DecidirPedido
{
    private readonly IRepositorioPedidos _repo;
    private readonly IUnidadDeTrabajoCompras _unidad;
    private readonly IFlujoAprobaciones _aprobaciones;

    /// <summary>Código de tipo de documento usado en las reglas de aprobación de pedidos de compra.</summary>
    public const string TipoDocumentoAprobacion = "Pedido";

    public DecidirPedido(IRepositorioPedidos repo, IUnidadDeTrabajoCompras unidad, IFlujoAprobaciones aprobaciones)
    {
        _repo = repo; _unidad = unidad; _aprobaciones = aprobaciones;
    }

    /// <summary>Confirma un pedido sin control de aprobación (flujos internos; p. ej. aprovisionamiento).</summary>
    public Task<Resultado<PedidoDto>> ConfirmarAsync(Guid id, CancellationToken ct = default) => CambiarAsync(id, p => p.Confirmar(), ct);

    /// <summary>
    /// Confirma un pedido. Si lo confirma un usuario (<paramref name="solicitanteUsuarioId"/> no vacío) y
    /// el importe supera el umbral de aprobación configurado, el pedido queda <b>pendiente de aprobación</b>
    /// (no se confirma ni avanza) y se abre una solicitud; en otro caso se confirma normalmente.
    /// </summary>
    public async Task<Resultado<PedidoDto>> ConfirmarAsync(Guid empresaId, Guid id, Guid solicitanteUsuarioId, CancellationToken ct = default)
    {
        var pedido = await _repo.ObtenerPorIdAsync(id, ct).ConfigureAwait(false);
        if (pedido is null)
        {
            return Resultado.Fallo<PedidoDto>(Error.NoEncontrado("pedido.no_encontrado", "No se encontró el pedido."));
        }

        if (solicitanteUsuarioId != Guid.Empty && pedido.Estado == EstadoPedido.Borrador
            && await _aprobaciones.RequiereAprobacionAsync(empresaId, TipoDocumentoAprobacion, pedido.Total, ct).ConfigureAwait(false))
        {
            var pend = pedido.MarcarPendienteAprobacion();
            if (pend.EsFallo)
            {
                return Resultado.Fallo<PedidoDto>(pend.Error);
            }

            await _unidad.GuardarCambiosAsync(ct).ConfigureAwait(false);
            await _aprobaciones.AbrirSolicitudAsync(empresaId, TipoDocumentoAprobacion, pedido.Id,
                $"Pedido {pedido.NumeroCompleto} · {pedido.ProveedorTexto}", pedido.Total, solicitanteUsuarioId, ct).ConfigureAwait(false);
            return Resultado.Ok(PedidoDto.Desde(pedido));
        }

        var r = pedido.Confirmar();
        if (r.EsFallo)
        {
            return Resultado.Fallo<PedidoDto>(r.Error);
        }

        await _unidad.GuardarCambiosAsync(ct).ConfigureAwait(false);
        return Resultado.Ok(PedidoDto.Desde(pedido));
    }

    public Task<Resultado<PedidoDto>> CancelarAsync(Guid id, CancellationToken ct = default) => CambiarAsync(id, p => p.Cancelar(), ct);

    private async Task<Resultado<PedidoDto>> CambiarAsync(Guid id, Func<PedidoCompra, Resultado> accion, CancellationToken ct)
    {
        var pedido = await _repo.ObtenerPorIdAsync(id, ct).ConfigureAwait(false);
        if (pedido is null)
        {
            return Resultado.Fallo<PedidoDto>(Error.NoEncontrado("pedido.no_encontrado", "No se encontró el pedido."));
        }

        var r = accion(pedido);
        if (r.EsFallo)
        {
            return Resultado.Fallo<PedidoDto>(r.Error);
        }

        await _unidad.GuardarCambiosAsync(ct).ConfigureAwait(false);
        return Resultado.Ok(PedidoDto.Desde(pedido));
    }
}

/// <summary>
/// Aplica al pedido de compra la resolución de su solicitud de aprobación: al aprobar pasa a
/// confirmado (sigue el curso normal: recibir, facturar); al rechazar queda cancelado. Es idempotente:
/// si el pedido ya no está pendiente, no hace nada. Lo invoca el módulo Aprobaciones a través del
/// puerto <see cref="IAplicadorResolucionAprobacion"/>.
/// </summary>
public sealed class AplicadorResolucionPedidos : IAplicadorResolucionAprobacion
{
    private readonly IRepositorioPedidos _repo;
    private readonly IUnidadDeTrabajoCompras _unidad;

    public AplicadorResolucionPedidos(IRepositorioPedidos repo, IUnidadDeTrabajoCompras unidad)
    {
        _repo = repo; _unidad = unidad;
    }

    public async Task AplicarAsync(Guid empresaId, string tipoDocumento, Guid documentoId, bool aprobada, CancellationToken ct = default)
    {
        if (!string.Equals(tipoDocumento, DecidirPedido.TipoDocumentoAprobacion, StringComparison.OrdinalIgnoreCase) || documentoId == Guid.Empty)
        {
            return;
        }

        var pedido = await _repo.ObtenerPorIdAsync(documentoId, ct).ConfigureAwait(false);
        if (pedido is null || pedido.Estado != EstadoPedido.PendienteAprobacion)
        {
            return;
        }

        var r = aprobada ? pedido.Aprobar() : pedido.RechazarAprobacion();
        if (r.EsFallo)
        {
            return;
        }

        await _unidad.GuardarCambiosAsync(ct).ConfigureAwait(false);
    }
}

public sealed class ListarPedidos
{
    private readonly IRepositorioPedidos _repo;
    public ListarPedidos(IRepositorioPedidos repo) => _repo = repo;
    public Task<IReadOnlyList<PedidoDto>> EjecutarAsync(Guid empresaId, CancellationToken ct = default) => _repo.ListarAsync(empresaId, ct);
}

public sealed class ObtenerPedido
{
    private readonly IRepositorioPedidos _repo;
    public ObtenerPedido(IRepositorioPedidos repo) => _repo = repo;
    public Task<PedidoDto?> EjecutarAsync(Guid id, CancellationToken ct = default) => _repo.ObtenerDtoAsync(id, ct);
}

// ---------------------------------------------------------------------------- Recepción (albarán)
public sealed class RecibirMercancia
{
    private readonly IRepositorioPedidos _pedidos;
    private readonly IRepositorioAlbaranes _albaranes;
    private readonly IResolverSerie _resolverSerie;
    private readonly IUnidadDeTrabajoCompras _unidad;
    private readonly EncolarSalidaCompras _encolarSalida;
    private readonly DespacharSalidaCompras _despacharSalida;
    private readonly IReloj _reloj;
    private readonly IEntradaInventarioCompras? _inventario;
    private readonly IAsignacionVentas? _asignacionVentas;
    private readonly ControlBloqueosTercero _bloqueos;
    private readonly ICondicionesTerceros? _condiciones;
    private readonly IRepositorioTransportistas? _transportistas;
    private readonly IConsultaProveedores _proveedores;

    private readonly IControlBloqueoDocumentos _control;
    private readonly AlxorCore.Nucleo.Aplicacion.ImputacionCentros? _centros;
    private readonly PreciosAlRecibirPedido? _precios;
    private readonly AlxorCore.Catalogo.Aplicacion.IConsultaProductos? _productos;

    public RecibirMercancia(IRepositorioPedidos pedidos, IRepositorioAlbaranes albaranes, IResolverSerie resolverSerie, IUnidadDeTrabajoCompras unidad,
        EncolarSalidaCompras encolarSalida, DespacharSalidaCompras despacharSalida, ControlBloqueosTercero bloqueos, IConsultaProveedores proveedores,
        IControlBloqueoDocumentos control, IReloj reloj, IEntradaInventarioCompras? inventario = null, IAsignacionVentas? asignacionVentas = null, ICondicionesTerceros? condiciones = null,
        IRepositorioTransportistas? transportistas = null, AlxorCore.Nucleo.Aplicacion.ImputacionCentros? centros = null, PreciosAlRecibirPedido? precios = null,
        AlxorCore.Catalogo.Aplicacion.IConsultaProductos? productos = null)
    {
        _control = control;
        _precios = precios;
        _productos = productos;
        _centros = centros;
        _transportistas = transportistas;
        _proveedores = proveedores;
        _bloqueos = bloqueos;
        _condiciones = condiciones;
        _pedidos = pedidos; _albaranes = albaranes; _resolverSerie = resolverSerie; _unidad = unidad;
        _encolarSalida = encolarSalida; _despacharSalida = despacharSalida;
        _reloj = reloj; _inventario = inventario; _asignacionVentas = asignacionVentas;
    }

    public async Task<Resultado<AlbaranDto>> EjecutarAsync(Guid empresaId, Guid pedidoId, RecibirMercanciaComando comando, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(comando);

        // Antes de leer el pedido: lo mismo no se puede recibir dos veces a la vez.
        await _unidad.BloquearAsync(Turnos.Compras(empresaId), ct).ConfigureAwait(false);
        var pedido = await _pedidos.ObtenerPorIdAsync(pedidoId, ct).ConfigureAwait(false);
        if (pedido is null)
        {
            return Resultado.Fallo<AlbaranDto>(Error.NoEncontrado("pedido.no_encontrado", "No se encontró el pedido."));
        }

        var recepciones = (comando.Lineas ?? Array.Empty<RecepcionLineaComando>()).Select(l => (l.LineaPedidoId, l.Cantidad)).ToList();
        if (recepciones.Count == 0)
        {
            return Resultado.Fallo<AlbaranDto>(Error.Validacion("albaran.sin_lineas", "Indica las cantidades recibidas."));
        }

        var fecha = comando.Fecha ?? _reloj.Hoy;
        if (await _control.NoAdmiteAsync(empresaId, TipoDocumento.AlbaranCompra, fecha, "albaran", ct).ConfigureAwait(false) is { } cerrado)
        {
            return Resultado.Fallo<AlbaranDto>(cerrado);
        }

        // Proveedor bloqueado para recepciones (o para compras): no se le admite mercancía.
        if (pedido.ProveedorId is { } proveedorId
            && await _bloqueos.ProveedorAsync(proveedorId, ProcesoBloqueado.RecepcionesCompra, comando.Fecha, ct).ConfigureAwait(false) is { } bloqueo)
        {
            return Resultado.Fallo<AlbaranDto>(bloqueo);
        }

        // Otro transportista que el del pedido no puede estar de baja (el del pedido sigue trayéndolo).
        if (comando.TransportistaId is { } trRecepcion && trRecepcion != pedido.TransportistaId && _transportistas is not null
            && await _transportistas.ObtenerPorIdAsync(trRecepcion, ct).ConfigureAwait(false) is { Activo: false } deBaja)
        {
            return Resultado.Fallo<AlbaranDto>(Error.Validacion("albaran.transportista_de_baja",
                $"El transportista «{deBaja.Nombre}» está de baja: selecciona otro o deja el del pedido."));
        }

        if (_centros is not null && await _centros.ComprobarAsync(empresaId, comando.CentroCosteId, pedido.CentroCosteId, ct).ConfigureAwait(false) is { } centroNoValido)
        {
            return Resultado.Fallo<AlbaranDto>(centroNoValido);
        }

        var registro = pedido.RegistrarRecepcion(recepciones);
        if (registro.EsFallo)
        {
            return Resultado.Fallo<AlbaranDto>(registro.Error);
        }

        var serie = await _resolverSerie.ParaAsync(empresaId, TipoDocumento.AlbaranCompra, fecha.Year, comando.Serie, pedido.ProveedorId, comando.CentroCosteId ?? pedido.CentroCosteId, ct).ConfigureAwait(false);
        if (serie.EsFallo)
        {
            return Resultado.Fallo<AlbaranDto>(serie.Error);
        }

        // Los lotes se comprueban ANTES de guardar nada: un albarán guardado cuya mercancía no puede entrar en el almacén
        // dejaría el pedido recibido y el stock sin subir.
        var almacenId = comando.AlmacenId ?? pedido.AlmacenId;
        var lineas = comando.Lineas!.Select(r => (Pedido: pedido.Lineas.Single(l => l.Id == r.LineaPedidoId), Recibida: r)).ToList();
        var lotes = await PrepararLotesAsync(empresaId, almacenId, fecha, lineas, ct).ConfigureAwait(false);
        if (lotes.EsFallo)
        {
            return Resultado.Fallo<AlbaranDto>(lotes.Error);
        }

        var plasticos = await PlasticosAsync(lineas.ConvertAll(l => l.Pedido), ct).ConfigureAwait(false);
        var lineasAlbaran = lineas.Select((l, i) => new LineaRecibida(l.Pedido.Id, l.Pedido.ProductoId, l.Pedido.Descripcion, l.Recibida.Cantidad, lotes.Valor[i],
            Plastico(l.Pedido, l.Recibida.Cantidad, plasticos))).ToList();

        var numero = await _albaranes.SiguienteNumeroAsync(empresaId, serie.Valor, ct).ConfigureAwait(false);
        var albaran = AlbaranCompra.Crear(empresaId, pedidoId, numero, fecha, comando.Referencia, lineasAlbaran, _reloj, serie.Valor.PrefijoONulo);
        if (albaran.EsFallo)
        {
            return Resultado.Fallo<AlbaranDto>(albaran.Error);
        }

        // Cabecera de gestión y logística del albarán (dimensiones informativas; no alteran importes ni stock).
        // El albarán HEREDA del pedido cada campo que la recepción no indique expresamente, almacén incluido:
        // la mercancía entra en el almacén del albarán.
        var almacenNombre = almacenId is { } suAlmacen && _inventario is not null ? await _inventario.NombreAlmacenAsync(suAlmacen, ct).ConfigureAwait(false) : null;
        albaran.Valor.EstablecerAlmacen(almacenId, almacenNombre ?? comando.AlmacenNombre ?? (almacenId == pedido.AlmacenId ? pedido.AlmacenNombre : null));
        albaran.Valor.EstablecerExpedicion(comando.Incoterm ?? pedido.Incoterm, comando.TransportistaId ?? pedido.TransportistaId,
            comando.TransportistaNombre ?? pedido.TransportistaNombre, comando.Portes == PortesCompra.NoAplica ? pedido.Portes : comando.Portes);
        albaran.Valor.EstablecerTransporte(comando.Matricula, comando.Conductor, comando.FechaSalida, comando.FechaLlegada);
        albaran.Valor.EstablecerCentroCoste(comando.CentroCosteId ?? pedido.CentroCosteId);
        albaran.Valor.EstablecerObservaciones(comando.Observaciones ?? pedido.Observaciones);

        _albaranes.Agregar(albaran.Valor);

        // Contabilización del albarán de compra (devengo anticipado). Se encola SIEMPRE en la misma
        // transacción; Contabilidad decide si lo contabiliza según el ajuste de la empresa
        // (ContabilizarAlbaranes). La base se valora con los precios del pedido de lo recibido.
        // Cada línea se redondea como lo hará la factura, para que esta regularice el mismo importe.
        var lineasContables = recepciones
            .Select(r => (Linea: pedido.Lineas.Single(l => l.Id == r.LineaPedidoId), r.Cantidad))
            .Select(x => new LineaContabilizable(x.Linea.ProductoId, x.Linea.ImporteDe(x.Cantidad)))
            .ToList();
        var baseAlbaran = lineasContables.Sum(l => l.Base);
        if (baseAlbaran > 0m)
        {
            // Con el tipo del proveedor y la cuenta de gasto de sus condiciones en la empresa (las mismas que usará su factura).
            var cuentaGasto = pedido.ProveedorId is { } provId && _condiciones is not null
                ? (await _condiciones.ProveedorAsync(empresaId, provId, ct).ConfigureAwait(false))?.CuentaGasto
                : null;
            var tipoProveedor = pedido.ProveedorId is { } fichaId ? (await _proveedores.ObtenerAsync(fichaId, ct).ConfigureAwait(false))?.Tipo : null;
            _encolarSalida.Contabilizacion(empresaId, new DocumentoContabilizable(
                SentidoContable.Compra, OrigenesContabilizacion.AlbaranCompra, albaran.Valor.Id, albaran.Valor.NumeroCompleto,
                pedido.ProveedorId, pedido.ProveedorTexto, fecha, baseAlbaran, Impuesto.IvaGeneral.Codigo, 0m, 0m, 0m, baseAlbaran, TipoTercero: tipoProveedor,
                CuentaResultado: cuentaGasto, Lineas: RepartoContable.Agrupar(lineasContables)));
        }

        await _unidad.GuardarCambiosAsync(ct).ConfigureAwait(false);
        await _despacharSalida.EjecutarAsync(ct: ct).ConfigureAwait(false);

        // Entrada automática en inventario de las líneas con artículo del catálogo, en el almacén del
        // albarán (el de la recepción o, si no lo indica, el del pedido). Sin almacén, lo que lleva control
        // de stock entra en el almacén por defecto: una recepción nunca deja el stock sin actualizar.
        var avisos = new List<string>();
        if (_inventario is not null)
        {
            var referencia = IConsultaRecepciones.Referencia(albaran.Valor.NumeroCompleto);
            var origen = string.Join(" · ", new[] { pedido.ProveedorTexto, $"albarán {albaran.Valor.NumeroCompleto}", albaran.Valor.Referencia is { Length: > 0 } suyo ? $"su albarán {suyo}" : null }.Where(t => !string.IsNullOrWhiteSpace(t)));
            var recibidos = new HashSet<Guid>();
            foreach (var ((lp, recibida), suyos) in lineas.Zip(lotes.Valor))
            {
                if (lp.ProductoId is not { } productoId)
                {
                    continue;
                }

                var entrada = await _inventario.RegistrarEntradaAsync(empresaId, productoId, albaran.Valor.AlmacenId, pedido.ProveedorId,
                    recibida.Cantidad, lp.FactorUnidad, referencia, fecha, suyos, lp.PrecioNeto, origen, albaran.Valor.Id, ct).ConfigureAwait(false);
                if (entrada.EsFallo)
                {
                    avisos.Add($"«{lp.Descripcion}» no ha entrado en el almacén: {entrada.Error.Mensaje}");
                }
                else if (entrada.Valor)
                {
                    recibidos.Add(productoId);
                }
            }

            // El stock recién entrado se asigna (reserva) a los pedidos de venta que lo esperaban.
            if (recibidos.Count > 0 && _asignacionVentas is not null)
            {
                await _asignacionVentas.AsignarEntradaAsync(empresaId, recibidos, ct).ConfigureAwait(false);
            }
        }

        // La última compra de cada artículo a este proveedor y, si se compró a otro precio, el nuevo.
        if (_precios is not null)
        {
            await _precios.RegistrarAsync(empresaId, pedido, albaran.Valor, comando.ActualizarPrecios, ct).ConfigureAwait(false);
        }

        return Resultado.Ok(AlbaranDto.Desde(albaran.Valor) with { Avisos = avisos.Count > 0 ? avisos : null });
    }

    private async Task<IReadOnlyDictionary<Guid, AlxorCore.Catalogo.Aplicacion.PlasticoDeArticulo>> PlasticosAsync(IReadOnlyList<LineaPedido> lineas, CancellationToken ct)
    {
        var ids = lineas.Where(l => l.ProductoId is not null).Select(l => l.ProductoId!.Value).Distinct().ToList();
        return _productos is null ? new Dictionary<Guid, AlxorCore.Catalogo.Aplicacion.PlasticoDeArticulo>() : await _productos.PlasticosAsync(ids, ct).ConfigureAwait(false);
    }

    /// <summary>El plástico de lo recibido de esa línea: la ficha lo dice por unidad de stock y el pedido puede ir en cajas o palés.</summary>
    private static PlasticoRecibido? Plastico(LineaPedido linea, decimal cantidad, IReadOnlyDictionary<Guid, AlxorCore.Catalogo.Aplicacion.PlasticoDeArticulo> plasticos)
    {
        if (linea.ProductoId is not { } id || !plasticos.TryGetValue(id, out var articulo))
        {
            return null;
        }

        var unidades = cantidad * linea.FactorUnidad;
        var p = articulo.Plastico;
        return new PlasticoRecibido(articulo.Nombre, p.Clave, Math.Round(unidades * p.Kg, 6, MidpointRounding.AwayFromZero),
            Math.Round(unidades * p.KgNoReciclado, 6, MidpointRounding.AwayFromZero), p.Regimen);
    }

    /// <summary>Los lotes de cada línea, comprobados. Las líneas sin artículo no entran en el almacén.</summary>
    private async Task<Resultado<IReadOnlyList<IReadOnlyList<LoteAlbaran>>>> PrepararLotesAsync(Guid empresaId, Guid? almacenId, DateOnly fecha,
        List<(LineaPedido Pedido, RecepcionLineaComando Recibida)> lineas, CancellationToken ct)
    {
        var resultado = new IReadOnlyList<LoteAlbaran>[lineas.Count];
        Array.Fill(resultado, []);
        if (_inventario is null)
        {
            return Resultado.Ok<IReadOnlyList<IReadOnlyList<LoteAlbaran>>>(resultado);
        }

        var conArticulo = lineas.Select((l, i) => (l.Pedido, l.Recibida, Indice: i)).Where(l => l.Pedido.ProductoId is not null).ToList();
        var preparadas = await _inventario.PrepararAsync(empresaId, almacenId, fecha,
            conArticulo.ConvertAll(l => new EntradaCompra(l.Pedido.ProductoId!.Value, l.Recibida.Cantidad, l.Pedido.FactorUnidad, l.Recibida.LotesIndicados)), ct).ConfigureAwait(false);
        if (preparadas.EsFallo)
        {
            return preparadas;
        }

        foreach (var (linea, suyos) in conArticulo.Zip(preparadas.Valor))
        {
            resultado[linea.Indice] = suyos;
        }

        return Resultado.Ok<IReadOnlyList<IReadOnlyList<LoteAlbaran>>>(resultado);
    }
}

/// <summary>Una línea de un pedido pendiente de recibir, con lo que hay que saber de los lotes de su artículo.</summary>
/// <param name="UnidadStock">Unidad en que se lleva el stock: los números de serie van por estas unidades, no por las del pedido.</param>
public sealed record LineaPorRecibirDto(Guid LineaPedidoId, Guid? ProductoId, string Descripcion, string? Unidad, decimal FactorUnidad, decimal Pendiente,
    string Trazabilidad, int? VidaUtilDias, int? DiasMinimosVida, string? UnidadStock);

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

        var pendientes = pedido.Lineas.Where(l => l.PendienteRecibir > 0m).ToList();
        var ids = pendientes.Where(l => l.ProductoId is not null).Select(l => l.ProductoId!.Value).Distinct().ToList();
        var reglas = _inventario is null || ids.Count == 0 ? new Dictionary<Guid, ReglasRecepcion>() : await _inventario.ReglasAsync(ids, ct).ConfigureAwait(false);
        return Resultado.Ok<IReadOnlyList<LineaPorRecibirDto>>(pendientes.ConvertAll(l =>
        {
            var suyas = l.ProductoId is { } id ? reglas.GetValueOrDefault(id) : null;
            return new LineaPorRecibirDto(l.Id, l.ProductoId, l.Descripcion, l.Unidad, l.FactorUnidad, l.PendienteRecibir,
                suyas?.Trazabilidad ?? SinTrazabilidad, suyas?.VidaUtilDias, suyas?.DiasMinimosVida, suyas?.Unidad);
        }));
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
/// Factura un pedido de compra: contabiliza la factura del proveedor a través del puerto
/// <see cref="IContabilizador"/> (crea el gasto con IVA soportado y, en modo Completo, el asiento) por
/// <b>lo recibido y aún no facturado</b> —o todo, si no se recibió nada— y lo anota en el pedido. Un
/// pedido puede facturarse en varias veces, a medida que llega la mercancía. Un gasto lleva un solo tipo de
/// IVA: si la factura trae varios, se registra un gasto por tipo, todos con el nº de la misma factura (el
/// libro de recibidas y el SII los reúnen).
/// </summary>
public sealed class FacturarPedido
{
    private readonly IRepositorioPedidos _pedidos;
    private readonly IContabilizador _contabilizador;
    private readonly IvaDePedido _iva;
    private readonly IUnidadDeTrabajoCompras _unidad;
    private readonly IReloj _reloj;

    public FacturarPedido(IRepositorioPedidos pedidos, IContabilizador contabilizador, IvaDePedido iva, IUnidadDeTrabajoCompras unidad, IReloj reloj)
    {
        _pedidos = pedidos; _contabilizador = contabilizador; _iva = iva; _unidad = unidad; _reloj = reloj;
    }

    public async Task<Resultado<PedidoDto>> EjecutarAsync(Guid empresaId, Guid pedidoId, FacturarPedidoComando comando, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(comando);

        // Antes de leer el pedido: lo mismo no se puede facturar dos veces a la vez.
        await _unidad.BloquearAsync(Turnos.Compras(empresaId), ct).ConfigureAwait(false);
        var pedido = await _pedidos.ObtenerPorIdAsync(pedidoId, ct).ConfigureAwait(false);
        if (pedido is null)
        {
            return Resultado.Fallo<PedidoDto>(Error.NoEncontrado("pedido.no_encontrado", "No se encontró el pedido."));
        }

        // Qué se factura: lo recibido y aún no facturado o, si no se recibió nada, todo lo pendiente.
        var preparada = pedido.PrepararFactura();
        if (preparada.EsFallo)
        {
            return Resultado.Fallo<PedidoDto>(preparada.Error);
        }

        // Los tipos de IVA se comprueban todos antes de registrar el primer gasto.
        var reparto = await _iva.RepartirAsync(empresaId, pedido, preparada.Valor, comando.CodigoIva, ct).ConfigureAwait(false);
        if (reparto.EsFallo)
        {
            return Resultado.Fallo<PedidoDto>(reparto.Error);
        }

        // El nº de la factura va en su propio campo del gasto (y en la referencia contable), no en el concepto.
        var concepto = $"Compra a {pedido.ProveedorTexto}";
        var fecha = comando.FechaFactura ?? _reloj.Hoy;
        var registrados = 0;
        try
        {
            foreach (var grupo in reparto.Valor)
            {
                // El reparto por artículos lleva lo que ya se recibió en albaranes. Si la empresa contabiliza albaranes, ese
                // importe ya se reconoció contra 4009; la factura lo regulariza en lugar de volver a llevarlo a gasto
                // (si no, se ignora).
                var datos = new DatosContabilizacion(pedido.ProveedorId, pedido.ProveedorTexto, concepto, fecha, grupo.Base,
                    grupo.CodigoIva, comando.PorcentajeIrpf, NumeroFactura: comando.NumeroFacturaProveedor, Lineas: grupo.Reparto, CentroCosteId: pedido.CentroCosteId);
                var contabilizado = await _contabilizador.ContabilizarAsync(empresaId, datos, Guid.Empty, ct).ConfigureAwait(false);
                if (contabilizado.EsFallo)
                {
                    return Resultado.Fallo<PedidoDto>(contabilizado.Error);
                }

                var facturado = pedido.Facturar(contabilizado.Valor.GastoId, grupo.Lineas);
                if (facturado.EsFallo)
                {
                    return Resultado.Fallo<PedidoDto>(facturado.Error);
                }

                registrados++;
            }

            return Resultado.Ok(PedidoDto.Desde(pedido));
        }
        finally
        {
            // De una vez, para no ceder el turno a medias. Y pase lo que pase: si uno no se ha podido registrar, el pedido sabe qué se facturó antes.
            if (registrados > 0)
            {
                await _unidad.GuardarCambiosAsync(CancellationToken.None).ConfigureAwait(false);
            }
        }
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
