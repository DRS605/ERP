using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AlxorCore.Terceros.Infraestructura.Persistencia.Migraciones
{
    /// <summary>
    /// T6b: bloqueos de tercero con nivel (bloqueo o aviso), procesos concretos (nombres más largos), quién
    /// los puso y quién y cuándo los levantó. Los existentes quedan como bloqueos.
    /// </summary>
    public partial class NivelYProcesosBloqueo : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AlterColumn<string>(
                name: "proceso",
                schema: "terceros",
                table: "bloqueo_tercero",
                type: "character varying(30)",
                maxLength: 30,
                nullable: false,
                oldClrType: typeof(string),
                oldType: "character varying(15)",
                oldMaxLength: 15);

            migrationBuilder.AddColumn<string>(
                name: "creado_por",
                schema: "terceros",
                table: "bloqueo_tercero",
                type: "character varying(120)",
                maxLength: 120,
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "levantado_en",
                schema: "terceros",
                table: "bloqueo_tercero",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "levantado_por",
                schema: "terceros",
                table: "bloqueo_tercero",
                type: "character varying(120)",
                maxLength: 120,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "nivel",
                schema: "terceros",
                table: "bloqueo_tercero",
                type: "character varying(10)",
                maxLength: 10,
                nullable: false,
                defaultValue: "Bloqueo");

            // Los bloqueos ya levantados toman como fecha de levantamiento la de su última modificación.
            migrationBuilder.Sql(
                "UPDATE terceros.bloqueo_tercero SET levantado_en = actualizado_en WHERE NOT activo AND levantado_en IS NULL;");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "creado_por",
                schema: "terceros",
                table: "bloqueo_tercero");

            migrationBuilder.DropColumn(
                name: "levantado_en",
                schema: "terceros",
                table: "bloqueo_tercero");

            migrationBuilder.DropColumn(
                name: "levantado_por",
                schema: "terceros",
                table: "bloqueo_tercero");

            migrationBuilder.DropColumn(
                name: "nivel",
                schema: "terceros",
                table: "bloqueo_tercero");

            migrationBuilder.AlterColumn<string>(
                name: "proceso",
                schema: "terceros",
                table: "bloqueo_tercero",
                type: "character varying(15)",
                maxLength: 15,
                nullable: false,
                oldClrType: typeof(string),
                oldType: "character varying(30)",
                oldMaxLength: 30);
        }
    }
}
