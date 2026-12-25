using AlxorCore.Gastos.Aplicacion;
using AlxorCore.Nucleo.Aplicacion;
using AlxorCore.Nucleo.Comun;
using AlxorCore.Tesoreria.Dominio;

namespace AlxorCore.Tesoreria.Aplicacion;

/// <summary>
/// Calcula el riesgo vivo de un tercero sumando el pendiente (total − liquidado) de sus documentos.
/// Implementa el puerto compartido <see cref="IConsultaRiesgo"/>; el de clientes lo delega en
/// <see cref="CalculoRiesgoClientes"/>, que además suma lo pendiente de facturar.
/// </summary>
public sealed class ConsultaRiesgo : IConsultaRiesgo
{
    private readonly IConsultaGastos _gastos;
    private readonly IRepositorioMovimientos _movimientos;
    private readonly IRepositorioCarteraInicial _cartera;
    private readonly CalculoRiesgoClientes _clientes;

    public ConsultaRiesgo(IConsultaGastos gastos, IRepositorioMovimientos movimientos, IRepositorioCarteraInicial cartera, CalculoRiesgoClientes clientes)
    {
        _gastos = gastos;
        _movimientos = movimientos;
        _cartera = cartera;
        _clientes = clientes;
    }

    /// <summary>Lo pendiente de cobro del cliente: facturas emitidas (menos abonos sin compensar) y cartera inicial.</summary>
    public Task<decimal> RiesgoVivoClienteAsync(Guid empresaId, Guid clienteId, CancellationToken ct = default) =>
        _clientes.PendienteCobroAsync(empresaId, clienteId, ct);

    /// <summary>Riesgo que se compara con el límite: lo pendiente de cobro y, según la empresa, lo pendiente de facturar.</summary>
    public Task<decimal> RiesgoClienteAsync(Guid empresaId, Guid clienteId, Guid? excluirPedidoId = null, CancellationToken ct = default) =>
        _clientes.RiesgoAsync(empresaId, clienteId, excluirPedidoId, ct);

    public async Task<decimal> RiesgoVivoProveedorAsync(Guid empresaId, Guid proveedorId, CancellationToken ct = default)
    {
        var gastos = await _gastos.ListarAsync(empresaId, ct).ConfigureAwait(false);
        var riesgo = 0m;
        // Un gasto anulado ya no se debe; uno pendiente de aprobación sí compromete el riesgo.
        foreach (var g in gastos.Where(g => g.ProveedorId == proveedorId && !string.Equals(g.Estado, nameof(AlxorCore.Gastos.Dominio.EstadoGasto.Anulado), StringComparison.OrdinalIgnoreCase)))
        {
            var liquidado = await _movimientos.SumaAsync(TipoDocumentoTesoreria.Gasto, g.Id, ct).ConfigureAwait(false);
            var pendiente = Redondeo.Dos(g.Total - liquidado);
            // Un abono del proveedor rebaja lo que se le debe, pero no antes de aprobarse.
            if (pendiente > 0m || EstadosGasto.Computa(g.Estado))
            {
                riesgo += pendiente;
            }
        }

        riesgo += await PendienteCarteraAsync(empresaId, SentidoMovimiento.Pago, proveedorId, ct).ConfigureAwait(false);
        return Math.Max(0m, Redondeo.Dos(riesgo));
    }

    /// <summary>Pendiente vivo de la cartera inicial de un tercero (partidas de apertura aún sin liquidar).</summary>
    private async Task<decimal> PendienteCarteraAsync(Guid empresaId, SentidoMovimiento sentido, Guid terceroId, CancellationToken ct)
    {
        var partidas = await _cartera.ListarPorTerceroAsync(empresaId, sentido, terceroId, ct).ConfigureAwait(false);
        var pendienteTotal = 0m;
        foreach (var p in partidas)
        {
            var liquidado = await _movimientos.SumaAsync(TipoDocumentoTesoreria.CarteraInicial, p.Id, ct).ConfigureAwait(false);
            var pendiente = Redondeo.Dos(p.Importe - liquidado);
            if (pendiente > 0m)
            {
                pendienteTotal += pendiente;
            }
        }

        return pendienteTotal;
    }
}
