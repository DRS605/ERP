using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AlxorCore.Facturacion.Infraestructura.Persistencia.Migraciones
{
    /// <inheritdoc />
    public partial class TrazaPedidoEnFactura : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "referencia",
                schema: "facturacion",
                table: "pedido_venta",
                type: "character varying(60)",
                maxLength: 60,
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "pedido_id",
                schema: "facturacion",
                table: "linea_factura",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "pedido_numero",
                schema: "facturacion",
                table: "linea_factura",
                type: "character varying(40)",
                maxLength: 40,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "su_referencia",
                schema: "facturacion",
                table: "linea_factura",
                type: "character varying(200)",
                maxLength: 200,
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "ix_linea_factura_albaran",
                schema: "facturacion",
                table: "linea_factura",
                column: "albaran_id",
                filter: "albaran_id IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "ix_linea_factura_pedido",
                schema: "facturacion",
                table: "linea_factura",
                column: "pedido_id",
                filter: "pedido_id IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "ix_factura_rectifica",
                schema: "facturacion",
                table: "factura",
                column: "rectifica_factura_id",
                filter: "rectifica_factura_id IS NOT NULL");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "ix_linea_factura_albaran",
                schema: "facturacion",
                table: "linea_factura");

            migrationBuilder.DropIndex(
                name: "ix_linea_factura_pedido",
                schema: "facturacion",
                table: "linea_factura");

            migrationBuilder.DropIndex(
                name: "ix_factura_rectifica",
                schema: "facturacion",
                table: "factura");

            migrationBuilder.DropColumn(
                name: "referencia",
                schema: "facturacion",
                table: "pedido_venta");

            migrationBuilder.DropColumn(
                name: "pedido_id",
                schema: "facturacion",
                table: "linea_factura");

            migrationBuilder.DropColumn(
                name: "pedido_numero",
                schema: "facturacion",
                table: "linea_factura");

            migrationBuilder.DropColumn(
                name: "su_referencia",
                schema: "facturacion",
                table: "linea_factura");
        }
    }
}
