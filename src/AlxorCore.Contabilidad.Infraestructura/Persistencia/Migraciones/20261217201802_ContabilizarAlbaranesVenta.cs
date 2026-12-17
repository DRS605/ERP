using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AlxorCore.Contabilidad.Infraestructura.Persistencia.Migraciones
{
    /// <inheritdoc />
    public partial class ContabilizarAlbaranesVenta : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<decimal>(
                name: "base_reconocida_pendiente",
                schema: "contabilidad",
                table: "documento_pendiente",
                type: "numeric(14,2)",
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<bool>(
                name: "contabilizar_albaranes",
                schema: "contabilidad",
                table: "config_contabilidad",
                type: "boolean",
                nullable: false,
                defaultValue: false);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "base_reconocida_pendiente",
                schema: "contabilidad",
                table: "documento_pendiente");

            migrationBuilder.DropColumn(
                name: "contabilizar_albaranes",
                schema: "contabilidad",
                table: "config_contabilidad");
        }
    }
}
