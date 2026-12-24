using System;
using AlxorCore.Persistencia;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AlxorCore.Organizacion.Infraestructura.Persistencia.Migraciones
{
    /// <inheritdoc />
    public partial class CierreConQuienLoHizo : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AlterColumn<DateOnly>(
                name: "fecha_bloqueo",
                schema: "organizacion",
                table: "bloqueo_documento",
                type: "date",
                nullable: true,
                oldClrType: typeof(DateOnly),
                oldType: "date");

            migrationBuilder.AddColumn<string>(
                name: "cambiado_por",
                schema: "organizacion",
                table: "bloqueo_documento",
                type: "character varying(200)",
                maxLength: 200,
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "cambiado_por",
                schema: "organizacion",
                table: "bloqueo_documento");

            // Los que se volvieron a abrir no tienen fecha: sin ellos sigue abierto.
            migrationBuilder.Sql(RlsSql.ConTodasLasEmpresas(["organizacion.bloqueo_documento"], "DELETE FROM organizacion.bloqueo_documento WHERE fecha_bloqueo IS NULL;"));

            migrationBuilder.AlterColumn<DateOnly>(
                name: "fecha_bloqueo",
                schema: "organizacion",
                table: "bloqueo_documento",
                type: "date",
                nullable: false,
                defaultValue: new DateOnly(1, 1, 1),
                oldClrType: typeof(DateOnly),
                oldType: "date",
                oldNullable: true);
        }
    }
}
