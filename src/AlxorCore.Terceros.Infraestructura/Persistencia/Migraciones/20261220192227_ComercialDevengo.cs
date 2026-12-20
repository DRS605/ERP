using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AlxorCore.Terceros.Infraestructura.Persistencia.Migraciones
{
    /// <inheritdoc />
    public partial class ComercialDevengo : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "devengo",
                schema: "terceros",
                table: "comercial",
                type: "character varying(12)",
                maxLength: 12,
                nullable: false,
                defaultValue: "AlFacturar");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "devengo",
                schema: "terceros",
                table: "comercial");
        }
    }
}
