using AlxorCore.Gastos.Aplicacion;
using AlxorCore.Nucleo.Aplicacion;
using AlxorCore.Nucleo.Comun;
using AlxorCore.Terceros.Aplicacion;
using Microsoft.EntityFrameworkCore;

namespace AlxorCore.Compras.Infraestructura;

/// <summary>El plástico de lo que se recibe de proveedores de otros países de la UE, para la declaración del impuesto sobre los envases.</summary>
internal sealed class ComprasPlastico : IComprasPlastico
{
    private readonly ComprasDbContext _contexto;
    private readonly IConsultaProveedores _proveedores;
    private readonly IConsultaFechasGasto _gastos;

    public ComprasPlastico(ComprasDbContext contexto, IConsultaProveedores proveedores, IConsultaFechasGasto gastos)
    {
        _contexto = contexto;
        _proveedores = proveedores;
        _gastos = gastos;
    }

    public async Task<IReadOnlyList<OperacionPlastico>> AdquisicionesAsync(Guid empresaId, DateOnly hasta, CancellationToken ct = default)
    {
        // Todas: cuenta cuándo salió o se facturó la mercancía, no el día en que se apuntó la entrada, que puede ser de otro trimestre.
        var albaranes = await _contexto.Albaranes.AsNoTracking()
            .Where(a => a.EmpresaId == empresaId && a.Lineas.Any(l => l.Plastico != null))
            .OrderBy(a => a.Fecha).ThenBy(a => a.Numero)
            .ToListAsync(ct).ConfigureAwait(false);
        if (albaranes.Count == 0)
        {
            return [];
        }

        var idsPedido = albaranes.Select(a => a.PedidoId).Distinct().ToList();
        var pedidos = await _contexto.Pedidos.AsNoTracking().Where(p => idsPedido.Contains(p.Id)).AsSplitQuery().ToDictionaryAsync(p => p.Id, ct).ConfigureAwait(false);
        var proveedores = new Dictionary<Guid, ProveedorDto>();
        foreach (var id in pedidos.Values.Where(p => p.ProveedorId is not null).Select(p => p.ProveedorId!.Value).Distinct())
        {
            if (await _proveedores.ObtenerAsync(id, ct).ConfigureAwait(false) is { } ficha && PaisesUe.EsDeOtroEstado(ficha.Pais, ficha.NifIva))
            {
                proveedores[id] = ficha;
            }
        }

        var deFuera = pedidos.Values.Where(p => p.ProveedorId is { } id && proveedores.ContainsKey(id)).Select(p => p.Id).ToHashSet();
        var facturas = await FacturasAsync(empresaId, pedidos.Values.Where(p => deFuera.Contains(p.Id)), ct).ConfigureAwait(false);
        var recibido = new Dictionary<Guid, decimal>();
        var resultado = new List<OperacionPlastico>();
        foreach (var albaran in albaranes.Where(a => deFuera.Contains(a.PedidoId)))
        {
            var proveedor = proveedores[pedidos[albaran.PedidoId].ProveedorId!.Value];
            foreach (var linea in albaran.Lineas)
            {
                var antes = recibido.GetValueOrDefault(linea.LineaPedidoId);
                recibido[linea.LineaPedidoId] = antes + linea.Cantidad;
                if (linea is { Plastico: { } p, ProductoId: { } productoId })
                {
                    resultado.Add(new OperacionPlastico(DocumentoPlastico.AlbaranCompra, albaran.PedidoId, albaran.Referencia is { Length: > 0 } suyo ? $"{suyo} (albarán {albaran.NumeroCompleto})" : $"Albarán {albaran.NumeroCompleto}",
                        albaran.FechaSalida ?? albaran.Fecha, productoId, p.Articulo, p.Clave, p.Kg, p.KgNoReciclado, p.Regimen, proveedor.Nombre, proveedor.NifIva ?? proveedor.NifFiscal,
                        FechaFactura: FechaDe(facturas.GetValueOrDefault(linea.LineaPedidoId), antes)));
                }
            }
        }

        return resultado.Where(o => o.Fecha <= hasta || o.FechaFactura <= hasta).ToList();
    }

    /// <summary>Las facturas de cada línea de pedido, en el orden en que se registraron: su fecha y cuánto facturan.</summary>
    private async Task<Dictionary<Guid, List<(DateOnly Fecha, decimal Cantidad)>>> FacturasAsync(Guid empresaId, IEnumerable<Dominio.PedidoCompra> pedidos, CancellationToken ct)
    {
        var facturaciones = pedidos.SelectMany(p => p.Facturaciones).OrderBy(f => f.Orden).ToList();
        var fechas = await _gastos.FechasAsync(empresaId, facturaciones.Select(f => f.GastoId).Distinct().ToList(), ct).ConfigureAwait(false);
        return facturaciones.Where(f => f.LineaPedidoId is not null && fechas.ContainsKey(f.GastoId)).GroupBy(f => f.LineaPedidoId!.Value)
            .ToDictionary(g => g.Key, g => g.Select(f => (fechas[f.GastoId], f.Cantidad)).ToList());
    }

    /// <summary>La factura que lleva lo recibido a partir de esa cantidad: la primera en la que ya cabe.</summary>
    private static DateOnly? FechaDe(List<(DateOnly Fecha, decimal Cantidad)>? facturas, decimal antes)
    {
        var acumulado = 0m;
        foreach (var (fecha, cantidad) in facturas ?? [])
        {
            acumulado += cantidad;
            if (acumulado > antes)
            {
                return fecha;
            }
        }

        return null;
    }
}
