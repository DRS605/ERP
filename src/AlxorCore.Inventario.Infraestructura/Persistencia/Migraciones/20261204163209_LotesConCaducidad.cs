using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AlxorCore.Inventario.Infraestructura.Persistencia.Migraciones
{
    /// <inheritdoc />
    public partial class LotesConCaducidad : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "lote",
                schema: "inventario",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    producto_id = table.Column<Guid>(type: "uuid", nullable: false),
                    codigo = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: false),
                    caducidad = table.Column<DateOnly>(type: "date", nullable: true),
                    origen = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    fecha_alta = table.Column<DateOnly>(type: "date", nullable: false),
                    creado_en = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    empresa_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_lote", x => x.id);
                });

            migrationBuilder.CreateIndex(
                name: "ix_lote_caducidad",
                schema: "inventario",
                table: "lote",
                columns: new[] { "empresa_id", "caducidad" });

            migrationBuilder.CreateIndex(
                name: "ux_lote_clave",
                schema: "inventario",
                table: "lote",
                columns: new[] { "empresa_id", "producto_id", "codigo" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "lote",
                schema: "inventario");
        }
    }
}
