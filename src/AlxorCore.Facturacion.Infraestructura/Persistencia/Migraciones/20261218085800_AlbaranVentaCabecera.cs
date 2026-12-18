using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AlxorCore.Facturacion.Infraestructura.Persistencia.Migraciones
{
    /// <inheritdoc />
    public partial class AlbaranVentaCabecera : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "almacen_id",
                schema: "facturacion",
                table: "albaran_venta",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "almacen_nombre",
                schema: "facturacion",
                table: "albaran_venta",
                type: "character varying(120)",
                maxLength: 120,
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "centro_coste_id",
                schema: "facturacion",
                table: "albaran_venta",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "comercial_id",
                schema: "facturacion",
                table: "albaran_venta",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "comercial_nombre",
                schema: "facturacion",
                table: "albaran_venta",
                type: "character varying(120)",
                maxLength: 120,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "conductor",
                schema: "facturacion",
                table: "albaran_venta",
                type: "character varying(120)",
                maxLength: 120,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "direccion_envio",
                schema: "facturacion",
                table: "albaran_venta",
                type: "character varying(300)",
                maxLength: 300,
                nullable: true);

            migrationBuilder.AddColumn<DateOnly>(
                name: "fecha_llegada",
                schema: "facturacion",
                table: "albaran_venta",
                type: "date",
                nullable: true);

            migrationBuilder.AddColumn<DateOnly>(
                name: "fecha_salida",
                schema: "facturacion",
                table: "albaran_venta",
                type: "date",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "incoterm",
                schema: "facturacion",
                table: "albaran_venta",
                type: "character varying(3)",
                maxLength: 3,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "matricula",
                schema: "facturacion",
                table: "albaran_venta",
                type: "character varying(120)",
                maxLength: 120,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "observaciones",
                schema: "facturacion",
                table: "albaran_venta",
                type: "character varying(1000)",
                maxLength: 1000,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "portes",
                schema: "facturacion",
                table: "albaran_venta",
                type: "character varying(20)",
                maxLength: 20,
                nullable: false,
                defaultValue: "NoAplica");

            migrationBuilder.AddColumn<Guid>(
                name: "transportista_id",
                schema: "facturacion",
                table: "albaran_venta",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "transportista_nombre",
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
                name: "almacen_id",
                schema: "facturacion",
                table: "albaran_venta");

            migrationBuilder.DropColumn(
                name: "almacen_nombre",
                schema: "facturacion",
                table: "albaran_venta");

            migrationBuilder.DropColumn(
                name: "centro_coste_id",
                schema: "facturacion",
                table: "albaran_venta");

            migrationBuilder.DropColumn(
                name: "comercial_id",
                schema: "facturacion",
                table: "albaran_venta");

            migrationBuilder.DropColumn(
                name: "comercial_nombre",
                schema: "facturacion",
                table: "albaran_venta");

            migrationBuilder.DropColumn(
                name: "conductor",
                schema: "facturacion",
                table: "albaran_venta");

            migrationBuilder.DropColumn(
                name: "direccion_envio",
                schema: "facturacion",
                table: "albaran_venta");

            migrationBuilder.DropColumn(
                name: "fecha_llegada",
                schema: "facturacion",
                table: "albaran_venta");

            migrationBuilder.DropColumn(
                name: "fecha_salida",
                schema: "facturacion",
                table: "albaran_venta");

            migrationBuilder.DropColumn(
                name: "incoterm",
                schema: "facturacion",
                table: "albaran_venta");

            migrationBuilder.DropColumn(
                name: "matricula",
                schema: "facturacion",
                table: "albaran_venta");

            migrationBuilder.DropColumn(
                name: "observaciones",
                schema: "facturacion",
                table: "albaran_venta");

            migrationBuilder.DropColumn(
                name: "portes",
                schema: "facturacion",
                table: "albaran_venta");

            migrationBuilder.DropColumn(
                name: "transportista_id",
                schema: "facturacion",
                table: "albaran_venta");

            migrationBuilder.DropColumn(
                name: "transportista_nombre",
                schema: "facturacion",
                table: "albaran_venta");
        }
    }
}
