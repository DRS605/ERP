using AlxorCore.Catalogo.Aplicacion;
using AlxorCore.Catalogo.Dominio;
using AlxorCore.Nucleo.Aplicacion;
using AlxorCore.Nucleo.Multiempresa;
using AlxorCore.Nucleo.Resultados;
using AlxorCore.Nucleo.Tiempo;
using AlxorCore.Terceros.Aplicacion;

namespace AlxorCore.Compras.Aplicacion;

/// <summary>A qué proveedor se propone comprar cada artículo.</summary>
public enum CriterioEncargo
{
    /// <summary>Al habitual; si no lo hay o no se le puede pedir, al más barato.</summary>
    Habitual = 1,

    /// <summary>Al más barato.</summary>
    Precio = 2,

    /// <summary>Al que antes lo sirve.</summary>
    Plazo = 3,
}

/// <summary>Lo que costaría pedir lo que falta de un artículo a uno de sus proveedores.</summary>
/// <param name="Cantidad">Lo que hay que pedirle, en <paramref name="Unidad"/>, con su mínimo y sus múltiplos.</param>
/// <param name="Factor">Unidades base que hay en la unidad.</param>
/// <param name="Precio">Por <paramref name="Unidad"/>, en euros y con descuentos. Sin precio del proveedor, el de la ficha.</param>
/// <param name="DeFicha">El precio es el de la ficha del artículo, porque el proveedor no tiene uno que valga hoy.</param>
/// <param name="PlazoEntregaDias">0 = sin dato.</param>
public sealed record OfertaEncargoDto(Guid ProveedorId, string Nombre, bool Habitual, string? Referencia, string Unidad, decimal Factor, decimal Cantidad, decimal Precio, bool DeFicha,
    int PlazoEntregaDias);

/// <summary>
/// Una necesidad de aprovisionamiento de un artículo, deducida de la demanda de venta pendiente:
/// <c>aComprar = max(0, demanda − físico − pendiente de recibir)</c>, en unidades base (<paramref name="Unidad"/>).
/// <paramref name="CantidadCompra"/> es lo que hay que pedir para cubrirlo en la unidad del proveedor propuesto: 30 botellas
/// son 3 cajas de 12.
/// </summary>
/// <param name="ProveedorNombre">El del propuesto (<paramref name="ProveedorId"/>).</param>
/// <param name="PrecioCompra">Lo que cuesta cada unidad base al propuesto, en euros y con descuentos.</param>
/// <param name="ProveedorId">El propuesto según el criterio. Null = no hay a quién pedírselo.</param>
/// <param name="Ofertas">Todos a los que se puede pedir, el propuesto incluido.</param>
/// <param name="Aviso">Por qué no se puede pedir al habitual, si está de baja o bloqueado.</param>
/// <param name="PrecioFicha">El de compra de la ficha, por unidad base: al que se pide a quien no tiene condiciones.</param>
public sealed record NecesidadCompraDto(
    Guid ProductoId, string Descripcion, decimal DemandaVenta, decimal Fisico, decimal PendienteRecibir,
    decimal AComprar, Guid? ProveedorHabitualId, string? ProveedorNombre, decimal PrecioCompra,
    string Unidad, string UnidadCompra, decimal FactorCompra, decimal CantidadCompra, decimal PrecioUnidadCompra,
    Guid? ProveedorId, int PlazoEntregaDias, IReadOnlyList<OfertaEncargoDto> Ofertas, string? Aviso, decimal PrecioFicha);

/// <summary>Un artículo que se encarga: a quién y cuánto. Lo que no se diga, lo propuesto.</summary>
/// <param name="Cantidad">En la unidad en la que lo sirve ese proveedor.</param>
public sealed record EncargoComando(Guid ProductoId, Guid? ProveedorId = null, decimal? Cantidad = null);

/// <summary>Qué se encarga: los artículos de <paramref name="Encargos"/>, los de <paramref name="ProductoIds"/> como se proponen o, sin ninguno, todos.</summary>
public sealed record GenerarEncargosComando(IReadOnlyCollection<Guid>? ProductoIds = null, IReadOnlyList<EncargoComando>? Encargos = null, CriterioEncargo Criterio = CriterioEncargo.Habitual);

/// <summary>Resultado de generar encargos: los pedidos creados, los artículos sin proveedor y los pedidos que no se pudieron crear, con su motivo.</summary>
public sealed record EncargosGeneradosDto(
    IReadOnlyList<PedidoDto> Pedidos, IReadOnlyList<NecesidadCompraDto> SinProveedor, IReadOnlyList<string> Errores);

