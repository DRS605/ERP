using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AlxorCore.Facturacion.Infraestructura.Persistencia.Migraciones
{
    /// <inheritdoc />
    public partial class OrdenDeLasLineas : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "orden",
                schema: "facturacion",
                table: "linea_recurrente",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<int>(
                name: "orden",
                schema: "facturacion",
                table: "linea_presupuesto",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<int>(
                name: "orden",
                schema: "facturacion",
                table: "linea_pedido_venta",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<int>(
                name: "orden",
                schema: "facturacion",
                table: "linea_factura",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<int>(
                name: "orden",
                schema: "facturacion",
                table: "linea_cargo_pedido_venta",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            // El orden en que se escribieron las líneas que ya existen no se guardó: se les da uno fijo. El albarán sigue el de su pedido.
            migrationBuilder.Sql(AlxorCore.Persistencia.RlsSql.ConTodasLasEmpresas(
                ["facturacion.linea_factura", "facturacion.linea_presupuesto", "facturacion.linea_recurrente"],
                AlxorCore.Persistencia.OrdenLineasSql.Numerar("facturacion.linea_factura", "factura_id") + "\n"
                + AlxorCore.Persistencia.OrdenLineasSql.Numerar("facturacion.linea_presupuesto", "presupuesto_id") + "\n"
                + AlxorCore.Persistencia.OrdenLineasSql.Numerar("facturacion.linea_recurrente", "factura_recurrente_id") + "\n"
                + AlxorCore.Persistencia.OrdenLineasSql.Numerar("facturacion.linea_pedido_venta", "pedido_venta_id") + "\n"
                + AlxorCore.Persistencia.OrdenLineasSql.Numerar("facturacion.linea_cargo_pedido_venta", "pedido_venta_id") + "\n"
                + AlxorCore.Persistencia.OrdenLineasSql.Numerar("facturacion.linea_albaran_venta", "albaran_venta_id", "p.orden", "LEFT JOIN facturacion.linea_pedido_venta p ON p.id = l.linea_pedido_id")));
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "orden",
                schema: "facturacion",
                table: "linea_recurrente");

            migrationBuilder.DropColumn(
                name: "orden",
                schema: "facturacion",
                table: "linea_presupuesto");

            migrationBuilder.DropColumn(
                name: "orden",
                schema: "facturacion",
                table: "linea_pedido_venta");

            migrationBuilder.DropColumn(
                name: "orden",
                schema: "facturacion",
                table: "linea_factura");

            migrationBuilder.DropColumn(
                name: "orden",
                schema: "facturacion",
                table: "linea_cargo_pedido_venta");
        }
    }
}
