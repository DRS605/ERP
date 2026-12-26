using AlxorCore.Nucleo.Aplicacion;
using AlxorCore.Nucleo.Comun;
using AlxorCore.Nucleo.Resultados;
using AlxorCore.Nucleo.Tiempo;
using AlxorCore.Organizacion.Aplicacion.Puertos;
using AlxorCore.Tesoreria.Dominio;

namespace AlxorCore.Tesoreria.Aplicacion;

/// <summary>Las remesas de pagos: su lista, su ficha, su fichero y lo que se cambia de ellas antes de que el banco pague.</summary>
public sealed class GestionRemesasPago
{
    private readonly IRepositorioRemesasPago _remesas;
    private readonly IRepositorioCuentasBancarias _cuentas;
    private readonly IRepositorioOperaciones _operaciones;
    private readonly IConsultaEmpresas _empresas;
    private readonly AprobacionDeRemesas _aprobacion;
    private readonly DeshacerRemesas _deshacer;
    private readonly IUnidadDeTrabajoTesoreria _unidad;
    private readonly IReloj _reloj;

    public GestionRemesasPago(IRepositorioRemesasPago remesas, IRepositorioCuentasBancarias cuentas, IRepositorioOperaciones operaciones, IConsultaEmpresas empresas, AprobacionDeRemesas aprobacion,
        DeshacerRemesas deshacer, IUnidadDeTrabajoTesoreria unidad, IReloj reloj)
    {
        (_remesas, _cuentas, _operaciones, _empresas) = (remesas, cuentas, operaciones, empresas);
        (_aprobacion, _deshacer, _unidad, _reloj) = (aprobacion, deshacer, unidad, reloj);
    }

    public async Task<IReadOnlyList<RemesaDePagoDto>> ListarAsync(Guid empresaId, FiltroRemesas filtro, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(filtro);
        var nombres = (await _cuentas.ListarAsync(empresaId, ct).ConfigureAwait(false)).ToDictionary(c => c.Id, c => c.Alias);
        DateTimeOffset? desde = filtro.Desde is { } primero ? _reloj.Zona.Inicio(primero).ToUniversalTime() : null;
        DateTimeOffset? antesDe = filtro.Hasta is { } ultimo ? _reloj.Zona.Fin(ultimo).ToUniversalTime() : null;
        return (await _remesas.ResumirAsync(empresaId, filtro, desde, antesDe, GestionRemesas.MaximoEnLista, ct).ConfigureAwait(false))
            .Select(f => RemesaDePagoDto.Desde(f, f.CuentaBancariaId is { } cuenta ? nombres.GetValueOrDefault(cuenta) : null)).ToList();
    }

    public async Task<Resultado<RemesaDePagoDto>> ObtenerAsync(Guid empresaId, Guid id, CancellationToken ct = default) =>
        await _remesas.ObtenerAsync(empresaId, id, ct).ConfigureAwait(false) is { } remesa ? Resultado.Ok(await FichaAsync(remesa, ct).ConfigureAwait(false)) : GestionRemesas.NoExiste<RemesaDePagoDto>();

    /// <summary>El fichero para el banco. No se entrega mientras falte aprobarla.</summary>
    public async Task<Resultado<FicheroRemesaDto>> FicheroAsync(Guid empresaId, Guid id, CancellationToken ct = default) =>
        await _remesas.ObtenerAsync(empresaId, id, ct).ConfigureAwait(false) is not { } remesa ? GestionRemesas.NoExiste<FicheroRemesaDto>()
        : remesa.Estado == EstadoRemesaPago.PendienteAprobacion ? Resultado.Fallo<FicheroRemesaDto>(remesa.NoSePaga()!)
        : Resultado.Ok(new FicheroRemesaDto(remesa.NombreArchivo, remesa.Fichero, remesa.Formato == FormatoRemesaPago.Transferencia ? "application/xml" : "text/plain"));

    /// <summary>Cambia las observaciones y, antes de presentarla, cuándo y cómo se ejecuta.</summary>
    public Task<Resultado<RemesaDePagoDto>> ModificarAsync(Guid empresaId, Guid id, ModificarRemesaPagoComando comando, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(comando);
        return CambiarAsync(empresaId, id, async remesa =>
        {
            var fecha = comando.FechaEjecucion ?? remesa.FechaEjecucion;
            if (fecha != remesa.FechaEjecucion && fecha < _reloj.Hoy)
            {
                return GenerarRemesaPago.FechaPasada;
            }

            var cambiada = remesa.CambiarEjecucion(fecha, comando.CargoUnico ?? remesa.CargoUnico, comando.Inmediata ?? remesa.Inmediata);
            if (cambiada.EsFallo)
            {
                return cambiada.Error;
            }

            remesa.Anotar(comando.Notas);
            return cambiada.Valor ? await RehacerAsync(remesa, ct).ConfigureAwait(false) : null;
        }, ct);
    }

