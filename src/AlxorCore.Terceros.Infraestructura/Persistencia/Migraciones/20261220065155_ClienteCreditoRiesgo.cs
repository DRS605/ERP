using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AlxorCore.Terceros.Infraestructura.Persistencia.Migraciones
{
    /// <inheritdoc />
    public partial class ClienteCreditoRiesgo : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "cliente_aval",
                schema: "terceros",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    entidad = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false),
                    importe = table.Column<decimal>(type: "numeric(14,2)", nullable: false),
                    referencia = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: true),
                    fecha_inicio = table.Column<DateOnly>(type: "date", nullable: true),
                    fecha_vencimiento = table.Column<DateOnly>(type: "date", nullable: true),
                    notas = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    cliente_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_cliente_aval", x => x.id);
                    table.ForeignKey(
                        name: "FK_cliente_aval_cliente_cliente_id",
                        column: x => x.cliente_id,
                        principalSchema: "terceros",
                        principalTable: "cliente",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "cliente_limite_riesgo",
                schema: "terceros",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    fecha = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    anterior = table.Column<decimal>(type: "numeric(14,2)", nullable: true),
                    nuevo = table.Column<decimal>(type: "numeric(14,2)", nullable: true),
                    motivo = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    usuario = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: true),
                    cliente_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_cliente_limite_riesgo", x => x.id);
                    table.ForeignKey(
                        name: "FK_cliente_limite_riesgo_cliente_cliente_id",
                        column: x => x.cliente_id,
                        principalSchema: "terceros",
                        principalTable: "cliente",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_cliente_aval_cliente_id",
                schema: "terceros",
                table: "cliente_aval",
                column: "cliente_id");

            migrationBuilder.CreateIndex(
                name: "IX_cliente_limite_riesgo_cliente_id",
                schema: "terceros",
                table: "cliente_limite_riesgo",
                column: "cliente_id");

            // Los clientes que ya tenían límite empiezan su historial con él, fechado en su última modificación.
            migrationBuilder.Sql(@"
INSERT INTO terceros.cliente_limite_riesgo (id, fecha, anterior, nuevo, motivo, usuario, cliente_id)
SELECT gen_random_uuid(), c.actualizado_en, NULL, c.limite_riesgo, 'Límite que ya tenía la ficha', NULL, c.id
FROM terceros.cliente c
WHERE c.limite_riesgo IS NOT NULL
  AND NOT EXISTS (SELECT 1 FROM terceros.cliente_limite_riesgo h WHERE h.cliente_id = c.id);");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "cliente_aval",
                schema: "terceros");

            migrationBuilder.DropTable(
                name: "cliente_limite_riesgo",
                schema: "terceros");
        }
    }
}
