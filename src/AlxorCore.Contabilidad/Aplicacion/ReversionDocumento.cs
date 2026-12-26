using AlxorCore.Contabilidad.Dominio;
using AlxorCore.Nucleo.Aplicacion;
using AlxorCore.Nucleo.Tiempo;

namespace AlxorCore.Contabilidad.Aplicacion;

/// <summary>
/// Revierte la contabilización de un documento de origen (gasto, factura…) al anularlo. Implementa el
/// puerto <see cref="IReversionContable"/>. Si el documento no tiene pendiente (modo Simple) o ya se
/// revirtió, no hace nada. Si está pendiente de contabilizar, cancela ese pendiente; si ya tiene
/// asiento, genera su <b>contrasiento</b> (los mismos apuntes con el debe y el haber invertidos), que
/// cuadra por construcción. Es idempotente.
/// </summary>
public sealed class ReversionDocumento : IReversionContable
{
    private readonly IRepositorioDocumentosPendientes _pendientes;
    private readonly IRepositorioAsientos _asientos;
    private readonly IUnidadDeTrabajoContabilidad _unidad;
    private readonly IReloj _reloj;

    public ReversionDocumento(IRepositorioDocumentosPendientes pendientes, IRepositorioAsientos asientos, IUnidadDeTrabajoContabilidad unidad, IReloj reloj)
    {
        _pendientes = pendientes;
        _asientos = asientos;
        _unidad = unidad;
        _reloj = reloj;
    }

    public async Task<bool> TieneAsientoAsync(Guid empresaId, string origenTipo, Guid origenId, CancellationToken ct = default) =>
        await _pendientes.ObtenerPorOrigenAsync(empresaId, origenTipo, origenId, ct).ConfigureAwait(false) is { Estado: EstadoContabilizacion.Contabilizado };

    public Task RevertirAsync(Guid empresaId, string origenTipo, Guid origenId, CancellationToken ct = default) => RevertirAsync(empresaId, origenTipo, origenId, enSuFecha: false, null, ct);

    public Task RevertirEnSuFechaAsync(Guid empresaId, string origenTipo, Guid origenId, CancellationToken ct = default) => RevertirAsync(empresaId, origenTipo, origenId, enSuFecha: true, null, ct);

    public Task RevertirElDiaAsync(Guid empresaId, string origenTipo, Guid origenId, DateOnly dia, CancellationToken ct = default) =>
        RevertirAsync(empresaId, origenTipo, origenId, enSuFecha: false, dia, ct);

    private async Task RevertirAsync(Guid empresaId, string origenTipo, Guid origenId, bool enSuFecha, DateOnly? dia, CancellationToken ct)
    {
        var doc = await _pendientes.ObtenerPorOrigenAsync(empresaId, origenTipo, origenId, ct).ConfigureAwait(false);
        if (doc is null || doc.Estado == EstadoContabilizacion.Anulado)
        {
            return; // Modo Simple (sin asientos) o ya revertido.
        }

        if (doc.Estado == EstadoContabilizacion.Contabilizado && doc.AsientoId is { } asientoId)
        {
            var original = await _asientos.ObtenerAsync(asientoId, ct).ConfigureAwait(false);
            if (original is not null)
            {
                // Contrasiento: mismos apuntes con debe/haber intercambiados (cuadra por construcción).
                var lineas = original.Apuntes
                    .Select(a => new LineaAsiento(a.CuentaCodigo, a.Haber, a.Debe, a.Concepto))
                    .ToList();
                // En un ejercicio ya cerrado no se añaden asientos.
                var fecha = (enSuFecha ? original.Fecha : dia) is { } pedida && !await _asientos.TieneCierreAsync(empresaId, pedida.Year, ct).ConfigureAwait(false) ? pedida : _reloj.Hoy;
                var ejercicio = fecha.Year;
                var numero = await _asientos.SiguienteNumeroAsync(empresaId, ejercicio, ct).ConfigureAwait(false);
                var concepto = "Anulación · " + original.Concepto;
                if (concepto.Length > Asiento.LongitudMaximaConcepto)
                {
                    concepto = concepto[..Asiento.LongitudMaximaConcepto];
                }

                var contra = Asiento.Crear(empresaId, ejercicio, numero, fecha, concepto, "Anulacion", lineas, _reloj);
                if (contra.EsCorrecto)
                {
                    _asientos.Agregar(contra.Valor);
                }
            }
        }

        doc.Anular();
        await _unidad.GuardarCambiosAsync(ct).ConfigureAwait(false);
    }
}
