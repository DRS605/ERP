using AlxorCore.Nucleo.Aplicacion;
using AlxorCore.Tesoreria.Dominio;

namespace AlxorCore.Tesoreria.Aplicacion;

/// <summary>
/// Implementa el puerto transversal <see cref="IConsultaPagosDocumento"/> sobre los movimientos de
/// Tesorería: devuelve cuánto se ha pagado de un gasto. Permite a otros módulos (p. ej. Gastos)
/// comprobar si un documento tiene pagos sin depender de Tesorería.
/// </summary>
public sealed class ConsultaPagosDocumento : IConsultaPagosDocumento
{
    private readonly IRepositorioMovimientos _movimientos;
    private readonly IRepositorioRemesas _remesas;

    public ConsultaPagosDocumento(IRepositorioMovimientos movimientos, IRepositorioRemesas remesas)
    {
        _movimientos = movimientos;
        _remesas = remesas;
    }

    public Task<decimal> TotalPagadoGastoAsync(Guid empresaId, Guid gastoId, CancellationToken ct = default) =>
        _movimientos.SumaAsync(TipoDocumentoTesoreria.Gasto, gastoId, ct);

    public Task<decimal> TotalCobradoFacturaAsync(Guid empresaId, Guid facturaId, CancellationToken ct = default) =>
        _movimientos.SumaAsync(TipoDocumentoTesoreria.Factura, facturaId, ct);

    public async Task<int?> RemesaPendienteFacturaAsync(Guid empresaId, Guid facturaId, CancellationToken ct = default) =>
        (await _remesas.LineasVivasAsync(empresaId, [facturaId], ct).ConfigureAwait(false))
            .Where(l => l.Tipo == TipoDocumentoTesoreria.Factura && l.PorCargar)
            .Select(l => (int?)l.RemesaNumero)
            .FirstOrDefault();

    public async Task<int?> RemesaPendienteGastoAsync(Guid empresaId, Guid gastoId, CancellationToken ct = default) =>
        (await _remesas.LineasVivasAsync(empresaId, [gastoId], ct).ConfigureAwait(false))
            .Where(l => l.Tipo == TipoDocumentoTesoreria.Gasto && l.PorCargar)
            .Select(l => (int?)l.RemesaNumero)
            .FirstOrDefault();

    public async Task<IReadOnlyCollection<int>> PlazosEnRemesaAsync(Guid empresaId, Guid facturaId, CancellationToken ct = default) =>
        (await _remesas.LineasVivasAsync(empresaId, [facturaId], ct).ConfigureAwait(false))
            .Where(l => l.Tipo == TipoDocumentoTesoreria.Factura && l.EstadoRemesa != EstadoRemesa.Anulada)
            .Select(l => l.NumeroVencimiento)
            .Distinct()
            .ToList();
}

/// <summary>
/// Implementa <see cref="IReasignacionCobros"/>: los cobros de la factura rectificada pasan a la
/// rectificativa que la sustituye, con su fecha, importe y método intactos.
/// </summary>
public sealed class ReasignacionCobros : IReasignacionCobros
{
    private readonly IRepositorioMovimientos _movimientos;
    private readonly IRepositorioOperaciones _operaciones;
    private readonly LectorDocumentos _documentos;
    private readonly IUnidadDeTrabajoTesoreria _unidad;

    public ReasignacionCobros(IRepositorioMovimientos movimientos, IRepositorioOperaciones operaciones, LectorDocumentos documentos, IUnidadDeTrabajoTesoreria unidad)
    {
        (_operaciones, _documentos) = (operaciones, documentos);
        _movimientos = movimientos;
        _unidad = unidad;
    }

    public async Task<decimal> ReasignarCobrosFacturaAsync(Guid empresaId, Guid facturaOrigenId, Guid facturaDestinoId, CancellationToken ct = default)
    {
        var cobros = await _movimientos.ListarAsync(TipoDocumentoTesoreria.Factura, facturaOrigenId, ct).ConfigureAwait(false);
        var traspasado = 0m;
        foreach (var cobro in cobros.Where(m => m.EmpresaId == empresaId && m.Sentido == SentidoMovimiento.Cobro))
        {
            cobro.ReasignarDocumento(facturaDestinoId);
            traspasado += cobro.Importe;
        }

        if (traspasado != 0m)
        {
            var numero = (await _documentos.LeerAsync(empresaId, TipoDocumentoTesoreria.Factura, facturaDestinoId, ct).ConfigureAwait(false))?.Numero;
            foreach (var operacion in await _operaciones.PorIdAsync(cobros.Select(m => m.OperacionId).OfType<Guid>().Distinct().ToList(), ct).ConfigureAwait(false))
            {
                operacion.Reasignar(facturaOrigenId, facturaDestinoId, numero);
            }

            await _unidad.GuardarCambiosAsync(ct).ConfigureAwait(false);
        }

        return traspasado;
    }
}
