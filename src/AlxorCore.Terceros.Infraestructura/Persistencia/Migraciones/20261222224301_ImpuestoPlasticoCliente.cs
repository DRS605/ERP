using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AlxorCore.Terceros.Infraestructura.Persistencia.Migraciones
{
    /// <inheritdoc />
    public partial class ImpuestoPlasticoCliente : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateOnly>(
                name: "declaracion_plastico",
                schema: "terceros",
                table: "cliente",
                type: "date",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "exencion_plastico",
                schema: "terceros",
                table: "cliente",
                type: "character varying(30)",
                maxLength: 30,
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "informar_plastico",
                schema: "terceros",
                table: "cliente",
                type: "boolean",
                nullable: false,
                defaultValue: false);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "declaracion_plastico",
                schema: "terceros",
                table: "cliente");

            migrationBuilder.DropColumn(
                name: "exencion_plastico",
                schema: "terceros",
                table: "cliente");

            migrationBuilder.DropColumn(
                name: "informar_plastico",
                schema: "terceros",
                table: "cliente");
        }
    }
}
