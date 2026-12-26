using AlxorCore.Persistencia;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using Xunit;

namespace AlxorCore.IntegrationTests;

/// <summary>
/// La base de datos separa por sí sola los datos de cada empresa y de cada grupo, sin contar con los filtros de la
/// aplicación. Recorre <b>todas</b> las tablas con <c>empresa_id</c> o <c>grupo_id</c>: una tabla nueva sin su
/// política hace fallar estas pruebas.
/// </summary>
public sealed class AislamientoBaseDatosTests : IClassFixture<FabricaApiPruebas>
{
    // De cada empresa, pero se alcanzan desde las demás de su grupo: la propia ficha de empresa y las condiciones de un
    // tercero, que cuelgan de un maestro del grupo.
    private static readonly HashSet<string> VisiblesEnElGrupo = ["organizacion.empresa", "terceros.condiciones_tercero_empresa"];

    // Las únicas que se dejan leer enteras durante una LecturaGlobal.
    private static readonly HashSet<string> ConLecturaGlobal =
    [
        "organizacion.empresa", "integraciones.clave_api", "integraciones.entrega_webhook", "facturacion.factura_recurrente",
        "facturacion.registro_facturacion", "facturacion.configuracion_verifactu", "recepcion.buzon_correo",
        "organizacion.aviso",
    ];

    // No son de ninguna empresa: usuarios, grupos y el registro de instalaciones de la plataforma.
    private static readonly HashSet<string> Globales = ["identidad.usuario", "organizacion.grupo", "organizacion.instalacion"];

    private readonly FabricaApiPruebas _fabrica;

    public AislamientoBaseDatosTests(FabricaApiPruebas fabrica) => _fabrica = fabrica;

    private sealed record Tabla(string Nombre, bool TieneEmpresa, bool TieneGrupo, string Insercion);

    [Fact]
    public async Task La_aplicacion_trabaja_con_un_rol_que_no_se_salta_la_separacion()
    {
        using var ambito = _fabrica.Services.CreateScope();
        var bd = ambito.ServiceProvider.GetRequiredService<AlxorCore.Organizacion.Infraestructura.Persistencia.OrganizacionDbContext>();
        var salta = await bd.Database
            .SqlQueryRaw<bool>("SELECT rolsuper OR rolbypassrls AS \"Value\" FROM pg_roles WHERE rolname = current_user").ToListAsync();

        salta.Should().Equal(false);
    }

    [Fact]
    public async Task Toda_tabla_de_empresa_o_de_grupo_lleva_la_separacion_forzada()
    {
        await using var con = await AbrirAsync();
        var sinSeparar = await ListaAsync(con, """
            SELECT n.nspname || '.' || c.relname FROM pg_class c JOIN pg_namespace n ON n.oid = c.relnamespace
            WHERE c.relkind IN ('r', 'p') AND n.nspname NOT IN ('information_schema', 'public') AND n.nspname NOT LIKE 'pg\_%'
              AND (n.nspname || '.' || c.relname = 'organizacion.empresa' OR EXISTS (
                    SELECT 1 FROM pg_attribute a WHERE a.attrelid = c.oid AND a.attname IN ('empresa_id', 'grupo_id') AND NOT a.attisdropped))
              AND NOT (c.relrowsecurity AND c.relforcerowsecurity)
            """);
        string.Join(", ", sinSeparar).Should().BeEmpty("toda tabla así necesita RlsSql.Activar o ActivarPorGrupo en la migración que la crea");

        // Las que no llevan empresa ni grupo son detalle (líneas, valores…) de una que sí: se llega a ellas por su cabecera (o por la de su cabecera).
        var sueltas = await ListaAsync(con, """
            WITH RECURSIVE t AS (
                SELECT c.oid, n.nspname || '.' || c.relname AS nombre, c.relrowsecurity AS separada
                FROM pg_class c JOIN pg_namespace n ON n.oid = c.relnamespace
                WHERE c.relkind IN ('r', 'p') AND n.nspname NOT IN ('information_schema', 'public') AND n.nspname NOT LIKE 'pg\_%'
                  AND c.relname <> '__historial_migraciones'),
            protegida AS (
                SELECT oid FROM t WHERE separada
                UNION SELECT k.conrelid FROM pg_constraint k JOIN protegida p ON p.oid = k.confrelid WHERE k.contype = 'f')
            SELECT t.nombre FROM t WHERE NOT EXISTS (SELECT 1 FROM protegida p WHERE p.oid = t.oid)
            """);
        sueltas.Should().BeEquivalentTo(Globales);
    }

