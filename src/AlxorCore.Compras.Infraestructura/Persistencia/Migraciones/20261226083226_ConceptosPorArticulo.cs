using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AlxorCore.Compras.Infraestructura.Persistencia.Migraciones
{
    /// <inheritdoc />
    public partial class ConceptosPorArticulo : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "familia_id",
                schema: "compras",
                table: "concepto_defecto",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "producto_id",
                schema: "compras",
                table: "concepto_defecto",
                type: "uuid",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // Sin las columnas pasarían a aplicarse a todo el documento.
            migrationBuilder.Sql(AlxorCore.Persistencia.RlsSql.ConTodasLasEmpresas(["compras.concepto_defecto"],
                "DELETE FROM compras.concepto_defecto WHERE producto_id IS NOT NULL OR familia_id IS NOT NULL;"));

            migrationBuilder.DropColumn(
                name: "familia_id",
                schema: "compras",
                table: "concepto_defecto");

            migrationBuilder.DropColumn(
                name: "producto_id",
                schema: "compras",
                table: "concepto_defecto");
        }
    }
}
