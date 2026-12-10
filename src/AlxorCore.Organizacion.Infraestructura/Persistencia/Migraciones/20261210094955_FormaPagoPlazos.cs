using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AlxorCore.Organizacion.Infraestructura.Persistencia.Migraciones
{
    /// <inheritdoc />
    public partial class FormaPagoPlazos : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "dia_pago_fijo",
                schema: "organizacion",
                table: "forma_pago",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "dias_entre_plazos",
                schema: "organizacion",
                table: "forma_pago",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<int>(
                name: "numero_plazos",
                schema: "organizacion",
                table: "forma_pago",
                type: "integer",
                nullable: false,
                defaultValue: 1);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "dia_pago_fijo",
                schema: "organizacion",
                table: "forma_pago");

            migrationBuilder.DropColumn(
                name: "dias_entre_plazos",
                schema: "organizacion",
                table: "forma_pago");

            migrationBuilder.DropColumn(
                name: "numero_plazos",
                schema: "organizacion",
                table: "forma_pago");
        }
    }
}
