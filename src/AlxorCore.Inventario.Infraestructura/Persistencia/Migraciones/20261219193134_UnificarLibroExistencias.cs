using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AlxorCore.Inventario.Infraestructura.Persistencia.Migraciones
{
    /// <inheritdoc />
    public partial class UnificarLibroExistencias : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // Un solo libro de existencias: el stock «simple» de la ficha del artículo (Catálogo) y su
            // histórico pasan al inventario por almacenes. Ver UnificacionStock para el detalle.
            migrationBuilder.Sql(AlxorCore.Persistencia.RlsSql.ConTodasLasEmpresas(UnificacionStock.Tablas, UnificacionStock.Sentencias));
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // Traslado de datos: el stock simple se conserva intacto como archivo, no hay nada que deshacer.
        }
    }
}
