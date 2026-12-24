using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AlxorCore.Divisas.Infraestructura.Persistencia.Migraciones
{
    /// <inheritdoc />
    public partial class OrigenYPrecisionDelCambio : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AlterColumn<decimal>(
                name: "tasa_eur",
                schema: "divisas",
                table: "tipo_cambio",
                type: "numeric(24,14)",
                nullable: false,
                oldClrType: typeof(decimal),
                oldType: "numeric(18,6)");

            migrationBuilder.AddColumn<string>(
                name: "origen",
                schema: "divisas",
                table: "tipo_cambio",
                type: "character varying(20)",
                maxLength: 20,
                nullable: false,
                defaultValue: "Manual");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "origen",
                schema: "divisas",
                table: "tipo_cambio");

            migrationBuilder.AlterColumn<decimal>(
                name: "tasa_eur",
                schema: "divisas",
                table: "tipo_cambio",
                type: "numeric(18,6)",
                nullable: false,
                oldClrType: typeof(decimal),
                oldType: "numeric(24,14)");
        }
    }
}
