using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AlxorCore.Terceros.Infraestructura.Persistencia.Migraciones
{
    /// <inheritdoc />
    public partial class ZonasRutasReparto : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // Varios días de reparto por ruta (máscara de bits: bit 0 = lunes … bit 6 = domingo). El día
            // único que tuviera cada zona pasa a la máscara antes de quitar la columna antigua.
            migrationBuilder.AddColumn<int>(
                name: "dias_reparto",
                schema: "terceros",
                table: "zona_reparto",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.Sql(
                "UPDATE terceros.zona_reparto SET dias_reparto = 1 << (dia_reparto - 1) WHERE dia_reparto BETWEEN 1 AND 7;");

            migrationBuilder.DropColumn(
                name: "dia_reparto",
                schema: "terceros",
                table: "zona_reparto");

            migrationBuilder.AddColumn<string>(
                name: "observaciones",
                schema: "terceros",
                table: "zona_reparto",
                type: "character varying(1000)",
                maxLength: 1000,
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "transportista_id",
                schema: "terceros",
                table: "zona_reparto",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "zona_reparto_id",
                schema: "terceros",
                table: "direccion_sujeto",
                type: "uuid",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "ix_direccion_sujeto_zona",
                schema: "terceros",
                table: "direccion_sujeto",
                column: "zona_reparto_id");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "ix_direccion_sujeto_zona",
                schema: "terceros",
                table: "direccion_sujeto");

            // Vuelve a un solo día: el primero de la semana que tuviera la ruta.
            migrationBuilder.AddColumn<int>(
                name: "dia_reparto",
                schema: "terceros",
                table: "zona_reparto",
                type: "integer",
                nullable: true);

            migrationBuilder.Sql(
                "UPDATE terceros.zona_reparto SET dia_reparto = (SELECT MIN(d) FROM generate_series(1, 7) AS d WHERE (dias_reparto & (1 << (d - 1))) <> 0) WHERE dias_reparto <> 0;");

            migrationBuilder.DropColumn(
                name: "dias_reparto",
                schema: "terceros",
                table: "zona_reparto");

            migrationBuilder.DropColumn(
                name: "observaciones",
                schema: "terceros",
                table: "zona_reparto");

            migrationBuilder.DropColumn(
                name: "transportista_id",
                schema: "terceros",
                table: "zona_reparto");

            migrationBuilder.DropColumn(
                name: "zona_reparto_id",
                schema: "terceros",
                table: "direccion_sujeto");
        }
    }
}
