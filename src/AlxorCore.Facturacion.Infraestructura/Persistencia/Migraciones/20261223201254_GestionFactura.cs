using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AlxorCore.Facturacion.Infraestructura.Persistencia.Migraciones
{
    /// <inheritdoc />
    public partial class GestionFactura : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "cuenta_cobro_banco",
                schema: "facturacion",
                table: "factura",
                type: "character varying(80)",
                maxLength: 80,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "cuenta_cobro_iban",
                schema: "facturacion",
                table: "factura",
                type: "character varying(34)",
                maxLength: 34,
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "cuenta_cobro_id",
                schema: "facturacion",
                table: "factura",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "enviada_a",
                schema: "facturacion",
                table: "factura",
                type: "character varying(500)",
                maxLength: 500,
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "enviada_en",
                schema: "facturacion",
                table: "factura",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "notas_internas",
                schema: "facturacion",
                table: "factura",
                type: "character varying(1000)",
                maxLength: 1000,
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "cuenta_cobro_banco",
                schema: "facturacion",
                table: "factura");

            migrationBuilder.DropColumn(
                name: "cuenta_cobro_iban",
                schema: "facturacion",
                table: "factura");

            migrationBuilder.DropColumn(
                name: "cuenta_cobro_id",
                schema: "facturacion",
                table: "factura");

            migrationBuilder.DropColumn(
                name: "enviada_a",
                schema: "facturacion",
                table: "factura");

            migrationBuilder.DropColumn(
                name: "enviada_en",
                schema: "facturacion",
                table: "factura");

            migrationBuilder.DropColumn(
                name: "notas_internas",
                schema: "facturacion",
                table: "factura");
        }
    }
}
