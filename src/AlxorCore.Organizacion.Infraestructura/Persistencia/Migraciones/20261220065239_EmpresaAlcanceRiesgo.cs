using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AlxorCore.Organizacion.Infraestructura.Persistencia.Migraciones
{
    /// <inheritdoc />
    public partial class EmpresaAlcanceRiesgo : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "riesgo_incluye_pedidos_sin_servir",
                schema: "organizacion",
                table: "empresa",
                type: "boolean",
                nullable: false,
                defaultValue: true);

            migrationBuilder.AddColumn<bool>(
                name: "riesgo_incluye_servido_sin_facturar",
                schema: "organizacion",
                table: "empresa",
                type: "boolean",
                nullable: false,
                defaultValue: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "riesgo_incluye_pedidos_sin_servir",
                schema: "organizacion",
                table: "empresa");

            migrationBuilder.DropColumn(
                name: "riesgo_incluye_servido_sin_facturar",
                schema: "organizacion",
                table: "empresa");
        }
    }
}
