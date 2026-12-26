using AlxorCore.Gastos.Aplicacion;
using AlxorCore.Gastos.Dominio;
using AlxorCore.Nucleo.Comun;
using Microsoft.EntityFrameworkCore;

namespace AlxorCore.Gastos.Infraestructura;

/// <summary>
/// La lista de facturas de compra. Lo pagado se lee de los movimientos de Tesorería en la misma consulta, que es la única forma de filtrar en la base de datos por lo que falta por
/// pagar: solo lectura, y con la misma separación por empresa que sus tablas.
/// </summary>
internal sealed class ConsultaFacturasCompra : IConsultaFacturasCompra
{
    private readonly GastosDbContext _contexto;

    public ConsultaFacturasCompra(GastosDbContext contexto) => _contexto = contexto;

    private sealed record PagoApuntado(Guid GastoId, decimal Importe);

    private sealed record PagoDePlazo(Guid GastoId, int Vencimiento, decimal Importe);

    private sealed record ConDua(Guid FacturaId);

    /// <summary>De unas facturas, las de importación que no están en ninguna declaración.</summary>
    internal static IQueryable<Gasto> SinDua(GastosDbContext contexto, Guid empresaId, IQueryable<Gasto> facturas)
    {
        var despachadas = contexto.Database.SqlQuery<ConDua>($"""
            SELECT (f ->> 'facturaId')::uuid AS "FacturaId" FROM gastos.gasto d CROSS JOIN LATERAL jsonb_array_elements(d.dua -> 'facturas') f
            WHERE d.empresa_id = {empresaId} AND d.dua IS NOT NULL AND d.estado <> 'Anulado'
            """);
        return facturas.Where(g => g.Importacion && g.Rectificacion == null && g.Estado != EstadoGasto.Anulado && !despachadas.Any(d => d.FacturaId == g.Id));
    }

