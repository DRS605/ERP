using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AlxorCore.Catalogo.Infraestructura.Persistencia.Migraciones
{
    /// <inheritdoc />
    public partial class NivelesStock : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<decimal>(
                name: "stock_maximo",
                schema: "catalogo",
                table: "producto",
                type: "numeric(14,3)",
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<decimal>(
                name: "stock_minimo",
                schema: "catalogo",
                table: "producto",
                type: "numeric(14,3)",
                nullable: false,
                defaultValue: 0m);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "stock_maximo",
                schema: "catalogo",
                table: "producto");

            migrationBuilder.DropColumn(
                name: "stock_minimo",
                schema: "catalogo",
                table: "producto");
        }
    }
}
