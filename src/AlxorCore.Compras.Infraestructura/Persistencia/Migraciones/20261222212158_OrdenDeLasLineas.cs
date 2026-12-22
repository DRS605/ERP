using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AlxorCore.Compras.Infraestructura.Persistencia.Migraciones
{
    /// <inheritdoc />
    public partial class OrdenDeLasLineas : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "orden",
                schema: "compras",
                table: "linea_solicitud",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<int>(
                name: "orden",
                schema: "compras",
                table: "linea_pedido",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<int>(
                name: "orden",
                schema: "compras",
                table: "linea_albaran",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            // El orden en que se escribieron las líneas que ya existen no se guardó: se les da uno fijo. El albarán sigue el de su pedido.
            migrationBuilder.Sql(AlxorCore.Persistencia.RlsSql.ConTodasLasEmpresas(
                ["compras.linea_solicitud", "compras.linea_pedido", "compras.linea_albaran"],
                AlxorCore.Persistencia.OrdenLineasSql.Numerar("compras.linea_solicitud", "solicitud_id") + "\n"
                + AlxorCore.Persistencia.OrdenLineasSql.Numerar("compras.linea_pedido", "pedido_id") + "\n"
                + AlxorCore.Persistencia.OrdenLineasSql.Numerar("compras.linea_albaran", "albaran_id", "p.orden", "LEFT JOIN compras.linea_pedido p ON p.id = l.linea_pedido_id")));
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "orden",
                schema: "compras",
                table: "linea_solicitud");

            migrationBuilder.DropColumn(
                name: "orden",
                schema: "compras",
                table: "linea_pedido");

            migrationBuilder.DropColumn(
                name: "orden",
                schema: "compras",
                table: "linea_albaran");
        }
    }
}
