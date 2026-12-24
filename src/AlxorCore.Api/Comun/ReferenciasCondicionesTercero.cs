using AlxorCore.Contabilidad.Aplicacion;
using AlxorCore.Contabilidad.Dominio;
using AlxorCore.Nucleo.Aplicacion;
using AlxorCore.Organizacion.Aplicacion.Puertos;
using AlxorCore.Tesoreria.Aplicacion;

namespace AlxorCore.Api.Comun;

/// <summary>
/// Comprueba las referencias de las condiciones por empresa de un tercero que viven en otros módulos: la forma
/// de cobro/pago (Organización), el banco propio (Tesorería), la tarifa (Catálogo) y la cuenta de gasto (Contabilidad). Terceros solo
/// conoce el núcleo, así que lo resuelve el host, que ve todos los módulos.
/// </summary>
internal sealed class ReferenciasCondicionesTercero : IReferenciasCondicionesTercero
{
    private readonly IConsultaFormasPago _formasPago;
    private readonly IRepositorioCuentasBancarias _cuentas;
    private readonly IRepositorioCuentas _plan;

    private readonly AlxorCore.Catalogo.Aplicacion.IRepositorioTarifas _tarifas;

    public ReferenciasCondicionesTercero(IConsultaFormasPago formasPago, IRepositorioCuentasBancarias cuentas, IRepositorioCuentas plan, AlxorCore.Catalogo.Aplicacion.IRepositorioTarifas tarifas)
    {
        _tarifas = tarifas;
        _formasPago = formasPago;
        _cuentas = cuentas;
        _plan = plan;
    }

    public async Task<AlxorCore.Nucleo.Comun.UsoFormaPago?> UsoFormaPagoAsync(Guid empresaId, Guid formaPagoId, CancellationToken ct = default) =>
        (await _formasPago.ListarAsync(empresaId, incluirInactivas: true, ct).ConfigureAwait(false)).FirstOrDefault(f => f.Id == formaPagoId)?.Uso;

    public async Task<bool> CuentaBancariaEmpresaActivaAsync(Guid empresaId, Guid cuentaId, CancellationToken ct = default) =>
        await _cuentas.ObtenerAsync(empresaId, cuentaId, ct).ConfigureAwait(false) is { Activa: true };

    public async Task<bool> TarifaDeEmpresaAsync(Guid empresaId, Guid tarifaId, CancellationToken ct = default) =>
        await _tarifas.ObtenerPorIdAsync(tarifaId, ct).ConfigureAwait(false) is { EsEspecial: false } t && t.LaUsa(empresaId);

    // La cuenta de gasto vale si está en el plan de la empresa (o en el plan básico, que se siembra al contabilizar),
    // cuelga de una cuenta suya o de una cuenta del PGC de los grupos 2 y 6: lo que falte se crea al contabilizar.
    public async Task<string?> RevisarCuentaGastoAsync(Guid empresaId, string codigo, CancellationToken ct = default)
    {
        // Una cuenta mal escrita (no son de 3 a 12 dígitos) la rechazan las propias condiciones con su motivo; aquí solo
        // se mira si una bien escrita existe o puede darse de alta en el plan.
        if (codigo.Length is < 3 or > Cuenta.LongitudMaximaCodigo || !codigo.All(char.IsAsciiDigit))
        {
            return null;
        }

        return PlanContable.Admite(await _plan.CodigosExistentesAsync(empresaId, ct).ConfigureAwait(false), codigo)
            ? null
            : $"La cuenta de gasto «{codigo}» no existe en el plan contable ni cuelga de ninguna de sus cuentas: selecciona una de la lista o una subcuenta suya.";
    }
}
