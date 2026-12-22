using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AlxorCore.Facturacion.Infraestructura.Persistencia.Migraciones
{
    /// <inheritdoc />
    public partial class KitDeLinea : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "kit",
                schema: "facturacion",
                table: "linea_presupuesto",
                type: "jsonb",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "kit",
                schema: "facturacion",
                table: "linea_pedido_venta",
                type: "jsonb",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "kit",
                schema: "facturacion",
                table: "linea_factura",
                type: "jsonb",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "kit",
                schema: "facturacion",
                table: "linea_albaran_venta",
                type: "jsonb",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "kit",
                schema: "facturacion",
                table: "linea_presupuesto");

            migrationBuilder.DropColumn(
                name: "kit",
                schema: "facturacion",
                table: "linea_pedido_venta");

            migrationBuilder.DropColumn(
                name: "kit",
                schema: "facturacion",
                table: "linea_factura");

            migrationBuilder.DropColumn(
                name: "kit",
                schema: "facturacion",
                table: "linea_albaran_venta");
        }
    }
}
