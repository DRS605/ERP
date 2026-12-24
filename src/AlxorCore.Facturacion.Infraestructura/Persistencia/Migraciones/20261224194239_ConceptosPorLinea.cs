using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AlxorCore.Facturacion.Infraestructura.Persistencia.Migraciones
{
    /// <inheritdoc />
    public partial class ConceptosPorLinea : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "calculo_cargo",
                schema: "facturacion",
                table: "linea_factura",
                type: "character varying(20)",
                maxLength: 20,
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "cargo_de_linea_id",
                schema: "facturacion",
                table: "linea_factura",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "cobrado_en_id",
                schema: "facturacion",
                table: "linea_cargo_presupuesto",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "linea_id",
                schema: "facturacion",
                table: "linea_cargo_presupuesto",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "cobrado_en_id",
                schema: "facturacion",
                table: "linea_cargo_pedido_venta",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "linea_id",
                schema: "facturacion",
                table: "linea_cargo_pedido_venta",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "cobrado_en_id",
                schema: "facturacion",
                table: "linea_cargo_albaran_venta",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "linea_id",
                schema: "facturacion",
                table: "linea_cargo_albaran_venta",
                type: "uuid",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "calculo_cargo",
                schema: "facturacion",
                table: "linea_factura");

            migrationBuilder.DropColumn(
                name: "cargo_de_linea_id",
                schema: "facturacion",
                table: "linea_factura");

            migrationBuilder.DropColumn(
                name: "cobrado_en_id",
                schema: "facturacion",
                table: "linea_cargo_presupuesto");

            migrationBuilder.DropColumn(
                name: "linea_id",
                schema: "facturacion",
                table: "linea_cargo_presupuesto");

            migrationBuilder.DropColumn(
                name: "cobrado_en_id",
                schema: "facturacion",
                table: "linea_cargo_pedido_venta");

            migrationBuilder.DropColumn(
                name: "linea_id",
                schema: "facturacion",
                table: "linea_cargo_pedido_venta");

            migrationBuilder.DropColumn(
                name: "cobrado_en_id",
                schema: "facturacion",
                table: "linea_cargo_albaran_venta");

            migrationBuilder.DropColumn(
                name: "linea_id",
                schema: "facturacion",
                table: "linea_cargo_albaran_venta");
        }
    }
}
