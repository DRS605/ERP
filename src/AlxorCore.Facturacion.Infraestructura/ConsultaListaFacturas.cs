using AlxorCore.Facturacion.Aplicacion;
using AlxorCore.Facturacion.Dominio;
using AlxorCore.Nucleo.Comun;
using Microsoft.EntityFrameworkCore;

namespace AlxorCore.Facturacion.Infraestructura;

/// <summary>
/// La lista de facturas emitidas. Lo cobrado se lee de los movimientos de Tesorería en la misma consulta, que es la única forma de filtrar en la
/// base de datos por lo que falta por cobrar: solo lectura, y con la misma separación por empresa que sus tablas.
/// </summary>
internal sealed class ConsultaListaFacturas : IConsultaListaFacturas
{
    private readonly FacturacionDbContext _contexto;

    private readonly IConsultaVerifactu _verifactu;

    public ConsultaListaFacturas(FacturacionDbContext contexto, IConsultaVerifactu verifactu) => (_contexto, _verifactu) = (contexto, verifactu);

    private sealed record CobroApuntado(Guid FacturaId, decimal Importe, decimal? EnDivisa);

    private sealed record CobroDePlazo(Guid FacturaId, int Vencimiento, decimal Importe);

    public async Task<ListaFacturasDto> ListarAsync(Guid empresaId, FiltroListaFacturas filtro, DateOnly hoy, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(filtro);
        var facturas = _contexto.Facturas.AsNoTracking().Where(f => f.EmpresaId == empresaId
            && (filtro.Desde == null || f.FechaEmision >= filtro.Desde)
            && (filtro.Hasta == null || f.FechaEmision <= filtro.Hasta)
            && (filtro.ClienteId == null || f.ClienteId == filtro.ClienteId)
            && (filtro.ComercialId == null || f.ComercialId == filtro.ComercialId)
            && (filtro.RecurrenteId == null || f.FacturaRecurrenteId == filtro.RecurrenteId)
            && (filtro.Tipo == null || f.TipoFactura == filtro.Tipo));
        if (filtro.SinEnviar)
        {
            // Un ticket se da en mano.
            facturas = facturas.Where(f => f.EnviadaEn == null && f.Estado == EstadoFactura.Emitida && f.TipoFactura != TipoFactura.Simplificada);
        }

        if (!string.IsNullOrWhiteSpace(filtro.Texto))
        {
            var patron = $"%{RepositorioPedidosVenta.Literal(filtro.Texto.Trim())}%";
            facturas = facturas.Where(f => EF.Functions.ILike(f.NumeroCompleto, patron, "\\")
                || EF.Functions.ILike(f.ClienteNombre, patron, "\\")
                || (f.ClienteNif != null && EF.Functions.ILike(f.ClienteNif, patron, "\\"))
                || (f.Referencia != null && EF.Functions.ILike(f.Referencia, patron, "\\"))
                || (f.CanjeadaEnNumero != null && EF.Functions.ILike(f.CanjeadaEnNumero, patron, "\\"))
                || (f.EsCanje && _contexto.Facturas.Any(t => t.CanjeadaEnId == f.Id && EF.Functions.ILike(t.NumeroCompleto, patron, "\\")))
                || f.Lineas.Any(l => l.EntregadoAId != null && EF.Functions.ILike(l.EntregadoANombre!, patron, "\\"))
                || f.Lineas.Any(l => EF.Functions.ILike(l.Descripcion, patron, "\\")
                    || (l.PedidoNumero != null && EF.Functions.ILike(l.PedidoNumero, patron, "\\"))
                    || (l.AlbaranNumero != null && EF.Functions.ILike(l.AlbaranNumero, patron, "\\"))
                    || (l.PresupuestoNumero != null && EF.Functions.ILike(l.PresupuestoNumero, patron, "\\"))
                    || (l.SuReferencia != null && EF.Functions.ILike(l.SuReferencia, patron, "\\")))
                || f.Suplidos.Any(s => EF.Functions.ILike(s.Concepto, patron, "\\") || (s.Justificante != null && EF.Functions.ILike(s.Justificante, patron, "\\"))));
        }

        var cobros = _contexto.Database.SqlQuery<CobroApuntado>($"""
            SELECT documento_id AS "FacturaId", importe AS "Importe", importe_divisa AS "EnDivisa" FROM tesoreria.movimiento WHERE empresa_id = {empresaId} AND tipo_documento = 'Factura'
            """);
        var filas = facturas.Select(f => new
        {
            Factura = f,
            Cobrado = cobros.Where(c => c.FacturaId == f.Id).Sum(c => (decimal?)c.Importe) ?? 0m,
            CobradoDivisa = cobros.Where(c => c.FacturaId == f.Id).Sum(c => c.EnDivisa) ?? 0m,
            // Un ticket, o una factura de antes de que tuvieran vencimientos, vence de una vez.
            Vencido = f.Vencimientos.Any() ? f.Vencimientos.Where(v => v.Fecha < hoy).Sum(v => (decimal?)v.Importe) ?? 0m : f.FechaVencimiento < hoy ? f.Total : 0m,
        });
        if (filtro.Situacion is SituacionFactura.PorCobrar or SituacionFactura.Vencida or SituacionFactura.Cobrada or SituacionFactura.AFavor)
        {
            filas = filas.Where(x => !x.Factura.EsCanje);
        }

        filas = filtro.Situacion switch
        {
            SituacionFactura.PorCobrar => filas.Where(x => x.Factura.Estado == EstadoFactura.Emitida && x.Factura.Total > x.Cobrado),
            SituacionFactura.Vencida => filas.Where(x => x.Factura.Estado == EstadoFactura.Emitida && x.Factura.Total > x.Cobrado && x.Vencido > x.Cobrado),
            // En otra moneda manda lo pagado en la suya.
            SituacionFactura.Cobrada => filas.Where(x => x.Factura.Estado == EstadoFactura.Emitida && x.Factura.Total <= x.Cobrado
                && (x.Factura.TotalDivisa == null ? x.Factura.Total == x.Cobrado : x.Factura.TotalDivisa >= x.CobradoDivisa)),
            SituacionFactura.AFavor => filas.Where(x => x.Factura.Estado == EstadoFactura.Emitida && x.Factura.Total < x.Cobrado
                && (x.Factura.TotalDivisa == null || x.Factura.TotalDivisa < x.CobradoDivisa)),
            SituacionFactura.Rectificada => filas.Where(x => x.Factura.Estado == EstadoFactura.Rectificada),
            SituacionFactura.Anulada => filas.Where(x => x.Factura.Estado == EstadoFactura.Anulada),
            SituacionFactura.EnTickets => filas.Where(x => x.Factura.EsCanje && x.Factura.Estado == EstadoFactura.Emitida),
            _ => filas,
        };

        var elegidas = await filas
            .OrderByDescending(x => x.Factura.FechaEmision).ThenByDescending(x => x.Factura.CreadoEn).ThenBy(x => x.Factura.Id)
            .Take(FiltroListaFacturas.Maximo + 1)
            .Select(x => new
            {
                x.Factura.Id, x.Factura.NumeroCompleto, x.Factura.TipoFactura, x.Factura.Estado, x.Factura.FechaEmision, x.Factura.FechaOperacion, x.Factura.FechaVencimiento,
                x.Factura.ClienteId, x.Factura.ClienteNombre, x.Factura.ClienteNif, x.Factura.BaseImponible, x.Factura.Total, x.Factura.FormaPagoNombre, x.Factura.ComercialNombre,
                x.Factura.Referencia, x.Factura.EnviadaEn, x.Factura.Divisa, x.Factura.TotalDivisa, x.Cobrado, x.CobradoDivisa, x.Factura.Rectificadas, x.Factura.CausaRectificacion, x.Factura.VuelveARepercutirId,
                x.Factura.EsCanje, x.Factura.Canjeados, x.Factura.CanjeadaEnNumero,
                Vencimientos = x.Factura.Vencimientos.Select(v => new VencimientoFacturaDto(v.Numero, v.Fecha, v.Importe, v.ImporteDivisa)).ToList(),
                Origenes = x.Factura.Lineas.Where(l => l.PedidoNumero != null || l.AlbaranNumero != null || l.PresupuestoNumero != null).OrderBy(l => l.Orden)
                    .Select(l => new { l.PedidoNumero, l.AlbaranNumero, l.PresupuestoNumero, l.EntregadoANombre }).ToList(),
            })
            .AsSplitQuery().ToListAsync(ct).ConfigureAwait(false);

        // Lo que se cobró de un plazo concreto, que lo salda a él y no al que vence antes.
        var conPlazos = elegidas.Where(f => f.Vencimientos.Count > 1 && f.Cobrado != 0m).Select(f => f.Id).ToArray();
        var asignado = (conPlazos.Length == 0 ? [] : await _contexto.Database.SqlQuery<CobroDePlazo>($"""
            SELECT documento_id AS "FacturaId", numero_vencimiento AS "Vencimiento", sum(importe) AS "Importe" FROM tesoreria.movimiento
            WHERE empresa_id = {empresaId} AND tipo_documento = 'Factura' AND numero_vencimiento IS NOT NULL AND documento_id = ANY({conPlazos}) GROUP BY documento_id, numero_vencimiento
            """).ToListAsync(ct).ConfigureAwait(false)).ToLookup(c => c.FacturaId);
        var correcciones = await CorreccionesDe.IdsAsync(_contexto, empresaId, elegidas.Select(f => f.Id).ToList(), ct).ConfigureAwait(false);
        var corrigen = correcciones.Count == 0 ? null
            : (await _contexto.Facturas.AsNoTracking().Where(f => correcciones.Contains(f.Id)).OrderBy(f => f.CreadoEn).Select(f => new { f.NumeroCompleto, f.Rectificadas, f.CausaRectificacion, f.VuelveARepercutirId }).ToListAsync(ct).ConfigureAwait(false))
                .SelectMany(c => c.Rectificadas.Select(r => (r.Id, c.NumeroCompleto, DeImpago: ReglasRectificacion.EsDeImpago(c.CausaRectificacion), DeNuevo: c.VuelveARepercutirId is not null))).ToLookup(c => c.Id);
        var registros = await _verifactu.SituacionesAsync(elegidas.Select(f => f.Id).ToList(), ct).ConfigureAwait(false);
        return new ListaFacturasDto(elegidas.Take(FiltroListaFacturas.Maximo).Select(f =>
        {
            var vale = f.Estado == EstadoFactura.Emitida;
            var pendienteDivisa = f.TotalDivisa is not { } total ? (decimal?)null : vale ? total - f.CobradoDivisa : 0m;
            var pendiente = !vale || f.EsCanje || pendienteDivisa == 0m ? 0m : f.Total - f.Cobrado;
            var proximo = pendiente <= 0m ? null : CarteraMultiplazo
                .PendientePorVencimiento(f.Id, f.Total, f.FechaVencimiento, f.Cobrado, new Dictionary<Guid, IReadOnlyList<VencimientoFacturaDto>> { [f.Id] = f.Vencimientos },
                    asignado: PagadoPorPlazo.Nada with { Euros = asignado[f.Id].ToDictionary(a => a.Vencimiento, a => a.Importe) })
                .Where(v => v.Pendiente > 0m).Select(v => (DateOnly?)v.Fecha).FirstOrDefault();
            return new FacturaEnLista(f.Id, f.NumeroCompleto, f.TipoFactura.ToString(), f.FechaEmision, f.FechaOperacion, f.ClienteId, f.ClienteNombre, f.ClienteNif,
                f.EsCanje && vale ? SituacionFactura.EnTickets : CobroDeFactura.Situacion(f.Estado.ToString(), pendiente, proximo < hoy), f.BaseImponible, f.Total, f.Cobrado, pendiente, proximo, f.FormaPagoNombre, f.ComercialNombre,
                f.Referencia, f.EnviadaEn,
                f.Origenes.Select(o => o.PedidoNumero).OfType<string>().Distinct(StringComparer.Ordinal).ToList(),
                f.Origenes.Select(o => o.AlbaranNumero).OfType<string>().Distinct(StringComparer.Ordinal).ToList())
            {
                Presupuestos = f.Origenes.Select(o => o.PresupuestoNumero).OfType<string>().Distinct(StringComparer.Ordinal).ToList(),
                Divisa = f.Divisa,
                TotalDivisa = f.TotalDivisa,
                PendienteDivisa = pendienteDivisa,
                Corrige = f.Rectificadas.Select(r => r.Numero).ToList(),
                Tickets = f.Canjeados.Select(t => t.Numero).ToList(),
                CanjeadaEn = f.CanjeadaEnNumero,
                CorregidaPor = corrigen?[f.Id].Where(c => !c.DeImpago).Select(c => c.NumeroCompleto).ToList() ?? [],
                IvaRecuperadoCon = corrigen?[f.Id].Where(c => c.DeImpago && !c.DeNuevo).Select(c => c.NumeroCompleto).ToList() ?? [],
                IvaRepercutidoCon = corrigen?[f.Id].Where(c => c.DeNuevo).Select(c => c.NumeroCompleto).ToList() ?? [],
                RecuperaIva = ReglasRectificacion.EsDeImpago(f.CausaRectificacion) ? f.VuelveARepercutirId is null : null,
                EntregadoA = f.Origenes.Select(o => o.EntregadoANombre).OfType<string>().Distinct(StringComparer.Ordinal).ToList(),
                Registro = registros.GetValueOrDefault(f.Id),
            };
        }).ToList(), elegidas.Count > FiltroListaFacturas.Maximo);
    }
}
