using Npgsql;

namespace AlxorCore.Persistencia;

/// <summary>Cómo queda la conexión de la aplicación respecto a la Row-Level Security.</summary>
public enum EstadoRolDatos
{
    /// <summary>El usuario de la conexión ya está sujeto a la RLS: no hay que cambiar de rol.</summary>
    ConexionRestringida,

    /// <summary>El usuario de la conexión es superusuario: se trabaja con <see cref="RolDatos.Nombre"/>.</summary>
    RolAplicado,

    /// <summary>El usuario se salta la RLS (<c>BYPASSRLS</c>) y no puede crear el rol: la RLS no actúa.</summary>
    SinProteccion,
}

/// <summary>
/// Rol de PostgreSQL con el que trabaja la aplicación. PostgreSQL no aplica la RLS a los superusuarios, y la
/// instalación en un equipo se conecta con <c>postgres</c>: con ese usuario se aplican las migraciones y, después,
/// cada conexión pasa a <see cref="Nombre"/> (sin superusuario, sin <c>BYPASSRLS</c> y solo con permiso para leer y
/// escribir datos), así que la RLS actúa también ahí. En cloud la conexión ya usa un rol restringido
/// (<c>scripts/sql/rol-aplicacion.sql</c>) y no cambia nada.
/// </summary>
public sealed class RolDatos
{
    /// <summary>Rol restringido de la aplicación.</summary>
    public const string Nombre = "alxor_app";

    private volatile bool _activo;

    /// <summary>Rol que toma cada conexión al abrirse; <c>none</c> (el propio usuario) mientras se migra o si no hace falta.</summary>
    public string Actual => _activo ? Nombre : "none";

    /// <summary>Vuelve a trabajar con el usuario de la conexión: las migraciones crean y cambian tablas.</summary>
    public void Suspender() => _activo = false;

    /// <summary>
    /// Si el usuario de la conexión es superusuario, crea el rol restringido (si no existe), le da permiso sobre las
    /// tablas de la aplicación y lo pone en uso. Se puede repetir en cada arranque: alcanza a las tablas nuevas.
    /// </summary>
    public async Task<EstadoRolDatos> PrepararAsync(string conexion, CancellationToken ct = default)
    {
        await using var con = new NpgsqlConnection(conexion);
        await con.OpenAsync(ct).ConfigureAwait(false);

        bool superusuario, saltaRls;
        await using (var consulta = new NpgsqlCommand("SELECT rolsuper, rolbypassrls FROM pg_roles WHERE rolname = current_user", con))
        await using (var fila = await consulta.ExecuteReaderAsync(ct).ConfigureAwait(false))
        {
            await fila.ReadAsync(ct).ConfigureAwait(false);
            (superusuario, saltaRls) = (fila.GetBoolean(0), fila.GetBoolean(1));
        }

        if (!superusuario)
        {
            _activo = false;
            return saltaRls ? EstadoRolDatos.SinProteccion : EstadoRolDatos.ConexionRestringida;
        }

        await using (var preparar = new NpgsqlCommand(SqlPreparar, con))
        {
            await preparar.ExecuteNonQueryAsync(ct).ConfigureAwait(false);
        }

        _activo = true;
        return EstadoRolDatos.RolAplicado;
    }

    // Los roles son de todo el servidor y puede haber varias bases arrancando a la vez: que otra lo cree antes no es un fallo.
    private const string SqlPreparar = $"""
        DO $rol$
        DECLARE esq text;
        BEGIN
            PERFORM pg_advisory_xact_lock(710100);
            IF NOT EXISTS (SELECT 1 FROM pg_roles WHERE rolname = '{Nombre}') THEN
                BEGIN
                    CREATE ROLE {Nombre} NOLOGIN NOSUPERUSER NOCREATEDB NOCREATEROLE NOBYPASSRLS;
                EXCEPTION WHEN duplicate_object OR unique_violation THEN NULL;
                END;
            END IF;
            IF EXISTS (SELECT 1 FROM pg_roles WHERE rolname = '{Nombre}' AND (rolsuper OR rolbypassrls)) THEN
                ALTER ROLE {Nombre} NOSUPERUSER NOBYPASSRLS;
            END IF;
            FOR esq IN
                SELECT nspname FROM pg_namespace
                WHERE nspname NOT IN ('information_schema', 'public') AND nspname NOT LIKE 'pg\_%'
            LOOP
                EXECUTE format('GRANT USAGE ON SCHEMA %I TO {Nombre}', esq);
                EXECUTE format('GRANT SELECT, INSERT, UPDATE, DELETE ON ALL TABLES IN SCHEMA %I TO {Nombre}', esq);
                EXECUTE format('GRANT USAGE, SELECT ON ALL SEQUENCES IN SCHEMA %I TO {Nombre}', esq);
            END LOOP;
        END $rol$;
        """;
}
