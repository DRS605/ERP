using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AlxorCore.Gastos.Infraestructura.Persistencia.Migraciones
{
    /// <inheritdoc />
    public partial class RectificativasRecibidas : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "rectifica_factura_id",
                schema: "gastos",
                table: "linea_gasto",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "rectifica_linea_id",
                schema: "gastos",
                table: "linea_gasto",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "rectificacion",
                schema: "gastos",
                table: "gasto",
                type: "jsonb",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "ix_linea_gasto_rectificada",
                schema: "gastos",
                table: "linea_gasto",
                column: "rectifica_factura_id",
                filter: "rectifica_factura_id IS NOT NULL");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "ix_linea_gasto_rectificada",
                schema: "gastos",
                table: "linea_gasto");

            migrationBuilder.DropColumn(
                name: "rectifica_factura_id",
                schema: "gastos",
                table: "linea_gasto");

            migrationBuilder.DropColumn(
                name: "rectifica_linea_id",
                schema: "gastos",
                table: "linea_gasto");

            migrationBuilder.DropColumn(
                name: "rectificacion",
                schema: "gastos",
                table: "gasto");
        }
    }
}
