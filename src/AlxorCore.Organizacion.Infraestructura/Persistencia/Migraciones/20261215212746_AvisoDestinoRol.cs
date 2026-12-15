using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AlxorCore.Organizacion.Infraestructura.Persistencia.Migraciones
{
    /// <inheritdoc />
    public partial class AvisoDestinoRol : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "destino_etiqueta",
                schema: "organizacion",
                table: "aviso",
                type: "character varying(120)",
                maxLength: 120,
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "lote_id",
                schema: "organizacion",
                table: "aviso",
                type: "uuid",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "destino_etiqueta",
                schema: "organizacion",
                table: "aviso");

            migrationBuilder.DropColumn(
                name: "lote_id",
                schema: "organizacion",
                table: "aviso");
        }
    }
}