    [Fact]
    public async Task Cada_tabla_solo_ensena_y_deja_escribir_lo_de_su_empresa_o_su_grupo()
    {
        await using var con = await AbrirAsync();
        var tablas = await TablasAsync(con);
        tablas.Should().HaveCountGreaterThan(100);

        await using var tx = await con.BeginTransactionAsync();
        await EjecutarAsync(con, "SET session_replication_role = replica"); // sin claves ajenas: basta una fila por tabla

        var (grupo, empresa, otroGrupo, otraEmpresa, hermana) = (Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid());
        await EjecutarAsync(con, tablas.Single(t => t.Nombre == "organizacion.empresa").Insercion, hermana, grupo);
        await EjecutarAsync(con, tablas.Single(t => t.Nombre == "organizacion.empresa").Insercion, otraEmpresa, otroGrupo);

        var fallos = new List<string>();
        foreach (var t in tablas)
        {
            await EjecutarAsync(con, "SET LOCAL ROLE none");
            await EjecutarAsync(con, t.Insercion, empresa, grupo);
            await EjecutarAsync(con, $"SET LOCAL ROLE {RolDatos.Nombre}");

            async Task Comprobar(string caso, bool seVe, Guid? comoEmpresa, Guid? comoGrupo, bool global = false)
            {
                await SesionAsync(con, comoEmpresa, comoGrupo, comoEmpresa ?? Guid.NewGuid(), global);
                var ve = await ContarAsync(con, $"SELECT count(*) FROM {t.Nombre} WHERE {Dueno(t)}", empresa, grupo) == 1;
                if (ve != seVe)
                {
                    fallos.Add($"{t.Nombre}: {caso} {(ve ? "se ve" : "no se ve")}");
                }
            }

            await Comprobar("en su empresa", true, empresa, grupo);
            await Comprobar("desde otra empresa de otro grupo", false, otraEmpresa, otroGrupo);
            await Comprobar("sin empresa elegida", false, null, null);
            await Comprobar("en una lectura global", ConLecturaGlobal.Contains(t.Nombre), null, null, global: true);
            if (t.TieneEmpresa)
            {
                await Comprobar("desde otra empresa del mismo grupo", VisiblesEnElGrupo.Contains(t.Nombre), hermana, grupo);
            }

            foreach (var global in new[] { false, true })
            {
                await SesionAsync(con, otraEmpresa, otroGrupo, Guid.NewGuid(), global);
                if (await ContarAsync(con, $"WITH x AS (DELETE FROM {t.Nombre} WHERE {Dueno(t)} RETURNING 1) SELECT count(*) FROM x", empresa, grupo) > 0)
                {
                    fallos.Add($"{t.Nombre}: se borra desde otra empresa");
                }

                await tx.SaveAsync("alta");
                try
                {
                    await EjecutarAsync(con, t.Insercion, empresa, grupo);
                    fallos.Add($"{t.Nombre}: se da de alta en otra empresa");
                }
                catch (PostgresException ex) when (ex.SqlState == PostgresErrorCodes.InsufficientPrivilege)
                {
                    // Lo esperado: «new row violates row-level security policy».
                }

                await tx.RollbackAsync("alta");
            }
        }

        string.Join(Environment.NewLine, fallos).Should().BeEmpty();
    }

