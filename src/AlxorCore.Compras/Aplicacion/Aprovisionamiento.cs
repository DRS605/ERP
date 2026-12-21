using AlxorCore.Catalogo.Aplicacion;
using AlxorCore.Catalogo.Dominio;
using AlxorCore.Nucleo.Aplicacion;
using AlxorCore.Nucleo.Multiempresa;
using AlxorCore.Nucleo.Resultados;
using AlxorCore.Terceros.Aplicacion;

namespace AlxorCore.Compras.Aplicacion;

/// <summary>
/// Una necesidad de aprovisionamiento de un artículo, deducida de la demanda de venta pendiente:
/// <c>aComprar = max(0, demanda − físico − pendiente de recibir)</c>, en unidades base (<paramref name="Unidad"/>).
/// <paramref name="CantidadCompra"/> es lo que hay que pedir para cubrirlo en la unidad de compra: 30 botellas son 3 cajas de 12.
/// </summary>
public sealed record NecesidadCompraDto(
    Guid ProductoId, string Descripcion, decimal DemandaVenta, decimal Fisico, decimal PendienteRecibir,
    decimal AComprar, Guid? ProveedorHabitualId, string? ProveedorNombre, decimal PrecioCompra,
    string Unidad, string UnidadCompra, decimal FactorCompra, decimal CantidadCompra, decimal PrecioUnidadCompra);

/// <summary>Comando para generar encargos de compra; si se indican artículos, limita a esos.</summary>
public sealed record GenerarEncargosComando(IReadOnlyCollection<Guid>? ProductoIds = null);

/// <summary>Resultado de generar encargos: los pedidos creados y los artículos que no se pudieron encargar.</summary>
public sealed record EncargosGeneradosDto(
    IReadOnlyList<PedidoDto> Pedidos, IReadOnlyList<NecesidadCompraDto> SinProveedor);

/// <summary>
/// Calcula las necesidades de compra a partir de la demanda de venta pendiente: para cada artículo con
/// pedidos de venta vivos, descuenta el stock físico y lo ya pedido a proveedor (pendiente de recibir).
/// Lo que falte es lo que hay que comprar. Enriquece con el proveedor habitual y el precio de compra.
/// </summary>
public sealed class NecesidadesCompra
{
    private readonly IDemandaVentas _demanda;
    private readonly IDemandaProduccion _demandaProduccion;
    private readonly IExistenciasConsulta _existencias;
    private readonly IRepositorioPedidos _pedidos;
    private readonly IConsultaProductos _productos;
    private readonly IConsultaProveedores _proveedores;
    private readonly MaestroUnidades _unidades;
    private readonly IContextoEmpresa _contexto;

    public NecesidadesCompra(IDemandaVentas demanda, IDemandaProduccion demandaProduccion, IExistenciasConsulta existencias,
        IRepositorioPedidos pedidos, IConsultaProductos productos, IConsultaProveedores proveedores, MaestroUnidades unidades, IContextoEmpresa contexto)
    {
        _demanda = demanda;
        _demandaProduccion = demandaProduccion;
        _existencias = existencias;
        _pedidos = pedidos;
        _productos = productos;
        _proveedores = proveedores;
        _unidades = unidades;
        _contexto = contexto;
    }

