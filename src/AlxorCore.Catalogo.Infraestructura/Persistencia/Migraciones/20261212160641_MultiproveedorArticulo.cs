using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AlxorCore.Catalogo.Infraestructura.Persistencia.Migraciones
{
    /// <inheritdoc />
    public partial class MultiproveedorArticulo : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "proveedor_articulo",
                schema: "catalogo",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    proveedor_id = table.Column<Guid>(type: "uuid", nullable: false),
                    precio_compra = table.Column<decimal>(type: "numeric(14,4)", nullable: false),
                    plazo_entrega_dias = table.Column<int>(type: "integer", nullable: false),
                    referencia_proveedor = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: true),
                    preferente = table.Column<bool>(type: "boolean", nullable: false),
                    cantidad_minima = table.Column<decimal>(type: "numeric(14,3)", nullable: false),
                    producto_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_proveedor_articulo", x => x.id);
                    table.ForeignKey(
                        name: "FK_proveedor_articulo_producto_producto_id",
                        column: x => x.producto_id,
                        principalSchema: "catalogo",
                        principalTable: "producto",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "ix_proveedor_articulo_unico",
                schema: "catalogo",
                table: "proveedor_articulo",
                columns: new[] { "producto_id", "proveedor_id" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "proveedor_articulo",
                schema: "catalogo");
        }
    }
}
