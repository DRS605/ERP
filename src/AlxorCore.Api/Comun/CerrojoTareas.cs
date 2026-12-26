using AlxorCore.Organizacion.Infraestructura.Persistencia;
using Microsoft.EntityFrameworkCore;

namespace AlxorCore.Api.Comun;

/// <summary>Claves de los cerrojos de los procesos en segundo plano (constantes, únicas por tarea).</summary>
public static class ClavesCerrojo
{
    public const long FacturacionRecurrente = 710_001;
    public const long Webhooks = 710_002;
    public const long BuzonProveedores = 710_003;
    public const long CopiasDiarias = 710_004;
    public const long Verifactu = 710_005;
    public const long AvisosPorCorreo = 710_006;
}

/// <summary>
/// Cerrojo distribuido basado en <c>pg_try_advisory_lock</c> de PostgreSQL. Permite que un proceso en
/// segundo plano se ejecute en <b>una sola instancia</b> aunque la aplicación esté escalada
/// horizontalmente (varias réplicas): solo la que obtiene el cerrojo hace el trabajo; las demás lo
/// saltan en ese ciclo. No necesita infraestructura extra (usa la propia base de datos).
/// </summary>
public sealed class CerrojoTareas
{
    private readonly IServiceScopeFactory _ambitos;
    private readonly ILogger<CerrojoTareas> _log;

    public CerrojoTareas(IServiceScopeFactory ambitos, ILogger<CerrojoTareas> log)
    {
        _ambitos = ambitos;
        _log = log;
    }

    /// <summary>
    /// Repite <paramref name="accion"/> cada <paramref name="intervalo"/>, en una sola instancia, hasta que se para el programa. Si una vez falla (la base de
    /// datos no responde, por ejemplo) se anota y se vuelve a intentar en la siguiente: una excepción sin recoger en un proceso en segundo plano pararía el
    /// programa entero.
    /// </summary>
    /// <param name="tarea">Cómo se llama en el registro.</param>
    public async Task RepetirAsync(long clave, string tarea, TimeSpan retardo, TimeSpan intervalo, Func<CancellationToken, Task> accion, CancellationToken ct)
    {
        try
        {
            await Task.Delay(retardo, ct).ConfigureAwait(false);
            using var temporizador = new PeriodicTimer(intervalo);
            do
            {
                await IntentarAsync(clave, tarea, accion, ct).ConfigureAwait(false);
            }
            while (await temporizador.WaitForNextTickAsync(ct).ConfigureAwait(false));
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            // Apagado normal.
        }
    }

    /// <summary>La ejecuta una vez, si le toca a esta instancia. Un fallo se anota y no sale de aquí.</summary>
    public async Task IntentarAsync(long clave, string tarea, Func<CancellationToken, Task> accion, CancellationToken ct)
    {
        try
        {
            await EjecutarSiLiderAsync(clave, accion, ct).ConfigureAwait(false);
        }
#pragma warning disable CA1031 // Sea lo que sea lo que ha fallado, el programa sigue.
        catch (Exception ex) when (!ct.IsCancellationRequested)
#pragma warning restore CA1031
        {
            _log.LogError(ex, "Fallo en el proceso automático «{Tarea}». Se vuelve a intentar en la siguiente ejecución.", tarea);
        }
    }

    /// <summary>
    /// Ejecuta <paramref name="accion"/> solo si se obtiene el cerrojo <paramref name="clave"/>. Devuelve
    /// true si se ejecutó (esta instancia era la «líder» en este ciclo) o false si otra lo tenía.
    /// </summary>
    public async Task<bool> EjecutarSiLiderAsync(long clave, Func<CancellationToken, Task> accion, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(accion);

        using var ambito = _ambitos.CreateScope();
        var baseDatos = ambito.ServiceProvider.GetRequiredService<OrganizacionDbContext>().Database;
        var conexion = baseDatos.GetDbConnection();
        var abiertaAqui = conexion.State != System.Data.ConnectionState.Open;
        if (abiertaAqui)
        {
            await baseDatos.OpenConnectionAsync(ct).ConfigureAwait(false);
        }

        try
        {
            bool obtenido;
            await using (var cmd = conexion.CreateCommand())
            {
                cmd.CommandText = $"SELECT pg_try_advisory_lock({clave})";
                obtenido = (bool)(await cmd.ExecuteScalarAsync(ct).ConfigureAwait(false))!;
            }

            if (!obtenido)
            {
                return false; // otra instancia está ejecutando esta tarea
            }

            try
            {
                await accion(ct).ConfigureAwait(false);
                return true;
            }
            finally
            {
                await using var liberar = conexion.CreateCommand();
                liberar.CommandText = $"SELECT pg_advisory_unlock({clave})";
                try
                {
                    await liberar.ExecuteScalarAsync(CancellationToken.None).ConfigureAwait(false);
                }
                catch (Exception ex)
                {
                    // Al cerrar la conexión el cerrojo de sesión se libera igualmente.
                    _log.LogWarning(ex, "No se pudo liberar el cerrojo {Clave} explícitamente.", clave);
                }
            }
        }
        finally
        {
            if (abiertaAqui)
            {
                await baseDatos.CloseConnectionAsync().ConfigureAwait(false);
            }
        }
    }
}
