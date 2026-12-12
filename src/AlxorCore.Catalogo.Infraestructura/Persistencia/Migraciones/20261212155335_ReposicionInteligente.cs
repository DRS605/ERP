using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AlxorCore.Catalogo.Infraestructura.Persistencia.Migraciones
{
    /// <inheritdoc />
    public partial class ReposicionInteligente : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "plazo_entrega_dias",
                schema: "catalogo",
                table: "producto",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<decimal>(
                name: "stock_seguridad",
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
                name: "plazo_entrega_dias",
                schema: "catalogo",
                table: "producto");

            migrationBuilder.DropColumn(
                name: "stock_seguridad",
                schema: "catalogo",
                table: "producto");
        }
    }
}
