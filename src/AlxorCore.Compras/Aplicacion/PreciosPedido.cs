using AlxorCore.Catalogo.Aplicacion;
using AlxorCore.Catalogo.Dominio;
using AlxorCore.Compras.Dominio;
using AlxorCore.Nucleo.Aplicacion;
using AlxorCore.Nucleo.Comun;
using AlxorCore.Nucleo.Multiempresa;
using AlxorCore.Nucleo.Resultados;
using AlxorCore.Nucleo.Tiempo;
using AlxorCore.Organizacion.Dominio;

namespace AlxorCore.Compras.Aplicacion;

/// <summary>La unidad en la que se pide un artículo.</summary>
internal static class UnidadesDePedido
{
    /// <summary>
    /// La unidad del artículo que se ha escrito, aunque sea de otra forma que conozca el maestro («palet» por «palé»). Null si no se
    /// dice ninguna; un error si el artículo no se maneja en ella.
    /// </summary>
    public static async Task<Resultado<string?>> ResolverAsync(MaestroUnidades? maestro, Guid? grupoId, ProductoDto articulo, string? texto, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(texto))
        {
            return Resultado.Ok<string?>(null);
        }

        var delMaestro = maestro is not null && grupoId is { } grupo ? UnidadMedida.Buscar(await maestro.UnidadesAsync(grupo, ct).ConfigureAwait(false), texto)?.Codigo : null;
        var clave = UnidadMedida.Clave(delMaestro ?? texto);
        var suya = UnidadMedida.Clave(articulo.Unidad) == clave ? articulo.Unidad : articulo.Unidades?.FirstOrDefault(u => UnidadMedida.Clave(u.Unidad) == clave)?.Unidad;
        return suya is not null
            ? Resultado.Ok<string?>(suya)
            : Resultado.Fallo<string?>(Error.Validacion("pedido.unidad_desconocida",
                $"«{articulo.Nombre}» no se maneja en «{texto.Trim()}»: añade esa unidad en su ficha o selecciona otra."));
    }
}

/// <summary>A cuánto se pide hoy (o el día que se diga) una cantidad de un artículo a un proveedor.</summary>
public sealed class ConsultarPrecioCompra
{
    private readonly IConsultaProductos _productos;
    private readonly MaestroUnidades _unidades;
    private readonly PreciosDeCompra _precios;
    private readonly IContextoEmpresa _contexto;
    private readonly IReloj _reloj;
    private readonly MonedasDeDocumento _monedas;

    public ConsultarPrecioCompra(IConsultaProductos productos, MaestroUnidades unidades, PreciosDeCompra precios, IContextoEmpresa contexto, IReloj reloj, MonedasDeDocumento monedas)
    {
        _monedas = monedas;
        _productos = productos;
        _unidades = unidades;
        _precios = precios;
        _contexto = contexto;
        _reloj = reloj;
    }

    /// <param name="moneda">En la que se quiere el precio. Sin divisa, en euros.</param>
    public async Task<Resultado<PropuestaCompraDto>> EjecutarAsync(Guid empresaId, Guid productoId, Guid? proveedorId, string? unidad, decimal? cantidad, DateOnly? fecha, MonedaPedida? moneda = null,
        CancellationToken ct = default)
    {
        if (await _productos.ObtenerAsync(productoId, ct).ConfigureAwait(false) is not { } articulo)
        {
            return Resultado.Fallo<PropuestaCompraDto>(Error.NoEncontrado("producto.no_encontrado", "El producto no existe."));
        }

        var suya = await UnidadesDePedido.ResolverAsync(_unidades, _contexto.GrupoId, articulo, unidad, ct).ConfigureAwait(false);
        if (suya.EsFallo)
        {
            return Resultado.Fallo<PropuestaCompraDto>(suya.Error);
        }

        var dia = fecha ?? _reloj.Hoy;
        var en = await _monedas.ParaCalcularAsync(empresaId, moneda?.Divisa, moneda?.Cambio, dia, ct).ConfigureAwait(false);
        return en.EsFallo ? Resultado.Fallo<PropuestaCompraDto>(en.Error)
            : Resultado.Ok(await _precios.ProponerAsync(empresaId, articulo, proveedorId, suya.Valor, cantidad ?? 0m, dia, en.Valor, ct).ConfigureAwait(false));
    }
}

/// <summary>Los precios de un pedido que no son los que tenía el proveedor, antes de recibirlo.</summary>
/// <param name="Actualizar">Lo que hace la empresa con ellos si en la recepción no se dice otra cosa.</param>
public sealed record CambiosPrecioPedidoDto(bool Actualizar, IReadOnlyList<CambioPrecioCompraDto> Cambios);

/// <summary>Lo que el circuito de compra enseña al catálogo al recibir: la última compra y los precios nuevos de cada proveedor.</summary>
public sealed class PreciosAlRecibirPedido
{
    private readonly IRepositorioPedidos _pedidos;
    private readonly PreciosDeCompra _precios;
    private readonly IAjustes _ajustes;
    private readonly IContextoEmpresa _contexto;

