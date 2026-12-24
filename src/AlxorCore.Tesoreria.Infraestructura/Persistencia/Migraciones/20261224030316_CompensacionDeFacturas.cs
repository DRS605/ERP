using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AlxorCore.Tesoreria.Infraestructura.Persistencia.Migraciones
{
    /// <inheritdoc />
    public partial class CompensacionDeFacturas : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "compensacion_id",
                schema: "tesoreria",
                table: "movimiento",
                type: "uuid",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "ix_movimiento_compensacion",
                schema: "tesoreria",
                table: "movimiento",
                column: "compensacion_id",
                filter: "compensacion_id IS NOT NULL");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "ix_movimiento_compensacion",
                schema: "tesoreria",
                table: "movimiento");

            migrationBuilder.DropColumn(
                name: "compensacion_id",
                schema: "tesoreria",
                table: "movimiento");
        }
    }
}
