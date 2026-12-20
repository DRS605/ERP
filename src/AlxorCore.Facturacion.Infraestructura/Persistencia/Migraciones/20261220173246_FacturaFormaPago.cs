using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AlxorCore.Facturacion.Infraestructura.Persistencia.Migraciones
{
    /// <inheritdoc />
    public partial class FacturaFormaPago : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "forma_pago_id",
                schema: "facturacion",
                table: "factura",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "forma_pago_nombre",
                schema: "facturacion",
                table: "factura",
                type: "character varying(80)",
                maxLength: 80,
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "forma_pago_id",
                schema: "facturacion",
                table: "factura");

            migrationBuilder.DropColumn(
                name: "forma_pago_nombre",
                schema: "facturacion",
                table: "factura");
        }
    }
}
