using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AlxorCore.Terceros.Infraestructura.Persistencia.Migraciones
{
    /// <inheritdoc />
    public partial class Comerciales : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "comercial_id",
                schema: "terceros",
                table: "cliente",
                type: "uuid",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "comercial",
                schema: "terceros",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    nombre = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false),
                    email = table.Column<string>(type: "character varying(254)", maxLength: 254, nullable: true),
                    comision_porcentaje = table.Column<decimal>(type: "numeric(5,2)", nullable: false),
                    activo = table.Column<bool>(type: "boolean", nullable: false),
                    creado_en = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    actualizado_en = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    grupo_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_comercial", x => x.id);
                });

            migrationBuilder.CreateIndex(
                name: "ux_comercial_grupo_nombre",
                schema: "terceros",
                table: "comercial",
                columns: new[] { "grupo_id", "nombre" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "comercial",
                schema: "terceros");

            migrationBuilder.DropColumn(
                name: "comercial_id",
                schema: "terceros",
                table: "cliente");
        }
    }
}
