using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AlxorCore.Catalogo.Infraestructura.Persistencia.Migraciones
{
    /// <inheritdoc />
    public partial class ArticuloLogistica : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<decimal>(
                name: "alto",
                schema: "catalogo",
                table: "producto",
                type: "numeric(10,2)",
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "ancho",
                schema: "catalogo",
                table: "producto",
                type: "numeric(10,2)",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "codigo_barras",
                schema: "catalogo",
                table: "producto",
                type: "character varying(20)",
                maxLength: 20,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "codigo_intrastat",
                schema: "catalogo",
                table: "producto",
                type: "character varying(20)",
                maxLength: 20,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "fabricante",
                schema: "catalogo",
                table: "producto",
                type: "character varying(120)",
                maxLength: 120,
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "fondo",
                schema: "catalogo",
                table: "producto",
                type: "numeric(10,2)",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "marca",
                schema: "catalogo",
                table: "producto",
                type: "character varying(80)",
                maxLength: 80,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "pais_origen",
                schema: "catalogo",
                table: "producto",
                type: "character varying(2)",
                maxLength: 2,
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "peso_bruto",
                schema: "catalogo",
                table: "producto",
                type: "numeric(12,3)",
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "peso_neto",
                schema: "catalogo",
                table: "producto",
                type: "numeric(12,3)",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "alto",
                schema: "catalogo",
                table: "producto");

            migrationBuilder.DropColumn(
                name: "ancho",
                schema: "catalogo",
                table: "producto");

            migrationBuilder.DropColumn(
                name: "codigo_barras",
                schema: "catalogo",
                table: "producto");

            migrationBuilder.DropColumn(
                name: "codigo_intrastat",
                schema: "catalogo",
                table: "producto");

            migrationBuilder.DropColumn(
                name: "fabricante",
                schema: "catalogo",
                table: "producto");

            migrationBuilder.DropColumn(
                name: "fondo",
                schema: "catalogo",
                table: "producto");

            migrationBuilder.DropColumn(
                name: "marca",
                schema: "catalogo",
                table: "producto");

            migrationBuilder.DropColumn(
                name: "pais_origen",
                schema: "catalogo",
                table: "producto");

            migrationBuilder.DropColumn(
                name: "peso_bruto",
                schema: "catalogo",
                table: "producto");

            migrationBuilder.DropColumn(
                name: "peso_neto",
                schema: "catalogo",
                table: "producto");
        }
    }
}
