using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AlxorCore.Produccion.Infraestructura.Persistencia.Migraciones
{
    /// <inheritdoc />
    public partial class CosteDeLoFabricado : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<decimal>(
                name: "coste_componentes",
                schema: "produccion",
                table: "orden_fabricacion",
                type: "numeric(14,2)",
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "otros_costes",
                schema: "produccion",
                table: "orden_fabricacion",
                type: "numeric(14,2)",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "coste_componentes",
                schema: "produccion",
                table: "orden_fabricacion");

            migrationBuilder.DropColumn(
                name: "otros_costes",
                schema: "produccion",
                table: "orden_fabricacion");
        }
    }
}
