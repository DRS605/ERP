using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AlxorCore.Catalogo.Infraestructura.Persistencia.Migraciones
{
    /// <inheritdoc />
    public partial class ClavesDeDeclaracion : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "calificacion",
                schema: "catalogo",
                table: "tipo_iva",
                type: "character varying(2)",
                maxLength: 2,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "clave_regimen",
                schema: "catalogo",
                table: "tipo_iva",
                type: "character varying(2)",
                maxLength: 2,
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "calificacion",
                schema: "catalogo",
                table: "tipo_iva");

            migrationBuilder.DropColumn(
                name: "clave_regimen",
                schema: "catalogo",
                table: "tipo_iva");
        }
    }
}
