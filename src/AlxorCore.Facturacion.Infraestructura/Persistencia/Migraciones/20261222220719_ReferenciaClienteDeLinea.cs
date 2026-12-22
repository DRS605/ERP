using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AlxorCore.Facturacion.Infraestructura.Persistencia.Migraciones
{
    /// <inheritdoc />
    public partial class ReferenciaClienteDeLinea : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "referencia_cliente",
                schema: "facturacion",
                table: "linea_presupuesto",
                type: "character varying(60)",
                maxLength: 60,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "referencia_cliente",
                schema: "facturacion",
                table: "linea_pedido_venta",
                type: "character varying(60)",
                maxLength: 60,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "referencia_cliente",
                schema: "facturacion",
                table: "linea_factura",
                type: "character varying(60)",
                maxLength: 60,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "referencia_cliente",
                schema: "facturacion",
                table: "linea_albaran_venta",
                type: "character varying(60)",
                maxLength: 60,
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "referencia_cliente",
                schema: "facturacion",
                table: "linea_presupuesto");

            migrationBuilder.DropColumn(
                name: "referencia_cliente",
                schema: "facturacion",
                table: "linea_pedido_venta");

            migrationBuilder.DropColumn(
                name: "referencia_cliente",
                schema: "facturacion",
                table: "linea_factura");

            migrationBuilder.DropColumn(
                name: "referencia_cliente",
                schema: "facturacion",
                table: "linea_albaran_venta");
        }
    }
}
