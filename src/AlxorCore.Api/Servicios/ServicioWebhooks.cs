using AlxorCore.Api.Comun;
using AlxorCore.Integraciones.Aplicacion;
using AlxorCore.Nucleo.Tiempo;

namespace AlxorCore.Api.Servicios;

/// <summary>Ajustes del proceso de entrega de webhooks en segundo plano.</summary>
public sealed class OpcionesWebhooks
{
    public const string Seccion = "Webhooks";

    /// <summary>Si está activo el proceso en segundo plano.</summary>
    public bool Activo { get; set; } = true;

    /// <summary>Espera inicial antes de la primera pasada tras arrancar.</summary>
    public TimeSpan RetardoInicial { get; set; } = TimeSpan.FromSeconds(10);

    /// <summary>Cada cuánto se revisan las entregas pendientes.</summary>
    public TimeSpan Intervalo { get; set; } = TimeSpan.FromSeconds(30);
}

/// <summary>
/// Proceso en segundo plano que entrega los <b>webhooks pendientes</b> de todas las empresas. En cada
/// pasada descubre las empresas con entregas vencidas y, para cada una, abre su ámbito con la empresa
/// fijada (aislamiento multiempresa) y ejecuta el envío con reintentos y backoff. Tolerante a fallos:
/// un error en una empresa no detiene al resto.
/// </summary>
public sealed class ServicioWebhooks : BackgroundService
{
    private readonly IServiceScopeFactory _ambitos;
    private readonly IReloj _reloj;
    private readonly ILogger<ServicioWebhooks> _log;
    private readonly OpcionesWebhooks _opciones;
    private readonly CerrojoTareas _cerrojo;

    public ServicioWebhooks(
        IServiceScopeFactory ambitos,
        RelojSistema reloj,
        ILogger<ServicioWebhooks> log,
        Microsoft.Extensions.Options.IOptions<OpcionesWebhooks> opciones,
        CerrojoTareas cerrojo)
    {
        _ambitos = ambitos;
        _reloj = reloj;
        _log = log;
        _opciones = opciones.Value;
        _cerrojo = cerrojo;
    }

    protected override Task ExecuteAsync(CancellationToken stoppingToken) => _opciones.Activo
        ? _cerrojo.RepetirAsync(ClavesCerrojo.Webhooks, "Entrega de webhooks", _opciones.RetardoInicial, _opciones.Intervalo, ProcesarTodasLasEmpresasAsync, stoppingToken)
        : Task.CompletedTask;

    private async Task ProcesarTodasLasEmpresasAsync(CancellationToken ct)
    {
        IReadOnlyList<Guid> empresas;
        using (var ambito = _ambitos.CreateScope())
        {
            var repositorio = ambito.ServiceProvider.GetRequiredService<IRepositorioEntregas>();
            empresas = await repositorio.EmpresasConPendientesAsync(_reloj.AhoraUtc, ct).ConfigureAwait(false);
        }

        foreach (var empresaId in empresas)
        {
            try
            {
                using var ambito = _ambitos.CreateScope();
                await ambito.ServiceProvider.FijarEmpresaAsync(empresaId, ct).ConfigureAwait(false);
                var caso = ambito.ServiceProvider.GetRequiredService<ProcesarEntregasWebhook>();
                await caso.EjecutarAsync(empresaId, ct).ConfigureAwait(false);
            }
#pragma warning disable CA1031 // Un fallo en una empresa no debe tumbar el proceso ni afectar a las demás.
            catch (Exception ex)
#pragma warning restore CA1031
            {
                _log.LogError(ex, "Fallo al entregar webhooks de la empresa {EmpresaId}.", empresaId);
            }
        }
    }
}
