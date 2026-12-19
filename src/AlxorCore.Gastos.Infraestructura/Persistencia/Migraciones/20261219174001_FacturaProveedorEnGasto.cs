using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AlxorCore.Gastos.Infraestructura.Persistencia.Migraciones
{
    /// <inheritdoc />
    public partial class FacturaProveedorEnGasto : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "clave_retencion",
                schema: "gastos",
                table: "gasto",
                type: "character varying(3)",
                maxLength: 3,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "numero_factura_proveedor",
                schema: "gastos",
                table: "gasto",
                type: "character varying(60)",
                maxLength: 60,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "proveedor_nif",
                schema: "gastos",
                table: "gasto",
                type: "character varying(20)",
                maxLength: 20,
                nullable: true);

            // Gastos ya registrados: la clave de retención que se aplicaba (G01) a los que tienen retención,
            // el NIF de la ficha del proveedor y el nº de la factura del buzón de recibidas, si vienen de él.
            // De todas las empresas: la RLS forzada dejaría el UPDATE sin filas.
            migrationBuilder.Sql(AlxorCore.Persistencia.RlsSql.ConTodasLasEmpresas(
                ["gastos.gasto", "terceros.proveedor", "recepcion.factura_recibida"],
                """
                UPDATE gastos.gasto SET clave_retencion = 'G01' WHERE porcentaje_irpf > 0 AND clave_retencion IS NULL;
                IF to_regclass('terceros.proveedor') IS NOT NULL THEN
                  UPDATE gastos.gasto g
                     SET proveedor_nif = LEFT(UPPER(REPLACE(REPLACE(REPLACE(COALESCE(NULLIF(TRIM(p.nif_fiscal), ''), NULLIF(TRIM(p.nif_iva), '')), ' ', ''), '-', ''), '.', '')), 20)
                    FROM terceros.proveedor p
                   WHERE g.proveedor_id = p.id AND g.proveedor_nif IS NULL;
                END IF;
                IF to_regclass('recepcion.factura_recibida') IS NOT NULL THEN
                  UPDATE gastos.gasto g
                     SET numero_factura_proveedor = LEFT(NULLIF(TRIM(f.numero_factura), ''), 60)
                    FROM recepcion.factura_recibida f
                   WHERE f.gasto_id = g.id AND g.numero_factura_proveedor IS NULL;
                END IF;
                """));
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "clave_retencion",
                schema: "gastos",
                table: "gasto");

            migrationBuilder.DropColumn(
                name: "numero_factura_proveedor",
                schema: "gastos",
                table: "gasto");

            migrationBuilder.DropColumn(
                name: "proveedor_nif",
                schema: "gastos",
                table: "gasto");
        }
    }
}
