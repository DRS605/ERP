using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AlxorCore.Compras.Infraestructura.Persistencia.Migraciones
{
    /// <inheritdoc />
    public partial class UnidadEnPedidoCompra : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<decimal>(
                name: "factor_unidad",
                schema: "compras",
                table: "linea_pedido",
                type: "numeric(18,6)",
                nullable: false,
                defaultValue: 1m);

            migrationBuilder.AddColumn<string>(
                name: "unidad",
                schema: "compras",
                table: "linea_pedido",
                type: "character varying(20)",
                maxLength: 20,
                nullable: true);

            // Lo pedido hasta ahora se recibía con la unidad de compra que el artículo tuviera en ese momento: se fija la de
            // hoy en cada línea, para que lo pendiente entre igual que antes. De todas las empresas: la RLS forzada dejaría
            // el UPDATE sin filas. Sin el catálogo (una base solo de compras) no hay de dónde tomarla.
            migrationBuilder.Sql(AlxorCore.Persistencia.RlsSql.ConTodasLasEmpresas(
                ["compras.linea_pedido", "catalogo.producto"],
                """
                IF to_regclass('catalogo.producto') IS NOT NULL THEN
                  UPDATE compras.linea_pedido l
                     SET unidad = left(COALESCE(NULLIF(btrim(p.unidad_compra), ''), p.unidad), 20),
                         factor_unidad = CASE WHEN p.factor_compra > 0 THEN p.factor_compra ELSE 1 END
                    FROM catalogo.producto p
                   WHERE p.id = l.producto_id;
                END IF;
                """));
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "factor_unidad",
                schema: "compras",
                table: "linea_pedido");

            migrationBuilder.DropColumn(
                name: "unidad",
                schema: "compras",
                table: "linea_pedido");
        }
    }
}
