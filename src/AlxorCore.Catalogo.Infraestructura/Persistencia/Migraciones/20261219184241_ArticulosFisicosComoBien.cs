using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AlxorCore.Catalogo.Infraestructura.Persistencia.Migraciones
{
    /// <inheritdoc />
    public partial class ArticulosFisicosComoBien : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // La interfaz clásica guardaba todo artículo nuevo como «Servicio» (no ofrecía el tipo). Desde
            // B0-7 el tipo decide si la línea lleva recargo de equivalencia, así que se reclasifican como
            // «Bien» los que delatan mercancía física: control de stock, lotes o series, peso, código
            // Intrastat o de barras, o movimientos de existencias. Idempotente.
            migrationBuilder.Sql(AlxorCore.Persistencia.RlsSql.ConTodasLasEmpresas(
                ["catalogo.producto", "catalogo.movimiento_stock"],
                """
                UPDATE catalogo.producto p
                   SET tipo = 'Bien'
                 WHERE p.tipo = 'Servicio'
                   AND (p.controlar_stock
                        OR p.seguimiento <> 'Ninguno'
                        OR p.peso_neto IS NOT NULL
                        OR p.peso_bruto IS NOT NULL
                        OR NULLIF(btrim(p.codigo_intrastat), '') IS NOT NULL
                        OR NULLIF(btrim(p.codigo_barras), '') IS NOT NULL
                        OR EXISTS (SELECT 1 FROM catalogo.movimiento_stock m WHERE m.producto_id = p.id));
                """));
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // Solo reclasifica datos: no hay nada que deshacer.
        }
    }
}