/// <summary>
/// Calcula las necesidades de compra a partir de la demanda de venta pendiente: para cada artículo con
/// pedidos de venta vivos, descuenta el stock físico y lo ya pedido a proveedor (pendiente de recibir).
/// Lo que falte es lo que hay que comprar, con lo que cuesta pedírselo a cada proveedor según sus condiciones.
/// </summary>
public sealed class NecesidadesCompra
{
    private readonly IDemandaVentas _demanda;
    private readonly IDemandaProduccion _demandaProduccion;
    private readonly IExistenciasConsulta _existencias;
    private readonly IRepositorioPedidos _pedidos;
    private readonly IConsultaProductos _productos;
    private readonly ProveedoresParaPedir _proveedores;
    private readonly CondicionesCompra _condiciones;
    private readonly MaestroUnidades _unidades;
    private readonly IContextoEmpresa _contexto;
    private readonly IReloj _reloj;

    public NecesidadesCompra(IDemandaVentas demanda, IDemandaProduccion demandaProduccion, IExistenciasConsulta existencias,
        IRepositorioPedidos pedidos, IConsultaProductos productos, ProveedoresParaPedir proveedores, CondicionesCompra condiciones, MaestroUnidades unidades, IContextoEmpresa contexto, IReloj reloj)
    {
        _demanda = demanda;
        _demandaProduccion = demandaProduccion;
        _existencias = existencias;
        _pedidos = pedidos;
        _productos = productos;
        _proveedores = proveedores;
        _condiciones = condiciones;
        _unidades = unidades;
        _contexto = contexto;
        _reloj = reloj;
    }

    public async Task<IReadOnlyList<NecesidadCompraDto>> EjecutarAsync(Guid empresaId, CriterioEncargo criterio = CriterioEncargo.Habitual, CancellationToken ct = default)
    {
        // Demanda total = pendiente de servir de ventas + componentes de órdenes de fabricación abiertas.
        var ventas = await _demanda.PendientePorProductoAsync(empresaId, ct).ConfigureAwait(false);
        var produccion = await _demandaProduccion.ComponentesPendientesAsync(empresaId, ct).ConfigureAwait(false);
        var demanda = ventas.Concat(produccion).GroupBy(d => d.ProductoId).ToDictionary(g => g.Key, g => g.Sum(d => d.Cantidad));
        if (demanda.Count == 0 || _contexto.GrupoId is not { } grupoId)
        {
            return [];
        }

        var fisico = await _existencias.FisicoPorProductoAsync(empresaId, demanda.Keys.ToList(), ct).ConfigureAwait(false);
        var pendienteRecibir = await _pedidos.PendienteRecibirPorProductoAsync(empresaId, ct).ConfigureAwait(false);
        var faltan = new List<NecesidadArticulo>();
        foreach (var (productoId, cantidad) in demanda)
        {
            var falta = Redondear(cantidad - fisico.GetValueOrDefault(productoId) - pendienteRecibir.GetValueOrDefault(productoId));
            if (falta > 0m && await _productos.ObtenerAsync(productoId, ct).ConfigureAwait(false) is { } articulo)
            {
                faltan.Add(new NecesidadArticulo(articulo, falta));
            }
        }

        var proveedores = await _proveedores.ListarAsync(grupoId, ct).ConfigureAwait(false);
        var hoy = DateOnly.FromDateTime(_reloj.AhoraUtc.UtcDateTime);
        var ofertas = await _condiciones.OfertasAsync(grupoId, empresaId, faltan, hoy, proveedores.Plazos, ct).ConfigureAwait(false);
        var unidades = await _unidades.UnidadesAsync(grupoId, ct).ConfigureAwait(false);
        var necesidades = faltan.Select(f =>
        {
            var p = f.Articulo;
            var suyas = ofertas[p.Id].ToList();
            var elegida = (criterio == CriterioEncargo.Habitual ? suyas.Find(o => o.Habitual) : null)
                          ?? CondicionesCompra.Mejor(suyas, criterio == CriterioEncargo.Plazo ? CriterioProveedor.Plazo : CriterioProveedor.Precio);
            var lista = suyas.Select(o => new OfertaEncargoDto(o.ProveedorId, proveedores.Disponibles[o.ProveedorId].Nombre, o.Habitual, o.Referencia, o.Unidad, o.Factor, o.Cantidad,
                    Precio((o.PrecioBase ?? p.PrecioCompra) * o.Factor), o.DeFicha || o.PrecioBase is null, o.PlazoEntregaDias))
                .OrderByDescending(o => o.ProveedorId == elegida?.ProveedorId).ThenBy(o => o.Precio / o.Factor).ToList();

            // Sin proveedor, lo que habría que pedir en la unidad de compra de la ficha y a su precio.
            var unidad = elegida?.Unidad ?? p.UnidadCompra ?? p.Unidad;
            var factor = elegida?.Factor ?? p.FactorCompra;
            var precioBase = elegida?.PrecioBase ?? p.PrecioCompra;
            return new NecesidadCompraDto(p.Id, p.Nombre, Redondear(demanda[p.Id]), fisico.GetValueOrDefault(p.Id), pendienteRecibir.GetValueOrDefault(p.Id), f.Cantidad,
                p.ProveedorHabitualId, elegida is null ? null : proveedores.Disponibles[elegida.ProveedorId].Nombre, Precio(precioBase),
                p.Unidad, unidad, factor, elegida?.Cantidad ?? UnidadMedida.AlAlza(unidades, unidad, f.Cantidad / factor), Precio(precioBase * factor),
                elegida?.ProveedorId, elegida?.PlazoEntregaDias ?? 0, lista, p.ProveedorHabitualId is { } h ? proveedores.Vetados.GetValueOrDefault(h) : null, p.PrecioCompra);
        });
        return necesidades.OrderBy(n => n.Descripcion, StringComparer.CurrentCultureIgnoreCase).ToList();
    }

