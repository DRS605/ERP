using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AlxorCore.Inventario.Infraestructura.Persistencia.Migraciones
{
    /// <inheritdoc />
    public partial class NivelesStock : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "nivel_stock",
                schema: "inventario",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    producto_id = table.Column<Guid>(type: "uuid", nullable: false),
                    almacen_id = table.Column<Guid>(type: "uuid", nullable: true),
                    desde_mes = table.Column<int>(type: "integer", nullable: true),
                    hasta_mes = table.Column<int>(type: "integer", nullable: true),
                    minimo = table.Column<decimal>(type: "numeric(18,3)", precision: 18, scale: 3, nullable: false),
                    maximo = table.Column<decimal>(type: "numeric(18,3)", precision: 18, scale: 3, nullable: false),
                    stock_seguridad = table.Column<decimal>(type: "numeric(18,3)", precision: 18, scale: 3, nullable: false),
                    punto_pedido = table.Column<decimal>(type: "numeric(18,3)", precision: 18, scale: 3, nullable: true),
                    plazo_entrega_dias = table.Column<int>(type: "integer", nullable: true),
                    multiplo = table.Column<decimal>(type: "numeric(18,3)", precision: 18, scale: 3, nullable: false),
                    reponer = table.Column<string>(type: "character varying(12)", maxLength: 12, nullable: false),
                    almacen_origen_id = table.Column<Guid>(type: "uuid", nullable: true),
                    proveedor_id = table.Column<Guid>(type: "uuid", nullable: true),
                    empresa_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_nivel_stock", x => x.id);
                });

            migrationBuilder.CreateIndex(
                name: "ux_nivel_stock_clave",
                schema: "inventario",
                table: "nivel_stock",
                columns: new[] { "empresa_id", "producto_id", "almacen_id", "desde_mes" },
                unique: true)
                .Annotation("Npgsql:NullsDistinct", false);

            migrationBuilder.Sql(AlxorCore.Persistencia.RlsSql.Activar("inventario", "nivel_stock"));
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "nivel_stock",
                schema: "inventario");
        }
    }
}
