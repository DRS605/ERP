using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AlxorCore.Facturacion.Infraestructura.Persistencia.Migraciones
{
    /// <inheritdoc />
    public partial class FacturaACambioDeTickets : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "canjea_ticket_id",
                schema: "facturacion",
                table: "linea_factura",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "canjeada_en_id",
                schema: "facturacion",
                table: "factura",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "canjeada_en_numero",
                schema: "facturacion",
                table: "factura",
                type: "character varying(30)",
                maxLength: 30,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "canjeados",
                schema: "facturacion",
                table: "factura",
                type: "jsonb",
                nullable: false,
                defaultValueSql: "'[]'::jsonb");

            migrationBuilder.AddColumn<bool>(
                name: "es_canje",
                schema: "facturacion",
                table: "factura",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.CreateIndex(
                name: "ix_factura_canjeada_en",
                schema: "facturacion",
                table: "factura",
                column: "canjeada_en_id",
                filter: "canjeada_en_id IS NOT NULL");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "ix_factura_canjeada_en",
                schema: "facturacion",
                table: "factura");

            migrationBuilder.DropColumn(
                name: "canjea_ticket_id",
                schema: "facturacion",
                table: "linea_factura");

            migrationBuilder.DropColumn(
                name: "canjeada_en_id",
                schema: "facturacion",
                table: "factura");

            migrationBuilder.DropColumn(
                name: "canjeada_en_numero",
                schema: "facturacion",
                table: "factura");

            migrationBuilder.DropColumn(
                name: "canjeados",
                schema: "facturacion",
                table: "factura");

            migrationBuilder.DropColumn(
                name: "es_canje",
                schema: "facturacion",
                table: "factura");
        }
    }
}
