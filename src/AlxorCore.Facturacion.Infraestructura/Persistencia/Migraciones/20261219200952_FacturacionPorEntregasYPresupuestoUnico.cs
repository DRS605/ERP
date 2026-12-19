using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AlxorCore.Facturacion.Infraestructura.Persistencia.Migraciones
{
    /// <inheritdoc />
    public partial class FacturacionPorEntregasYPresupuestoUnico : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "pedido_venta_id",
                schema: "facturacion",
                table: "presupuesto",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "factura_cargos_id",
                schema: "facturacion",
                table: "pedido_venta",
                type: "uuid",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "facturacion_pedido_venta",
                schema: "facturacion",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    orden = table.Column<int>(type: "integer", nullable: false),
                    factura_id = table.Column<Guid>(type: "uuid", nullable: false),
                    linea_pedido_id = table.Column<Guid>(type: "uuid", nullable: false),
                    cantidad = table.Column<decimal>(type: "numeric(14,3)", nullable: false),
                    cantidad_servida_con_factura = table.Column<decimal>(type: "numeric(14,3)", nullable: false),
                    pedido_venta_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_facturacion_pedido_venta", x => x.id);
                    table.ForeignKey(
                        name: "FK_facturacion_pedido_venta_pedido_venta_pedido_venta_id",
                        column: x => x.pedido_venta_id,
                        principalSchema: "facturacion",
                        principalTable: "pedido_venta",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_facturacion_pedido_venta_pedido_venta_id",
                schema: "facturacion",
                table: "facturacion_pedido_venta",
                column: "pedido_venta_id");

            migrationBuilder.CreateIndex(
                name: "ix_facturacion_pedido_venta_factura",
                schema: "facturacion",
                table: "facturacion_pedido_venta",
                column: "factura_id");

            // Datos de antes: libera lo facturado con facturas ya anuladas, anota lo que facturó cada factura
            // de pedido vigente y acepta los presupuestos que ya se habían convertido en pedido.
            migrationBuilder.Sql(AlxorCore.Persistencia.RlsSql.ConTodasLasEmpresas(RellenoFacturacionPedidos.Tablas, RellenoFacturacionPedidos.Sentencias));
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "facturacion_pedido_venta",
                schema: "facturacion");

            migrationBuilder.DropColumn(
                name: "pedido_venta_id",
                schema: "facturacion",
                table: "presupuesto");

            migrationBuilder.DropColumn(
                name: "factura_cargos_id",
                schema: "facturacion",
                table: "pedido_venta");
        }
    }
}
