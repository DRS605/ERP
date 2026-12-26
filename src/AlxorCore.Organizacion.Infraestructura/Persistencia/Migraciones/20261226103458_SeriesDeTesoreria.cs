using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AlxorCore.Organizacion.Infraestructura.Persistencia.Migraciones
{
    /// <inheritdoc />
    public partial class SeriesDeTesoreria : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            System.ArgumentNullException.ThrowIfNull(migrationBuilder);
            migrationBuilder.Sql(AlxorCore.Persistencia.RlsSql.ConTodasLasEmpresas(["organizacion.empresa", "organizacion.serie_numeracion"], """
                  INSERT INTO organizacion.serie_numeracion (id, empresa_id, tipo_documento, prefijo, nombre, creado_en)
                    SELECT gen_random_uuid(), e.id, n.tipo, n.prefijo, n.nombre, now()
                    FROM organizacion.empresa e CROSS JOIN (VALUES ('Cobro', 'CB', 'Cobros'), ('Pago', 'PG', 'Pagos'), ('MovimientoTesoreria', 'MT', 'Movimientos de tesorería')) AS n (tipo, prefijo, nombre)
                    WHERE NOT EXISTS (SELECT 1 FROM organizacion.serie_numeracion s WHERE s.empresa_id = e.id AND s.tipo_documento = n.tipo);
                """));
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            System.ArgumentNullException.ThrowIfNull(migrationBuilder);
            migrationBuilder.Sql(AlxorCore.Persistencia.RlsSql.ConTodasLasEmpresas(["organizacion.serie_numeracion", "organizacion.asignacion_serie"], """
                  DELETE FROM organizacion.asignacion_serie WHERE tipo_documento IN ('Cobro', 'Pago', 'MovimientoTesoreria');
                  DELETE FROM organizacion.serie_numeracion WHERE tipo_documento IN ('Cobro', 'Pago', 'MovimientoTesoreria');
                """));
        }
    }
}
