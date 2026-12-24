using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AlxorCore.Facturacion.Infraestructura.Persistencia.Migraciones
{
    /// <inheritdoc />
    public partial class DetalleDeLosCargos : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "acreedor_id",
                schema: "facturacion",
                table: "linea_factura",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "acreedor_nombre",
                schema: "facturacion",
                table: "linea_factura",
                type: "character varying(200)",
                maxLength: 200,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "cuenta_contable",
                schema: "facturacion",
                table: "linea_factura",
                type: "character varying(12)",
                maxLength: 12,
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "sin_comision",
                schema: "facturacion",
                table: "linea_factura",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<Guid>(
                name: "acreedor_id",
                schema: "facturacion",
                table: "linea_cargo_presupuesto",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "acreedor_nombre",
                schema: "facturacion",
                table: "linea_cargo_presupuesto",
                type: "character varying(200)",
                maxLength: 200,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "cuenta_contable",
                schema: "facturacion",
                table: "linea_cargo_presupuesto",
                type: "character varying(12)",
                maxLength: 12,
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "sin_comision",
                schema: "facturacion",
                table: "linea_cargo_presupuesto",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<Guid>(
                name: "acreedor_id",
                schema: "facturacion",
                table: "linea_cargo_pedido_venta",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "acreedor_nombre",
                schema: "facturacion",
                table: "linea_cargo_pedido_venta",
                type: "character varying(200)",
                maxLength: 200,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "cuenta_contable",
                schema: "facturacion",
                table: "linea_cargo_pedido_venta",
                type: "character varying(12)",
                maxLength: 12,
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "sin_comision",
                schema: "facturacion",
                table: "linea_cargo_pedido_venta",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<Guid>(
                name: "acreedor_id",
                schema: "facturacion",
                table: "linea_cargo_albaran_venta",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "acreedor_nombre",
                schema: "facturacion",
                table: "linea_cargo_albaran_venta",
                type: "character varying(200)",
                maxLength: 200,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "cuenta_contable",
                schema: "facturacion",
                table: "linea_cargo_albaran_venta",
                type: "character varying(12)",
                maxLength: 12,
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "sin_comision",
                schema: "facturacion",
                table: "linea_cargo_albaran_venta",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<Guid>(
                name: "acreedor_id",
                schema: "facturacion",
                table: "cargo_abono_defecto",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "acreedor_nombre",
                schema: "facturacion",
                table: "cargo_abono_defecto",
                type: "character varying(200)",
                maxLength: 200,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "cuenta_contable",
                schema: "facturacion",
                table: "cargo_abono_defecto",
                type: "character varying(12)",
                maxLength: 12,
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "sin_comision",
                schema: "facturacion",
                table: "cargo_abono_defecto",
                type: "boolean",
                nullable: false,
                defaultValue: false);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "acreedor_id",
                schema: "facturacion",
                table: "linea_factura");

            migrationBuilder.DropColumn(
                name: "acreedor_nombre",
                schema: "facturacion",
                table: "linea_factura");

            migrationBuilder.DropColumn(
                name: "cuenta_contable",
                schema: "facturacion",
                table: "linea_factura");

            migrationBuilder.DropColumn(
                name: "sin_comision",
                schema: "facturacion",
                table: "linea_factura");

            migrationBuilder.DropColumn(
                name: "acreedor_id",
                schema: "facturacion",
                table: "linea_cargo_presupuesto");

            migrationBuilder.DropColumn(
                name: "acreedor_nombre",
                schema: "facturacion",
                table: "linea_cargo_presupuesto");

            migrationBuilder.DropColumn(
                name: "cuenta_contable",
                schema: "facturacion",
                table: "linea_cargo_presupuesto");

            migrationBuilder.DropColumn(
                name: "sin_comision",
                schema: "facturacion",
                table: "linea_cargo_presupuesto");

            migrationBuilder.DropColumn(
                name: "acreedor_id",
                schema: "facturacion",
                table: "linea_cargo_pedido_venta");

            migrationBuilder.DropColumn(
                name: "acreedor_nombre",
                schema: "facturacion",
                table: "linea_cargo_pedido_venta");

            migrationBuilder.DropColumn(
                name: "cuenta_contable",
                schema: "facturacion",
                table: "linea_cargo_pedido_venta");

            migrationBuilder.DropColumn(
                name: "sin_comision",
                schema: "facturacion",
                table: "linea_cargo_pedido_venta");

            migrationBuilder.DropColumn(
                name: "acreedor_id",
                schema: "facturacion",
                table: "linea_cargo_albaran_venta");

            migrationBuilder.DropColumn(
                name: "acreedor_nombre",
                schema: "facturacion",
                table: "linea_cargo_albaran_venta");

            migrationBuilder.DropColumn(
                name: "cuenta_contable",
                schema: "facturacion",
                table: "linea_cargo_albaran_venta");

            migrationBuilder.DropColumn(
                name: "sin_comision",
                schema: "facturacion",
                table: "linea_cargo_albaran_venta");

            migrationBuilder.DropColumn(
                name: "acreedor_id",
                schema: "facturacion",
                table: "cargo_abono_defecto");

            migrationBuilder.DropColumn(
                name: "acreedor_nombre",
                schema: "facturacion",
                table: "cargo_abono_defecto");

            migrationBuilder.DropColumn(
                name: "cuenta_contable",
                schema: "facturacion",
                table: "cargo_abono_defecto");

            migrationBuilder.DropColumn(
                name: "sin_comision",
                schema: "facturacion",
                table: "cargo_abono_defecto");
        }
    }
}
