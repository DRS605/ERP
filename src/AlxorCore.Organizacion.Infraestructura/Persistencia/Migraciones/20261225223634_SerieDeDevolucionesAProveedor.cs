using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AlxorCore.Organizacion.Infraestructura.Persistencia.Migraciones
{
    /// <summary>Las devoluciones a proveedor se numeran con su propia serie.</summary>
    public partial class SerieDeDevolucionesAProveedor : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            System.ArgumentNullException.ThrowIfNull(migrationBuilder);
            migrationBuilder.Sql(AlxorCore.Persistencia.RlsSql.ConTodasLasEmpresas(["organizacion.empresa", "organizacion.serie_numeracion"], """
                  INSERT INTO organizacion.serie_numeracion (id, empresa_id, tipo_documento, prefijo, nombre, creado_en)
                    SELECT gen_random_uuid(), e.id, 'DevolucionCompra', 'DP', 'Devoluciones a proveedor', now() FROM organizacion.empresa e
                    WHERE NOT EXISTS (SELECT 1 FROM organizacion.serie_numeracion s WHERE s.empresa_id = e.id AND s.tipo_documento = 'DevolucionCompra');
                """));
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            System.ArgumentNullException.ThrowIfNull(migrationBuilder);
            migrationBuilder.Sql(AlxorCore.Persistencia.RlsSql.ConTodasLasEmpresas(["organizacion.serie_numeracion", "organizacion.asignacion_serie", "organizacion.bloqueo_documento"], """
                  DELETE FROM organizacion.asignacion_serie WHERE tipo_documento = 'DevolucionCompra';
                  DELETE FROM organizacion.serie_numeracion WHERE tipo_documento = 'DevolucionCompra';
                  DELETE FROM organizacion.bloqueo_documento WHERE tipo = 'DevolucionCompra';
                """));
        }
    }
}
