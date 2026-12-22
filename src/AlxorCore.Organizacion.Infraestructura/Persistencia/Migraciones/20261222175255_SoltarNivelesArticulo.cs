using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AlxorCore.Organizacion.Infraestructura.Persistencia.Migraciones
{
    /// <inheritdoc />
    public partial class SoltarNivelesArticulo : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // Al eliminar un artículo se quitan también sus niveles de stock.
            migrationBuilder.Sql(AlxorCore.Persistencia.ComprobacionUsoSql.FuncionSoltarArticulo);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // La función sirve igual sin la tabla de niveles: no hay nada que deshacer.
        }
    }
}
