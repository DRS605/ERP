using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AlxorCore.Contabilidad.Infraestructura.Persistencia.Migraciones
{
    /// <inheritdoc />
    public partial class RecargoYErrorEnPendientes : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<decimal>(
                name: "cuota_recargo",
                schema: "contabilidad",
                table: "documento_pendiente",
                type: "numeric(14,2)",
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<string>(
                name: "ultimo_error",
                schema: "contabilidad",
                table: "documento_pendiente",
                type: "character varying(500)",
                maxLength: 500,
                nullable: true);

            // Reparación: las ventas con recargo de equivalencia que ya estaban en la cola nunca se
            // podían contabilizar (el asiento descuadraba por el importe del recargo). Su recargo se
            // recupera exacto: Total = Base + IVA + Recargo - Retención.
            migrationBuilder.Sql(@"
UPDATE contabilidad.documento_pendiente
   SET cuota_recargo = total - (base_imponible + cuota_iva - retencion_irpf)
 WHERE sentido = 'Venta'
   AND estado = 'Pendiente'
   AND origen_tipo <> 'AlbaranVenta'
   AND total - (base_imponible + cuota_iva - retencion_irpf) > 0;");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "cuota_recargo",
                schema: "contabilidad",
                table: "documento_pendiente");

            migrationBuilder.DropColumn(
                name: "ultimo_error",
                schema: "contabilidad",
                table: "documento_pendiente");
        }
    }
}
