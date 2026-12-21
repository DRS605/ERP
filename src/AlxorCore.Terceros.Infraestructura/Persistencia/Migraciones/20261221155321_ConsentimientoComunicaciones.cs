using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AlxorCore.Terceros.Infraestructura.Persistencia.Migraciones
{
    /// <inheritdoc />
    public partial class ConsentimientoComunicaciones : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "comunicaciones",
                schema: "terceros",
                table: "sujeto",
                type: "character varying(20)",
                maxLength: 20,
                nullable: false,
                defaultValue: "SinIndicar");

            migrationBuilder.AddColumn<DateOnly>(
                name: "fecha_comunicaciones",
                schema: "terceros",
                table: "sujeto",
                type: "date",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "origen_comunicaciones",
                schema: "terceros",
                table: "sujeto",
                type: "character varying(200)",
                maxLength: 200,
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "comunicaciones",
                schema: "terceros",
                table: "sujeto");

            migrationBuilder.DropColumn(
                name: "fecha_comunicaciones",
                schema: "terceros",
                table: "sujeto");

            migrationBuilder.DropColumn(
                name: "origen_comunicaciones",
                schema: "terceros",
                table: "sujeto");
        }
    }
}
