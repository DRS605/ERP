using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AlxorCore.Organizacion.Infraestructura.Persistencia.Migraciones
{
    /// <inheritdoc />
    public partial class FuncionesTipoTercero : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // Tipos de cliente/proveedor: dónde los guardan por su nombre otros módulos (reglas de contabilización y
            // cargos por defecto) y llevarles el nombre nuevo al renombrar un tipo (ver RepositorioCategoriasTercero).
            migrationBuilder.Sql(AlxorCore.Persistencia.ComprobacionUsoSql.FuncionUsoTipoTercero);
            migrationBuilder.Sql(AlxorCore.Persistencia.ComprobacionUsoSql.FuncionRenombrarTipoTercero);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("DROP FUNCTION IF EXISTS public.alxor_renombrar_tipo_tercero(text, text);");
            migrationBuilder.Sql("DROP FUNCTION IF EXISTS public.alxor_uso_tipo_tercero(text);");
        }
    }
}
