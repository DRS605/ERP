using AlxorCore.Persistencia;
using FluentAssertions;
using Npgsql;
using Xunit;

namespace AlxorCore.IntegrationTests;

/// <summary>
/// Las tablas llevan <c>FORCE ROW LEVEL SECURITY</c>: la política obliga también a su propietario. Una
/// migración que rellena datos sin empresa activa no ve ninguna fila y no hace nada, sin error, salvo que
/// la ejecute un superusuario (así se prueba en desarrollo, y por eso no se veía).
/// <see cref="RlsSql.ConTodasLasEmpresas"/> quita el FORCE durante el relleno y lo restaura.
/// </summary>
public sealed class RellenoMigracionConRlsTests : IClassFixture<FabricaApiPruebas>
{
    public RellenoMigracionConRlsTests(FabricaApiPruebas fabrica) => _ = fabrica; // garantiza la base creada

    [Fact]
    public async Task El_relleno_alcanza_las_filas_de_todas_las_empresas_y_deja_la_rls_forzada()
    {
        var sufijo = Guid.NewGuid().ToString("N")[..10];
        var rol = $"prop_{sufijo}";
        var esquema = $"rls_{sufijo}";
        await using var conexion = new NpgsqlConnection(FabricaApiPruebas.Conexion);
        await conexion.OpenAsync();
        async Task<object?> Sql(string sql) { await using var c = new NpgsqlCommand(sql, conexion); return await c.ExecuteScalarAsync(); }

        try
        {
            await Sql($"CREATE ROLE {rol} NOSUPERUSER NOBYPASSRLS; CREATE SCHEMA {esquema} AUTHORIZATION {rol};");
            await Sql($"""
                SET ROLE {rol};
                CREATE TABLE {esquema}.dato (id int PRIMARY KEY, empresa_id uuid NOT NULL, valor text);
                ALTER TABLE {esquema}.dato ENABLE ROW LEVEL SECURITY;
                ALTER TABLE {esquema}.dato FORCE ROW LEVEL SECURITY;
                CREATE POLICY pol ON {esquema}.dato USING (empresa_id = NULLIF(current_setting('app.empresa_actual', true), '')::uuid);
                RESET ROLE;
                INSERT INTO {esquema}.dato VALUES (1, gen_random_uuid(), NULL), (2, gen_random_uuid(), NULL);
                """);

            // Sin el bloque, el propietario no ve nada que actualizar.
            await Sql($"SET ROLE {rol}; UPDATE {esquema}.dato SET valor = 'sin bloque'; RESET ROLE;");
            (await Sql($"SELECT count(*) FROM {esquema}.dato WHERE valor IS NOT NULL")).Should().Be(0L);

            await Sql($"SET ROLE {rol}; {RlsSql.ConTodasLasEmpresas([$"{esquema}.dato", $"{esquema}.no_existe"], $"UPDATE {esquema}.dato SET valor = 'relleno';")} RESET ROLE;");

            (await Sql($"SELECT count(*) FROM {esquema}.dato WHERE valor = 'relleno'")).Should().Be(2L);
            (await Sql($"SELECT relforcerowsecurity FROM pg_class WHERE oid = '{esquema}.dato'::regclass")).Should().Be(true);
        }
        finally
        {
            await Sql($"RESET ROLE; DROP SCHEMA IF EXISTS {esquema} CASCADE; DROP ROLE IF EXISTS {rol};");
        }
    }
}
