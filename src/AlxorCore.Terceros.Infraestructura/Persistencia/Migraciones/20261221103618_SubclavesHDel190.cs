using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AlxorCore.Terceros.Infraestructura.Persistencia.Migraciones
{
    /// <inheritdoc />
    public partial class SubclavesHDel190 : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // Las subclaves H pasan a las del diseño de registro del 190 de la AEAT: 01 agrícola o ganadera,
            // 02 porcino y avicultura, 03 forestal, 04 módulos. Se renumera lo guardado con la numeración
            // anterior (01 módulos, 02 agrícola, 03 porcino, 04 forestal) en una sola sentencia por tabla, para
            // que una clave no se renumere dos veces. De todas las empresas: la RLS forzada dejaría el UPDATE sin filas.
            migrationBuilder.Sql(AlxorCore.Persistencia.RlsSql.ConTodasLasEmpresas(
                ["terceros.proveedor", "terceros.agricultor"],
                """
                UPDATE terceros.proveedor SET clave_retencion = CASE clave_retencion WHEN 'H01' THEN 'H04' WHEN 'H02' THEN 'H01' WHEN 'H03' THEN 'H02' WHEN 'H04' THEN 'H03' END
                 WHERE clave_retencion IN ('H01', 'H02', 'H03', 'H04');
                UPDATE terceros.agricultor SET clave_retencion = CASE clave_retencion WHEN 'H01' THEN 'H04' WHEN 'H02' THEN 'H01' WHEN 'H03' THEN 'H02' WHEN 'H04' THEN 'H03' END
                 WHERE clave_retencion IN ('H01', 'H02', 'H03', 'H04');
                """));
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // Vuelta a la numeración anterior (H01 módulos, H02 agrícola, H03 porcino, H04 forestal).
            migrationBuilder.Sql(AlxorCore.Persistencia.RlsSql.ConTodasLasEmpresas(
                ["terceros.proveedor", "terceros.agricultor"],
                """
                UPDATE terceros.proveedor SET clave_retencion = CASE clave_retencion WHEN 'H01' THEN 'H02' WHEN 'H02' THEN 'H03' WHEN 'H03' THEN 'H04' WHEN 'H04' THEN 'H01' END
                 WHERE clave_retencion IN ('H01', 'H02', 'H03', 'H04');
                UPDATE terceros.agricultor SET clave_retencion = CASE clave_retencion WHEN 'H01' THEN 'H02' WHEN 'H02' THEN 'H03' WHEN 'H03' THEN 'H04' WHEN 'H04' THEN 'H01' END
                 WHERE clave_retencion IN ('H01', 'H02', 'H03', 'H04');
                """));
        }
    }
}
