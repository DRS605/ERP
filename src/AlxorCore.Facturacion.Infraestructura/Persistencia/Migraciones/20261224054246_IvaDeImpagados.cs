using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AlxorCore.Facturacion.Infraestructura.Persistencia.Migraciones
{
    /// <inheritdoc />
    public partial class IvaDeImpagados : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "comunicacion_aeat",
                schema: "facturacion",
                table: "factura",
                type: "jsonb",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "impago",
                schema: "facturacion",
                table: "factura",
                type: "jsonb",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "vuelve_a_repercutir_id",
                schema: "facturacion",
                table: "factura",
                type: "uuid",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "comunicacion_aeat",
                schema: "facturacion",
                table: "factura");

            migrationBuilder.DropColumn(
                name: "impago",
                schema: "facturacion",
                table: "factura");

            migrationBuilder.DropColumn(
                name: "vuelve_a_repercutir_id",
                schema: "facturacion",
                table: "factura");
        }
    }
}
