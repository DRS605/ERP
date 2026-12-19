using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AlxorCore.Compras.Infraestructura.Persistencia.Migraciones
{
    /// <inheritdoc />
    public partial class FacturacionPorRecepciones : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "facturacion_pedido_compra",
                schema: "compras",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    orden = table.Column<int>(type: "integer", nullable: false),
                    gasto_id = table.Column<Guid>(type: "uuid", nullable: false),
                    linea_pedido_id = table.Column<Guid>(type: "uuid", nullable: false),
                    cantidad = table.Column<decimal>(type: "numeric(14,3)", nullable: false),
                    pedido_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_facturacion_pedido_compra", x => x.id);
                    table.ForeignKey(
                        name: "FK_facturacion_pedido_compra_pedido_compra_pedido_id",
                        column: x => x.pedido_id,
                        principalSchema: "compras",
                        principalTable: "pedido_compra",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_facturacion_pedido_compra_pedido_id",
                schema: "compras",
                table: "facturacion_pedido_compra",
                column: "pedido_id");

            migrationBuilder.CreateIndex(
                name: "ix_facturacion_pedido_compra_gasto",
                schema: "compras",
                table: "facturacion_pedido_compra",
                column: "gasto_id");

            // Sin relleno: los pedidos facturados antes no guardaban qué gasto los facturó, así que no hay
            // con qué enlazarlos. Siguen «Facturado» como estaban; lo nuevo ya se anota al facturar.
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "facturacion_pedido_compra",
                schema: "compras");
        }
    }
}
