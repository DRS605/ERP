using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AlxorCore.Compras.Infraestructura.Persistencia.Migraciones
{
    /// <inheritdoc />
    public partial class DescuentosEnPedidoCompra : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AlterColumn<decimal>(
                name: "precio_unitario",
                schema: "compras",
                table: "linea_pedido",
                type: "numeric(18,6)",
                nullable: false,
                oldClrType: typeof(decimal),
                oldType: "numeric(14,4)");

            migrationBuilder.AddColumn<decimal>(
                name: "descuento",
                schema: "compras",
                table: "linea_pedido",
                type: "numeric(5,2)",
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<decimal>(
                name: "descuento2",
                schema: "compras",
                table: "linea_pedido",
                type: "numeric(5,2)",
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<string>(
                name: "referencia_proveedor",
                schema: "compras",
                table: "linea_pedido",
                type: "character varying(60)",
                maxLength: 60,
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "descuento",
                schema: "compras",
                table: "linea_pedido");

            migrationBuilder.DropColumn(
                name: "descuento2",
                schema: "compras",
                table: "linea_pedido");

            migrationBuilder.DropColumn(
                name: "referencia_proveedor",
                schema: "compras",
                table: "linea_pedido");

            migrationBuilder.AlterColumn<decimal>(
                name: "precio_unitario",
                schema: "compras",
                table: "linea_pedido",
                type: "numeric(14,4)",
                nullable: false,
                oldClrType: typeof(decimal),
                oldType: "numeric(18,6)");
        }
    }
}
