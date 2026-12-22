using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AlxorCore.Organizacion.Infraestructura.Persistencia.Migraciones
{
    /// <inheritdoc />
    public partial class FuncionesFamilia : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // Las familias de artículos se guardan por su nombre en las reglas de contabilización y en los documentos
            // pendientes de cada empresa: para renombrarlas y para saber si se usan. Y qué artículos tienen existencias.
            migrationBuilder.Sql(AlxorCore.Persistencia.ComprobacionUsoSql.FuncionReglasDeFamilia);
            migrationBuilder.Sql(AlxorCore.Persistencia.ComprobacionUsoSql.FuncionRenombrarFamilia);
            migrationBuilder.Sql(AlxorCore.Persistencia.ComprobacionUsoSql.FuncionArticulosConExistencias);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("DROP FUNCTION IF EXISTS public.alxor_reglas_de_familia(text);");
            migrationBuilder.Sql("DROP FUNCTION IF EXISTS public.alxor_renombrar_familia(text, text, boolean);");
            migrationBuilder.Sql("DROP FUNCTION IF EXISTS public.alxor_articulos_con_existencias(uuid[]);");
        }
    }
}
