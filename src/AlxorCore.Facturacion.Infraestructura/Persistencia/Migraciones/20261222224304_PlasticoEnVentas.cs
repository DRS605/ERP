using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AlxorCore.Facturacion.Infraestructura.Persistencia.Migraciones
{
    /// <inheritdoc />
    public partial class PlasticoEnVentas : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "es_impuesto_plastico",
                schema: "facturacion",
                table: "linea_factura",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<string>(
                name: "plastico",
                schema: "facturacion",
                table: "linea_factura",
                type: "jsonb",
                nullable: false,
                defaultValueSql: "'[]'::jsonb");

            migrationBuilder.AddColumn<string>(
                name: "plastico",
                schema: "facturacion",
                table: "linea_albaran_venta",
                type: "jsonb",
                nullable: false,
                defaultValueSql: "'[]'::jsonb");

            migrationBuilder.AddColumn<string>(
                name: "mencion_plastico",
                schema: "facturacion",
                table: "factura",
                type: "character varying(1000)",
                maxLength: 1000,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "mencion_plastico",
                schema: "facturacion",
                table: "albaran_venta",
                type: "character varying(1000)",
                maxLength: 1000,
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "es_impuesto_plastico",
                schema: "facturacion",
                table: "linea_factura");

            migrationBuilder.DropColumn(
                name: "plastico",
                schema: "facturacion",
                table: "linea_factura");

            migrationBuilder.DropColumn(
                name: "plastico",
                schema: "facturacion",
                table: "linea_albaran_venta");

            migrationBuilder.DropColumn(
                name: "mencion_plastico",
                schema: "facturacion",
                table: "factura");

            migrationBuilder.DropColumn(
                name: "mencion_plastico",
                schema: "facturacion",
                table: "albaran_venta");
        }
    }
}
