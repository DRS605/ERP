using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AlxorCore.Compras.Infraestructura.Persistencia.Migraciones
{
    /// <summary>Los pedidos de compra se numeran por serie, no por proveedor. El proveedor sigue en el índice porque los de antes repiten número.</summary>
    public partial class NumerosPorSerieEnCompras : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            System.ArgumentNullException.ThrowIfNull(migrationBuilder);

            migrationBuilder.DropIndex(
                name: "ux_pedido_serie_proveedor",
                schema: "compras",
                table: "pedido_compra");

            migrationBuilder.CreateIndex(
                name: "ux_pedido_serie_proveedor",
                schema: "compras",
                table: "pedido_compra",
                columns: new[] { "empresa_id", "serie", "ejercicio", "proveedor_id", "numero" },
                unique: true,
                filter: "proveedor_id IS NOT NULL")
                .Annotation("Npgsql:NullsDistinct", false);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            System.ArgumentNullException.ThrowIfNull(migrationBuilder);

            migrationBuilder.DropIndex(
                name: "ux_pedido_serie_proveedor",
                schema: "compras",
                table: "pedido_compra");

            migrationBuilder.CreateIndex(
                name: "ux_pedido_serie_proveedor",
                schema: "compras",
                table: "pedido_compra",
                columns: new[] { "empresa_id", "ejercicio", "proveedor_id", "numero" },
                unique: true);
        }
    }
}
