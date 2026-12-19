using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AlxorCore.Facturacion.Infraestructura.Persistencia.Migraciones
{
    /// <inheritdoc />
    public partial class CargosPedidoVenta : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "linea_cargo_pedido_venta",
                schema: "facturacion",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    concepto = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    valor = table.Column<decimal>(type: "numeric(14,4)", nullable: false),
                    codigo_iva = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    porcentaje = table.Column<bool>(type: "boolean", nullable: false),
                    es_abono = table.Column<bool>(type: "boolean", nullable: false),
                    pedido_venta_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_linea_cargo_pedido_venta", x => x.id);
                    table.ForeignKey(
                        name: "FK_linea_cargo_pedido_venta_pedido_venta_pedido_venta_id",
                        column: x => x.pedido_venta_id,
                        principalSchema: "facturacion",
                        principalTable: "pedido_venta",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_linea_cargo_pedido_venta_pedido_venta_id",
                schema: "facturacion",
                table: "linea_cargo_pedido_venta",
                column: "pedido_venta_id");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "linea_cargo_pedido_venta",
                schema: "facturacion");
        }
    }
}
