using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AlxorCore.Facturacion.Infraestructura.Persistencia.Migraciones
{
    /// <inheritdoc />
    public partial class FechaDeDevengo : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateOnly>(
                name: "fecha_devengo",
                schema: "facturacion",
                table: "factura",
                type: "date",
                nullable: false,
                defaultValue: new DateOnly(1, 1, 1));

            // Las que ya existen: el día de la operación. Las entregas a otros países de la Unión, el de la factura o el 15 del mes siguiente (véase DevengoIva).
            migrationBuilder.Sql(AlxorCore.Persistencia.RlsSql.ConTodasLasEmpresas(["facturacion.factura", "facturacion.linea_factura"], """
                UPDATE facturacion.factura f SET fecha_devengo = CASE
                  WHEN f.rectifica_factura_id IS NOT NULL THEN f.fecha_emision
                  WHEN f.mencion_fiscal ILIKE '%art. 25%' OR EXISTS (SELECT 1 FROM facturacion.linea_factura l WHERE l.factura_id = f.id AND l.codigo_iva ILIKE 'INTRA%')
                    THEN LEAST(f.fecha_emision, (date_trunc('month', f.fecha_operacion) + interval '1 month 14 days')::date)
                  ELSE f.fecha_operacion
                END;
                """));
            migrationBuilder.AlterColumn<DateOnly>(name: "fecha_devengo", schema: "facturacion", table: "factura", type: "date", nullable: false,
                oldClrType: typeof(DateOnly), oldType: "date", oldDefaultValue: new DateOnly(1, 1, 1));
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "fecha_devengo",
                schema: "facturacion",
                table: "factura");
        }
    }
}