    /// <summary>Anota el día en que se entrega al banco.</summary>
    public Task<Resultado<RemesaDePagoDto>> PresentarAsync(Guid empresaId, Guid id, PresentarRemesaComando comando, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(comando);
        return CambiarAsync(empresaId, id, remesa => Task.FromResult(ErrorDe(remesa.Presentar(comando.Quitar ? null : _reloj.NoFutura(comando.Fecha)))), ct);
    }

    /// <summary>Quita unos vencimientos antes de entregarla: se rehace el fichero y vuelven a estar libres. Si estaba por aprobar, se pide de nuevo por el importe que queda.</summary>
    public async Task<Resultado<RemesaDePagoDto>> QuitarAsync(Guid empresaId, Guid id, QuitarPagosComando comando, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(comando);
        var (pendiente, aprobar) = (false, false);
        RemesaPago? suya = null;
        var hecho = await CambiarAsync(empresaId, id, async remesa =>
        {
            (suya, pendiente) = (remesa, remesa.Estado == EstadoRemesaPago.PendienteAprobacion);
            if (ErrorDe(remesa.Quitar((comando.Lineas ?? []).Distinct().ToList())) is { } no)
            {
                return no;
            }

            aprobar = pendiente && await _aprobacion.RequiereAsync(remesa, ct).ConfigureAwait(false);
            if (pendiente && !aprobar)
            {
                remesa.Aprobar();
            }

            return await RehacerAsync(remesa, ct).ConfigureAwait(false);
        }, ct).ConfigureAwait(false);
        if (hecho.EsCorrecto && pendiente)
        {
            await _aprobacion.AnularAsync(suya!, ct).ConfigureAwait(false);
            if (aprobar)
            {
                await _aprobacion.AbrirAsync(suya!, ct).ConfigureAwait(false);
            }
        }

        return hecho;
    }

    /// <summary>Anula una remesa de la que el banco aún no ha pagado nada.</summary>
    public async Task<Resultado<RemesaDePagoDto>> AnularAsync(Guid empresaId, Guid id, MotivoRemesaComando comando, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(comando);
        RemesaPago? esperaba = null;
        var hecho = await CambiarAsync(empresaId, id, remesa =>
        {
            esperaba = remesa.Estado == EstadoRemesaPago.PendienteAprobacion ? remesa : null;
            return Task.FromResult(ErrorDe(remesa.Anular(comando.Motivo, _reloj)));
        }, ct).ConfigureAwait(false);
        if (hecho.EsCorrecto && esperaba is not null)
        {
            await _aprobacion.AnularAsync(esperaba, ct).ConfigureAwait(false);
        }

        return hecho;
    }

    /// <summary>Deshace un rechazo que no llegó a pasar por la cuenta: los vencimientos de la transferencia vuelven a la remesa.</summary>
    /// <param name="lineaId">Cualquiera de ellos.</param>
    public Task<Resultado<RemesaDePagoDto>> RestituirAsync(Guid empresaId, Guid id, Guid lineaId, CancellationToken ct = default) => CambiarAsync(empresaId, id, async remesa =>
    {
        var lineas = remesa.Restituir(remesa.Lineas.FirstOrDefault(l => l.Id == lineaId)?.Transferencia ?? string.Empty);
        return lineas.EsFallo ? lineas.Error
            : await _deshacer.NoVuelvenAsync(empresaId, lineas.Valor.Select(l => VencimientoDeRemesa.De(l, devuelto: false)).ToList(), ct, pagos: true).ConfigureAwait(false);
    }, ct);

    /// <summary>Anota que se ha avisado al proveedor de sus pagos.</summary>
    public Task<Resultado<RemesaDePagoDto>> AvisadoAsync(Guid empresaId, Guid id, IReadOnlyCollection<string> transferencias, CancellationToken ct = default) => CambiarAsync(empresaId, id, remesa =>
    {
        remesa.Avisar(transferencias, _reloj.AhoraUtc);
        return Task.FromResult<Error?>(null);
    }, ct);

    private async Task<Error?> RehacerAsync(RemesaPago remesa, CancellationToken ct)
    {
        if (await _empresas.ObtenerAsync(remesa.EmpresaId, ct).ConfigureAwait(false) is { } empresa)
        {
            FicherosDePago.Generar(remesa, empresa, await FicherosDePago.CuentaAsync(remesa, _cuentas, ct).ConfigureAwait(false), _reloj.Ahora);
        }

        return null;
    }

