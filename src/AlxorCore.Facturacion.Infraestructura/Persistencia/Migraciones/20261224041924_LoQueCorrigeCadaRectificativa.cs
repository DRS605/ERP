using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AlxorCore.Facturacion.Infraestructura.Persistencia.Migraciones
{
    /// <inheritdoc />
    public partial class LoQueCorrigeCadaRectificativa : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "rectifica_factura_id",
                schema: "facturacion",
                table: "linea_factura",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "rectifica_linea_id",
                schema: "facturacion",
                table: "linea_factura",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "vuelve_mercancia",
                schema: "facturacion",
                table: "factura",
                type: "boolean",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "ix_factura_rectificadas",
                schema: "facturacion",
                table: "factura",
                column: "rectificadas",
                filter: "metodo_rectificacion IS NOT NULL")
                .Annotation("Npgsql:IndexMethod", "gin")
                .Annotation("Npgsql:IndexOperators", new[] { "jsonb_path_ops" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "ix_factura_rectificadas",
                schema: "facturacion",
                table: "factura");

            migrationBuilder.DropColumn(
                name: "rectifica_factura_id",
                schema: "facturacion",
                table: "linea_factura");

            migrationBuilder.DropColumn(
                name: "rectifica_linea_id",
                schema: "facturacion",
                table: "linea_factura");

            migrationBuilder.DropColumn(
                name: "vuelve_mercancia",
                schema: "facturacion",
                table: "factura");
        }
    }
}
