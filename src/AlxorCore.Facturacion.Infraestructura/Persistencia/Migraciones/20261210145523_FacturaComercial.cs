using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AlxorCore.Facturacion.Infraestructura.Persistencia.Migraciones
{
    /// <inheritdoc />
    public partial class FacturaComercial : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "comercial_id",
                schema: "facturacion",
                table: "factura",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "comercial_nombre",
                schema: "facturacion",
                table: "factura",
                type: "character varying(120)",
                maxLength: 120,
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "comercial_id",
                schema: "facturacion",
                table: "factura");

            migrationBuilder.DropColumn(
                name: "comercial_nombre",
                schema: "facturacion",
                table: "factura");
        }
    }
}
