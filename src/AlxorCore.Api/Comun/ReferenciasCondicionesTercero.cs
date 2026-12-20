using AlxorCore.Nucleo.Aplicacion;
using AlxorCore.Organizacion.Aplicacion.Puertos;
using AlxorCore.Tesoreria.Aplicacion;

namespace AlxorCore.Api.Comun;

/// <summary>
/// Comprueba las referencias de las condiciones por empresa de un tercero que viven en otros módulos: la forma
/// de cobro/pago (Organización) y el banco propio (Tesorería). Terceros solo conoce el núcleo, así que lo
/// resuelve el host, que ve todos los módulos.
/// </summary>
internal sealed class ReferenciasCondicionesTercero : IReferenciasCondicionesTercero
{
    private readonly IConsultaFormasPago _formasPago;
    private readonly IRepositorioCuentasBancarias _cuentas;

    public ReferenciasCondicionesTercero(IConsultaFormasPago formasPago, IRepositorioCuentasBancarias cuentas)
    {
        _formasPago = formasPago;
        _cuentas = cuentas;
    }

    public async Task<bool> FormaPagoExisteAsync(Guid empresaId, Guid formaPagoId, CancellationToken ct = default) =>
        (await _formasPago.ListarAsync(empresaId, incluirInactivas: true, ct).ConfigureAwait(false)).Any(f => f.Id == formaPagoId);

    public async Task<bool> CuentaBancariaEmpresaActivaAsync(Guid empresaId, Guid cuentaId, CancellationToken ct = default) =>
        await _cuentas.ObtenerAsync(empresaId, cuentaId, ct).ConfigureAwait(false) is { Activa: true };
}
