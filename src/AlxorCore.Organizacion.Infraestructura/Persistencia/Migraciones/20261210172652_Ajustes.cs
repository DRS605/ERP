using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AlxorCore.Organizacion.Infraestructura.Persistencia.Migraciones
{
    /// <inheritdoc />
    public partial class Ajustes : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "ajuste",
                schema: "organizacion",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    empresa_id = table.Column<Guid>(type: "uuid", nullable: true),
                    clave = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: false),
                    valor = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                    creado_en = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    actualizado_en = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    grupo_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ajuste", x => x.id);
                });

            migrationBuilder.CreateIndex(
                name: "ux_ajuste_grupo_clave",
                schema: "organizacion",
                table: "ajuste",
                columns: new[] { "grupo_id", "clave" },
                unique: true,
                filter: "empresa_id IS NULL");

            migrationBuilder.CreateIndex(
                name: "ux_ajuste_grupo_empresa_clave",
                schema: "organizacion",
                table: "ajuste",
                columns: new[] { "grupo_id", "empresa_id", "clave" },
                unique: true,
                filter: "empresa_id IS NOT NULL");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "ajuste",
                schema: "organizacion");
        }
    }
}
