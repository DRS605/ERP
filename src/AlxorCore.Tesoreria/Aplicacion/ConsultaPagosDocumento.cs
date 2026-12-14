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
}
