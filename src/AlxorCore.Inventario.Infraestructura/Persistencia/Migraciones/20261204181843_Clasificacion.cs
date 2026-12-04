using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AlxorCore.Inventario.Infraestructura.Persistencia.Migraciones
{
    /// <inheritdoc />
    public partial class Clasificacion : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "clasificacion",
                schema: "inventario",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    partida_id = table.Column<Guid>(type: "uuid", nullable: false),
                    producto_origen_id = table.Column<Guid>(type: "uuid", nullable: false),
                    almacen_id = table.Column<Guid>(type: "uuid", nullable: false),
                    cantidad_origen = table.Column<decimal>(type: "numeric(14,3)", nullable: false),
                    merma = table.Column<decimal>(type: "numeric(14,3)", nullable: false),
                    fecha = table.Column<DateOnly>(type: "date", nullable: false),
                    creado_en = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    empresa_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_clasificacion", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "linea_clasificacion",
                schema: "inventario",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    clasificacion_id = table.Column<Guid>(type: "uuid", nullable: false),
                    producto_destino_id = table.Column<Guid>(type: "uuid", nullable: false),
                    categoria = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: true),
                    cantidad = table.Column<decimal>(type: "numeric(14,3)", nullable: false),
                    lote_destino = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_linea_clasificacion", x => x.id);
                    table.ForeignKey(
                        name: "FK_linea_clasificacion_clasificacion_clasificacion_id",
                        column: x => x.clasificacion_id,
                        principalSchema: "inventario",
                        principalTable: "clasificacion",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "ix_clasificacion_partida",
                schema: "inventario",
                table: "clasificacion",
                columns: new[] { "empresa_id", "partida_id" });

            migrationBuilder.CreateIndex(
                name: "IX_linea_clasificacion_clasificacion_id",
                schema: "inventario",
                table: "linea_clasificacion",
                column: "clasificacion_id");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "linea_clasificacion",
                schema: "inventario");

            migrationBuilder.DropTable(
                name: "clasificacion",
                schema: "inventario");
        }
    }
}
