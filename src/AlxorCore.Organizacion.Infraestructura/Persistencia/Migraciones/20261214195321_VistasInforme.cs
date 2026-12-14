using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AlxorCore.Organizacion.Infraestructura.Persistencia.Migraciones
{
    /// <inheritdoc />
    public partial class VistasInforme : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "vista_informe",
                schema: "organizacion",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    empresa_id = table.Column<Guid>(type: "uuid", nullable: false),
                    usuario_id = table.Column<Guid>(type: "uuid", nullable: true),
                    creador_usuario_id = table.Column<Guid>(type: "uuid", nullable: false),
                    pantalla = table.Column<string>(type: "character varying(160)", maxLength: 160, nullable: false),
                    nombre = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: false),
                    configuracion = table.Column<string>(type: "text", nullable: false),
                    es_predeterminada = table.Column<bool>(type: "boolean", nullable: false),
                    creado_en = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    actualizado_en = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    grupo_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_vista_informe", x => x.id);
                });

            migrationBuilder.CreateIndex(
                name: "ix_vista_informe_empresa_pantalla",
                schema: "organizacion",
                table: "vista_informe",
                columns: new[] { "empresa_id", "pantalla" });

            migrationBuilder.CreateIndex(
                name: "ix_vista_informe_empresa_usuario_pantalla",
                schema: "organizacion",
                table: "vista_informe",
                columns: new[] { "empresa_id", "usuario_id", "pantalla" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "vista_informe",
                schema: "organizacion");
        }
    }
}
