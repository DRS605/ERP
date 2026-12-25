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

/// <param name="Lotes">Con qué lotes o números de serie entró, con su cantidad en la unidad del stock.</param>
public sealed record LineaAlbaranDto(Guid LineaPedidoId, Guid? ProductoId, string Descripcion, decimal Cantidad, IReadOnlyList<LoteAlbaran> Lotes)
{
    /// <summary>En el que ha entrado, si no es el del albarán.</summary>
    public Guid? AlmacenId { get; init; }

    public string? AlmacenNombre { get; init; }
}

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
        a.Lineas.Select(l => new LineaAlbaranDto(l.LineaPedidoId, l.ProductoId, l.Descripcion, l.Cantidad, l.Lotes) { AlmacenId = l.AlmacenId, AlmacenNombre = l.AlmacenNombre }).ToList());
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
/// <param name="AlmacenId">En el que entra. Null = el de por defecto, si el artículo lleva control de stock.</param>
public sealed record EntradaCompra(Guid ProductoId, decimal Cantidad, decimal FactorUnidad, IReadOnlyList<LoteRecibidoComando> Lotes, Guid? AlmacenId);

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
    /// <param name="costeUnitarioCompra">En euros.</param>
    Task<Resultado<bool>> RegistrarEntradaAsync(Guid empresaId, Guid productoId, Guid? almacenId, Guid? proveedorId,
        decimal cantidad, decimal factorUnidad, string? referencia, DateOnly fecha, IReadOnlyList<LoteAlbaran> lotes, decimal costeUnitarioCompra, string? origen,
        Guid albaranId, CancellationToken ct = default);

    /// <summary>
    /// Comprueba que lo recibido podrá entrar (lote de los artículos que lo llevan, un número de serie por unidad, cantidades
    /// que cuadran) antes de guardar el albarán, y devuelve los lotes de cada línea con su cantidad en unidades del stock y su
    /// caducidad, en el mismo orden.
    /// </summary>
    Task<Resultado<IReadOnlyList<IReadOnlyList<LoteAlbaran>>>> PrepararAsync(Guid empresaId, DateOnly fecha, IReadOnlyList<EntradaCompra> lineas, CancellationToken ct = default);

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
        if (pedido is null || pedido.EmpresaId != empresaId)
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
        var lineas = comando.Lineas!.Select(r => (Pedido: pedido.Lineas.Single(l => l.Id == r.LineaPedidoId), Recibida: r)).ToList();
        var destinos = lineas.ConvertAll(l => l.Recibida.AlmacenId ?? comando.AlmacenId ?? pedido.AlmacenDe(l.Pedido));

        // Si todo entra en el mismo sitio, es el del albarán; si no, cada línea dice el suyo.
        var almacenId = destinos.Distinct().Count() == 1 ? destinos[0] : comando.AlmacenId ?? pedido.AlmacenId;
        var almacenes = await NombresAsync(destinos.Append(almacenId), pedido, comando, ct).ConfigureAwait(false);
        var lotes = await PrepararLotesAsync(empresaId, fecha, lineas, destinos, ct).ConfigureAwait(false);
        if (lotes.EsFallo)
        {
            return Resultado.Fallo<AlbaranDto>(lotes.Error);
        }

        var plasticos = await PlasticosAsync(lineas.ConvertAll(l => l.Pedido), ct).ConfigureAwait(false);
        var lineasAlbaran = lineas.Select((l, i) => new LineaRecibida(l.Pedido.Id, l.Pedido.ProductoId, l.Pedido.Descripcion, l.Recibida.Cantidad, lotes.Valor[i],
            Plastico(l.Pedido, l.Recibida.Cantidad, plasticos))
        {
            AlmacenId = destinos[i] == almacenId ? null : destinos[i],
            AlmacenNombre = destinos[i] == almacenId || destinos[i] is not { } suyo ? null : almacenes.GetValueOrDefault(suyo),
        }).ToList();

        var numero = await _albaranes.SiguienteNumeroAsync(empresaId, serie.Valor, ct).ConfigureAwait(false);
        var albaran = AlbaranCompra.Crear(empresaId, pedidoId, numero, fecha, comando.Referencia, lineasAlbaran, _reloj, serie.Valor.PrefijoONulo);
        if (albaran.EsFallo)
        {
            return Resultado.Fallo<AlbaranDto>(albaran.Error);
        }

        // Cabecera de gestión y logística del albarán (dimensiones informativas; no alteran importes ni stock).
        // El albarán HEREDA del pedido cada campo que la recepción no indique expresamente, almacén incluido:
        // la mercancía entra en el almacén del albarán.
        albaran.Valor.EstablecerAlmacen(almacenId, almacenId is { } suAlmacen ? almacenes.GetValueOrDefault(suAlmacen) : null);
        albaran.Valor.EstablecerExpedicion(comando.Incoterm ?? pedido.Incoterm, comando.TransportistaId ?? pedido.TransportistaId,
            comando.TransportistaNombre ?? pedido.TransportistaNombre, comando.Portes == PortesCompra.NoAplica ? pedido.Portes : comando.Portes);
        albaran.Valor.EstablecerTransporte(comando.Matricula, comando.Conductor, comando.FechaSalida, comando.FechaLlegada);
        albaran.Valor.EstablecerCentroCoste(comando.CentroCosteId ?? pedido.CentroCosteId);
        albaran.Valor.EstablecerObservaciones(comando.Observaciones ?? pedido.Observaciones);

        _albaranes.Agregar(albaran.Valor);

        // Contabilización del albarán de compra (devengo anticipado). Se encola SIEMPRE en la misma
        // transacción; Contabilidad decide si lo contabiliza según el ajuste de la empresa
        // (ContabilizarAlbaranes). La base se valora con los precios del pedido de lo recibido, en euros al cambio del pedido.
        // Cada línea se redondea como lo hará la factura, para que esta regularice el mismo importe.
        var lineasContables = recepciones
            .Select(r => (Linea: pedido.Lineas.Single(l => l.Id == r.LineaPedidoId), r.Cantidad))
            .Select(x => new LineaContabilizable(x.Linea.ProductoId, pedido.Moneda.AEuros(x.Linea.ImporteDe(x.Cantidad))))
            .ToList();
        var baseAlbaran = lineasContables.Sum(l => l.Base);
        if (baseAlbaran > 0m)
        {
            // Con el tipo del proveedor y la cuenta de gasto de sus condiciones en la empresa (las mismas que usará su factura).
            var cuentaGasto = pedido.ProveedorId is { } provId && _condiciones is not null
                ? (await _condiciones.ProveedorAsync(empresaId, provId, ct).ConfigureAwait(false))?.CuentaGasto
                : null;
            var suyos = lineas.Select(l => l.Pedido.CodigoIva).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
            var tipoProveedor = pedido.ProveedorId is { } fichaId ? (await _proveedores.ObtenerAsync(fichaId, ct).ConfigureAwait(false))?.Tipo : null;
            _encolarSalida.Contabilizacion(empresaId, new DocumentoContabilizable(
                SentidoContable.Compra, OrigenesContabilizacion.AlbaranCompra, albaran.Valor.Id, albaran.Valor.NumeroCompleto,
                pedido.ProveedorId, pedido.ProveedorTexto, fecha, baseAlbaran, suyos is [{ } unico] ? unico : Impuesto.IvaGeneral.Codigo, 0m, 0m, 0m, baseAlbaran, TipoTercero: tipoProveedor,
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
            foreach (var ((lp, recibida), suyos, destino) in lineas.Zip(lotes.Valor, destinos))
            {
                if (lp.ProductoId is not { } productoId)
                {
                    continue;
                }

                var entrada = await _inventario.RegistrarEntradaAsync(empresaId, productoId, destino, pedido.ProveedorId,
                    recibida.Cantidad, lp.FactorUnidad, referencia, fecha, suyos, lp.CosteUnitario * pedido.Moneda.Tasa, origen, albaran.Valor.Id, ct).ConfigureAwait(false);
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

    private async Task<IReadOnlyDictionary<Guid, string?>> NombresAsync(IEnumerable<Guid?> almacenes, PedidoCompra pedido, RecibirMercanciaComando comando, CancellationToken ct)
    {
        var nombres = new Dictionary<Guid, string?>();
        foreach (var id in almacenes.OfType<Guid>().Distinct())
        {
            nombres[id] = (_inventario is null ? null : await _inventario.NombreAlmacenAsync(id, ct).ConfigureAwait(false))
                ?? (id == comando.AlmacenId ? comando.AlmacenNombre : id == pedido.AlmacenId ? pedido.AlmacenNombre : pedido.Lineas.FirstOrDefault(l => l.AlmacenId == id)?.AlmacenNombre);
        }

        return nombres;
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
    private async Task<Resultado<IReadOnlyList<IReadOnlyList<LoteAlbaran>>>> PrepararLotesAsync(Guid empresaId, DateOnly fecha,
        List<(LineaPedido Pedido, RecepcionLineaComando Recibida)> lineas, List<Guid?> destinos, CancellationToken ct)
    {
        var resultado = new IReadOnlyList<LoteAlbaran>[lineas.Count];
        Array.Fill(resultado, []);
        if (_inventario is null)
        {
            return Resultado.Ok<IReadOnlyList<IReadOnlyList<LoteAlbaran>>>(resultado);
        }

        var conArticulo = lineas.Select((l, i) => (l.Pedido, l.Recibida, Indice: i)).Where(l => l.Pedido.ProductoId is not null).ToList();
        var preparadas = await _inventario.PrepararAsync(empresaId, fecha,
            conArticulo.ConvertAll(l => new EntradaCompra(l.Pedido.ProductoId!.Value, l.Recibida.Cantidad, l.Pedido.FactorUnidad, l.Recibida.LotesIndicados, destinos[l.Indice])), ct).ConfigureAwait(false);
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
    string Trazabilidad, int? VidaUtilDias, int? DiasMinimosVida, string? UnidadStock)
{
    /// <summary>En el que ha de entrar: el de la línea o el del pedido.</summary>
    public Guid? AlmacenId { get; init; }

    public string? AlmacenNombre { get; init; }

    public string? ReferenciaProveedor { get; init; }

    public DateOnly? FechaPrevista { get; init; }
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

        var pendientes = pedido.Lineas.Where(l => l.PendienteRecibir > 0m).ToList();
        var ids = pendientes.Where(l => l.ProductoId is not null).Select(l => l.ProductoId!.Value).Distinct().ToList();
        var reglas = _inventario is null || ids.Count == 0 ? new Dictionary<Guid, ReglasRecepcion>() : await _inventario.ReglasAsync(ids, ct).ConfigureAwait(false);
        return Resultado.Ok<IReadOnlyList<LineaPorRecibirDto>>(pendientes.ConvertAll(l =>
        {
            var suyas = l.ProductoId is { } id ? reglas.GetValueOrDefault(id) : null;
            return new LineaPorRecibirDto(l.Id, l.ProductoId, l.Descripcion, l.Unidad, l.FactorUnidad, l.PendienteRecibir,
                suyas?.Trazabilidad ?? SinTrazabilidad, suyas?.VidaUtilDias, suyas?.DiasMinimosVida, suyas?.Unidad)
            {
                AlmacenId = pedido.AlmacenDe(l),
                AlmacenNombre = l.AlmacenId is null ? pedido.AlmacenNombre : l.AlmacenNombre,
                ReferenciaProveedor = l.ReferenciaProveedor,
                FechaPrevista = pedido.FechaPrevistaDe(l),
            };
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

        // Los tipos de IVA se comprueban todos antes de registrar el primer gasto.
        var conceptos = pedido.ConceptosAFacturar(preparada.Valor, comando.SinConceptos);
        var reparto = await _iva.RepartirAsync(empresaId, pedido, preparada.Valor, conceptos, comando.CodigoIva, ct).ConfigureAwait(false);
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

                var facturado = pedido.Facturar(contabilizado.Valor.GastoId, grupo.Lineas, grupo.Conceptos);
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
