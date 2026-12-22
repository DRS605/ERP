-- Rol de aplicación para producción (cloud multi-tenant).
--
-- La Row-Level Security (RLS) que aísla los datos por empresa SOLO es efectiva si la aplicación se
-- conecta con un rol SIN privilegios de superusuario y SIN BYPASSRLS. En un equipo o en desarrollo la app se
-- conecta con «postgres» y ella misma crea este rol y trabaja con él (ver RolDatos); este script es para
-- producción en cloud, donde la cadena de conexión de la app DEBE usar este rol directamente.
--
-- Las migraciones (DDL: crear tablas, políticas…) se ejecutan con el rol propietario (el dueño del
-- esquema), NO con este rol. Este rol es solo de datos (DML).
--
-- Uso (como propietario/superusuario, una vez por base de datos; reejecutable):
--   psql "$URL_PROPIETARIO" -v app_pass="'una-contraseña-fuerte'" -f rol-aplicacion.sql

\set ON_ERROR_STOP on

-- Crea el rol si no existe y fija su contraseña (idempotente).
DO $$
BEGIN
    IF NOT EXISTS (SELECT 1 FROM pg_roles WHERE rolname = 'alxor_app') THEN
        CREATE ROLE alxor_app LOGIN NOSUPERUSER NOCREATEDB NOCREATEROLE NOBYPASSRLS;
    END IF;
END $$;
-- LOGIN también aquí: si lo creó la aplicación (instalación en un equipo), existe sin permiso para conectarse.
ALTER ROLE alxor_app WITH LOGIN PASSWORD :app_pass;

GRANT CONNECT ON DATABASE :"DBNAME" TO alxor_app;

-- Concede uso de cada esquema de la aplicación y DML sobre sus tablas y secuencias, y deja preparadas
-- las concesiones por defecto para las tablas/secuencias que creen futuras migraciones.
DO $$
DECLARE esq text;
BEGIN
    FOR esq IN
        SELECT nspname FROM pg_namespace
        WHERE nspname NOT IN ('pg_catalog', 'information_schema', 'public')
          AND nspname NOT LIKE 'pg_%'
    LOOP
        EXECUTE format('GRANT USAGE ON SCHEMA %I TO alxor_app', esq);
        EXECUTE format('GRANT SELECT, INSERT, UPDATE, DELETE ON ALL TABLES IN SCHEMA %I TO alxor_app', esq);
        EXECUTE format('GRANT USAGE, SELECT ON ALL SEQUENCES IN SCHEMA %I TO alxor_app', esq);
        -- Por defecto para lo que cree el propietario en el futuro.
        EXECUTE format('ALTER DEFAULT PRIVILEGES IN SCHEMA %I GRANT SELECT, INSERT, UPDATE, DELETE ON TABLES TO alxor_app', esq);
        EXECUTE format('ALTER DEFAULT PRIVILEGES IN SCHEMA %I GRANT USAGE, SELECT ON SEQUENCES TO alxor_app', esq);
    END LOOP;
END $$;

-- Comprobación: el rol no debe poder saltarse la RLS.
SELECT rolname, rolsuper, rolbypassrls FROM pg_roles WHERE rolname = 'alxor_app';
