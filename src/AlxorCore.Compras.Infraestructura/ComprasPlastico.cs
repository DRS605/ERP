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

        var proveedores = await DeOtroEstadoAsync(albaranes.Select(a => a.ProveedorId!.Value), ct).ConfigureAwait(false);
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
                    resultado.Add(new OperacionPlastico(DocumentoPlastico.AlbaranCompra, albaran.Id, albaran.Referencia is { Length: > 0 } suyo ? $"{suyo} (albarán {albaran.NumeroCompleto})" : $"Albarán {albaran.NumeroCompleto}",
                        albaran.FechaSalida ?? albaran.Fecha, productoId, p.Articulo, p.Clave, p.Kg, p.KgNoReciclado, p.Regimen, proveedor.Nombre, proveedor.NifIva ?? proveedor.NifFiscal,
                        FechaFactura: albaran.Facturaciones.Where(f => f.LineaId == linea.Id && facturas.ContainsKey(f.GastoId)).OrderBy(f => f.Orden).Select(f => (DateOnly?)facturas[f.GastoId]).FirstOrDefault()));
                }
            }
        }

        return resultado.Where(o => o.Fecha <= hasta || o.FechaFactura <= hasta).ToList();
    }

    public async Task<IReadOnlyList<OperacionPlastico>> DevolucionesAsync(Guid empresaId, DateOnly desde, DateOnly hasta, CancellationToken ct = default)
    {
        var devoluciones = await _contexto.Devoluciones.AsNoTracking()
            .Where(d => d.EmpresaId == empresaId && d.ProveedorId != null && d.Estado != EstadoDevolucionCompra.Anulada && d.FechaSalida >= desde && d.FechaSalida <= hasta)
            .OrderBy(d => d.FechaSalida).ThenBy(d => d.CreadoEn).AsSplitQuery().ToListAsync(ct).ConfigureAwait(false);
        var proveedores = devoluciones.Count == 0 ? [] : await DeOtroEstadoAsync(devoluciones.Select(d => d.ProveedorId!.Value), ct).ConfigureAwait(false);
        var deFuera = devoluciones.Where(d => proveedores.ContainsKey(d.ProveedorId!.Value)).ToList();
        var albaranes = deFuera.SelectMany(d => d.AlbaranIds).Distinct().ToList();
        var recibido = (await _contexto.Albaranes.AsNoTracking().Where(a => a.EmpresaId == empresaId && albaranes.Contains(a.Id)).AsSplitQuery().ToListAsync(ct).ConfigureAwait(false))
            .SelectMany(a => a.Lineas).Where(l => l.Plastico is not null && l.Cantidad > 0m).ToDictionary(l => l.Id);

        // El plástico es el que se anotó al recibir la mercancía, en proporción a lo que se devuelve.
        return (from d in deFuera
                let proveedor = proveedores[d.ProveedorId!.Value]
                from l in d.Lineas
                let entro = l.LineaAlbaranId is { } linea ? recibido.GetValueOrDefault(linea) : null
                where entro is not null && l.ProductoId is not null
                let p = entro.Plastico!
                select new OperacionPlastico(DocumentoPlastico.DevolucionCompra, d.Id, $"Devolución {d.NumeroCompleto}", d.FechaSalida!.Value, l.ProductoId!.Value, p.Articulo, p.Clave, p.Kg * l.Cantidad / entro.Cantidad,
                    p.KgNoReciclado * l.Cantidad / entro.Cantidad, p.Regimen, proveedor.Nombre, proveedor.NifIva ?? proveedor.NifFiscal, FueraDeEspana: true)).ToList();
    }

    /// <summary>De esos proveedores, los que son de otro país de la UE.</summary>
    private async Task<Dictionary<Guid, ProveedorDto>> DeOtroEstadoAsync(IEnumerable<Guid> ids, CancellationToken ct)
    {
        var proveedores = new Dictionary<Guid, ProveedorDto>();
        foreach (var id in ids.Distinct())
        {
            if (await _proveedores.ObtenerAsync(id, ct).ConfigureAwait(false) is { } ficha && PaisesUe.EsDeOtroEstado(ficha.Pais, ficha.NifIva))
            {
                proveedores[id] = ficha;
            }
        }

        return proveedores;
    }
}
