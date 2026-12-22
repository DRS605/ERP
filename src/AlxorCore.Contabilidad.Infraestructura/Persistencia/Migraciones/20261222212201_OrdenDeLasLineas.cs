using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AlxorCore.Contabilidad.Infraestructura.Persistencia.Migraciones
{
    /// <inheritdoc />
    public partial class OrdenDeLasLineas : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "orden",
                schema: "contabilidad",
                table: "apunte",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            // El orden de los apuntes que ya existen no se guardó: se les da uno fijo, primero los del debe.
            migrationBuilder.Sql(AlxorCore.Persistencia.RlsSql.ConTodasLasEmpresas(
                ["contabilidad.apunte"],
                AlxorCore.Persistencia.OrdenLineasSql.Numerar("contabilidad.apunte", "asiento_id", "(l.debe = 0)")));
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "orden",
                schema: "contabilidad",
                table: "apunte");
        }
    }
}
