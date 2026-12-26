using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AlxorCore.Tesoreria.Infraestructura.Persistencia.Migraciones
{
    /// <inheritdoc />
    public partial class FormatoDeConfirming : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "contrato_confirming",
                schema: "tesoreria",
                table: "cuenta_bancaria",
                type: "character varying(20)",
                maxLength: 20,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "formato_confirming",
                schema: "tesoreria",
                table: "cuenta_bancaria",
                type: "character varying(15)",
                maxLength: 15,
                nullable: false,
                defaultValue: "Aef");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "contrato_confirming",
                schema: "tesoreria",
                table: "cuenta_bancaria");

            migrationBuilder.DropColumn(
                name: "formato_confirming",
                schema: "tesoreria",
                table: "cuenta_bancaria");
        }
    }
}
