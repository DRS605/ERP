using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AlxorCore.Compras.Infraestructura.Persistencia.Migraciones
{
    /// <inheritdoc />
    public partial class PrecioPedidoCompraCuatroDecimales : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AlterColumn<decimal>(
                name: "precio_unitario",
                schema: "compras",
                table: "linea_pedido",
                type: "numeric(14,4)",
                nullable: false,
                oldClrType: typeof(decimal),
                oldType: "numeric(14,2)");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AlterColumn<decimal>(
                name: "precio_unitario",
                schema: "compras",
                table: "linea_pedido",
                type: "numeric(14,2)",
                nullable: false,
                oldClrType: typeof(decimal),
                oldType: "numeric(14,4)");
        }
    }
}
