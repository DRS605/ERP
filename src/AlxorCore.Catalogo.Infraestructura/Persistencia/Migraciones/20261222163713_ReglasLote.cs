using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AlxorCore.Catalogo.Infraestructura.Persistencia.Migraciones
{
    /// <inheritdoc />
    public partial class ReglasLote : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "dias_minimos_vida",
                schema: "catalogo",
                table: "producto",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "salida_lotes",
                schema: "catalogo",
                table: "producto",
                type: "character varying(12)",
                maxLength: 12,
                nullable: false,
                defaultValue: "Caducidad");

            migrationBuilder.AddColumn<int>(
                name: "vida_util_dias",
                schema: "catalogo",
                table: "producto",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "dias_minimos_vida",
                schema: "catalogo",
                table: "familia",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "salida_lotes",
                schema: "catalogo",
                table: "familia",
                type: "character varying(12)",
                maxLength: 12,
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "vida_util_dias",
                schema: "catalogo",
                table: "familia",
                type: "integer",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "dias_minimos_vida",
                schema: "catalogo",
                table: "producto");

            migrationBuilder.DropColumn(
                name: "salida_lotes",
                schema: "catalogo",
                table: "producto");

            migrationBuilder.DropColumn(
                name: "vida_util_dias",
                schema: "catalogo",
                table: "producto");

            migrationBuilder.DropColumn(
                name: "dias_minimos_vida",
                schema: "catalogo",
                table: "familia");

            migrationBuilder.DropColumn(
                name: "salida_lotes",
                schema: "catalogo",
                table: "familia");

            migrationBuilder.DropColumn(
                name: "vida_util_dias",
                schema: "catalogo",
                table: "familia");
        }
    }
}