    public async Task<ListaFacturasCompraDto> ListarAsync(Guid empresaId, FiltroFacturasCompra filtro, DateOnly hoy, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(filtro);
        DocumentoExpedido? documento = Enum.TryParse<DocumentoExpedido>(filtro.Documento, ignoreCase: true, out var suyo) ? suyo : null;
        var expedido = string.Equals(filtro.Documento, "Expedido", StringComparison.OrdinalIgnoreCase);
        var facturas = _contexto.Gastos.AsNoTracking().Where(g => g.EmpresaId == empresaId
            && (filtro.Desde == null || g.Fecha >= filtro.Desde)
            && (filtro.Hasta == null || g.Fecha <= filtro.Hasta)
            && (filtro.ProveedorId == null || g.ProveedorId == filtro.ProveedorId)
            && (documento == null || g.DocumentoExpedido == documento)
            && (!expedido || g.DocumentoExpedido != null)
            && (filtro.Rectificativas == null || g.Rectificacion != null == filtro.Rectificativas)
            && (!filtro.SinFirmar || (g.DocumentoExpedido != null && g.FirmadoEn == null && g.Estado != EstadoGasto.Anulado))
            && (!filtro.SinAdjunto || (g.DocumentoExpedido == null && g.Estado != EstadoGasto.Anulado && !_contexto.Adjuntos.Any(a => a.GastoId == g.Id))));
        if (filtro.SinDua)
        {
            facturas = SinDua(_contexto, empresaId, facturas);
        }

        if (!string.IsNullOrWhiteSpace(filtro.Texto))
        {
            var patron = $"%{filtro.Texto.Trim().Replace("\\", "\\\\", StringComparison.Ordinal).Replace("%", "\\%", StringComparison.Ordinal).Replace("_", "\\_", StringComparison.Ordinal)}%";
            facturas = facturas.Where(g => EF.Functions.ILike(g.Serie + g.Ejercicio.ToString() + "/" + g.Numero.ToString().PadLeft(5, '0'), patron, "\\")
                || EF.Functions.ILike(g.Concepto, patron, "\\")
                || (g.ProveedorTexto != null && EF.Functions.ILike(g.ProveedorTexto, patron, "\\"))
                || (g.NumeroFacturaProveedor != null && EF.Functions.ILike(g.NumeroFacturaProveedor, patron, "\\"))
                || (g.ProveedorNif != null && EF.Functions.ILike(g.ProveedorNif, patron, "\\"))
                || g.Lineas.Any(l => EF.Functions.ILike(l.Descripcion, patron, "\\") || (l.ReferenciaProveedor != null && EF.Functions.ILike(l.ReferenciaProveedor, patron, "\\"))
                    || (l.OrigenDocumento != null && EF.Functions.ILike(l.OrigenDocumento, patron, "\\"))));
        }

        var pagos = _contexto.Database.SqlQuery<PagoApuntado>($"""
            SELECT documento_id AS "GastoId", importe AS "Importe" FROM tesoreria.movimiento WHERE empresa_id = {empresaId} AND tipo_documento = 'Gasto'
            """);
        var filas = facturas.Select(g => new
        {
            Factura = g,
            Pagado = pagos.Where(p => p.GastoId == g.Id).Sum(p => (decimal?)p.Importe) ?? 0m,
            // Una de antes de que tuvieran plazos vence de una vez.
            Vencido = g.Vencimientos.Any() ? g.Vencimientos.Where(v => v.Fecha < hoy).Sum(v => (decimal?)v.Importe) ?? 0m : g.FechaVencimiento < hoy ? g.Total : 0m,
        });
        filas = filtro.Situacion switch
        {
            SituacionFacturaCompra.PendienteAprobacion => filas.Where(x => x.Factura.Estado == EstadoGasto.PendienteAprobacion),
            SituacionFacturaCompra.Anulada => filas.Where(x => x.Factura.Estado == EstadoGasto.Anulado),
            SituacionFacturaCompra.PorPagar => filas.Where(x => x.Factura.Estado == EstadoGasto.Registrado && x.Factura.Total > x.Pagado),
            SituacionFacturaCompra.Vencida => filas.Where(x => x.Factura.Estado == EstadoGasto.Registrado && x.Factura.Total > x.Pagado && x.Vencido > x.Pagado),
            SituacionFacturaCompra.Pagada => filas.Where(x => x.Factura.Estado == EstadoGasto.Registrado && x.Factura.Total == x.Pagado),
            SituacionFacturaCompra.AFavor => filas.Where(x => x.Factura.Estado == EstadoGasto.Registrado && x.Factura.Total < x.Pagado),
            _ => filas,
        };

        var elegidas = await filas.OrderByDescending(x => x.Factura.Fecha).ThenByDescending(x => x.Factura.CreadoEn).ThenBy(x => x.Factura.Id).Take(FiltroFacturasCompra.Maximo + 1)
            .Select(x => new
            {
                x.Factura.Id, x.Factura.Serie, x.Factura.Ejercicio, x.Factura.Numero, x.Factura.NumeroFacturaProveedor, x.Factura.Fecha, x.Factura.FechaFactura, x.Factura.FechaVencimiento, x.Factura.ProveedorId,
                x.Factura.ProveedorTexto, x.Factura.ProveedorNif, x.Factura.Concepto, x.Factura.Estado, x.Factura.BaseImponible, x.Factura.Total, x.Factura.Divisa, x.Factura.TotalDivisa,
                x.Factura.DocumentoExpedido, x.Factura.FirmadoEn, x.Pagado, Rectificativa = x.Factura.Rectificacion != null, Dua = x.Factura.Dua != null,
                Plazos = x.Factura.Vencimientos.OrderBy(v => v.Fecha).ThenBy(v => v.Numero).Select(v => new { v.Numero, v.Fecha, v.Importe }).ToList(),
                Documentos = x.Factura.Lineas.Where(l => l.OrigenDocumento != null).OrderBy(l => l.Orden).Select(l => l.OrigenDocumento!).ToList(),
                Adjuntos = _contexto.Adjuntos.Count(a => a.GastoId == x.Factura.Id),
            })
            .AsSplitQuery().ToListAsync(ct).ConfigureAwait(false);

        // Lo que se pagó de un plazo concreto, que lo salda a él y no al que vence antes.
        var conPlazos = elegidas.Where(g => g.Plazos.Count > 1 && g.Pagado != 0m).Select(g => g.Id).ToArray();
        var asignado = (conPlazos.Length == 0 ? [] : await _contexto.Database.SqlQuery<PagoDePlazo>($"""
            SELECT documento_id AS "GastoId", numero_vencimiento AS "Vencimiento", sum(importe) AS "Importe" FROM tesoreria.movimiento
            WHERE empresa_id = {empresaId} AND tipo_documento = 'Gasto' AND numero_vencimiento IS NOT NULL AND documento_id = ANY({conPlazos}) GROUP BY documento_id, numero_vencimiento
            """).ToListAsync(ct).ConfigureAwait(false)).ToLookup(p => p.GastoId);
        return new ListaFacturasCompraDto(elegidas.Take(FiltroFacturasCompra.Maximo).Select(g =>
        {
            var pendiente = g.Estado == EstadoGasto.Anulado ? 0m : g.Total - g.Pagado;
            DateOnly? proximo = null;
            if (pendiente > 0m)
            {
                var plazos = g.Plazos.Count > 0 ? g.Plazos.Select(p => new PlazoPendiente(p.Numero, p.Fecha, p.Importe)) : [new PlazoPendiente(1, g.FechaVencimiento, g.Total)];
                proximo = RepartoPlazos.Pendiente(plazos, g.Pagado, asignado[g.Id].ToDictionary(a => a.Vencimiento, a => a.Importe)).Where(p => p.Importe > 0m).Select(p => (DateOnly?)p.Fecha).FirstOrDefault();
            }

            return new FacturaCompraEnLista(g.Id, Gasto.NumeroDe(g.Serie, g.Ejercicio, g.Numero), g.NumeroFacturaProveedor, g.Fecha, g.FechaFactura, g.ProveedorId, g.ProveedorTexto, g.ProveedorNif, g.Concepto,
                PagoDeFactura.Situacion(g.Estado.ToString(), pendiente, proximo < hoy), g.BaseImponible, g.Total, g.Pagado, pendiente, proximo, g.Divisa, g.TotalDivisa, g.DocumentoExpedido?.ToString(), g.FirmadoEn,
                g.Documentos.Distinct(StringComparer.Ordinal).ToList(), g.Adjuntos) { Rectificativa = g.Rectificativa, Dua = g.Dua };
        }).ToList(), elegidas.Count > FiltroFacturasCompra.Maximo);
    }
}
