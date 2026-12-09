using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AlxorCore.Terceros.Infraestructura.Persistencia.Migraciones
{
    /// <inheritdoc />
    public partial class SujetoRaizTerceros : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "sujeto_id",
                schema: "terceros",
                table: "proveedor",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "sujeto_id",
                schema: "terceros",
                table: "cliente",
                type: "uuid",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "sujeto",
                schema: "terceros",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tipo = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    tipo_identificador = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    identificador = table.Column<string>(type: "character varying(25)", maxLength: 25, nullable: true),
                    nombre = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    primer_apellido = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    segundo_apellido = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    pais_emisor = table.Column<string>(type: "character varying(2)", maxLength: 2, nullable: false),
                    activo = table.Column<bool>(type: "boolean", nullable: false),
                    creado_en = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    actualizado_en = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    grupo_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_sujeto", x => x.id);
                });

            migrationBuilder.CreateIndex(
                name: "ix_sujeto_grupo_nombre",
                schema: "terceros",
                table: "sujeto",
                columns: new[] { "grupo_id", "nombre" });

            migrationBuilder.CreateIndex(
                name: "ux_sujeto_grupo_identificador",
                schema: "terceros",
                table: "sujeto",
                columns: new[] { "grupo_id", "identificador" },
                unique: true,
                filter: "identificador IS NOT NULL");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "sujeto",
                schema: "terceros");

            migrationBuilder.DropColumn(
                name: "sujeto_id",
                schema: "terceros",
                table: "proveedor");

            migrationBuilder.DropColumn(
                name: "sujeto_id",
                schema: "terceros",
                table: "cliente");
        }
    }
}
