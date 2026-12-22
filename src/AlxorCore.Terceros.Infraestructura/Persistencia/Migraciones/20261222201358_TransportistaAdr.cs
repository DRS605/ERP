using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AlxorCore.Terceros.Infraestructura.Persistencia.Migraciones
{
    /// <inheritdoc />
    public partial class TransportistaAdr : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "equipo_adr",
                schema: "terceros",
                table: "transportista_vehiculo",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<DateOnly>(
                name: "adr_hasta",
                schema: "terceros",
                table: "transportista_conductor",
                type: "date",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "equipo_adr",
                schema: "terceros",
                table: "transportista_vehiculo");

            migrationBuilder.DropColumn(
                name: "adr_hasta",
                schema: "terceros",
                table: "transportista_conductor");
        }
    }
}
