using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AlxorCore.Compras.Infraestructura.Persistencia.Migraciones
{
    /// <inheritdoc />
    public partial class PedidoCompraCabecera : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "almacen_id",
                schema: "compras",
                table: "pedido_compra",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "almacen_nombre",
                schema: "compras",
                table: "pedido_compra",
                type: "character varying(200)",
                maxLength: 200,
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "centro_coste_id",
                schema: "compras",
                table: "pedido_compra",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "incoterm",
                schema: "compras",
                table: "pedido_compra",
                type: "character varying(3)",
                maxLength: 3,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "observaciones",
                schema: "compras",
                table: "pedido_compra",
                type: "character varying(1000)",
                maxLength: 1000,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "portes",
                schema: "compras",
                table: "pedido_compra",
                type: "character varying(20)",
                maxLength: 20,
                nullable: false,
                defaultValue: "NoAplica");

            migrationBuilder.AddColumn<Guid>(
                name: "transportista_id",
                schema: "compras",
                table: "pedido_compra",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "transportista_nombre",
                schema: "compras",
                table: "pedido_compra",
                type: "character varying(200)",
                maxLength: 200,
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "almacen_id",
                schema: "compras",
                table: "pedido_compra");

            migrationBuilder.DropColumn(
                name: "almacen_nombre",
                schema: "compras",
                table: "pedido_compra");

            migrationBuilder.DropColumn(
                name: "centro_coste_id",
                schema: "compras",
                table: "pedido_compra");

            migrationBuilder.DropColumn(
                name: "incoterm",
                schema: "compras",
                table: "pedido_compra");

            migrationBuilder.DropColumn(
                name: "observaciones",
                schema: "compras",
                table: "pedido_compra");

            migrationBuilder.DropColumn(
                name: "portes",
                schema: "compras",
                table: "pedido_compra");

            migrationBuilder.DropColumn(
                name: "transportista_id",
                schema: "compras",
                table: "pedido_compra");

            migrationBuilder.DropColumn(
                name: "transportista_nombre",
                schema: "compras",
                table: "pedido_compra");
        }
    }
}
