using AlxorCore.Facturacion.Aplicacion;
using AlxorCore.Facturacion.Dominio;
using Microsoft.EntityFrameworkCore;

namespace AlxorCore.Facturacion.Infraestructura;

internal sealed class ConsultaCargosAcreedor : IConsultaCargosAcreedor
{
    private readonly FacturacionDbContext _contexto;

    public ConsultaCargosAcreedor(FacturacionDbContext contexto) => _contexto = contexto;

    public async Task<IReadOnlyList<CargoDeAcreedor>> ListarAsync(Guid empresaId, DateOnly desde, DateOnly hasta, Guid? acreedorId, bool facturados, bool sinFacturar, CancellationToken ct = default)
    {
        var filas = new List<CargoDeAcreedor>();
        if (facturados)
        {
            var facturas = await FacturasConAcreedor(empresaId).AsNoTracking().Where(f => f.FechaEmision >= desde && f.FechaEmision <= hasta).ToListAsync(ct).ConfigureAwait(false);
            filas.AddRange(facturas.SelectMany(f => CargosDeAcreedores.De(f).Select(i => De(i, f.Id, false, f.NumeroCompleto, f.FechaEmision, f.ClienteId, f.ClienteNombre))));
        }

        if (sinFacturar)
        {
            // Los de otros días también: los de importe fijo de un pedido van con el primero que se facture de él.
            var albaranes = await AlbaranesConAcreedor(empresaId).AsNoTracking().AsSplitQuery().ToListAsync(ct).ConfigureAwait(false);
            var pedidos = albaranes.SelectMany(a => a.PedidoIds).Distinct().ToList();
            var presupuestos = albaranes.SelectMany(a => a.PresupuestoIds).Distinct().ToList();
            var documentos = new DocumentosDeEntregas(
                pedidos.Count == 0 ? [] : await _contexto.PedidosVenta.AsNoTracking().AsSplitQuery().Where(p => p.EmpresaId == empresaId && pedidos.Contains(p.Id)).ToListAsync(ct).ConfigureAwait(false),
                presupuestos.Count == 0 ? [] : await _contexto.Presupuestos.AsNoTracking().AsSplitQuery().Where(p => p.EmpresaId == empresaId && presupuestos.Contains(p.Id)).ToListAsync(ct).ConfigureAwait(false));
            filas.AddRange(CargosDeAcreedores.SinFacturar(albaranes, documentos).Where(x => x.Albaran.Fecha >= desde && x.Albaran.Fecha <= hasta)
                .SelectMany(x => x.Importes.Select(i => De(i, x.Albaran.Id, true, x.Albaran.NumeroCompleto, x.Albaran.Fecha, x.Albaran.ClienteId, x.Albaran.ClienteNombre))));
        }

        return filas.Where(f => acreedorId is null || f.AcreedorId == acreedorId).ToList();
    }

    private static CargoDeAcreedor De(ImporteDeAcreedor i, Guid id, bool esAlbaran, string numero, DateOnly fecha, Guid? clienteId, string cliente) =>
        new(i.Acreedor.Id, i.Acreedor.Nombre, i.Concepto, i.Destino, id, esAlbaran, numero, fecha, clienteId, cliente, i.Importe);

    // Lo que va dentro del precio o del coste está en una columna jsonb, que no se puede mirar desde LINQ: se filtra en SQL para no leer todas las ventas.
    private IQueryable<Factura> FacturasConAcreedor(Guid empresaId) => _contexto.Facturas.FromSqlInterpolated($"""
        SELECT f.* FROM facturacion.factura f
        WHERE f.empresa_id = {empresaId} AND f.estado = 'Emitida' AND NOT f.es_canje
          AND (EXISTS (SELECT 1 FROM facturacion.linea_factura l WHERE l.factura_id = f.id AND (l.acreedor_id IS NOT NULL OR jsonb_path_exists(l.cargos, '$[*].acreedor.id')))
            OR EXISTS (SELECT 1 FROM facturacion.suplido_factura s WHERE s.factura_id = f.id AND s.acreedor_id IS NOT NULL))
        """);

    private IQueryable<AlbaranVenta> AlbaranesConAcreedor(Guid empresaId) => _contexto.AlbaranesVenta.FromSqlInterpolated($"""
        SELECT a.* FROM facturacion.albaran_venta a
        WHERE a.empresa_id = {empresaId} AND a.estado IN ('PendienteValorar', 'PendienteFacturar', 'FacturadoParcial', 'SinFactura')
          AND (EXISTS (SELECT 1 FROM facturacion.linea_cargo_albaran_venta c WHERE c.albaran_venta_id = a.id AND c.acreedor_id IS NOT NULL)
            OR EXISTS (SELECT 1 FROM facturacion.linea_albaran_venta l WHERE l.albaran_venta_id = a.id AND (jsonb_path_exists(l.cargos, '$[*].acreedor.id')
              OR EXISTS (SELECT 1 FROM facturacion.linea_cargo_pedido_venta c WHERE c.pedido_venta_id = l.pedido_id AND c.acreedor_id IS NOT NULL)
              OR EXISTS (SELECT 1 FROM facturacion.linea_cargo_presupuesto c WHERE c.presupuesto_id = l.presupuesto_id AND c.acreedor_id IS NOT NULL))))
        """);
}
