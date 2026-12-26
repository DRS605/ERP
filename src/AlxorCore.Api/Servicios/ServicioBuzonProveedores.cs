using AlxorCore.Api.Comun;
using AlxorCore.Nucleo.Tiempo;
using AlxorCore.Recepcion.Aplicacion;
using AlxorCore.Recepcion.Dominio;
using AlxorCore.Recepcion.Infraestructura;
using Microsoft.Extensions.Options;

namespace AlxorCore.Api.Servicios;

/// <summary>
/// Proceso en segundo plano que revisa el buzón de facturas de <b>todas las empresas</b> que lo tienen configurado, cada una con su intervalo, y da entrada a las facturas nuevas.
/// No registra nada: eso lo decide una persona. Un error en una empresa no detiene a las demás.
/// </summary>
public sealed class ServicioBuzonProveedores : BackgroundService
{
    /// <summary>Empresas a la vez: un servidor de correo lento no hace esperar a las demás.</summary>
    private const int ALaVez = 4;

    private static readonly TimeSpan Intervalo = TimeSpan.FromMinutes(1);

    private readonly IServiceScopeFactory _ambitos;
    private readonly RelojSistema _reloj;
    private readonly ILogger<ServicioBuzonProveedores> _log;
    private readonly OpcionesBuzon _opciones;
    private readonly CerrojoTareas _cerrojo;
    private bool _configuracionPasada;

    public ServicioBuzonProveedores(IServiceScopeFactory ambitos, RelojSistema reloj, ILogger<ServicioBuzonProveedores> log, IOptions<OpcionesBuzon> opciones, CerrojoTareas cerrojo)
    {
        ArgumentNullException.ThrowIfNull(opciones);
        (_ambitos, _reloj, _log, _opciones, _cerrojo) = (ambitos, reloj, log, opciones.Value, cerrojo);
    }

    protected override Task ExecuteAsync(CancellationToken stoppingToken) =>
        _cerrojo.RepetirAsync(ClavesCerrojo.BuzonProveedores, "Buzón de facturas", TimeSpan.FromSeconds(20), Intervalo, PasadaAsync, stoppingToken);

    private async Task PasadaAsync(CancellationToken ct)
    {
        if (!_configuracionPasada)
        {
            await PasarConfiguracionAsync(ct).ConfigureAwait(false);
            _configuracionPasada = true;
        }

        IReadOnlyList<Guid> empresas;
        using (var ambito = _ambitos.CreateScope())
        {
            empresas = await ambito.ServiceProvider.GetRequiredService<IRepositorioBuzones>().EmpresasPorRevisarAsync(_reloj.AhoraUtc, ct).ConfigureAwait(false);
        }

        await Parallel.ForEachAsync(empresas, new ParallelOptions { MaxDegreeOfParallelism = ALaVez, CancellationToken = ct }, async (empresa, c) => await EnSuEmpresaAsync(empresa, async servicios =>
        {
            var revisado = await servicios.GetRequiredService<RevisarBuzon>().EjecutarAsync(empresa, c).ConfigureAwait(false);
            if (revisado.EsFallo)
            {
                _log.LogWarning("Buzón de facturas de la empresa {Empresa}: {Motivo}", empresa, revisado.Error.Mensaje);
            }
            else if (revisado.Valor.Altas > 0)
            {
                _log.LogInformation("Buzón de facturas de la empresa {Empresa}: {Altas} factura(s) nueva(s).", empresa, revisado.Valor.Altas);
            }
        }, c).ConfigureAwait(false)).ConfigureAwait(false);
    }

    /// <summary>El buzón que se configuraba en el fichero del servidor, para una sola empresa, pasa a ser el de esa empresa si todavía no tiene ninguno.</summary>
    private async Task PasarConfiguracionAsync(CancellationToken ct)
    {
        if (!_opciones.Configurado || _opciones.EmpresaId is not { } empresa)
        {
            return;
        }

        await EnSuEmpresaAsync(empresa, async servicios =>
        {
            var configuracion = servicios.GetRequiredService<ConfiguracionBuzon>();
            if (await configuracion.ObtenerAsync(empresa, ct).ConfigureAwait(false) is not null)
            {
                return;
            }

            var clave = _opciones.SecretoRef is { Length: > 0 } referencia ? servicios.GetRequiredService<IAlmacenSecretos>().Obtener(referencia) : null;
            var guardado = await configuracion.GuardarAsync(empresa, new BuzonComando(_opciones.Host, _opciones.Puerto, _opciones.UsarSsl ? SeguridadBuzon.Ssl : SeguridadBuzon.StartTls, _opciones.Usuario, clave,
                null, null, Math.Clamp(_opciones.IntervaloSegundos / 60, BuzonCorreo.IntervaloMinimo, BuzonCorreo.IntervaloMaximo), Activo: true, null), ct).ConfigureAwait(false);
            if (guardado.EsFallo)
            {
                _log.LogWarning("El buzón de facturas del fichero de configuración no se ha podido pasar a la empresa {Empresa}: {Motivo}", empresa, guardado.Error.Mensaje);
            }
            else
            {
                _log.LogInformation("El buzón de facturas del fichero de configuración ya es el de la empresa {Empresa}: la sección BuzonProveedores se puede quitar.", empresa);
            }
        }, ct).ConfigureAwait(false);
    }

    private async Task EnSuEmpresaAsync(Guid empresaId, Func<IServiceProvider, Task> hacer, CancellationToken ct)
    {
        try
        {
            using var ambito = _ambitos.CreateScope();
            await ambito.ServiceProvider.FijarEmpresaAsync(empresaId, ct).ConfigureAwait(false);
            await hacer(ambito.ServiceProvider).ConfigureAwait(false);
        }
#pragma warning disable CA1031 // Un fallo del buzón de una empresa no debe detener el proceso.
        catch (Exception ex) when (ex is not OperationCanceledException)
#pragma warning restore CA1031
        {
            _log.LogError(ex, "Fallo al revisar el buzón de facturas de la empresa {Empresa}.", empresaId);
        }
    }
}
