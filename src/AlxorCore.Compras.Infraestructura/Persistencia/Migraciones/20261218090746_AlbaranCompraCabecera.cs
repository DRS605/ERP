using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AlxorCore.Compras.Infraestructura.Persistencia.Migraciones
{
    /// <inheritdoc />
    public partial class AlbaranCompraCabecera : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "almacen_id",
                schema: "compras",
                table: "albaran_compra",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "almacen_nombre",
                schema: "compras",
                table: "albaran_compra",
                type: "character varying(120)",
                maxLength: 120,
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "centro_coste_id",
                schema: "compras",
                table: "albaran_compra",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "conductor",
                schema: "compras",
                table: "albaran_compra",
                type: "character varying(120)",
                maxLength: 120,
                nullable: true);

            migrationBuilder.AddColumn<DateOnly>(
                name: "fecha_llegada",
                schema: "compras",
                table: "albaran_compra",
                type: "date",
                nullable: true);

            migrationBuilder.AddColumn<DateOnly>(
                name: "fecha_salida",
                schema: "compras",
                table: "albaran_compra",
                type: "date",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "incoterm",
                schema: "compras",
                table: "albaran_compra",
                type: "character varying(3)",
                maxLength: 3,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "matricula",
                schema: "compras",
                table: "albaran_compra",
                type: "character varying(120)",
                maxLength: 120,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "observaciones",
                schema: "compras",
                table: "albaran_compra",
                type: "character varying(1000)",
                maxLength: 1000,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "portes",
                schema: "compras",
                table: "albaran_compra",
                type: "character varying(20)",
                maxLength: 20,
                nullable: false,
                defaultValue: "NoAplica");

            migrationBuilder.AddColumn<Guid>(
                name: "transportista_id",
                schema: "compras",
                table: "albaran_compra",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "transportista_nombre",
                schema: "compras",
                table: "albaran_compra",
                type: "character varying(120)",
                maxLength: 120,
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "almacen_id",
                schema: "compras",
                table: "albaran_compra");

            migrationBuilder.DropColumn(
                name: "almacen_nombre",
                schema: "compras",
                table: "albaran_compra");

            migrationBuilder.DropColumn(
                name: "centro_coste_id",
                schema: "compras",
                table: "albaran_compra");

            migrationBuilder.DropColumn(
                name: "conductor",
                schema: "compras",
                table: "albaran_compra");

            migrationBuilder.DropColumn(
                name: "fecha_llegada",
                schema: "compras",
                table: "albaran_compra");

            migrationBuilder.DropColumn(
                name: "fecha_salida",
                schema: "compras",
                table: "albaran_compra");

            migrationBuilder.DropColumn(
                name: "incoterm",
                schema: "compras",
                table: "albaran_compra");

            migrationBuilder.DropColumn(
                name: "matricula",
                schema: "compras",
                table: "albaran_compra");

            migrationBuilder.DropColumn(
                name: "observaciones",
                schema: "compras",
                table: "albaran_compra");

            migrationBuilder.DropColumn(
                name: "portes",
                schema: "compras",
                table: "albaran_compra");

            migrationBuilder.DropColumn(
                name: "transportista_id",
                schema: "compras",
                table: "albaran_compra");

            migrationBuilder.DropColumn(
                name: "transportista_nombre",
                schema: "compras",
                table: "albaran_compra");
        }
    }
}
