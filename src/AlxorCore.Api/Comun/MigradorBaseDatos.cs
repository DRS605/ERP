using AlxorCore.Identidad.Infraestructura.Persistencia;
using AlxorCore.Organizacion.Infraestructura.Persistencia;
using AlxorCore.Persistencia;
using AlxorCore.Personal.Infraestructura;
using AlxorCore.Produccion.Infraestructura;
using AlxorCore.Proyectos.Infraestructura;
using Microsoft.EntityFrameworkCore;

namespace AlxorCore.Api.Comun;

/// <summary>
/// Aplica las migraciones de EF Core de <b>todos</b> los módulos en un único punto. Es la fuente única
/// de la lista de contextos: así, al añadir un módulo, solo hay que tocar aquí (no el arranque ni las
/// pruebas).
///
/// <para>
/// En cloud, las migraciones no deben ejecutarse en cada arranque (varias instancias arrancando a la
/// vez colisionarían) ni con el rol restringido de la aplicación. Se ejecutan como <b>paso previo
/// controlado</b> del despliegue, una sola vez y con el rol propietario: <c>AlxorCore.Api --migrar</c>
/// (ver <see cref="EjecutarModoMigracionAsync"/>). En desarrollo se siguen aplicando al arrancar por
/// comodidad.
/// </para>
/// </summary>
public static class MigradorBaseDatos
{
    /// <summary>Argumento de línea de comandos que activa el modo «solo migrar y salir».</summary>
    public const string ArgumentoMigrar = "--migrar";

    /// <summary>
    /// Aplica las migraciones pendientes de todos los contextos. El orden empieza por los módulos
    /// fundacionales (identidad y organización); el resto son independientes entre sí (cada uno es
    /// dueño de su esquema).
    /// </summary>
    public static async Task MigrarTodoAsync(IServiceProvider servicios, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(servicios);

        using var ambito = servicios.CreateScope();
        var sp = ambito.ServiceProvider;
        sp.GetRequiredService<RolDatos>().Suspender();

        // Algún relleno mira de qué grupo es cada empresa: aunque migre un propietario sin superusuario, las ve todas.
        using var lectura = LecturaGlobal.Abrir();

        // Orden deliberado: identidad y organización primero (base del resto); los demás, por módulo.
        await MigrarAsync<IdentidadDbContext>(sp, ct).ConfigureAwait(false);
        await MigrarAsync<OrganizacionDbContext>(sp, ct).ConfigureAwait(false);
        await MigrarAsync<AlxorCore.Terceros.Infraestructura.TercerosDbContext>(sp, ct).ConfigureAwait(false);
        await MigrarAsync<AlxorCore.Catalogo.Infraestructura.CatalogoDbContext>(sp, ct).ConfigureAwait(false);
        await MigrarAsync<AlxorCore.Facturacion.Infraestructura.FacturacionDbContext>(sp, ct).ConfigureAwait(false);
        await MigrarAsync<AlxorCore.Gastos.Infraestructura.GastosDbContext>(sp, ct).ConfigureAwait(false);
        await MigrarAsync<AlxorCore.Recepcion.Infraestructura.RecepcionDbContext>(sp, ct).ConfigureAwait(false);
        await MigrarAsync<AlxorCore.Contabilidad.Infraestructura.ContabilidadDbContext>(sp, ct).ConfigureAwait(false);
        await MigrarAsync<AlxorCore.Compras.Infraestructura.ComprasDbContext>(sp, ct).ConfigureAwait(false);
        await MigrarAsync<AlxorCore.Inventario.Infraestructura.InventarioDbContext>(sp, ct).ConfigureAwait(false);
        await MigrarAsync<ProduccionDbContext>(sp, ct).ConfigureAwait(false);
        await MigrarAsync<PersonalDbContext>(sp, ct).ConfigureAwait(false);
        await MigrarAsync<ProyectosDbContext>(sp, ct).ConfigureAwait(false);
        await MigrarAsync<AlxorCore.Tesoreria.Infraestructura.TesoreriaDbContext>(sp, ct).ConfigureAwait(false);
        await MigrarAsync<AlxorCore.Auditoria.Infraestructura.AuditoriaDbContext>(sp, ct).ConfigureAwait(false);
        await MigrarAsync<AlxorCore.Divisas.Infraestructura.DivisasDbContext>(sp, ct).ConfigureAwait(false);
        await MigrarAsync<AlxorCore.Aprobaciones.Infraestructura.AprobacionesDbContext>(sp, ct).ConfigureAwait(false);
        await MigrarAsync<AlxorCore.Integraciones.Infraestructura.IntegracionesDbContext>(sp, ct).ConfigureAwait(false);
        await MigrarAsync<AlxorCore.Personalizacion.Infraestructura.PersonalizacionDbContext>(sp, ct).ConfigureAwait(false);
        await MigrarAsync<AlxorCore.Analitica.Infraestructura.AnaliticaDbContext>(sp, ct).ConfigureAwait(false);
        await PrepararRolAsync(servicios, ct).ConfigureAwait(false);
    }

    /// <summary>
    /// Deja la aplicación trabajando con un usuario sujeto a la RLS (ver <see cref="RolDatos"/>). Después de migrar y en
    /// cada arranque que no migra.
    /// </summary>
    public static async Task PrepararRolAsync(IServiceProvider servicios, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(servicios);

        var conexion = servicios.GetRequiredService<IConfiguration>().GetConnectionString("AlxorCore")
            ?? throw new InvalidOperationException("Falta la cadena de conexión «AlxorCore» en la configuración.");
        var registrador = servicios.GetRequiredService<ILoggerFactory>().CreateLogger(typeof(RolDatos));
        switch (await servicios.GetRequiredService<RolDatos>().PrepararAsync(conexion, ct).ConfigureAwait(false))
        {
            case EstadoRolDatos.RolAplicado:
                registrador.LogInformation("La aplicación trabaja con el rol {Rol}: la base de datos separa los datos de cada empresa.", RolDatos.Nombre);
                break;
            case EstadoRolDatos.SinProteccion:
                registrador.LogWarning("El usuario de la base de datos tiene BYPASSRLS: la base de datos no separa los datos de cada empresa. Usa el rol {Rol} (scripts/sql/rol-aplicacion.sql).", RolDatos.Nombre);
                break;
            default:
                break;
        }
    }

    private static Task MigrarAsync<TContexto>(IServiceProvider sp, CancellationToken ct)
        where TContexto : DbContext
        => sp.GetRequiredService<TContexto>().Database.MigrateAsync(ct);

    /// <summary>
    /// Si entre los argumentos está <see cref="ArgumentoMigrar"/>, aplica todas las migraciones y
    /// devuelve <c>true</c> (el llamante debe terminar el proceso sin arrancar el servidor web). Pensado
    /// para el job de migración del despliegue, que corre con el rol propietario y una sola vez.
    /// </summary>
    public static async Task<bool> EjecutarModoMigracionAsync(string[] argumentos, IServiceProvider servicios, ILogger registrador, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(argumentos);
        ArgumentNullException.ThrowIfNull(registrador);

        if (Array.IndexOf(argumentos, ArgumentoMigrar) < 0)
        {
            return false;
        }

        registrador.LogInformation("Modo migración: aplicando migraciones pendientes de todos los módulos.");
        await MigrarTodoAsync(servicios, ct).ConfigureAwait(false);
        registrador.LogInformation("Modo migración: migraciones aplicadas correctamente.");
        return true;
    }
}
