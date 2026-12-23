using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AlxorCore.Terceros.Infraestructura.Persistencia.Migraciones
{
    /// <inheritdoc />
    public partial class FacturacionDelCliente : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "agrupacion_factura",
                schema: "terceros",
                table: "cliente",
                type: "character varying(20)",
                maxLength: 20,
                nullable: false,
                defaultValue: "TodoJunto");

            migrationBuilder.AddColumn<string>(
                name: "periodicidad_factura",
                schema: "terceros",
                table: "cliente",
                type: "character varying(20)",
                maxLength: 20,
                nullable: false,
                defaultValue: "Mensual");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "agrupacion_factura",
                schema: "terceros",
                table: "cliente");

            migrationBuilder.DropColumn(
                name: "periodicidad_factura",
                schema: "terceros",
                table: "cliente");
        }
    }
}