    public async Task<IReadOnlyList<NecesidadCompraDto>> EjecutarAsync(Guid empresaId, CancellationToken ct = default)
    {
        // Demanda total = pendiente de servir de ventas + componentes de órdenes de fabricación abiertas.
        var ventas = await _demanda.PendientePorProductoAsync(empresaId, ct).ConfigureAwait(false);
        var produccion = await _demandaProduccion.ComponentesPendientesAsync(empresaId, ct).ConfigureAwait(false);

        var demandaPorProducto = new Dictionary<Guid, decimal>();
        foreach (var d in ventas.Concat(produccion))
        {
            demandaPorProducto[d.ProductoId] = demandaPorProducto.GetValueOrDefault(d.ProductoId, 0m) + d.Cantidad;
        }

        var demanda = demandaPorProducto.Select(kv => new DemandaProducto(kv.Key, kv.Value)).ToList();
        if (demanda.Count == 0)
        {
            return [];
        }

        var productoIds = demanda.Select(d => d.ProductoId).Distinct().ToList();
        var fisico = await _existencias.FisicoPorProductoAsync(empresaId, productoIds, ct).ConfigureAwait(false);
        var pendienteRecibir = await _pedidos.PendienteRecibirPorProductoAsync(empresaId, ct).ConfigureAwait(false);

        var unidades = _contexto.GrupoId is { } grupoId ? await _unidades.UnidadesAsync(grupoId, ct).ConfigureAwait(false) : [];
        var necesidades = new List<NecesidadCompraDto>();
        foreach (var d in demanda)
        {
            var f = fisico.GetValueOrDefault(d.ProductoId, 0m);
            var pr = pendienteRecibir.GetValueOrDefault(d.ProductoId, 0m);
            var aComprar = Redondear(d.Cantidad - f - pr);
            if (aComprar <= 0m)
            {
                continue;
            }

            var producto = await _productos.ObtenerAsync(d.ProductoId, ct).ConfigureAwait(false);
            string? proveedorNombre = null;
            if (producto?.ProveedorHabitualId is { } provId)
            {
                var proveedor = await _proveedores.ObtenerAsync(provId, ct).ConfigureAwait(false);
                proveedorNombre = proveedor?.Nombre;
            }

            var unidad = producto?.Unidad ?? string.Empty;
            var unidadCompra = producto?.UnidadCompra ?? unidad;
            var factor = producto?.FactorCompra ?? 1m;
            necesidades.Add(new NecesidadCompraDto(
                d.ProductoId, producto?.Nombre ?? "—", Redondear(d.Cantidad), f, pr, aComprar,
                producto?.ProveedorHabitualId, proveedorNombre, producto?.PrecioCompra ?? 0m,
                unidad, unidadCompra, factor, UnidadMedida.AlAlza(unidades, unidadCompra, aComprar / factor), producto?.PrecioCompraPorUnidadCompra ?? 0m));
        }

        return necesidades.OrderBy(n => n.Descripcion, StringComparer.CurrentCultureIgnoreCase).ToList();
    }

    internal static decimal Redondear(decimal v) => Math.Round(v, 3, MidpointRounding.AwayFromZero);
}

/// <summary>
/// Genera encargos (pedidos de compra en borrador) a partir de las necesidades de venta, agrupando por
/// proveedor habitual. Los artículos sin proveedor habitual se devuelven aparte para que el usuario
/// decida. Reutiliza <see cref="CrearPedido"/> (numeración, serie, validación de proveedor).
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

        var necesidades = await _necesidades.EjecutarAsync(empresaId, ct).ConfigureAwait(false);
        if (comando.ProductoIds is { Count: > 0 } ids)
        {
            var filtro = ids.ToHashSet();
            necesidades = necesidades.Where(n => filtro.Contains(n.ProductoId)).ToList();
        }

        var sinProveedor = necesidades.Where(n => n.ProveedorHabitualId is null).ToList();
        var conProveedor = necesidades.Where(n => n.ProveedorHabitualId is { });

        var pedidos = new List<PedidoDto>();
        foreach (var grupo in conProveedor.GroupBy(n => n.ProveedorHabitualId!.Value))
        {
            var lineas = grupo
                .Select(n => new LineaPedidoComando(n.Descripcion, n.CantidadCompra, n.PrecioUnidadCompra, n.ProductoId, n.UnidadCompra))
                .ToList();

            var creado = await _crear.EjecutarAsync(empresaId, new CrearPedidoComando(null, lineas, grupo.Key), ct).ConfigureAwait(false);
            if (creado.EsFallo)
            {
                return Resultado.Fallo<EncargosGeneradosDto>(creado.Error);
            }

            pedidos.Add(creado.Valor);
        }

        return Resultado.Ok(new EncargosGeneradosDto(pedidos, sinProveedor));
    }
}
