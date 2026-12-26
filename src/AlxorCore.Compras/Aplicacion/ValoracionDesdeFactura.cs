using AlxorCore.Compras.Dominio;
using AlxorCore.Gastos.Aplicacion;
using AlxorCore.Nucleo.Comun;
using AlxorCore.Nucleo.Resultados;

namespace AlxorCore.Compras.Aplicacion;

/// <summary>Un albarán al que una factura le ha puesto precio.</summary>
/// <param name="Contabilizado">Lo que decía su asiento antes de tenerlo.</param>
internal sealed record AlbaranValorado(AlbaranCompra Albaran, IReadOnlyList<PedidoCompra> Pedidos, string Contabilizado)
{
    /// <summary>La factura no le ha puesto precio, pero cambia lo que se espera de él: tiene mercancía devuelta.</summary>
    public bool SoloPorLoDevuelto { get; init; }
}

/// <summary>
/// Pone precio a la mercancía que se recibió sin saberlo: el que trae la factura del proveedor. No se guarda nada hasta que la factura está registrada.
/// </summary>
public sealed class ValoracionDesdeFactura
{
    private readonly IRepositorioAlbaranes _albaranes;
    private readonly IRepositorioPedidos _pedidos;
    private readonly CabecerasDePedido _cabeceras;
    private readonly PreparacionAlbaranCompra _preparacion;
    private readonly ContabilidadAlbaranesCompra _contabilidad;
    private readonly AlmacenDeAlbaranesCompra _almacen;
    private readonly PreciosAlRecibirPedido _precios;
    private readonly IUnidadDeTrabajoCompras _unidad;

    public ValoracionDesdeFactura(IRepositorioAlbaranes albaranes, IRepositorioPedidos pedidos, CabecerasDePedido cabeceras, PreparacionAlbaranCompra preparacion, ContabilidadAlbaranesCompra contabilidad,
        AlmacenDeAlbaranesCompra almacen, PreciosAlRecibirPedido precios, IUnidadDeTrabajoCompras unidad) =>
        (_albaranes, _pedidos, _cabeceras, _preparacion, _contabilidad, _almacen, _precios, _unidad) = (albaranes, pedidos, cabeceras, preparacion, contabilidad, almacen, precios, unidad);

    /// <summary>Valora los albaranes de las líneas de una factura que estén sin precio, sin guardarlos.</summary>
    internal async Task<Resultado<IReadOnlyList<AlbaranValorado>>> ValorarAsync(Guid empresaId, IReadOnlyList<LineaFacturaCompraComando> lineas, CancellationToken ct)
    {
        var facturadas = lineas.Where(l => l is { LineaAlbaranId: not null, Cantidad: > 0m }).ToLookup(l => l.LineaAlbaranId!.Value);
        var valorados = new List<AlbaranValorado>();
        foreach (var albaran in facturadas.Count == 0 ? [] : await _albaranes.DeLineasAsync(empresaId, [.. facturadas.Select(l => l.Key)], [], ct).ConfigureAwait(false))
        {
            if (!albaran.Lineas.Any(l => l.SinValorar && facturadas.Contains(l.Id)) || albaran.PuedeCambiarse().EsFallo)
            {
                continue;
            }

            var pedidos = new List<PedidoCompra>();
            foreach (var id in albaran.PedidoIds)
            {
                if (await _pedidos.ObtenerPorIdAsync(id, ct).ConfigureAwait(false) is { } pedido)
                {
                    pedidos.Add(pedido);
                }
            }

            var contabilizado = ContabilidadAlbaranesCompra.QueSeContabiliza(albaran);
            var proveedor = await _cabeceras.ProveedorAsync(albaran.ProveedorId, ct).ConfigureAwait(false);
            var conPrecio = albaran.Lineas.Select(l => ConSuPrecio(l, l.SinValorar ? facturadas[l.Id].ToList() : [])).ToList();
            var preparado = await _preparacion.PrepararAsync(empresaId, new ContenidoAlbaran(proveedor, albaran.Moneda, albaran.Fecha, conPrecio, null, albaran.AlmacenId, pedidos, albaran), ct).ConfigureAwait(false);
            if (preparado.EsFallo)
            {
                return No(preparado.Error);
            }

            if ((albaran.CambiarLineas(preparado.Valor.Lineas) is { EsFallo: true } otras ? otras : albaran.EstablecerConceptos(preparado.Valor.Conceptos)) is { EsFallo: true } noVale)
            {
                return No(noVale.Error);
            }

            valorados.Add(new AlbaranValorado(albaran, pedidos, contabilizado));
        }

        return Resultado.Ok<IReadOnlyList<AlbaranValorado>>(valorados);
    }

