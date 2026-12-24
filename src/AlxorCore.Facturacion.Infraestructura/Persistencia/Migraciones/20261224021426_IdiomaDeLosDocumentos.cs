using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AlxorCore.Facturacion.Infraestructura.Persistencia.Migraciones
{
    /// <inheritdoc />
    public partial class IdiomaDeLosDocumentos : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "glosario",
                schema: "facturacion",
                table: "factura",
                type: "jsonb",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "idioma",
                schema: "facturacion",
                table: "factura",
                type: "character varying(2)",
                maxLength: 2,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "concepto_idiomas",
                schema: "facturacion",
                table: "cargo_abono_defecto",
                type: "jsonb",
                nullable: false,
                defaultValueSql: "'{}'::jsonb");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "glosario",
                schema: "facturacion",
                table: "factura");

            migrationBuilder.DropColumn(
                name: "idioma",
                schema: "facturacion",
                table: "factura");

            migrationBuilder.DropColumn(
                name: "concepto_idiomas",
                schema: "facturacion",
                table: "cargo_abono_defecto");
        }
    }
}
