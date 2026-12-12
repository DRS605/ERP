using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AlxorCore.Analitica.Infraestructura.Persistencia.Migraciones
{
    /// <inheritdoc />
    public partial class PresupuestoCentro : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "presupuesto_centro",
                schema: "analitica",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    centro_coste_id = table.Column<Guid>(type: "uuid", nullable: false),
                    ejercicio = table.Column<int>(type: "integer", nullable: false),
                    mes = table.Column<int>(type: "integer", nullable: false),
                    importe = table.Column<decimal>(type: "numeric(14,2)", nullable: false),
                    empresa_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_presupuesto_centro", x => x.id);
                });

            migrationBuilder.CreateIndex(
                name: "ux_presupuesto_centro_clave",
                schema: "analitica",
                table: "presupuesto_centro",
                columns: new[] { "empresa_id", "centro_coste_id", "ejercicio", "mes" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "presupuesto_centro",
                schema: "analitica");
        }
    }
}
