using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AlxorCore.Contabilidad.Infraestructura.Persistencia.Migraciones
{
    /// <inheritdoc />
    public partial class RellenoRecargoTodasLasEmpresas : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // Repite la reparación de RecargoYErrorEnPendientes para todas las empresas: aquella se
            // ejecutaba con la RLS forzada y, si el propietario no es superusuario, no veía ninguna fila.
            // Solo toca las ventas pendientes que siguen sin recargo (idempotente).
            migrationBuilder.Sql(AlxorCore.Persistencia.RlsSql.ConTodasLasEmpresas(
                ["contabilidad.documento_pendiente"],
                """
                UPDATE contabilidad.documento_pendiente
                   SET cuota_recargo = total - (base_imponible + cuota_iva - retencion_irpf)
                 WHERE sentido = 'Venta'
                   AND estado = 'Pendiente'
                   AND origen_tipo <> 'AlbaranVenta'
                   AND cuota_recargo = 0
                   AND total - (base_imponible + cuota_iva - retencion_irpf) > 0;
                """));
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // Solo rellena datos: no hay nada que deshacer.
        }
    }
}
