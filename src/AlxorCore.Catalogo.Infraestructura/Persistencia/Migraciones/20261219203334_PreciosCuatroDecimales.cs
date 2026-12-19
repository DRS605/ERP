using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AlxorCore.Catalogo.Infraestructura.Persistencia.Migraciones
{
    /// <inheritdoc />
    public partial class PreciosCuatroDecimales : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AlterColumn<decimal>(
                name: "precio_unitario",
                schema: "catalogo",
                table: "producto",
                type: "numeric(14,4)",
                nullable: false,
                oldClrType: typeof(decimal),
                oldType: "numeric(12,2)");

            migrationBuilder.AlterColumn<decimal>(
                name: "precio_compra",
                schema: "catalogo",
                table: "producto",
                type: "numeric(14,4)",
                nullable: false,
                oldClrType: typeof(decimal),
                oldType: "numeric(12,2)");

            migrationBuilder.AlterColumn<decimal>(
                name: "precio_venta",
                schema: "catalogo",
                table: "historico_precio",
                type: "numeric(14,4)",
                nullable: false,
                oldClrType: typeof(decimal),
                oldType: "numeric(12,2)");

            migrationBuilder.AlterColumn<decimal>(
                name: "precio_compra",
                schema: "catalogo",
                table: "historico_precio",
                type: "numeric(14,4)",
                nullable: false,
                oldClrType: typeof(decimal),
                oldType: "numeric(12,2)");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AlterColumn<decimal>(
                name: "precio_unitario",
                schema: "catalogo",
                table: "producto",
                type: "numeric(12,2)",
                nullable: false,
                oldClrType: typeof(decimal),
                oldType: "numeric(14,4)");

            migrationBuilder.AlterColumn<decimal>(
                name: "precio_compra",
                schema: "catalogo",
                table: "producto",
                type: "numeric(12,2)",
                nullable: false,
                oldClrType: typeof(decimal),
                oldType: "numeric(14,4)");

            migrationBuilder.AlterColumn<decimal>(
                name: "precio_venta",
                schema: "catalogo",
                table: "historico_precio",
                type: "numeric(12,2)",
                nullable: false,
                oldClrType: typeof(decimal),
                oldType: "numeric(14,4)");

            migrationBuilder.AlterColumn<decimal>(
                name: "precio_compra",
                schema: "catalogo",
                table: "historico_precio",
                type: "numeric(12,2)",
                nullable: false,
                oldClrType: typeof(decimal),
                oldType: "numeric(14,4)");
        }
    }
}
