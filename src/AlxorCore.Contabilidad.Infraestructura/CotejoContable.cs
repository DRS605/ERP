using AlxorCore.Contabilidad.Aplicacion;
using AlxorCore.Contabilidad.Dominio;
using AlxorCore.Nucleo.Aplicacion;
using Microsoft.EntityFrameworkCore;

namespace AlxorCore.Contabilidad.Infraestructura;

/// <summary>El saldo de la cuenta en la que se contabilizan los albaranes hasta que llega su factura, y cuáles tienen asiento.</summary>
internal sealed class CotejoContable : ICotejoContable
{
    private readonly ContabilidadDbContext _contexto;
    private readonly IRepositorioAsientos _asientos;
    private readonly IRepositorioConfigContabilidad _config;

    public CotejoContable(ContabilidadDbContext contexto, IRepositorioAsientos asientos, IRepositorioConfigContabilidad config)
    {
        _contexto = contexto;
        _asientos = asientos;
        _config = config;
    }

    public async Task<SaldoPorFacturar?> ObtenerAsync(Guid empresaId, string origenTipo, IReadOnlyCollection<Guid> documentos, DateOnly hasta, CancellationToken ct = default)
    {
        var config = await _config.ObtenerAsync(empresaId, ct).ConfigureAwait(false);
        if (config is not { Modo: ModoContabilidad.Completo })
        {
            return null;
        }

        var compra = origenTipo == OrigenesContabilizacion.AlbaranCompra;
        var cuenta = compra ? PlanBasico.CuentaProveedoresPendienteRecibir : PlanBasico.CuentaClientesPendienteFacturar;
        var deudor = (await _asientos.SaldosAFechaAsync(empresaId, hasta, cuenta, ct).ConfigureAwait(false)).Sum(s => s.Debe - s.Haber);

        // Si se han dejado de contabilizar, el saldo que quede sigue siendo de albaranes.
        if (!config.ContabilizarAlbaranes && deudor == 0m)
        {
            return null;
        }

        var facturas = compra ? OrigenesContabilizacion.Gasto : OrigenesContabilizacion.FacturaVenta;
        var porRegularizar = await _contexto.DocumentosPendientes
            .Where(d => d.EmpresaId == empresaId && d.OrigenTipo == facturas && d.Estado == EstadoContabilizacion.Pendiente && d.FechaDocumento <= hasta)
            .SumAsync(d => d.BaseReconocidaPendiente, ct).ConfigureAwait(false);
        var ids = documentos.ToList();
        var contabilizados = await _contexto.DocumentosPendientes
            .Where(d => d.EmpresaId == empresaId && d.OrigenTipo == origenTipo && d.Estado == EstadoContabilizacion.Contabilizado && ids.Contains(d.OrigenId))
            .Select(d => d.OrigenId).ToListAsync(ct).ConfigureAwait(false);
        return new SaldoPorFacturar(cuenta, compra ? -deudor : deudor, porRegularizar, contabilizados.ToHashSet());
    }
}
