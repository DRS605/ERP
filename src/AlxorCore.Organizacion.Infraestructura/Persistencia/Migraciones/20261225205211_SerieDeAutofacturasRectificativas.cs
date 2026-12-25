using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AlxorCore.Organizacion.Infraestructura.Persistencia.Migraciones
{
    /// <summary>Las facturas rectificativas que la empresa expide en nombre del proveedor se numeran en su propia serie (RD 1619/2012 art. 6.1.a).</summary>
    public partial class SerieDeAutofacturasRectificativas : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            System.ArgumentNullException.ThrowIfNull(migrationBuilder);
            migrationBuilder.AlterColumn<string>(
                name: "tipo_documento",
                schema: "organizacion",
                table: "serie_numeracion",
                type: "character varying(40)",
                maxLength: 40,
                nullable: false,
                oldClrType: typeof(string),
                oldType: "character varying(20)",
                oldMaxLength: 20);

            migrationBuilder.AlterColumn<string>(
                name: "tipo_documento",
                schema: "organizacion",
                table: "asignacion_serie",
                type: "character varying(40)",
                maxLength: 40,
                nullable: false,
                oldClrType: typeof(string),
                oldType: "character varying(20)",
                oldMaxLength: 20);

            migrationBuilder.Sql(AlxorCore.Persistencia.RlsSql.ConTodasLasEmpresas(["organizacion.empresa", "organizacion.serie_numeracion"], """
                  INSERT INTO organizacion.serie_numeracion (id, empresa_id, tipo_documento, prefijo, nombre, creado_en)
                    SELECT gen_random_uuid(), e.id, 'AutofacturaRectificativa', 'AFR', 'Autofacturas rectificativas', now() FROM organizacion.empresa e
                    WHERE NOT EXISTS (SELECT 1 FROM organizacion.serie_numeracion s WHERE s.empresa_id = e.id AND s.tipo_documento = 'AutofacturaRectificativa');
                """));
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            System.ArgumentNullException.ThrowIfNull(migrationBuilder);
            migrationBuilder.Sql(AlxorCore.Persistencia.RlsSql.ConTodasLasEmpresas(["organizacion.serie_numeracion", "organizacion.asignacion_serie"], """
                  DELETE FROM organizacion.asignacion_serie WHERE tipo_documento = 'AutofacturaRectificativa';
                  DELETE FROM organizacion.serie_numeracion WHERE tipo_documento = 'AutofacturaRectificativa';
                """));

            migrationBuilder.AlterColumn<string>(
                name: "tipo_documento",
                schema: "organizacion",
                table: "serie_numeracion",
                type: "character varying(20)",
                maxLength: 20,
                nullable: false,
                oldClrType: typeof(string),
                oldType: "character varying(40)",
                oldMaxLength: 40);

            migrationBuilder.AlterColumn<string>(
                name: "tipo_documento",
                schema: "organizacion",
                table: "asignacion_serie",
                type: "character varying(20)",
                maxLength: 20,
                nullable: false,
                oldClrType: typeof(string),
                oldType: "character varying(40)",
                oldMaxLength: 40);
        }
    }
}
