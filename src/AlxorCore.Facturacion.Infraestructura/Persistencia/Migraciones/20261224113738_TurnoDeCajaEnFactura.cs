using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AlxorCore.Facturacion.Infraestructura.Persistencia.Migraciones
{
    /// <inheritdoc />
    public partial class TurnoDeCajaEnFactura : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "turno_caja_id",
                schema: "facturacion",
                table: "factura",
                type: "uuid",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "ix_factura_turno_caja",
                schema: "facturacion",
                table: "factura",
                column: "turno_caja_id",
                filter: "turno_caja_id IS NOT NULL");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "ix_factura_turno_caja",
                schema: "facturacion",
                table: "factura");

            migrationBuilder.DropColumn(
                name: "turno_caja_id",
                schema: "facturacion",
                table: "factura");
        }
    }
}
