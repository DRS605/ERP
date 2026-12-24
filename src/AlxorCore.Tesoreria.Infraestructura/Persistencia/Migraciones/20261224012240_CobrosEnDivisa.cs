using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AlxorCore.Tesoreria.Infraestructura.Persistencia.Migraciones
{
    /// <inheritdoc />
    public partial class CobrosEnDivisa : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<decimal>(
                name: "diferencia_cambio",
                schema: "tesoreria",
                table: "movimiento",
                type: "numeric(14,2)",
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<string>(
                name: "divisa",
                schema: "tesoreria",
                table: "movimiento",
                type: "character varying(3)",
                maxLength: 3,
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "importe_divisa",
                schema: "tesoreria",
                table: "movimiento",
                type: "numeric(18,2)",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "diferencia_cambio",
                schema: "tesoreria",
                table: "movimiento");

            migrationBuilder.DropColumn(
                name: "divisa",
                schema: "tesoreria",
                table: "movimiento");

            migrationBuilder.DropColumn(
                name: "importe_divisa",
                schema: "tesoreria",
                table: "movimiento");
        }
    }
}
