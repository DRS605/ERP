using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AlxorCore.Facturacion.Infraestructura.Persistencia.Migraciones
{
    /// <inheritdoc />
    public partial class LineaFacturaCantidadEntregada : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<decimal>(
                name: "cantidad_entregada",
                schema: "facturacion",
                table: "linea_factura",
                type: "numeric(14,3)",
                nullable: false,
                defaultValue: 0m);

            // Facturas ya emitidas desde un pedido servido con albarán: lo servido salió entonces del
            // almacén, así que se marca como entregado en su línea (misma factura, artículo, cantidad y
            // descripción que la línea del pedido) para que una anulación no lo devuelva al stock.
            migrationBuilder.Sql(AlxorCore.Persistencia.RlsSql.ConTodasLasEmpresas(
                ["facturacion.linea_factura", "facturacion.pedido_venta", "facturacion.linea_pedido_venta"],
                """
                UPDATE facturacion.linea_factura lf
                   SET cantidad_entregada = LEAST(lp.cantidad_servida, lf.cantidad)
                  FROM facturacion.pedido_venta p
                  JOIN facturacion.linea_pedido_venta lp ON lp.pedido_venta_id = p.id
                 WHERE p.factura_id = lf.factura_id
                   AND lp.producto_id = lf.producto_id
                   AND lp.cantidad = lf.cantidad
                   AND lp.descripcion = lf.descripcion
                   AND lp.cantidad_servida > 0
                   AND lf.cantidad > 0;
                """));
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "cantidad_entregada",
                schema: "facturacion",
                table: "linea_factura");
        }
    }
}
