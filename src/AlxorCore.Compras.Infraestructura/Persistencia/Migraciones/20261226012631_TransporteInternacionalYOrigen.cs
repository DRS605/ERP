using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AlxorCore.Compras.Infraestructura.Persistencia.Migraciones
{
    /// <inheritdoc />
    public partial class TransporteInternacionalYOrigen : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "pais_origen",
                schema: "compras",
                table: "linea_albaran",
                type: "character varying(2)",
                maxLength: 2,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "transporte_internacional",
                schema: "compras",
                table: "albaran_compra",
                type: "jsonb",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "pais_origen",
                schema: "compras",
                table: "linea_albaran");

            migrationBuilder.DropColumn(
                name: "transporte_internacional",
                schema: "compras",
                table: "albaran_compra");
        }
    }
}
