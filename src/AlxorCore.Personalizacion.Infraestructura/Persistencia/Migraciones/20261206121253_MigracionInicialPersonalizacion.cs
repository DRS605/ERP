using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AlxorCore.Personalizacion.Infraestructura.Persistencia.Migraciones
{
    /// <inheritdoc />
    public partial class MigracionInicialPersonalizacion : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.EnsureSchema(
                name: "personalizacion");

            migrationBuilder.CreateTable(
                name: "campo_personalizado",
                schema: "personalizacion",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    entidad = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    clave = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                    etiqueta = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    tipo = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    obligatorio = table.Column<bool>(type: "boolean", nullable: false),
                    orden = table.Column<int>(type: "integer", nullable: false),
                    opciones = table.Column<string>(type: "text", nullable: true),
                    activo = table.Column<bool>(type: "boolean", nullable: false),
                    creado_en = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    actualizado_en = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    empresa_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_campo_personalizado", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "valor_campo_personalizado",
                schema: "personalizacion",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    campo_id = table.Column<Guid>(type: "uuid", nullable: false),
                    entidad_id = table.Column<Guid>(type: "uuid", nullable: false),
                    valor = table.Column<string>(type: "text", nullable: true),
                    actualizado_en = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    empresa_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_valor_campo_personalizado", x => x.id);
                    table.ForeignKey(
                        name: "FK_valor_campo_personalizado_campo_personalizado_campo_id",
                        column: x => x.campo_id,
                        principalSchema: "personalizacion",
                        principalTable: "campo_personalizado",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "ux_campo_personalizado_empresa_entidad_clave",
                schema: "personalizacion",
                table: "campo_personalizado",
                columns: new[] { "empresa_id", "entidad", "clave" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_valor_campo_personalizado_campo_id",
                schema: "personalizacion",
                table: "valor_campo_personalizado",
                column: "campo_id");

            migrationBuilder.CreateIndex(
                name: "ix_valor_campo_empresa_entidad",
                schema: "personalizacion",
                table: "valor_campo_personalizado",
                columns: new[] { "empresa_id", "entidad_id" });

            migrationBuilder.CreateIndex(
                name: "ux_valor_campo_empresa_campo_entidad",
                schema: "personalizacion",
                table: "valor_campo_personalizado",
                columns: new[] { "empresa_id", "campo_id", "entidad_id" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "valor_campo_personalizado",
                schema: "personalizacion");

            migrationBuilder.DropTable(
                name: "campo_personalizado",
                schema: "personalizacion");
        }
    }
}
