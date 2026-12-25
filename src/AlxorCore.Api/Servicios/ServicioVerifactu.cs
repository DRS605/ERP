using AlxorCore.Api.Comun;
using AlxorCore.Facturacion.Aplicacion;
using AlxorCore.Facturacion.Dominio;
using AlxorCore.Nucleo.Tiempo;

namespace AlxorCore.Api.Servicios;

/// <summary>
/// Proceso en segundo plano que remite a la AEAT los registros de facturación de <b>todas las empresas</b> que tienen alguno esperando y ya pueden hacerlo, y que
/// avisa de los certificados que caducan. Un error en una empresa no detiene a las demás.
/// </summary>
public sealed class ServicioVerifactu : BackgroundService
{
    /// <summary>Empresas a la vez: la AEAT puede tardar en contestar a una y las demás no la esperan.</summary>
    private const int ALaVez = 4;

    private static readonly TimeSpan EntreRevisionesDeCertificados = TimeSpan.FromHours(1);

    private readonly IServiceScopeFactory _ambitos;
    private readonly RelojSistema _reloj;
    private readonly ILogger<ServicioVerifactu> _log;
    private readonly OpcionesVerifactu _opciones;
    private readonly CerrojoTareas _cerrojo;
    private DateTimeOffset _certificadosRevisados = DateTimeOffset.MinValue;

    public ServicioVerifactu(IServiceScopeFactory ambitos, RelojSistema reloj, ILogger<ServicioVerifactu> log, OpcionesVerifactu opciones, CerrojoTareas cerrojo)
    {
        (_ambitos, _reloj, _log, _opciones, _cerrojo) = (ambitos, reloj, log, opciones, cerrojo);
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!_opciones.Activo)
        {
            return;
        }

        try
        {
            await Task.Delay(_opciones.RetardoInicial, stoppingToken).ConfigureAwait(false);
            using var temporizador = new PeriodicTimer(_opciones.Intervalo);
            do
            {
                await _cerrojo.EjecutarSiLiderAsync(ClavesCerrojo.Verifactu, PasadaAsync, stoppingToken).ConfigureAwait(false);
            }
            while (await temporizador.WaitForNextTickAsync(stoppingToken).ConfigureAwait(false));
        }
        catch (OperationCanceledException)
        {
            // Apagado normal.
        }
    }

    private async Task PasadaAsync(CancellationToken ct)
    {
        var ahora = _reloj.AhoraUtc;
        var revisarCertificados = ahora - _certificadosRevisados >= EntreRevisionesDeCertificados;
        IReadOnlyList<Guid> porRemitir, porCaducar = [];
        using (var ambito = _ambitos.CreateScope())
        {
            var repositorio = ambito.ServiceProvider.GetRequiredService<IRepositorioVerifactu>();
            porRemitir = await repositorio.EmpresasPorRemitirAsync(ahora, ct).ConfigureAwait(false);
            if (revisarCertificados)
            {
                porCaducar = await repositorio.EmpresasConCertificadoAsync(ahora.AddDays(ConfiguracionVerifactu.DiasDeAvisoCaducidad), ct).ConfigureAwait(false);
                _certificadosRevisados = ahora;
            }
        }

        var opciones = new ParallelOptions { MaxDegreeOfParallelism = ALaVez, CancellationToken = ct };
        await Parallel.ForEachAsync(porCaducar, opciones, async (empresa, c) => await EnSuAmbitoAsync(empresa, (caso, x) => caso.AvisarDeCaducidadAsync(empresa, x), c).ConfigureAwait(false)).ConfigureAwait(false);
        await Parallel.ForEachAsync(porRemitir, opciones, async (empresa, c) =>
        {
            // Mientras haya para llenar otro envío no se espera (Orden HAC/1177/2024, art. 16).
            var seguir = true;
            while (seguir && !c.IsCancellationRequested)
            {
                seguir = false;
                await EnSuAmbitoAsync(empresa, async (caso, x) => seguir = await RemitirAsync(caso, empresa, x).ConfigureAwait(false), c).ConfigureAwait(false);
            }
        }).ConfigureAwait(false);
    }

    private async Task<bool> RemitirAsync(RemitirRegistros caso, Guid empresaId, CancellationToken ct)
    {
        var r = await caso.EjecutarAsync(empresaId, aPeticion: false, ct).ConfigureAwait(false);
        if (r.EsFallo || r.Valor.EnvioId is null)
        {
            return false;
        }

        _log.LogInformation("VERI*FACTU, empresa {EmpresaId}: {Registros} registro(s) remitido(s), {Aceptados} aceptado(s), {ConErrores} con errores, {Rechazados} rechazado(s). {Motivo}",
            empresaId, r.Valor.Registros, r.Valor.Aceptados, r.Valor.ConErrores, r.Valor.Rechazados, r.Valor.Motivo);
        return r.Valor.SeguirYa;
    }

    private async Task EnSuAmbitoAsync(Guid empresaId, Func<RemitirRegistros, CancellationToken, Task> tarea, CancellationToken ct)
    {
        try
        {
            using var ambito = _ambitos.CreateScope();
            await ambito.ServiceProvider.FijarEmpresaAsync(empresaId, ct).ConfigureAwait(false);
            await tarea(ambito.ServiceProvider.GetRequiredService<RemitirRegistros>(), ct).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            // Se está parando el programa.
        }
#pragma warning disable CA1031 // Un fallo en una empresa no debe tumbar el proceso ni afectar a las demás.
        catch (Exception ex)
#pragma warning restore CA1031
        {
            _log.LogError(ex, "Fallo al remitir a la AEAT los registros de facturación de la empresa {EmpresaId}.", empresaId);
        }
    }
}
