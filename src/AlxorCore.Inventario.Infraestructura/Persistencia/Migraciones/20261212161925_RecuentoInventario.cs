using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AlxorCore.Inventario.Infraestructura.Persistencia.Migraciones
{
    /// <inheritdoc />
    public partial class RecuentoInventario : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "recuento",
                schema: "inventario",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    almacen_id = table.Column<Guid>(type: "uuid", nullable: false),
                    descripcion = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    fecha = table.Column<DateOnly>(type: "date", nullable: false),
                    estado = table.Column<string>(type: "character varying(12)", maxLength: 12, nullable: false),
                    creado_en = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    aplicado_en = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    empresa_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_recuento", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "linea_recuento",
                schema: "inventario",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    recuento_id = table.Column<Guid>(type: "uuid", nullable: false),
                    producto_id = table.Column<Guid>(type: "uuid", nullable: false),
                    ubicacion_id = table.Column<Guid>(type: "uuid", nullable: true),
                    lote = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: true),
                    stock_teorico = table.Column<decimal>(type: "numeric(14,3)", nullable: false),
                    cantidad_contada = table.Column<decimal>(type: "numeric(14,3)", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_linea_recuento", x => x.id);
                    table.ForeignKey(
                        name: "FK_linea_recuento_recuento_recuento_id",
                        column: x => x.recuento_id,
                        principalSchema: "inventario",
                        principalTable: "recuento",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_linea_recuento_recuento_id",
                schema: "inventario",
                table: "linea_recuento",
                column: "recuento_id");

            migrationBuilder.CreateIndex(
                name: "ix_recuento_almacen",
                schema: "inventario",
                table: "recuento",
                columns: new[] { "empresa_id", "almacen_id" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "linea_recuento",
                schema: "inventario");

            migrationBuilder.DropTable(
                name: "recuento",
                schema: "inventario");
        }
    }
}
