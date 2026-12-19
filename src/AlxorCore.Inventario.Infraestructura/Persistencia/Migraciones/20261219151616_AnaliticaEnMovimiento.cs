using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AlxorCore.Inventario.Infraestructura.Persistencia.Migraciones
{
    /// <inheritdoc />
    public partial class AnaliticaEnMovimiento : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "centro_coste_id",
                schema: "inventario",
                table: "movimiento_inventario",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "proyecto_id",
                schema: "inventario",
                table: "movimiento_inventario",
                type: "uuid",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "centro_coste_id",
                schema: "inventario",
                table: "movimiento_inventario");

            migrationBuilder.DropColumn(
                name: "proyecto_id",
                schema: "inventario",
                table: "movimiento_inventario");
        }
    }
}
