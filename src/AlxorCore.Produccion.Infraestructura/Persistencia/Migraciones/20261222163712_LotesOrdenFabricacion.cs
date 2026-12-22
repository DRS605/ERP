using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AlxorCore.Produccion.Infraestructura.Persistencia.Migraciones
{
    /// <inheritdoc />
    public partial class LotesOrdenFabricacion : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "lotes",
                schema: "produccion",
                table: "orden_fabricacion",
                type: "jsonb",
                nullable: false,
                defaultValueSql: "'[]'::jsonb");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "lotes",
                schema: "produccion",
                table: "orden_fabricacion");
        }
    }
}
