using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AlxorCore.Catalogo.Infraestructura.Persistencia.Migraciones
{
    /// <inheritdoc />
    public partial class ComisionArticuloYProcesoPrecio : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<decimal>(
                name: "comision_venta",
                schema: "catalogo",
                table: "producto",
                type: "numeric(5,2)",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "detalle",
                schema: "catalogo",
                table: "historico_precio",
                type: "character varying(200)",
                maxLength: 200,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "proceso",
                schema: "catalogo",
                table: "historico_precio",
                type: "character varying(20)",
                maxLength: 20,
                nullable: false,
                defaultValue: "Manual");

            migrationBuilder.AddColumn<decimal>(
                name: "comision_venta",
                schema: "catalogo",
                table: "familia",
                type: "numeric(5,2)",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "comision_venta",
                schema: "catalogo",
                table: "producto");

            migrationBuilder.DropColumn(
                name: "detalle",
                schema: "catalogo",
                table: "historico_precio");

            migrationBuilder.DropColumn(
                name: "proceso",
                schema: "catalogo",
                table: "historico_precio");

            migrationBuilder.DropColumn(
                name: "comision_venta",
                schema: "catalogo",
                table: "familia");
        }
    }
}