    private static decimal Redondear(decimal v) => Math.Round(v, 3, MidpointRounding.AwayFromZero);

    private static decimal Precio(decimal v) => Math.Round(v, Dominio.PedidoCompra.DecimalesPrecio, MidpointRounding.AwayFromZero);
}

/// <summary>
/// Genera encargos (pedidos de compra en borrador) a partir de las necesidades de venta, uno por proveedor. Los artículos
/// sin proveedor se devuelven aparte para que el usuario decida. Los precios, los descuentos y las referencias los pone
/// <see cref="CrearPedido"/> con las condiciones de cada proveedor y la cantidad que se le pide.
/// </summary>
public sealed class GenerarEncargosCompra
{
    private readonly NecesidadesCompra _necesidades;
    private readonly CrearPedido _crear;

    public GenerarEncargosCompra(NecesidadesCompra necesidades, CrearPedido crear)
    {
        _necesidades = necesidades;
        _crear = crear;
    }

    public async Task<Resultado<EncargosGeneradosDto>> EjecutarAsync(Guid empresaId, GenerarEncargosComando comando, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(comando);
        var encargos = (comando.Encargos ?? []).ToLookup(e => e.ProductoId);
        if (comando.Encargos is { Count: > 0 } && encargos.Any(g => g.Count() > 1 || g.First().Cantidad <= 0m))
        {
            return Resultado.Fallo<EncargosGeneradosDto>(Error.Validacion("aprovisionamiento.encargo_no_valido", "Cada artículo se encarga una sola vez y con una cantidad mayor que cero."));
        }

        var elegidos = comando.Encargos is { Count: > 0 } ? encargos.Select(g => g.Key).ToHashSet() : comando.ProductoIds is { Count: > 0 } ids ? ids.ToHashSet() : null;
        var necesidades = (await _necesidades.EjecutarAsync(empresaId, comando.Criterio, ct).ConfigureAwait(false)).Where(n => elegidos is null || elegidos.Contains(n.ProductoId)).ToList();

        var sinProveedor = new List<NecesidadCompraDto>();
        var lineas = new List<(Guid ProveedorId, LineaPedidoComando Linea)>();
        foreach (var n in necesidades)
        {
            var encargo = encargos[n.ProductoId].FirstOrDefault();
            if ((encargo?.ProveedorId ?? n.ProveedorId) is not { } proveedorId)
            {
                sinProveedor.Add(n);
                continue;
            }

            // A otro proveedor se le pide en la unidad y la cantidad en que lo sirve él; si no tiene condiciones, lo mismo que al propuesto.
            var oferta = n.Ofertas.FirstOrDefault(o => o.ProveedorId == proveedorId);
            lineas.Add((proveedorId, new LineaPedidoComando(n.Descripcion, encargo?.Cantidad ?? oferta?.Cantidad ?? n.CantidadCompra, null, n.ProductoId, oferta?.Unidad ?? n.UnidadCompra)));
        }

        var pedidos = new List<PedidoDto>();
        var errores = new List<Error>();
        foreach (var grupo in lineas.GroupBy(l => l.ProveedorId))
        {
            var creado = await _crear.EjecutarAsync(empresaId, new CrearPedidoComando(null, grupo.Select(l => l.Linea).ToList(), grupo.Key), ct).ConfigureAwait(false);
            if (creado.EsFallo)
            {
                errores.Add(creado.Error);
            }
            else
            {
                pedidos.Add(creado.Valor);
            }
        }

        return pedidos.Count == 0 && errores.Count > 0
            ? Resultado.Fallo<EncargosGeneradosDto>(errores[0])
            : Resultado.Ok(new EncargosGeneradosDto(pedidos, sinProveedor, errores.Select(e => e.Mensaje).ToList()));
    }
}
