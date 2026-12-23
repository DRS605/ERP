using AlxorCore.Compras.Dominio;
using AlxorCore.Nucleo.Aplicacion;
using AlxorCore.Nucleo.Tiempo;

namespace AlxorCore.Compras.Aplicacion;

/// <summary>
/// Lo que hay de cada artículo en cada almacén, lo que ya tiene destino y lo que va a llegar: pedidos de clientes y a proveedores, órdenes de fabricación y traspasos.
/// Es la misma cuenta para la reposición y para la consulta de existencias.
/// </summary>
public sealed class SituacionArticulos
{
    private readonly IDemandaVentas _ventas;
    private readonly IDemandaProduccion _produccion;
    private readonly IStockParaReponer _stock;
    private readonly IRepositorioPedidos _pedidos;
    private readonly IReloj _reloj;

    public SituacionArticulos(IDemandaVentas ventas, IDemandaProduccion produccion, IStockParaReponer stock, IRepositorioPedidos pedidos, IReloj reloj)
    {
        _ventas = ventas;
        _produccion = produccion;
        _stock = stock;
        _pedidos = pedidos;
        _reloj = reloj;
    }

    public async Task<(StockParaReponer Stock, IReadOnlyDictionary<(Guid ProductoId, Guid AlmacenId), SituacionStock> Situaciones)> LeerAsync(Guid empresaId, CancellationToken ct = default)
    {
        var stock = await _stock.LeerAsync(empresaId, _reloj.Hoy, CalcularReposicion.VentanaConsumoDias, ct).ConfigureAwait(false);

        // Un documento sin almacén se entiende que es del almacén por defecto; si no hay ninguno, todo va junto.
        var sinAlmacen = stock.AlmacenPorDefecto ?? Guid.Empty;
        var situaciones = stock.Stock.ToDictionary(s => (s.ProductoId, s.AlmacenId), s => new SituacionStock
        {
            Fisico = s.Fisico, NoServible = s.NoServible, Reservado = s.Reservado, ConsumoDiario = CalcularReposicion.AlDia(s.Consumo + s.Traspasado),
        });
        void Sumar(Guid productoId, Guid? almacenId, Func<SituacionStock, SituacionStock> cambio)
        {
            var clave = (productoId, almacenId ?? sinAlmacen);
            situaciones[clave] = cambio(situaciones.GetValueOrDefault(clave) ?? SituacionStock.Vacia);
        }

        foreach (var d in await _ventas.PendientePorProductoAsync(empresaId, ct).ConfigureAwait(false))
        {
            Sumar(d.ProductoId, d.AlmacenId, s => s with { Ventas = s.Ventas + d.Cantidad });
        }

        foreach (var d in await _produccion.ComponentesPendientesAsync(empresaId, ct).ConfigureAwait(false))
        {
            Sumar(d.ProductoId, d.AlmacenId, s => s with { Produccion = s.Produccion + d.Cantidad });
        }

        foreach (var d in await _produccion.EnFabricacionAsync(empresaId, ct).ConfigureAwait(false))
        {
            Sumar(d.ProductoId, d.AlmacenId, s => s with { EnFabricacion = s.EnFabricacion + d.Cantidad });
        }

        foreach (var c in await _pedidos.PendienteRecibirAsync(empresaId, ct).ConfigureAwait(false))
        {
            Sumar(c.ProductoId, c.AlmacenId, s => s with { PorRecibir = s.PorRecibir + c.PorRecibir, EnBorrador = s.EnBorrador + c.EnBorrador });
        }

        foreach (var t in stock.Traspasos)
        {
            // Lo que viaja se cuenta donde va a llegar, y no en el almacén de tránsito, para no contarlo dos veces.
            if (t.AlmacenTransitoId is { } transito)
            {
                Sumar(t.ProductoId, transito, s => s with { Fisico = s.Fisico - t.Cantidad });
                Sumar(t.ProductoId, t.AlmacenDestinoId, s => s with { EnTraspaso = s.EnTraspaso + t.Cantidad });
            }
            else
            {
                Sumar(t.ProductoId, t.AlmacenDestinoId, s => s with { TraspasoEnBorrador = s.TraspasoEnBorrador + t.Cantidad });
            }
        }

        return (stock, situaciones);
    }
}
