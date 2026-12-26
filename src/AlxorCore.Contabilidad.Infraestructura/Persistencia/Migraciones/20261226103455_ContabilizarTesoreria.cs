using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AlxorCore.Contabilidad.Infraestructura.Persistencia.Migraciones
{
    /// <inheritdoc />
    public partial class ContabilizarTesoreria : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "apuntes",
                schema: "contabilidad",
                table: "documento_pendiente",
                type: "jsonb",
                nullable: false,
                defaultValueSql: "'[]'::jsonb");

            migrationBuilder.AddColumn<bool>(
                name: "contabilizar_tesoreria",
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
                name: "apuntes",
                schema: "contabilidad",
                table: "documento_pendiente");

            migrationBuilder.DropColumn(
                name: "contabilizar_tesoreria",
                schema: "contabilidad",
                table: "config_contabilidad");
        }
    }
}
