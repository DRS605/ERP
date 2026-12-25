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
