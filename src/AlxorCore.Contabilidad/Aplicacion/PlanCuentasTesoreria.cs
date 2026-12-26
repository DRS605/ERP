using AlxorCore.Contabilidad.Dominio;
using AlxorCore.Nucleo.Aplicacion;
using AlxorCore.Nucleo.Comun;
using AlxorCore.Nucleo.Resultados;

namespace AlxorCore.Contabilidad.Aplicacion;

/// <summary>
/// Las subcuentas de los bancos (572…), las pólizas (5201…) y las cajas (570…). Se crean también en modo Simple: si la empresa pasa a llevar la
/// contabilidad completa, cada banco ya tiene la suya.
/// </summary>
public sealed class PlanCuentasTesoreria : IPlanCuentasTesoreria
{
    private readonly IRepositorioCuentas _cuentas;
    private readonly IRepositorioAsientos _asientos;
    private readonly IRepositorioConfigContabilidad _config;
    private readonly IUnidadDeTrabajoContabilidad _unidad;

    public PlanCuentasTesoreria(IRepositorioCuentas cuentas, IRepositorioAsientos asientos, IRepositorioConfigContabilidad config, IUnidadDeTrabajoContabilidad unidad)
    {
        _cuentas = cuentas;
        _asientos = asientos;
        _config = config;
        _unidad = unidad;
    }

    public async Task<Resultado<string>> AsegurarSubcuentaAsync(Guid empresaId, string raiz, string? codigo, string nombre, IReadOnlyCollection<string> ocupadas, CancellationToken ct = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(raiz);
        await SembradorPlan.AsegurarAsync(empresaId, _cuentas, ct).ConfigureAwait(false);
        await _cuentas.BloquearAsync(empresaId, ct).ConfigureAwait(false);
        if (string.IsNullOrWhiteSpace(codigo))
        {
            var longitud = (await _config.ObtenerAsync(empresaId, ct).ConfigureAwait(false))?.LongitudSubcuenta ?? ConfiguracionContabilidad.LongitudSubcuentaDefecto;
            var plan = await _cuentas.CodigosExistentesAsync(empresaId, ct).ConfigureAwait(false);
            codigo = SubcuentasTerceros.SiguienteCodigo(raiz, Math.Max(longitud, raiz.Length + 1), plan.Concat(ocupadas));
        }

        codigo = codigo.Trim();
        var alta = await AltaCuentas.AsegurarAsync(_cuentas, empresaId, codigo, nombre, "de tesorería", ct).ConfigureAwait(false);
        await _unidad.GuardarCambiosAsync(ct).ConfigureAwait(false);
        return alta.EsFallo ? Resultado.Fallo<string>(alta.Error) : Resultado.Ok(codigo);
    }

    public async Task<IReadOnlyDictionary<string, decimal>?> SaldosAsync(Guid empresaId, IReadOnlyCollection<string> codigos, DateOnly fecha, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(codigos);
        if ((await _config.ObtenerAsync(empresaId, ct).ConfigureAwait(false))?.Modo != ModoContabilidad.Completo)
        {
            return null;
        }

        var saldos = new Dictionary<string, decimal>(StringComparer.Ordinal);
        foreach (var prefijo in codigos.Select(c => c[..Math.Min(c.Length, 3)]).Distinct(StringComparer.Ordinal))
        {
            foreach (var s in await _asientos.SaldosAFechaAsync(empresaId, fecha, prefijo, ct).ConfigureAwait(false))
            {
                saldos[s.CuentaCodigo] = Redondeo.Dos(s.Debe - s.Haber);
            }
        }

        return codigos.Distinct(StringComparer.Ordinal).ToDictionary(c => c, c => saldos.GetValueOrDefault(c), StringComparer.Ordinal);
    }
}
