using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AlxorCore.Contabilidad.Infraestructura.Persistencia.Migraciones
{
    /// <inheritdoc />
    public partial class BloqueoPeriodosContables : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "bloqueo_actualizado_en",
                schema: "contabilidad",
                table: "config_contabilidad",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<DateOnly>(
                name: "fecha_bloqueo",
                schema: "contabilidad",
                table: "config_contabilidad",
                type: "date",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "bloqueo_actualizado_en",
                schema: "contabilidad",
                table: "config_contabilidad");

            migrationBuilder.DropColumn(
                name: "fecha_bloqueo",
                schema: "contabilidad",
                table: "config_contabilidad");
        }
    }
}
