using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AlxorCore.Catalogo.Infraestructura.Persistencia.Migraciones
{
    /// <inheritdoc />
    public partial class PlasticoArticulo : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "plastico_certificado",
                schema: "catalogo",
                table: "producto",
                type: "character varying(120)",
                maxLength: 120,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "plastico_clave",
                schema: "catalogo",
                table: "producto",
                type: "character varying(20)",
                maxLength: 20,
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "plastico_fabricado",
                schema: "catalogo",
                table: "producto",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<decimal>(
                name: "plastico_kg",
                schema: "catalogo",
                table: "producto",
                type: "numeric(14,6)",
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "plastico_kg_reciclado",
                schema: "catalogo",
                table: "producto",
                type: "numeric(14,6)",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "plastico_regimen",
                schema: "catalogo",
                table: "producto",
                type: "character varying(30)",
                maxLength: 30,
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "plastico_certificado",
                schema: "catalogo",
                table: "producto");

            migrationBuilder.DropColumn(
                name: "plastico_clave",
                schema: "catalogo",
                table: "producto");

            migrationBuilder.DropColumn(
                name: "plastico_fabricado",
                schema: "catalogo",
                table: "producto");

            migrationBuilder.DropColumn(
                name: "plastico_kg",
                schema: "catalogo",
                table: "producto");

            migrationBuilder.DropColumn(
                name: "plastico_kg_reciclado",
                schema: "catalogo",
                table: "producto");

            migrationBuilder.DropColumn(
                name: "plastico_regimen",
                schema: "catalogo",
                table: "producto");
        }
    }
}
