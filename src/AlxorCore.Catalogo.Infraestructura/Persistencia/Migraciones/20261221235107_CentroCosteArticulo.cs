using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AlxorCore.Catalogo.Infraestructura.Persistencia.Migraciones
{
    /// <inheritdoc />
    public partial class CentroCosteArticulo : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "centro_coste_articulo",
                schema: "catalogo",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    producto_id = table.Column<Guid>(type: "uuid", nullable: true),
                    familia_id = table.Column<Guid>(type: "uuid", nullable: true),
                    centro_coste_id = table.Column<Guid>(type: "uuid", nullable: false),
                    empresa_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_centro_coste_articulo", x => x.id);
                    table.CheckConstraint("ck_centro_coste_articulo_dueno", "(producto_id IS NULL) <> (familia_id IS NULL)");
                    table.ForeignKey(
                        name: "FK_centro_coste_articulo_familia_familia_id",
                        column: x => x.familia_id,
                        principalSchema: "catalogo",
                        principalTable: "familia",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_centro_coste_articulo_producto_producto_id",
                        column: x => x.producto_id,
                        principalSchema: "catalogo",
                        principalTable: "producto",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_centro_coste_articulo_familia_id",
                schema: "catalogo",
                table: "centro_coste_articulo",
                column: "familia_id");

            migrationBuilder.CreateIndex(
                name: "IX_centro_coste_articulo_producto_id",
                schema: "catalogo",
                table: "centro_coste_articulo",
                column: "producto_id");

            migrationBuilder.CreateIndex(
                name: "ux_centro_coste_articulo_familia",
                schema: "catalogo",
                table: "centro_coste_articulo",
                columns: new[] { "empresa_id", "familia_id" },
                unique: true,
                filter: "familia_id IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "ux_centro_coste_articulo_producto",
                schema: "catalogo",
                table: "centro_coste_articulo",
                columns: new[] { "empresa_id", "producto_id" },
                unique: true,
                filter: "producto_id IS NOT NULL");

            migrationBuilder.Sql(AlxorCore.Persistencia.RlsSql.Activar("catalogo", "centro_coste_articulo"));
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "centro_coste_articulo",
                schema: "catalogo");
        }
    }
}