    [Fact]
    public async Task Antes_de_elegir_empresa_cada_usuario_ve_solo_las_suyas_y_no_puede_darse_acceso()
    {
        await using var con = await AbrirAsync();
        var tablas = (await TablasAsync(con)).ToDictionary(t => t.Nombre);
        await using var tx = await con.BeginTransactionAsync();
        await EjecutarAsync(con, "SET session_replication_role = replica");

        var (usuario, suya, retirada, ajena) = (Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid());
        foreach (var e in new[] { suya, retirada, ajena })
        {
            await EjecutarAsync(con, tablas["organizacion.empresa"].Insercion, e, Guid.NewGuid());
            await EjecutarAsync(con, tablas["organizacion.rol_personalizado"].Insercion, e, Guid.NewGuid());
        }

        const string Alta = "INSERT INTO organizacion.membresia (id, usuario_id, empresa_id, rol_codigo, estado, creado_en) VALUES (gen_random_uuid(), $1, $2, 'propietario', $3, now())";
        await EjecutarAsync(con, Alta, usuario, suya, "Activa");
        await EjecutarAsync(con, Alta, usuario, retirada, "Revocada");
        await EjecutarAsync(con, Alta, Guid.NewGuid(), ajena, "Activa");

        await EjecutarAsync(con, $"SET LOCAL ROLE {RolDatos.Nombre}");
        await SesionAsync(con, null, null, usuario, global: false);

        (await ListaAsync(con, "SELECT id::text FROM organizacion.empresa")).Should().Equal(suya.ToString());
        (await ListaAsync(con, "SELECT empresa_id::text FROM organizacion.rol_personalizado")).Should().Equal(suya.ToString());
        (await ListaAsync(con, "SELECT empresa_id::text FROM organizacion.membresia")).Should().BeEquivalentTo([suya.ToString(), retirada.ToString()]);

        var reactivar = await ContarAsync(con, "WITH x AS (UPDATE organizacion.membresia SET estado = 'Activa' WHERE usuario_id = $1 RETURNING 1) SELECT count(*) FROM x", usuario);
        reactivar.Should().Be(0);
        var darseAcceso = () => EjecutarAsync(con, Alta, usuario, ajena, "Activa");
        (await darseAcceso.Should().ThrowAsync<PostgresException>()).Which.SqlState.Should().Be(PostgresErrorCodes.InsufficientPrivilege);
    }

    [Theory]
    [InlineData("NOSUPERUSER NOBYPASSRLS", EstadoRolDatos.ConexionRestringida)]
    [InlineData("NOSUPERUSER BYPASSRLS", EstadoRolDatos.SinProteccion)]
    [InlineData("SUPERUSER", EstadoRolDatos.RolAplicado)]
    public async Task Solo_cambia_de_rol_si_el_usuario_de_la_conexion_es_superusuario(string atributos, EstadoRolDatos esperado)
    {
        var usuario = $"prueba_{Guid.NewGuid():N}"[..20];
        await using var con = await AbrirAsync();
        await EjecutarAsync(con, $"CREATE ROLE {usuario} LOGIN PASSWORD '{usuario}' {atributos}");
        try
        {
            var conexion = new NpgsqlConnectionStringBuilder(FabricaApiPruebas.Conexion) { Username = usuario, Password = usuario, Pooling = false };
            var rol = new RolDatos();

            (await rol.PrepararAsync(conexion.ConnectionString)).Should().Be(esperado);
            rol.Actual.Should().Be(esperado == EstadoRolDatos.RolAplicado ? RolDatos.Nombre : "none");
            rol.Suspender();
            rol.Actual.Should().Be("none");
        }
        finally
        {
            await EjecutarAsync(con, $"DROP OWNED BY {usuario}; DROP ROLE {usuario}");
        }
    }

    private static string Dueno(Tabla t) => t.Nombre == "organizacion.empresa" ? "id = $1 AND grupo_id = $2"
        : string.Join(" AND ", new[] { t.TieneEmpresa ? "empresa_id = $1" : "$1::uuid IS NOT NULL", t.TieneGrupo ? "grupo_id = $2" : "$2::uuid IS NOT NULL" });

