using AlxorCore.Compras.Dominio;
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
            .Where(a => a.EmpresaId == empresaId && a.ProveedorId != null && a.Estado != EstadoAlbaranCompra.Anulado && a.Lineas.Any(l => l.Plastico != null))
            .OrderBy(a => a.Fecha).ThenBy(a => a.Numero)
            .AsSplitQuery().ToListAsync(ct).ConfigureAwait(false);
        if (albaranes.Count == 0)
        {
            return [];
        }

        var proveedores = new Dictionary<Guid, ProveedorDto>();
        foreach (var id in albaranes.Select(a => a.ProveedorId!.Value).Distinct())
        {
            if (await _proveedores.ObtenerAsync(id, ct).ConfigureAwait(false) is { } ficha && PaisesUe.EsDeOtroEstado(ficha.Pais, ficha.NifIva))
            {
                proveedores[id] = ficha;
            }
        }

        var deFuera = albaranes.Where(a => proveedores.ContainsKey(a.ProveedorId!.Value)).ToList();
        var facturas = await _gastos.FechasAsync(empresaId, deFuera.SelectMany(a => a.GastoIds).Distinct().ToList(), ct).ConfigureAwait(false);
        var resultado = new List<OperacionPlastico>();
        foreach (var albaran in deFuera)
        {
            var proveedor = proveedores[albaran.ProveedorId!.Value];
            foreach (var linea in albaran.Lineas)
            {
                if (linea is { Plastico: { } p, ProductoId: { } productoId })
                {
                    resultado.Add(new OperacionPlastico(DocumentoPlastico.AlbaranCompra, linea.PedidoId ?? albaran.Id, albaran.Referencia is { Length: > 0 } suyo ? $"{suyo} (albarán {albaran.NumeroCompleto})" : $"Albarán {albaran.NumeroCompleto}",
                        albaran.FechaSalida ?? albaran.Fecha, productoId, p.Articulo, p.Clave, p.Kg, p.KgNoReciclado, p.Regimen, proveedor.Nombre, proveedor.NifIva ?? proveedor.NifFiscal,
                        FechaFactura: albaran.Facturaciones.Where(f => f.LineaId == linea.Id && facturas.ContainsKey(f.GastoId)).OrderBy(f => f.Orden).Select(f => (DateOnly?)facturas[f.GastoId]).FirstOrDefault()));
                }
            }
        }

        return resultado.Where(o => o.Fecha <= hasta || o.FechaFactura <= hasta).ToList();
    }
}
