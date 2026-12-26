using AlxorCore.Api.Comun;
using AlxorCore.Documentos.Aplicacion;
using AlxorCore.Nucleo.Tiempo;
using AlxorCore.Organizacion.Aplicacion.Puertos;

namespace AlxorCore.Api.Servicios;

/// <summary>
/// Proceso en segundo plano que manda por correo los avisos internos de <b>todas las empresas</b>. Quien escribe el aviso no espera al servidor de correo, y si este no responde
/// se vuelve a intentar. Sin servidor de correo configurado no hace nada.
/// </summary>
public sealed class ServicioAvisosPorCorreo : BackgroundService
{
    /// <summary>Empresas a la vez: un servidor de correo lento no hace esperar a las demás.</summary>
    private const int ALaVez = 4;

    private readonly IServiceScopeFactory _ambitos;
    private readonly RelojSistema _reloj;
    private readonly ILogger<ServicioAvisosPorCorreo> _log;
    private readonly CerrojoTareas _cerrojo;
    private readonly bool _activo;

    public ServicioAvisosPorCorreo(IServiceScopeFactory ambitos, RelojSistema reloj, ILogger<ServicioAvisosPorCorreo> log, CerrojoTareas cerrojo, IConfiguration configuracion)
    {
        (_ambitos, _reloj, _log, _cerrojo) = (ambitos, reloj, log, cerrojo);
        _activo = configuracion.GetValue("Avisos:PorCorreo", true);
    }

    protected override Task ExecuteAsync(CancellationToken stoppingToken) => _activo
        ? _cerrojo.RepetirAsync(ClavesCerrojo.AvisosPorCorreo, "Avisos por correo", TimeSpan.FromSeconds(25), TimeSpan.FromSeconds(30), PasadaAsync, stoppingToken)
        : Task.CompletedTask;

    private async Task PasadaAsync(CancellationToken ct)
    {
        IReadOnlyList<Guid> empresas;
        using (var ambito = _ambitos.CreateScope())
        {
            if (!ambito.ServiceProvider.GetRequiredService<IServicioCorreo>().Disponible)
            {
                return;
            }

            empresas = await ambito.ServiceProvider.GetRequiredService<IRepositorioAvisos>().EmpresasConCorreoPendienteAsync(_reloj.AhoraUtc, ct).ConfigureAwait(false);
        }

        await Parallel.ForEachAsync(empresas, new ParallelOptions { MaxDegreeOfParallelism = ALaVez, CancellationToken = ct }, EnSuEmpresaAsync).ConfigureAwait(false);
    }

    private async ValueTask EnSuEmpresaAsync(Guid empresaId, CancellationToken ct)
    {
        try
        {
            using var ambito = _ambitos.CreateScope();
            await ambito.ServiceProvider.FijarEmpresaAsync(empresaId, ct).ConfigureAwait(false);
            await ambito.ServiceProvider.GetRequiredService<EnviarAvisosPorCorreo>().EjecutarAsync(empresaId, ct).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            // Se está parando el programa.
        }
#pragma warning disable CA1031 // Un fallo en una empresa no debe afectar a las demás.
        catch (Exception ex)
#pragma warning restore CA1031
        {
            _log.LogError(ex, "Fallo al enviar por correo los avisos de la empresa {EmpresaId}.", empresaId);
        }
    }
}
