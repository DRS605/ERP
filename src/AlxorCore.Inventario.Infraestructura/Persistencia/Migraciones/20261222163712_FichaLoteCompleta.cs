using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AlxorCore.Inventario.Infraestructura.Persistencia.Migraciones
{
    /// <inheritdoc />
    public partial class FichaLoteCompleta : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateOnly>(
                name: "fecha_fabricacion",
                schema: "inventario",
                table: "lote",
                type: "date",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "lote_proveedor",
                schema: "inventario",
                table: "lote",
                type: "character varying(80)",
                maxLength: 80,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "observaciones",
                schema: "inventario",
                table: "lote",
                type: "character varying(500)",
                maxLength: 500,
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "proveedor_id",
                schema: "inventario",
                table: "lote",
                type: "uuid",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "fecha_fabricacion",
                schema: "inventario",
                table: "lote");

            migrationBuilder.DropColumn(
                name: "lote_proveedor",
                schema: "inventario",
                table: "lote");

            migrationBuilder.DropColumn(
                name: "observaciones",
                schema: "inventario",
                table: "lote");

            migrationBuilder.DropColumn(
                name: "proveedor_id",
                schema: "inventario",
                table: "lote");
        }
    }
}
