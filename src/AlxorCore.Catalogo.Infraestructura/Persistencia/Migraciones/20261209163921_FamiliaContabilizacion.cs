using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AlxorCore.Catalogo.Infraestructura.Persistencia.Migraciones
{
    /// <inheritdoc />
    public partial class FamiliaContabilizacion : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "codigo_iva_defecto",
                schema: "catalogo",
                table: "familia",
                type: "character varying(15)",
                maxLength: 15,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "cuenta_compras",
                schema: "catalogo",
                table: "familia",
                type: "character varying(15)",
                maxLength: 15,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "cuenta_ventas",
                schema: "catalogo",
                table: "familia",
                type: "character varying(15)",
                maxLength: 15,
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "margen_objetivo",
                schema: "catalogo",
                table: "familia",
                type: "numeric(5,2)",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "proveedor_habitual_id",
                schema: "catalogo",
                table: "familia",
                type: "uuid",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "codigo_iva_defecto",
                schema: "catalogo",
                table: "familia");

            migrationBuilder.DropColumn(
                name: "cuenta_compras",
                schema: "catalogo",
                table: "familia");

            migrationBuilder.DropColumn(
                name: "cuenta_ventas",
                schema: "catalogo",
                table: "familia");

            migrationBuilder.DropColumn(
                name: "margen_objetivo",
                schema: "catalogo",
                table: "familia");

            migrationBuilder.DropColumn(
                name: "proveedor_habitual_id",
                schema: "catalogo",
                table: "familia");
        }
    }
}
