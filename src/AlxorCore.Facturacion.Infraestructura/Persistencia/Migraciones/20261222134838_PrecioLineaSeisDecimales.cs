using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AlxorCore.Facturacion.Infraestructura.Persistencia.Migraciones
{
    /// <inheritdoc />
    public partial class PrecioLineaSeisDecimales : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AlterColumn<decimal>(
                name: "precio_unitario",
                schema: "facturacion",
                table: "linea_recurrente",
                type: "numeric(18,6)",
                nullable: false,
                oldClrType: typeof(decimal),
                oldType: "numeric(14,4)");

            migrationBuilder.AddColumn<bool>(
                name: "segun_tarifa",
                schema: "facturacion",
                table: "linea_recurrente",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AlterColumn<decimal>(
                name: "precio_unitario",
                schema: "facturacion",
                table: "linea_presupuesto",
                type: "numeric(18,6)",
                nullable: false,
                oldClrType: typeof(decimal),
                oldType: "numeric(14,4)");

            migrationBuilder.AlterColumn<decimal>(
                name: "precio_unitario",
                schema: "facturacion",
                table: "linea_pedido_venta",
                type: "numeric(18,6)",
                nullable: false,
                oldClrType: typeof(decimal),
                oldType: "numeric(14,4)");

            migrationBuilder.AlterColumn<decimal>(
                name: "precio_unitario",
                schema: "facturacion",
                table: "linea_factura",
                type: "numeric(18,6)",
                nullable: false,
                oldClrType: typeof(decimal),
                oldType: "numeric(14,4)");

            migrationBuilder.AlterColumn<decimal>(
                name: "precio_en_unidad_precio",
                schema: "facturacion",
                table: "linea_factura",
                type: "numeric(18,6)",
                nullable: true,
                oldClrType: typeof(decimal),
                oldType: "numeric(14,4)",
                oldNullable: true);

            migrationBuilder.AlterColumn<decimal>(
                name: "factor_precio",
                schema: "facturacion",
                table: "linea_factura",
                type: "numeric(18,6)",
                nullable: false,
                oldClrType: typeof(decimal),
                oldType: "numeric(14,4)");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "segun_tarifa",
                schema: "facturacion",
                table: "linea_recurrente");

            migrationBuilder.AlterColumn<decimal>(
                name: "precio_unitario",
                schema: "facturacion",
                table: "linea_recurrente",
                type: "numeric(14,4)",
                nullable: false,
                oldClrType: typeof(decimal),
                oldType: "numeric(18,6)");

            migrationBuilder.AlterColumn<decimal>(
                name: "precio_unitario",
                schema: "facturacion",
                table: "linea_presupuesto",
                type: "numeric(14,4)",
                nullable: false,
                oldClrType: typeof(decimal),
                oldType: "numeric(18,6)");

            migrationBuilder.AlterColumn<decimal>(
                name: "precio_unitario",
                schema: "facturacion",
                table: "linea_pedido_venta",
                type: "numeric(14,4)",
                nullable: false,
                oldClrType: typeof(decimal),
                oldType: "numeric(18,6)");

            migrationBuilder.AlterColumn<decimal>(
                name: "precio_unitario",
                schema: "facturacion",
                table: "linea_factura",
                type: "numeric(14,4)",
                nullable: false,
                oldClrType: typeof(decimal),
                oldType: "numeric(18,6)");

            migrationBuilder.AlterColumn<decimal>(
                name: "precio_en_unidad_precio",
                schema: "facturacion",
                table: "linea_factura",
                type: "numeric(14,4)",
                nullable: true,
                oldClrType: typeof(decimal),
                oldType: "numeric(18,6)",
                oldNullable: true);

            migrationBuilder.AlterColumn<decimal>(
                name: "factor_precio",
                schema: "facturacion",
                table: "linea_factura",
                type: "numeric(14,4)",
                nullable: false,
                oldClrType: typeof(decimal),
                oldType: "numeric(18,6)");
        }
    }
}
