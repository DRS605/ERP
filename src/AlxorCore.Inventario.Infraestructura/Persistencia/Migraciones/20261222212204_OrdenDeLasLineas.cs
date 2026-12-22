using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AlxorCore.Inventario.Infraestructura.Persistencia.Migraciones
{
    /// <inheritdoc />
    public partial class OrdenDeLasLineas : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "orden",
                schema: "inventario",
                table: "linea_recuento",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<int>(
                name: "orden",
                schema: "inventario",
                table: "linea_clasificacion",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            // Las hojas de recuento que ya existen quedan por ubicación; las clasificaciones, en un orden fijo.
            migrationBuilder.Sql(AlxorCore.Persistencia.RlsSql.ConTodasLasEmpresas(
                ["inventario.linea_recuento", "inventario.linea_clasificacion", "inventario.ubicacion"],
                AlxorCore.Persistencia.OrdenLineasSql.Numerar("inventario.linea_recuento", "recuento_id", "u.codigo, l.producto_id, l.lote", "LEFT JOIN inventario.ubicacion u ON u.id = l.ubicacion_id") + "\n"
                + AlxorCore.Persistencia.OrdenLineasSql.Numerar("inventario.linea_clasificacion", "clasificacion_id")));
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "orden",
                schema: "inventario",
                table: "linea_recuento");

            migrationBuilder.DropColumn(
                name: "orden",
                schema: "inventario",
                table: "linea_clasificacion");
        }
    }
}
