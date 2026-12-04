using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AlxorCore.Facturacion.Infraestructura.Persistencia.Migraciones
{
    /// <inheritdoc />
    public partial class PrecioPorUnidadPactada : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<decimal>(
                name: "factor_precio",
                schema: "facturacion",
                table: "linea_factura",
                type: "numeric(14,4)",
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<decimal>(
                name: "precio_en_unidad_precio",
                schema: "facturacion",
                table: "linea_factura",
                type: "numeric(14,4)",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "unidad_precio",
                schema: "facturacion",
                table: "linea_factura",
                type: "character varying(20)",
                maxLength: 20,
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "factor_precio",
                schema: "facturacion",
                table: "linea_factura");

            migrationBuilder.DropColumn(
                name: "precio_en_unidad_precio",
                schema: "facturacion",
                table: "linea_factura");

            migrationBuilder.DropColumn(
                name: "unidad_precio",
                schema: "facturacion",
                table: "linea_factura");
        }
    }
}
