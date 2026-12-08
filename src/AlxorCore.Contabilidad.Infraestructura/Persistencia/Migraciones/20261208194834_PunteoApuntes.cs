using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AlxorCore.Contabilidad.Infraestructura.Persistencia.Migraciones
{
    /// <inheritdoc />
    public partial class PunteoApuntes : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "punteado",
                schema: "contabilidad",
                table: "apunte",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "punteado_en",
                schema: "contabilidad",
                table: "apunte",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "punteo_referencia",
                schema: "contabilidad",
                table: "apunte",
                type: "character varying(40)",
                maxLength: 40,
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "punteado",
                schema: "contabilidad",
                table: "apunte");

            migrationBuilder.DropColumn(
                name: "punteado_en",
                schema: "contabilidad",
                table: "apunte");

            migrationBuilder.DropColumn(
                name: "punteo_referencia",
                schema: "contabilidad",
                table: "apunte");
        }
    }
}
