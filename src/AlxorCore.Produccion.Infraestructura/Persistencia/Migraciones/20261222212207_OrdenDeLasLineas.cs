using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AlxorCore.Produccion.Infraestructura.Persistencia.Migraciones
{
    /// <inheritdoc />
    public partial class OrdenDeLasLineas : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "orden",
                schema: "produccion",
                table: "componente_plan",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            // El orden de los componentes que ya existen no se guardó: quedan por nombre.
            migrationBuilder.Sql(AlxorCore.Persistencia.RlsSql.ConTodasLasEmpresas(
                ["produccion.componente_plan"],
                AlxorCore.Persistencia.OrdenLineasSql.Numerar("produccion.componente_plan", "orden_id", "l.nombre")));
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "orden",
                schema: "produccion",
                table: "componente_plan");
        }
    }
}
