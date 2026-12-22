using AlxorCore.Api.Comun;
using AlxorCore.Nucleo.Tiempo;
using Microsoft.Extensions.Options;

namespace AlxorCore.Api.Servicios;

/// <summary>
/// Proceso en segundo plano que hace una copia de seguridad de la base de datos una vez al día, a
/// la hora configurada (por defecto, las 3 de la madrugada). Así la empresa tiene sus datos a salvo
/// sin acordarse de nada. Se puede apagar con <see cref="OpcionesCopias.Automatica"/>.
/// </summary>
public sealed class ServicioCopiasDiarias : BackgroundService
{
    private readonly ServicioCopias _copias;
    private readonly ILogger<ServicioCopiasDiarias> _log;
    private readonly OpcionesCopias _opciones;
    private readonly CerrojoTareas _cerrojo;
    private readonly IReloj _reloj;

    public ServicioCopiasDiarias(ServicioCopias copias, ILogger<ServicioCopiasDiarias> log, IOptions<OpcionesCopias> opciones, CerrojoTareas cerrojo, RelojSistema reloj)
    {
        _reloj = reloj;
        _copias = copias;
        _log = log;
        _opciones = opciones.Value;
        _cerrojo = cerrojo;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!_opciones.Automatica)
        {
            return;
        }

        var hora = Math.Clamp(_opciones.HoraDiaria, 0, 23);
        try
        {
            while (!stoppingToken.IsCancellationRequested)
            {
                await Task.Delay(EsperaHasta(hora, _reloj), stoppingToken).ConfigureAwait(false);
                try
                {
                    // Un solo ejecutor entre instancias (escalado horizontal): una única copia diaria.
                    await _cerrojo.EjecutarSiLiderAsync(ClavesCerrojo.CopiasDiarias, _copias.CrearAsync, stoppingToken).ConfigureAwait(false);
                }
                catch (InvalidOperationException ex)
                {
                    _log.LogWarning(ex, "No se pudo hacer la copia de seguridad automática.");
                }
            }
        }
        catch (OperationCanceledException)
        {
            // Apagado normal del servicio.
        }
    }

    /// <summary>Tiempo hasta la próxima vez que den las <paramref name="hora"/>:00 en la península, esté donde esté el servidor.</summary>
    public static TimeSpan EsperaHasta(int hora, IReloj reloj)
    {
        ArgumentNullException.ThrowIfNull(reloj);

        var ahora = reloj.AhoraUtc;
        var siguiente = reloj.Zona.Instante(reloj.Hoy, new TimeOnly(hora, 0));
        return (siguiente > ahora ? siguiente : reloj.Zona.Instante(reloj.Hoy.AddDays(1), new TimeOnly(hora, 0))) - ahora;
    }
}
