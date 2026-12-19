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

    public ConsultaPagosDocumento(IRepositorioMovimientos movimientos) => _movimientos = movimientos;

    public Task<decimal> TotalPagadoGastoAsync(Guid empresaId, Guid gastoId, CancellationToken ct = default) =>
        _movimientos.SumaAsync(TipoDocumentoTesoreria.Gasto, gastoId, ct);

    public Task<decimal> TotalCobradoFacturaAsync(Guid empresaId, Guid facturaId, CancellationToken ct = default) =>
        _movimientos.SumaAsync(TipoDocumentoTesoreria.Factura, facturaId, ct);
}

/// <summary>
/// Implementa <see cref="IReasignacionCobros"/>: los cobros de la factura rectificada pasan a la
/// rectificativa que la sustituye, con su fecha, importe y método intactos.
/// </summary>
public sealed class ReasignacionCobros : IReasignacionCobros
{
    private readonly IRepositorioMovimientos _movimientos;
    private readonly IUnidadDeTrabajoTesoreria _unidad;

    public ReasignacionCobros(IRepositorioMovimientos movimientos, IUnidadDeTrabajoTesoreria unidad)
    {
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
            await _unidad.GuardarCambiosAsync(ct).ConfigureAwait(false);
        }

        return traspasado;
    }
}