    /// <summary>Las tablas de empresa o de grupo, con la inserción de una fila mínima ($1 = empresa, $2 = grupo).</summary>
    private static async Task<List<Tabla>> TablasAsync(NpgsqlConnection con)
    {
        await using var c = new NpgsqlCommand("""
            SELECT n.nspname || '.' || c.relname,
                   bool_or(a.attname = 'empresa_id') OR n.nspname || '.' || c.relname = 'organizacion.empresa',
                   bool_or(a.attname = 'grupo_id'),
                   format('INSERT INTO %I.%I (%s) SELECT %s FROM (SELECT $1::uuid AS e, $2::uuid AS g) x', n.nspname, c.relname,
                     string_agg(quote_ident(a.attname), ', ' ORDER BY a.attnum),
                     string_agg(CASE
                       WHEN a.attname = 'empresa_id' OR (n.nspname || '.' || c.relname = 'organizacion.empresa' AND a.attname = 'id') THEN 'x.e'
                       WHEN a.attname = 'grupo_id' THEN 'x.g'
                       ELSE CASE format_type(a.atttypid, -1)
                         WHEN 'uuid' THEN 'gen_random_uuid()' WHEN 'integer' THEN '1' WHEN 'bigint' THEN '1' WHEN 'numeric' THEN '1'
                         WHEN 'boolean' THEN 'false' WHEN 'date' THEN 'current_date' WHEN 'timestamp with time zone' THEN 'now()'
                         WHEN 'jsonb' THEN '''{}''::jsonb' WHEN 'text[]' THEN '''{}''::text[]' WHEN 'uuid[]' THEN '''{}''::uuid[]' WHEN 'bytea' THEN '''x''::bytea'
                         ELSE format('left(md5(random()::text), %s)', least(coalesce(nullif(a.atttypmod, -1) - 4, 12), 12)) END END, ', ' ORDER BY a.attnum))
            FROM pg_class c JOIN pg_namespace n ON n.oid = c.relnamespace
            JOIN pg_attribute a ON a.attrelid = c.oid AND a.attnum > 0 AND NOT a.attisdropped AND a.attgenerated = '' AND a.attidentity = ''
              AND (a.attnotnull OR a.attname IN ('empresa_id', 'grupo_id') OR (a.attname = 'producto_id' AND c.relname IN ('cuenta_articulo', 'centro_coste_articulo', 'ubicacion_defecto')))
            WHERE c.relkind IN ('r', 'p') AND n.nspname NOT IN ('information_schema', 'public') AND n.nspname NOT LIKE 'pg\_%'
            GROUP BY n.nspname, c.relname
            HAVING bool_or(a.attname IN ('empresa_id', 'grupo_id'))
            ORDER BY 1
            """, con);
        await using var filas = await c.ExecuteReaderAsync();
        var tablas = new List<Tabla>();
        while (await filas.ReadAsync())
        {
            tablas.Add(new Tabla(filas.GetString(0), filas.GetBoolean(1), filas.GetBoolean(2), filas.GetString(3)));
        }

        return tablas;
    }

    private static async Task<NpgsqlConnection> AbrirAsync()
    {
        var con = new NpgsqlConnection(FabricaApiPruebas.Conexion);
        await con.OpenAsync();
        return con;
    }

    private static Task SesionAsync(NpgsqlConnection con, Guid? empresa, Guid? grupo, Guid usuario, bool global) =>
        EjecutarAsync(con, """
            SELECT set_config('app.empresa_actual', $1, true), set_config('app.grupo_actual', $2, true),
                   set_config('app.usuario_actual', $3, true), set_config('app.lectura_global', $4, true)
            """, empresa?.ToString() ?? "", grupo?.ToString() ?? "", usuario.ToString(), global ? "si" : "");

    private static async Task EjecutarAsync(NpgsqlConnection con, string sql, params object[] valores)
    {
        await using var c = Comando(con, sql, valores);
        await c.ExecuteNonQueryAsync();
    }

    private static async Task<long> ContarAsync(NpgsqlConnection con, string sql, params object[] valores)
    {
        await using var c = Comando(con, sql, valores);
        return (long)(await c.ExecuteScalarAsync())!;
    }

    private static async Task<List<string>> ListaAsync(NpgsqlConnection con, string sql)
    {
        await using var c = Comando(con, sql, []);
        await using var filas = await c.ExecuteReaderAsync();
        var lista = new List<string>();
        while (await filas.ReadAsync())
        {
            lista.Add(filas.GetString(0));
        }

        return lista;
    }

    private static NpgsqlCommand Comando(NpgsqlConnection con, string sql, object[] valores)
    {
        var c = new NpgsqlCommand(sql, con);
        foreach (var valor in valores)
        {
            c.Parameters.Add(new NpgsqlParameter { Value = valor });
        }

        return c;
    }
}
