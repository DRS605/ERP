using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AlxorCore.Terceros.Infraestructura.Persistencia.Migraciones
{
    /// <inheritdoc />
    public partial class ClienteFiscal : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "excluir_modelo_347",
                schema: "terceros",
                table: "cliente",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<string>(
                name: "regimen_iva",
                schema: "terceros",
                table: "cliente",
                type: "character varying(25)",
                maxLength: 25,
                nullable: false,
                defaultValue: "General");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "excluir_modelo_347",
                schema: "terceros",
                table: "cliente");

            migrationBuilder.DropColumn(
                name: "regimen_iva",
                schema: "terceros",
                table: "cliente");
        }
    }
}
