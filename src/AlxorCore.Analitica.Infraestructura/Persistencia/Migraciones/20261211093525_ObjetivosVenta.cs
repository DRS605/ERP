using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AlxorCore.Analitica.Infraestructura.Persistencia.Migraciones
{
    /// <inheritdoc />
    public partial class ObjetivosVenta : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "objetivo_venta",
                schema: "analitica",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    ejercicio = table.Column<int>(type: "integer", nullable: false),
                    mes = table.Column<int>(type: "integer", nullable: false),
                    comercial_id = table.Column<Guid>(type: "uuid", nullable: true),
                    importe = table.Column<decimal>(type: "numeric(14,2)", nullable: false),
                    empresa_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_objetivo_venta", x => x.id);
                });

            migrationBuilder.CreateIndex(
                name: "ux_objetivo_venta_comercial",
                schema: "analitica",
                table: "objetivo_venta",
                columns: new[] { "empresa_id", "ejercicio", "mes", "comercial_id" },
                unique: true,
                filter: "comercial_id IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "ux_objetivo_venta_global",
                schema: "analitica",
                table: "objetivo_venta",
                columns: new[] { "empresa_id", "ejercicio", "mes" },
                unique: true,
                filter: "comercial_id IS NULL");

            // Aislamiento multiempresa a nivel de base de datos (RLS), como en centro_coste.
            migrationBuilder.Sql(AlxorCore.Persistencia.RlsSql.Activar("analitica", "objetivo_venta"));
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "objetivo_venta",
                schema: "analitica");
        }
    }
}