    private async Task<Resultado<RemesaDePagoDto>> CambiarAsync(Guid empresaId, Guid id, Func<RemesaPago, Task<Error?>> cambio, CancellationToken ct)
    {
        await _unidad.BloquearAsync(Turnos.De("remesa", id), ct).ConfigureAwait(false);
        if (await _remesas.ObtenerAsync(empresaId, id, ct).ConfigureAwait(false) is not { } remesa)
        {
            return GestionRemesas.NoExiste<RemesaDePagoDto>();
        }

        if (await cambio(remesa).ConfigureAwait(false) is { } error)
        {
            return Resultado.Fallo<RemesaDePagoDto>(error);
        }

        await _unidad.GuardarCambiosAsync(ct).ConfigureAwait(false);
        return Resultado.Ok(await FichaAsync(remesa, ct).ConfigureAwait(false));
    }

    internal async Task<RemesaDePagoDto> FichaAsync(RemesaPago remesa, CancellationToken ct)
    {
        var cuenta = (await _cuentas.ListarAsync(remesa.EmpresaId, ct).ConfigureAwait(false)).FirstOrDefault(c => c.Id == remesa.CuentaBancariaId);
        var numeros = await _operaciones.NumerosAsync(remesa.Liquidaciones.Select(l => l.OperacionId).ToList(), ct).ConfigureAwait(false);
        return RemesaDePagoDto.Desde(remesa, cuenta?.Alias) with
        {
            IvaComisiones = cuenta?.Condiciones.IvaComisiones, EntidadConFicha = cuenta?.AcreedorId is not null,
            Liquidaciones = remesa.Liquidaciones.Select(l => new LiquidacionRemesaDto(l.Tipo, l.Fecha, l.Adeudos, l.Nominal, l.Intereses, l.Comisiones, l.Liquido, l.OperacionId, numeros.GetValueOrDefault(l.OperacionId))).ToList(),
        };
    }

    private static Error? ErrorDe(Resultado hecho) => hecho.EsFallo ? hecho.Error : null;
}

/// <summary>
/// Aplica a la remesa de pagos la resolución de su solicitud de aprobación: aprobada, se puede entregar al banco; rechazada, queda anulada y sus vencimientos vuelven a estar libres. Si ya no está pendiente,
/// no hace nada.
/// </summary>
public sealed class AplicadorResolucionRemesasPago : IAplicadorResolucionAprobacion
{
    private readonly IRepositorioRemesasPago _remesas;
    private readonly IRepositorioCuentasBancarias _cuentas;
    private readonly IConsultaEmpresas _empresas;
    private readonly IUnidadDeTrabajoTesoreria _unidad;
    private readonly IReloj _reloj;

    public AplicadorResolucionRemesasPago(IRepositorioRemesasPago remesas, IRepositorioCuentasBancarias cuentas, IConsultaEmpresas empresas, IUnidadDeTrabajoTesoreria unidad, IReloj reloj) =>
        (_remesas, _cuentas, _empresas, _unidad, _reloj) = (remesas, cuentas, empresas, unidad, reloj);

    public async Task<Resultado> AplicarAsync(Guid empresaId, string tipoDocumento, Guid documentoId, bool aprobada, CancellationToken ct = default)
    {
        if (!string.Equals(tipoDocumento, AprobacionDeRemesas.TipoDocumento, StringComparison.OrdinalIgnoreCase) || documentoId == Guid.Empty)
        {
            return Resultado.Ok();
        }

        await _unidad.BloquearAsync(Turnos.De("remesa", documentoId), ct).ConfigureAwait(false);
        if (await _remesas.ObtenerAsync(empresaId, documentoId, ct).ConfigureAwait(false) is not { Estado: EstadoRemesaPago.PendienteAprobacion } remesa)
        {
            return Resultado.Ok();
        }

        if (!aprobada)
        {
            remesa.NoAprobar(_reloj.AhoraUtc);
            await _unidad.GuardarCambiosAsync(ct).ConfigureAwait(false);
            return Resultado.Ok();
        }

        if (remesa.FechaEjecucion < _reloj.Hoy && await _empresas.ObtenerAsync(empresaId, ct).ConfigureAwait(false) is { } empresa
            && remesa.CambiarEjecucion(FicherosDePago.SiguienteLaborable(_reloj.Hoy), remesa.CargoUnico, remesa.Inmediata) is { EsCorrecto: true, Valor: true })
        {
            // Mientras se aprobaba ha pasado el día en que se iba a pagar: el banco no admitiría el fichero.
            FicherosDePago.Generar(remesa, empresa, await FicherosDePago.CuentaAsync(remesa, _cuentas, ct).ConfigureAwait(false), _reloj.Ahora);
        }

        remesa.Aprobar();
        await _unidad.GuardarCambiosAsync(ct).ConfigureAwait(false);
        return Resultado.Ok();
    }
}
