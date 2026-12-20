using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AlxorCore.Terceros.Infraestructura.Persistencia.Migraciones
{
    /// <inheritdoc />
    public partial class ProveedorCompraFiscal : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "codigo_iva_defecto",
                schema: "terceros",
                table: "proveedor",
                type: "character varying(20)",
                maxLength: 20,
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "criterio_caja",
                schema: "terceros",
                table: "proveedor",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<decimal>(
                name: "descuento_pronto_pago",
                schema: "terceros",
                table: "proveedor",
                type: "numeric(5,2)",
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<bool>(
                name: "excluir_modelo_347",
                schema: "terceros",
                table: "proveedor",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<string>(
                name: "incoterm",
                schema: "terceros",
                table: "proveedor",
                type: "character varying(3)",
                maxLength: 3,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "observaciones",
                schema: "terceros",
                table: "proveedor",
                type: "character varying(2000)",
                maxLength: 2000,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "observaciones_documentos",
                schema: "terceros",
                table: "proveedor",
                type: "character varying(1000)",
                maxLength: 1000,
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "pedido_minimo",
                schema: "terceros",
                table: "proveedor",
                type: "numeric(14,2)",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "plazo_entrega_dias",
                schema: "terceros",
                table: "proveedor",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "portes",
                schema: "terceros",
                table: "proveedor",
                type: "character varying(10)",
                maxLength: 10,
                nullable: false,
                defaultValue: "NoAplica");

            migrationBuilder.AddColumn<string>(
                name: "regimen_iva",
                schema: "terceros",
                table: "proveedor",
                type: "character varying(25)",
                maxLength: 25,
                nullable: false,
                defaultValue: "General");

            migrationBuilder.AddColumn<Guid>(
                name: "transportista_habitual_id",
                schema: "terceros",
                table: "proveedor",
                type: "uuid",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "codigo_iva_defecto",
                schema: "terceros",
                table: "proveedor");

            migrationBuilder.DropColumn(
                name: "criterio_caja",
                schema: "terceros",
                table: "proveedor");

            migrationBuilder.DropColumn(
                name: "descuento_pronto_pago",
                schema: "terceros",
                table: "proveedor");

            migrationBuilder.DropColumn(
                name: "excluir_modelo_347",
                schema: "terceros",
                table: "proveedor");

            migrationBuilder.DropColumn(
                name: "incoterm",
                schema: "terceros",
                table: "proveedor");

            migrationBuilder.DropColumn(
                name: "observaciones",
                schema: "terceros",
                table: "proveedor");

            migrationBuilder.DropColumn(
                name: "observaciones_documentos",
                schema: "terceros",
                table: "proveedor");

            migrationBuilder.DropColumn(
                name: "pedido_minimo",
                schema: "terceros",
                table: "proveedor");

            migrationBuilder.DropColumn(
                name: "plazo_entrega_dias",
                schema: "terceros",
                table: "proveedor");

            migrationBuilder.DropColumn(
                name: "portes",
                schema: "terceros",
                table: "proveedor");

            migrationBuilder.DropColumn(
                name: "regimen_iva",
                schema: "terceros",
                table: "proveedor");

            migrationBuilder.DropColumn(
                name: "transportista_habitual_id",
                schema: "terceros",
                table: "proveedor");
        }
    }
}