    public PreciosAlRecibirPedido(IRepositorioPedidos pedidos, PreciosDeCompra precios, IAjustes ajustes, IContextoEmpresa contexto)
    {
        _pedidos = pedidos;
        _precios = precios;
        _ajustes = ajustes;
        _contexto = contexto;
    }

    /// <summary>Si la empresa guarda los precios recibidos como los del proveedor cuando no se dice otra cosa.</summary>
    public Task<bool> SeActualizanAsync(Guid empresaId, CancellationToken ct = default) => AjusteAsync(empresaId, CatalogoAjustes.ComprasPrecioProveedorAlRecibir, ct);

    /// <summary>Las líneas aún sin recibir del todo cuyo precio no es el que tenía el proveedor el día del pedido.</summary>
    public async Task<Resultado<CambiosPrecioPedidoDto>> CambiosAsync(Guid empresaId, Guid pedidoId, CancellationToken ct = default)
    {
        var pedido = await _pedidos.ObtenerPorIdAsync(pedidoId, ct).ConfigureAwait(false);
        if (pedido is null || pedido.EmpresaId != empresaId)
        {
            return Resultado.Fallo<CambiosPrecioPedidoDto>(Error.NoEncontrado("pedido.no_encontrado", "No se encontró el pedido."));
        }

        var actualizar = await SeActualizanAsync(empresaId, ct).ConfigureAwait(false);
        var pendientes = pedido.Lineas.Where(l => l.PendienteRecibir > 0m).Select(l => (Linea: (LineaDeCompra)l, Pedida: l.Cantidad, Recibido: l.PendienteRecibir));
        return Resultado.Ok(new CambiosPrecioPedidoDto(actualizar, pedido.ProveedorId is { } proveedor
            ? await _precios.CambiosAsync(proveedor, pedido.Fecha, Compradas(pendientes), pedido.Moneda, ct).ConfigureAwait(false)
            : []));
    }

    /// <summary>
    /// Apunta en los artículos lo recibido con un albarán, a su precio: el de cada pedido vale desde el día en que se pidió, y el de lo que vino sin pedido, desde el del
    /// albarán. <paramref name="actualizar"/> manda sobre el ajuste de la empresa.
    /// </summary>
    /// <param name="pedidos">Los del albarán.</param>
    public async Task RegistrarAsync(Guid empresaId, IReadOnlyList<PedidoCompra> pedidos, AlbaranCompra albaran, bool? actualizar, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(pedidos);
        ArgumentNullException.ThrowIfNull(albaran);
        var valoradas = albaran.Lineas.Where(l => !l.SinValorar && l.ProductoId is not null).ToList();
        if (albaran.ProveedorId is not { } proveedor || valoradas.Count == 0)
        {
            return;
        }

        var cambiar = new PreciosAlRecibir(
            actualizar ?? await AjusteAsync(empresaId, CatalogoAjustes.ComprasPrecioProveedorAlRecibir, ct).ConfigureAwait(false),
            actualizar is not false && await AjusteAsync(empresaId, CatalogoAjustes.ComprasCosteFichaAlRecibir, ct).ConfigureAwait(false));
        foreach (var suyas in valoradas.GroupBy(l => l.PedidoId))
        {
            var pedido = pedidos.FirstOrDefault(p => p.Id == suyas.Key);
            var lineas = Compradas(suyas.Select(l => (Linea: (LineaDeCompra)l, Pedida: pedido?.Lineas.FirstOrDefault(x => x.Id == l.LineaPedidoId)?.Cantidad ?? l.Cantidad, Recibido: l.Cantidad)));
            await _precios.RegistrarRecepcionAsync(proveedor, pedido?.Fecha ?? albaran.Fecha, albaran.Fecha, $"Albarán {albaran.NumeroCompleto}", lineas, cambiar, albaran.Moneda, ct).ConfigureAwait(false);
        }
    }

    private async Task<bool> AjusteAsync(Guid empresaId, string clave, CancellationToken ct) =>
        _contexto.GrupoId is { } grupoId && await _ajustes.ObtenerBooleanoAsync(grupoId, empresaId, clave, ct).ConfigureAwait(false);

    // El precio del proveedor es el suyo, sin ningún concepto adicional: ni los del documento ni los que ya traía del pedido.
    private static List<LineaComprada> Compradas(IEnumerable<(LineaDeCompra Linea, decimal Pedida, decimal Recibido)> lineas) =>
        lineas.Where(x => x.Linea.ProductoId is not null)
            .Select(x => new LineaComprada(x.Linea.Id, x.Linea.ProductoId!.Value, x.Linea.Unidad, x.Linea.FactorUnidad, x.Pedida, x.Recibido, x.Linea.PrecioUnitario - CalculoCargos.EnElPrecio(x.Linea.Conceptos), x.Linea.Descuento,
                x.Linea.Descuento2, x.Linea.ReferenciaProveedor))
            .ToList();
}
