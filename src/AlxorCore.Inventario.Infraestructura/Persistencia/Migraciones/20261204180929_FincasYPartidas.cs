using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AlxorCore.Inventario.Infraestructura.Persistencia.Migraciones
{
    /// <inheritdoc />
    public partial class FincasYPartidas : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "partida_id",
                schema: "inventario",
                table: "lote",
                type: "uuid",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "finca",
                schema: "inventario",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    codigo = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    nombre = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false),
                    provincia = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: true),
                    referencia_sigpac = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: true),
                    superficie_ha = table.Column<decimal>(type: "numeric(12,4)", nullable: true),
                    activa = table.Column<bool>(type: "boolean", nullable: false),
                    empresa_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_finca", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "partida",
                schema: "inventario",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    codigo = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: false),
                    producto_id = table.Column<Guid>(type: "uuid", nullable: true),
                    finca_id = table.Column<Guid>(type: "uuid", nullable: true),
                    cultivo = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: true),
                    fecha_recoleccion = table.Column<DateOnly>(type: "date", nullable: true),
                    campania = table.Column<int>(type: "integer", nullable: true),
                    observaciones = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    creado_en = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    empresa_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_partida", x => x.id);
                });

            migrationBuilder.CreateIndex(
                name: "ux_finca_codigo",
                schema: "inventario",
                table: "finca",
                columns: new[] { "empresa_id", "codigo" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_partida_finca",
                schema: "inventario",
                table: "partida",
                columns: new[] { "empresa_id", "finca_id" });

            migrationBuilder.CreateIndex(
                name: "ux_partida_codigo",
                schema: "inventario",
                table: "partida",
                columns: new[] { "empresa_id", "codigo" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "finca",
                schema: "inventario");

            migrationBuilder.DropTable(
                name: "partida",
                schema: "inventario");

            migrationBuilder.DropColumn(
                name: "partida_id",
                schema: "inventario",
                table: "lote");
        }
    }
}
