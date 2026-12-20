using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AlxorCore.Organizacion.Infraestructura.Persistencia.Migraciones
{
    /// <inheritdoc />
    public partial class FuncionEnUso : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // Bajas de maestros: saber si un cliente o proveedor se ha usado en alguna empresa del grupo y, al
            // eliminar uno sin uso, soltar su subcuenta sin apuntes (ver ComprobadorUso en la API).
            migrationBuilder.Sql(AlxorCore.Persistencia.ComprobacionUsoSql.FuncionEnUso);
            migrationBuilder.Sql(AlxorCore.Persistencia.ComprobacionUsoSql.FuncionSoltarTercero);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("DROP FUNCTION IF EXISTS public.alxor_soltar_tercero(uuid);");
            migrationBuilder.Sql("DROP FUNCTION IF EXISTS public.alxor_en_uso(text[], uuid);");
        }
    }
}
