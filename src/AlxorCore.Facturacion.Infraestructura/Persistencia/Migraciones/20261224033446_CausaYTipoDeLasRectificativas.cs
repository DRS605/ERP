using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AlxorCore.Facturacion.Infraestructura.Persistencia.Migraciones
{
    /// <inheritdoc />
    public partial class CausaYTipoDeLasRectificativas : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "causa_rectificacion",
                schema: "facturacion",
                table: "factura",
                type: "character varying(30)",
                maxLength: 30,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "metodo_rectificacion",
                schema: "facturacion",
                table: "factura",
                type: "character varying(20)",
                maxLength: 20,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "rectificadas",
                schema: "facturacion",
                table: "factura",
                type: "jsonb",
                nullable: false,
                defaultValueSql: "'[]'::jsonb");

            migrationBuilder.AddColumn<string>(
                name: "tipo_rectificativa",
                schema: "facturacion",
                table: "factura",
                type: "character varying(2)",
                maxLength: 2,
                nullable: true);

            // Las que ya hay sustituyen a la suya y se declararon todas como R1. De la causa solo se sabe lo que se escribió en el motivo.
            migrationBuilder.Sql(AlxorCore.Persistencia.RlsSql.ConTodasLasEmpresas(["facturacion.factura"], """
                UPDATE facturacion.factura r
                SET tipo_rectificativa = 'R1', metodo_rectificacion = 'Sustitucion',
                    rectificadas = jsonb_build_array(jsonb_build_object(
                        'id', o.id, 'numero', o.numero_completo, 'fecha', o.fecha_emision, 'fechaDevengo', o.fecha_devengo, 'clienteNombre', o.cliente_nombre, 'clienteNif', o.cliente_nif,
                        'importes', jsonb_build_object('base', o.base_imponible, 'iva', o.cuota_iva, 'recargo', o.recargo_total, 'retencion', o.retencion_irpf, 'total', o.total),
                        'enDivisa', CASE WHEN o.divisa <> 'EUR' THEN jsonb_build_object('base', o.base_divisa, 'iva', o.cuota_iva_divisa, 'recargo', o.recargo_divisa, 'retencion', o.retencion_divisa, 'total', o.total_divisa) END))
                FROM facturacion.factura o
                WHERE o.id = r.rectifica_factura_id AND o.empresa_id = r.empresa_id AND r.tipo_factura = 'Rectificativa';
                """));
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "causa_rectificacion",
                schema: "facturacion",
                table: "factura");

            migrationBuilder.DropColumn(
                name: "metodo_rectificacion",
                schema: "facturacion",
                table: "factura");

            migrationBuilder.DropColumn(
                name: "rectificadas",
                schema: "facturacion",
                table: "factura");

            migrationBuilder.DropColumn(
                name: "tipo_rectificativa",
                schema: "facturacion",
                table: "factura");
        }
    }
}