    /// <summary>Los albaranes que tienen mercancía devuelta: facturarlos, o dejar de hacerlo, cambia lo que se espera de ellos. Se piden antes de anotar la factura.</summary>
    internal static IReadOnlyList<AlbaranValorado> ConDevuelto(IEnumerable<AlbaranCompra> albaranes, IReadOnlyList<AlbaranValorado> valorados) =>
        albaranes.DistinctBy(a => a.Id).Where(a => a.Lineas.Any(l => l.CantidadDevuelta > 0m) && !valorados.Any(v => v.Albaran.Id == a.Id))
            .Select(a => new AlbaranValorado(a, [], ContabilidadAlbaranesCompra.QueSeContabiliza(a)) { SoloPorLoDevuelto = true }).ToList();

    /// <summary>Guarda los albaranes de una factura ya registrada, con lo que cambia al saberse el precio de los que no lo tenían: su coste en el almacén, su asiento y los precios del proveedor.</summary>
    internal async Task GuardarAsync(Guid empresaId, IReadOnlyList<AlbaranValorado> valorados, CancellationToken ct)
    {
        var anteriores = new List<Guid>();
        foreach (var (albaran, _, contabilizado) in valorados)
        {
            await _almacen.CorregirCostesAsync(albaran, ct).ConfigureAwait(false);
            if (!string.Equals(contabilizado, ContabilidadAlbaranesCompra.QueSeContabiliza(albaran), StringComparison.Ordinal))
            {
                anteriores.Add(await _contabilidad.RenovarAsync(albaran, ct).ConfigureAwait(false));
            }
        }

        await _unidad.GuardarCambiosAsync(ct).ConfigureAwait(false);
        if (anteriores.Count > 0)
        {
            await _contabilidad.DespacharAsync(empresaId, anteriores, ct).ConfigureAwait(false);
        }

        foreach (var (albaran, pedidos, _) in valorados.Where(v => !v.SoloPorLoDevuelto))
        {
            await _precios.RegistrarAsync(empresaId, pedidos, albaran, null, ct).ConfigureAwait(false);
        }
    }

    private static LineaAlbaranCompraComando ConSuPrecio(LineaAlbaran l, List<LineaFacturaCompraComando> facturadas)
    {
        var suya = new LineaAlbaranCompraComando(l.Cantidad) { Id = l.Id, AlmacenId = l.AlmacenId, LineaPedidoId = l.LineaPedidoId };
        return facturadas switch
        {
            [] => suya,
            [{ Importe: null } unica] => suya with { PrecioUnitario = unica.PrecioUnitario, Descuento = unica.Descuento, Descuento2 = unica.Descuento2 },

            // Con varios precios en la factura, el medio.
            _ => suya with { PrecioUnitario = Redondeo.PrecioLinea(facturadas.Sum(OrigenesDeFacturaCompra.ImporteDe) / facturadas.Sum(f => f.Cantidad)), Descuento = 0m, Descuento2 = 0m },
        };
    }

    private static Resultado<IReadOnlyList<AlbaranValorado>> No(Error error) => Resultado.Fallo<IReadOnlyList<AlbaranValorado>>(error);
}
