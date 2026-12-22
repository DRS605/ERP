using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AlxorCore.Catalogo.Infraestructura.Persistencia.Migraciones
{
    /// <inheritdoc />
    public partial class UltimaCompraAProveedor : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<decimal>(
                name: "ultima_compra_cantidad",
                schema: "catalogo",
                table: "proveedor_articulo",
                type: "numeric(18,3)",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ultima_compra_documento",
                schema: "catalogo",
                table: "proveedor_articulo",
                type: "character varying(60)",
                maxLength: 60,
                nullable: true);

            migrationBuilder.AddColumn<DateOnly>(
                name: "ultima_compra_fecha",
                schema: "catalogo",
                table: "proveedor_articulo",
                type: "date",
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "ultima_compra_precio",
                schema: "catalogo",
                table: "proveedor_articulo",
                type: "numeric(18,6)",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "ultima_compra_cantidad",
                schema: "catalogo",
                table: "proveedor_articulo");

            migrationBuilder.DropColumn(
                name: "ultima_compra_documento",
                schema: "catalogo",
                table: "proveedor_articulo");

            migrationBuilder.DropColumn(
                name: "ultima_compra_fecha",
                schema: "catalogo",
                table: "proveedor_articulo");

            migrationBuilder.DropColumn(
                name: "ultima_compra_precio",
                schema: "catalogo",
                table: "proveedor_articulo");
        }
    }
}
