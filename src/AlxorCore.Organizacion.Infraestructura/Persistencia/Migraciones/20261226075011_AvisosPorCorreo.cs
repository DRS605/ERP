using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AlxorCore.Organizacion.Infraestructura.Persistencia.Migraciones
{
    /// <inheritdoc />
    public partial class AvisosPorCorreo : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "avisos_por_correo",
                schema: "organizacion",
                table: "membresia",
                type: "character varying(20)",
                maxLength: 20,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "correo",
                schema: "organizacion",
                table: "aviso",
                type: "character varying(20)",
                maxLength: 20,
                nullable: false,
                defaultValue: "NoProcede");

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "correo_desde",
                schema: "organizacion",
                table: "aviso",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "correo_intentos",
                schema: "organizacion",
                table: "aviso",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.CreateIndex(
                name: "ix_aviso_correo_pendiente",
                schema: "organizacion",
                table: "aviso",
                column: "correo_desde",
                filter: "correo_desde IS NOT NULL");

            // El proceso que los envía necesita saber qué empresas tienen alguno pendiente.
            migrationBuilder.Sql(AlxorCore.Persistencia.RlsSql.PermitirLecturaGlobal("organizacion", "aviso"));
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(AlxorCore.Persistencia.RlsSql.QuitarLecturaGlobal("organizacion", "aviso"));

            migrationBuilder.DropIndex(
                name: "ix_aviso_correo_pendiente",
                schema: "organizacion",
                table: "aviso");

            migrationBuilder.DropColumn(
                name: "avisos_por_correo",
                schema: "organizacion",
                table: "membresia");

            migrationBuilder.DropColumn(
                name: "correo",
                schema: "organizacion",
                table: "aviso");

            migrationBuilder.DropColumn(
                name: "correo_desde",
                schema: "organizacion",
                table: "aviso");

            migrationBuilder.DropColumn(
                name: "correo_intentos",
                schema: "organizacion",
                table: "aviso");
        }
    }
}
