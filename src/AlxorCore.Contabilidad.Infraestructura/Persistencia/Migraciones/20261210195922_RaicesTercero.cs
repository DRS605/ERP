using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AlxorCore.Contabilidad.Infraestructura.Persistencia.Migraciones
{
    /// <inheritdoc />
    public partial class RaicesTercero : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "raiz_acreedores",
                schema: "contabilidad",
                table: "config_contabilidad",
                type: "character varying(11)",
                maxLength: 11,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "raiz_clientes",
                schema: "contabilidad",
                table: "config_contabilidad",
                type: "character varying(11)",
                maxLength: 11,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "raiz_proveedores",
                schema: "contabilidad",
                table: "config_contabilidad",
                type: "character varying(11)",
                maxLength: 11,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "raiz_trabajadores",
                schema: "contabilidad",
                table: "config_contabilidad",
                type: "character varying(11)",
                maxLength: 11,
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "raiz_acreedores",
                schema: "contabilidad",
                table: "config_contabilidad");

            migrationBuilder.DropColumn(
                name: "raiz_clientes",
                schema: "contabilidad",
                table: "config_contabilidad");

            migrationBuilder.DropColumn(
                name: "raiz_proveedores",
                schema: "contabilidad",
                table: "config_contabilidad");

            migrationBuilder.DropColumn(
                name: "raiz_trabajadores",
                schema: "contabilidad",
                table: "config_contabilidad");
        }
    }
}
