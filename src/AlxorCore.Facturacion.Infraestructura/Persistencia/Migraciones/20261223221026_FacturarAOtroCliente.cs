using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AlxorCore.Facturacion.Infraestructura.Persistencia.Migraciones
{
    /// <inheritdoc />
    public partial class FacturarAOtroCliente : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "facturar_a_id",
                schema: "facturacion",
                table: "presupuesto",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "facturar_a_nombre",
                schema: "facturacion",
                table: "presupuesto",
                type: "character varying(200)",
                maxLength: 200,
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "facturar_a_id",
                schema: "facturacion",
                table: "pedido_venta",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "facturar_a_nombre",
                schema: "facturacion",
                table: "pedido_venta",
                type: "character varying(200)",
                maxLength: 200,
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "entregado_a_id",
                schema: "facturacion",
                table: "linea_factura",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "entregado_a_nombre",
                schema: "facturacion",
                table: "linea_factura",
                type: "character varying(200)",
                maxLength: 200,
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "facturar_a_id",
                schema: "facturacion",
                table: "albaran_venta",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "facturar_a_nombre",
                schema: "facturacion",
                table: "albaran_venta",
                type: "character varying(200)",
                maxLength: 200,
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "ix_presupuesto_facturar_a",
                schema: "facturacion",
                table: "presupuesto",
                column: "facturar_a_id",
                filter: "facturar_a_id IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "ix_pedido_venta_facturar_a",
                schema: "facturacion",
                table: "pedido_venta",
                column: "facturar_a_id",
                filter: "facturar_a_id IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "ix_linea_factura_entregado_a",
                schema: "facturacion",
                table: "linea_factura",
                column: "entregado_a_id",
                filter: "entregado_a_id IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "ix_albaran_venta_facturar_a",
                schema: "facturacion",
                table: "albaran_venta",
                column: "facturar_a_id",
                filter: "facturar_a_id IS NOT NULL");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "ix_presupuesto_facturar_a",
                schema: "facturacion",
                table: "presupuesto");

            migrationBuilder.DropIndex(
                name: "ix_pedido_venta_facturar_a",
                schema: "facturacion",
                table: "pedido_venta");

            migrationBuilder.DropIndex(
                name: "ix_linea_factura_entregado_a",
                schema: "facturacion",
                table: "linea_factura");

            migrationBuilder.DropIndex(
                name: "ix_albaran_venta_facturar_a",
                schema: "facturacion",
                table: "albaran_venta");

            migrationBuilder.DropColumn(
                name: "facturar_a_id",
                schema: "facturacion",
                table: "presupuesto");

            migrationBuilder.DropColumn(
                name: "facturar_a_nombre",
                schema: "facturacion",
                table: "presupuesto");

            migrationBuilder.DropColumn(
                name: "facturar_a_id",
                schema: "facturacion",
                table: "pedido_venta");

            migrationBuilder.DropColumn(
                name: "facturar_a_nombre",
                schema: "facturacion",
                table: "pedido_venta");

            migrationBuilder.DropColumn(
                name: "entregado_a_id",
                schema: "facturacion",
                table: "linea_factura");

            migrationBuilder.DropColumn(
                name: "entregado_a_nombre",
                schema: "facturacion",
                table: "linea_factura");

            migrationBuilder.DropColumn(
                name: "facturar_a_id",
                schema: "facturacion",
                table: "albaran_venta");

            migrationBuilder.DropColumn(
                name: "facturar_a_nombre",
                schema: "facturacion",
                table: "albaran_venta");
        }
    }
}
