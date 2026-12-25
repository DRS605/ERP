using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AlxorCore.Compras.Infraestructura.Persistencia.Migraciones
{
    /// <inheritdoc />
    public partial class PedidoDeCompraCompleto : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "atencion_de",
                schema: "compras",
                table: "pedido_compra",
                type: "character varying(120)",
                maxLength: 120,
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "cambio",
                schema: "compras",
                table: "pedido_compra",
                type: "numeric(24,14)",
                nullable: false,
                defaultValue: 1m);

            migrationBuilder.AddColumn<bool>(
                name: "cambio_pactado",
                schema: "compras",
                table: "pedido_compra",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<Guid>(
                name: "comprador_id",
                schema: "compras",
                table: "pedido_compra",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "comprador_nombre",
                schema: "compras",
                table: "pedido_compra",
                type: "character varying(160)",
                maxLength: 160,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "direccion_entrega",
                schema: "compras",
                table: "pedido_compra",
                type: "character varying(300)",
                maxLength: 300,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "divisa",
                schema: "compras",
                table: "pedido_compra",
                type: "character varying(3)",
                maxLength: 3,
                nullable: false,
                defaultValue: "EUR");

            migrationBuilder.AddColumn<string>(
                name: "enviado_a",
                schema: "compras",
                table: "pedido_compra",
                type: "character varying(300)",
                maxLength: 300,
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "enviado_en",
                schema: "compras",
                table: "pedido_compra",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "enviado_por",
                schema: "compras",
                table: "pedido_compra",
                type: "character varying(20)",
                maxLength: 20,
                nullable: true);

            migrationBuilder.AddColumn<DateOnly>(
                name: "fecha_prevista",
                schema: "compras",
                table: "pedido_compra",
                type: "date",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "forma_pago_id",
                schema: "compras",
                table: "pedido_compra",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "forma_pago_nombre",
                schema: "compras",
                table: "pedido_compra",
                type: "character varying(200)",
                maxLength: 200,
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "modificado_en",
                schema: "compras",
                table: "pedido_compra",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "notas_internas",
                schema: "compras",
                table: "pedido_compra",
                type: "character varying(1000)",
                maxLength: 1000,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "proveedor_domicilio",
                schema: "compras",
                table: "pedido_compra",
                type: "character varying(400)",
                maxLength: 400,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "proveedor_nif",
                schema: "compras",
                table: "pedido_compra",
                type: "character varying(20)",
                maxLength: 20,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "referencia",
                schema: "compras",
                table: "pedido_compra",
                type: "character varying(60)",
                maxLength: 60,
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "almacen_id",
                schema: "compras",
                table: "linea_pedido",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "almacen_nombre",
                schema: "compras",
                table: "linea_pedido",
                type: "character varying(200)",
                maxLength: 200,
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "cantidad_anulada",
                schema: "compras",
                table: "linea_pedido",
                type: "numeric(14,3)",
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<string>(
                name: "codigo_iva",
                schema: "compras",
                table: "linea_pedido",
                type: "character varying(20)",
                maxLength: 20,
                nullable: true);

            migrationBuilder.AddColumn<DateOnly>(
                name: "fecha_prevista",
                schema: "compras",
                table: "linea_pedido",
                type: "date",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "motivo_anulada",
                schema: "compras",
                table: "linea_pedido",
                type: "character varying(200)",
                maxLength: 200,
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "almacen_id",
                schema: "compras",
                table: "linea_albaran",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "almacen_nombre",
                schema: "compras",
                table: "linea_albaran",
                type: "character varying(200)",
                maxLength: 200,
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "ix_pedido_empresa_fecha",
                schema: "compras",
                table: "pedido_compra",
                columns: new[] { "empresa_id", "fecha" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "ix_pedido_empresa_fecha",
                schema: "compras",
                table: "pedido_compra");

            migrationBuilder.DropColumn(
                name: "atencion_de",
                schema: "compras",
                table: "pedido_compra");

            migrationBuilder.DropColumn(
                name: "cambio",
                schema: "compras",
                table: "pedido_compra");

            migrationBuilder.DropColumn(
                name: "cambio_pactado",
                schema: "compras",
                table: "pedido_compra");

            migrationBuilder.DropColumn(
                name: "comprador_id",
                schema: "compras",
                table: "pedido_compra");

            migrationBuilder.DropColumn(
                name: "comprador_nombre",
                schema: "compras",
                table: "pedido_compra");

            migrationBuilder.DropColumn(
                name: "direccion_entrega",
                schema: "compras",
                table: "pedido_compra");

            migrationBuilder.DropColumn(
                name: "divisa",
                schema: "compras",
                table: "pedido_compra");

            migrationBuilder.DropColumn(
                name: "enviado_a",
                schema: "compras",
                table: "pedido_compra");

            migrationBuilder.DropColumn(
                name: "enviado_en",
                schema: "compras",
                table: "pedido_compra");

            migrationBuilder.DropColumn(
                name: "enviado_por",
                schema: "compras",
                table: "pedido_compra");

            migrationBuilder.DropColumn(
                name: "fecha_prevista",
                schema: "compras",
                table: "pedido_compra");

            migrationBuilder.DropColumn(
                name: "forma_pago_id",
                schema: "compras",
                table: "pedido_compra");

            migrationBuilder.DropColumn(
                name: "forma_pago_nombre",
                schema: "compras",
                table: "pedido_compra");

            migrationBuilder.DropColumn(
                name: "modificado_en",
                schema: "compras",
                table: "pedido_compra");

            migrationBuilder.DropColumn(
                name: "notas_internas",
                schema: "compras",
                table: "pedido_compra");

            migrationBuilder.DropColumn(
                name: "proveedor_domicilio",
                schema: "compras",
                table: "pedido_compra");

            migrationBuilder.DropColumn(
                name: "proveedor_nif",
                schema: "compras",
                table: "pedido_compra");

            migrationBuilder.DropColumn(
                name: "referencia",
                schema: "compras",
                table: "pedido_compra");

            migrationBuilder.DropColumn(
                name: "almacen_id",
                schema: "compras",
                table: "linea_pedido");

            migrationBuilder.DropColumn(
                name: "almacen_nombre",
                schema: "compras",
                table: "linea_pedido");

            migrationBuilder.DropColumn(
                name: "cantidad_anulada",
                schema: "compras",
                table: "linea_pedido");

            migrationBuilder.DropColumn(
                name: "codigo_iva",
                schema: "compras",
                table: "linea_pedido");

            migrationBuilder.DropColumn(
                name: "fecha_prevista",
                schema: "compras",
                table: "linea_pedido");

            migrationBuilder.DropColumn(
                name: "motivo_anulada",
                schema: "compras",
                table: "linea_pedido");

            migrationBuilder.DropColumn(
                name: "almacen_id",
                schema: "compras",
                table: "linea_albaran");

            migrationBuilder.DropColumn(
                name: "almacen_nombre",
                schema: "compras",
                table: "linea_albaran");
        }
    }
}
