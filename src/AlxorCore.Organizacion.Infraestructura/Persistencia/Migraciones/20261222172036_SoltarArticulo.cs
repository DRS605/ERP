using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AlxorCore.Organizacion.Infraestructura.Persistencia.Migraciones
{
    /// <inheritdoc />
    public partial class SoltarArticulo : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // Las ubicaciones por defecto de un artículo o una familia se quitan al eliminarlo.
            migrationBuilder.Sql(AlxorCore.Persistencia.ComprobacionUsoSql.FuncionSoltarArticulo);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("DROP FUNCTION IF EXISTS public.alxor_soltar_articulo(uuid);");
        }
    }
}
