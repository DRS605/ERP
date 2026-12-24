using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AlxorCore.Facturacion.Infraestructura.Persistencia.Migraciones
{
    /// <inheritdoc />
    public partial class MonedaDeLosDocumentosDeVenta : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<decimal>(
                name: "importe_divisa",
                schema: "facturacion",
                table: "vencimiento_factura",
                type: "numeric(14,2)",
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "cambio",
                schema: "facturacion",
                table: "presupuesto",
                type: "numeric(24,14)",
                nullable: false,
                defaultValue: 1m);

            migrationBuilder.AddColumn<bool>(
                name: "cambio_pactado",
                schema: "facturacion",
                table: "presupuesto",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<string>(
                name: "divisa",
                schema: "facturacion",
                table: "presupuesto",
                type: "character varying(3)",
                maxLength: 3,
                nullable: false,
                defaultValue: "EUR");

            migrationBuilder.AddColumn<decimal>(
                name: "cambio",
                schema: "facturacion",
                table: "pedido_venta",
                type: "numeric(24,14)",
                nullable: false,
                defaultValue: 1m);

            migrationBuilder.AddColumn<bool>(
                name: "cambio_pactado",
                schema: "facturacion",
                table: "pedido_venta",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<string>(
                name: "divisa",
                schema: "facturacion",
                table: "pedido_venta",
                type: "character varying(3)",
                maxLength: 3,
                nullable: false,
                defaultValue: "EUR");

            migrationBuilder.AddColumn<decimal>(
                name: "base_divisa",
                schema: "facturacion",
                table: "linea_factura",
                type: "numeric(14,2)",
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "cuota_iva_divisa",
                schema: "facturacion",
                table: "linea_factura",
                type: "numeric(14,2)",
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "cuota_recargo_divisa",
                schema: "facturacion",
                table: "linea_factura",
                type: "numeric(14,2)",
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "precio_divisa",
                schema: "facturacion",
                table: "linea_factura",
                type: "numeric(18,6)",
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "base_divisa",
                schema: "facturacion",
                table: "factura",
                type: "numeric(14,2)",
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "cambio",
                schema: "facturacion",
                table: "factura",
                type: "numeric(24,14)",
                nullable: false,
                defaultValue: 1m);

            migrationBuilder.AddColumn<bool>(
                name: "cambio_pactado",
                schema: "facturacion",
                table: "factura",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<decimal>(
                name: "cuota_iva_divisa",
                schema: "facturacion",
                table: "factura",
                type: "numeric(14,2)",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "divisa",
                schema: "facturacion",
                table: "factura",
                type: "character varying(3)",
                maxLength: 3,
                nullable: false,
                defaultValue: "EUR");

            migrationBuilder.AddColumn<decimal>(
                name: "recargo_divisa",
                schema: "facturacion",
                table: "factura",
                type: "numeric(14,2)",
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "retencion_divisa",
                schema: "facturacion",
                table: "factura",
                type: "numeric(14,2)",
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "total_divisa",
                schema: "facturacion",
                table: "factura",
                type: "numeric(14,2)",
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "cambio",
                schema: "facturacion",
                table: "albaran_venta",
                type: "numeric(24,14)",
                nullable: false,
                defaultValue: 1m);

            migrationBuilder.AddColumn<bool>(
                name: "cambio_pactado",
                schema: "facturacion",
                table: "albaran_venta",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<string>(
                name: "divisa",
                schema: "facturacion",
                table: "albaran_venta",
                type: "character varying(3)",
                maxLength: 3,
                nullable: false,
                defaultValue: "EUR");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "importe_divisa",
                schema: "facturacion",
                table: "vencimiento_factura");

            migrationBuilder.DropColumn(
                name: "cambio",
                schema: "facturacion",
                table: "presupuesto");

            migrationBuilder.DropColumn(
                name: "cambio_pactado",
                schema: "facturacion",
                table: "presupuesto");

            migrationBuilder.DropColumn(
                name: "divisa",
                schema: "facturacion",
                table: "presupuesto");

            migrationBuilder.DropColumn(
                name: "cambio",
                schema: "facturacion",
                table: "pedido_venta");

            migrationBuilder.DropColumn(
                name: "cambio_pactado",
                schema: "facturacion",
                table: "pedido_venta");

            migrationBuilder.DropColumn(
                name: "divisa",
                schema: "facturacion",
                table: "pedido_venta");

            migrationBuilder.DropColumn(
                name: "base_divisa",
                schema: "facturacion",
                table: "linea_factura");

            migrationBuilder.DropColumn(
                name: "cuota_iva_divisa",
                schema: "facturacion",
                table: "linea_factura");

            migrationBuilder.DropColumn(
                name: "cuota_recargo_divisa",
                schema: "facturacion",
                table: "linea_factura");

            migrationBuilder.DropColumn(
                name: "precio_divisa",
                schema: "facturacion",
                table: "linea_factura");

            migrationBuilder.DropColumn(
                name: "base_divisa",
                schema: "facturacion",
                table: "factura");

            migrationBuilder.DropColumn(
                name: "cambio",
                schema: "facturacion",
                table: "factura");

            migrationBuilder.DropColumn(
                name: "cambio_pactado",
                schema: "facturacion",
                table: "factura");

            migrationBuilder.DropColumn(
                name: "cuota_iva_divisa",
                schema: "facturacion",
                table: "factura");

            migrationBuilder.DropColumn(
                name: "divisa",
                schema: "facturacion",
                table: "factura");

            migrationBuilder.DropColumn(
                name: "recargo_divisa",
                schema: "facturacion",
                table: "factura");

            migrationBuilder.DropColumn(
                name: "retencion_divisa",
                schema: "facturacion",
                table: "factura");

            migrationBuilder.DropColumn(
                name: "total_divisa",
                schema: "facturacion",
                table: "factura");

            migrationBuilder.DropColumn(
                name: "cambio",
                schema: "facturacion",
                table: "albaran_venta");

            migrationBuilder.DropColumn(
                name: "cambio_pactado",
                schema: "facturacion",
                table: "albaran_venta");

            migrationBuilder.DropColumn(
                name: "divisa",
                schema: "facturacion",
                table: "albaran_venta");
        }
    }
}
