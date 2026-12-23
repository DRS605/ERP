using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AlxorCore.Facturacion.Infraestructura.Persistencia.Migraciones
{
    /// <inheritdoc />
    public partial class PedidoVentaCompleto : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "forma_pago_id",
                schema: "facturacion",
                table: "pedido_venta",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "forma_pago_nombre",
                schema: "facturacion",
                table: "pedido_venta",
                type: "character varying(200)",
                maxLength: 200,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "notas_internas",
                schema: "facturacion",
                table: "pedido_venta",
                type: "character varying(1000)",
                maxLength: 1000,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "solicitado_por",
                schema: "facturacion",
                table: "pedido_venta",
                type: "character varying(120)",
                maxLength: 120,
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "urgente",
                schema: "facturacion",
                table: "pedido_venta",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<string>(
                name: "via",
                schema: "facturacion",
                table: "pedido_venta",
                type: "character varying(20)",
                maxLength: 20,
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "cantidad_anulada",
                schema: "facturacion",
                table: "linea_pedido_venta",
                type: "numeric(14,3)",
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<string>(
                name: "motivo_anulada",
                schema: "facturacion",
                table: "linea_pedido_venta",
                type: "character varying(200)",
                maxLength: 200,
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "forma_pago_id",
                schema: "facturacion",
                table: "albaran_venta",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "forma_pago_nombre",
                schema: "facturacion",
                table: "albaran_venta",
                type: "character varying(120)",
                maxLength: 120,
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "forma_pago_id",
                schema: "facturacion",
                table: "pedido_venta");

            migrationBuilder.DropColumn(
                name: "forma_pago_nombre",
                schema: "facturacion",
                table: "pedido_venta");

            migrationBuilder.DropColumn(
                name: "notas_internas",
                schema: "facturacion",
                table: "pedido_venta");

            migrationBuilder.DropColumn(
                name: "solicitado_por",
                schema: "facturacion",
                table: "pedido_venta");

            migrationBuilder.DropColumn(
                name: "urgente",
                schema: "facturacion",
                table: "pedido_venta");

            migrationBuilder.DropColumn(
                name: "via",
                schema: "facturacion",
                table: "pedido_venta");

            migrationBuilder.DropColumn(
                name: "cantidad_anulada",
                schema: "facturacion",
                table: "linea_pedido_venta");

            migrationBuilder.DropColumn(
                name: "motivo_anulada",
                schema: "facturacion",
                table: "linea_pedido_venta");

            migrationBuilder.DropColumn(
                name: "forma_pago_id",
                schema: "facturacion",
                table: "albaran_venta");

            migrationBuilder.DropColumn(
                name: "forma_pago_nombre",
                schema: "facturacion",
                table: "albaran_venta");
        }
    }
}
