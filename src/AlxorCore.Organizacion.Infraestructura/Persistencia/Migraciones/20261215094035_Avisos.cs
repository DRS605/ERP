using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AlxorCore.Organizacion.Infraestructura.Persistencia.Migraciones
{
    /// <inheritdoc />
    public partial class Avisos : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "aviso",
                schema: "organizacion",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    empresa_id = table.Column<Guid>(type: "uuid", nullable: false),
                    de_usuario_id = table.Column<Guid>(type: "uuid", nullable: false),
                    para_usuario_id = table.Column<Guid>(type: "uuid", nullable: false),
                    asunto = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false),
                    mensaje = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: false),
                    prioridad = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    ref_tipo = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: true),
                    ref_id = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: true),
                    ref_texto = table.Column<string>(type: "character varying(160)", maxLength: 160, nullable: true),
                    ref_ruta = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: true),
                    leido = table.Column<bool>(type: "boolean", nullable: false),
                    leido_en = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    creado_en = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    grupo_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_aviso", x => x.id);
                });

            migrationBuilder.CreateIndex(
                name: "ix_aviso_empresa_de",
                schema: "organizacion",
                table: "aviso",
                columns: new[] { "empresa_id", "de_usuario_id" });

            migrationBuilder.CreateIndex(
                name: "ix_aviso_empresa_para_leido",
                schema: "organizacion",
                table: "aviso",
                columns: new[] { "empresa_id", "para_usuario_id", "leido" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "aviso",
                schema: "organizacion");
        }
    }
}
