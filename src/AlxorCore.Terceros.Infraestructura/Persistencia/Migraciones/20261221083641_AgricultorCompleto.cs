using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AlxorCore.Terceros.Infraestructura.Persistencia.Migraciones
{
    /// <inheritdoc />
    public partial class AgricultorCompleto : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateOnly>(
                name: "autofacturacion_desde",
                schema: "terceros",
                table: "agricultor",
                type: "date",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "clave_retencion",
                schema: "terceros",
                table: "agricultor",
                type: "character varying(3)",
                maxLength: 3,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "codigo_impuesto",
                schema: "terceros",
                table: "agricultor",
                type: "character varying(15)",
                maxLength: 15,
                nullable: false,
                defaultValue: "REAGP12");

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "fecha_baja",
                schema: "terceros",
                table: "agricultor",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<DateOnly>(
                name: "fecha_baja_socio",
                schema: "terceros",
                table: "agricultor",
                type: "date",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "observaciones",
                schema: "terceros",
                table: "agricultor",
                type: "character varying(2000)",
                maxLength: 2000,
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "proveedor_id",
                schema: "terceros",
                table: "agricultor",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "regimen",
                schema: "terceros",
                table: "agricultor",
                type: "character varying(10)",
                maxLength: 10,
                nullable: false,
                defaultValue: "Reagp");

            migrationBuilder.CreateIndex(
                name: "ux_agricultor_proveedor",
                schema: "terceros",
                table: "agricultor",
                column: "proveedor_id",
                unique: true,
                filter: "proveedor_id IS NOT NULL");

            // Los agricultores que ya había quedan en el REAGP con la compensación agrícola, salvo los que no pueden
            // estar en él: sociedades, cooperativas y SAT (por la letra del NIF) y los de fuera de la península y
            // Baleares, que pasan al régimen general con el IVA de la fruta. Con retención, su clave es la agrícola
            // (H02). Los dados de baja toman como fecha de baja la de su última modificación.
            migrationBuilder.Sql("""
                UPDATE terceros.agricultor a
                SET regimen = 'General', codigo_impuesto = 'IVA4'
                FROM (SELECT id,
                             upper(btrim(coalesce(nif_fiscal, ''))) AS nif,
                             upper(btrim(coalesce(direccion_pais, ''))) AS pais,
                             btrim(coalesce(direccion_cp, '')) AS cp
                      FROM terceros.agricultor) d
                WHERE d.id = a.id
                  AND (left(CASE WHEN length(d.nif) > 9 AND d.nif LIKE 'ES%' THEN substr(d.nif, 3) ELSE d.nif END, 1) IN ('A', 'B', 'C', 'D', 'F', 'V')
                       OR d.pais NOT IN ('', 'ES')
                       OR left(d.cp, 2) IN ('35', '38', '51', '52'));

                UPDATE terceros.agricultor SET clave_retencion = 'H02' WHERE irpf_defecto > 0 AND clave_retencion IS NULL;

                UPDATE terceros.agricultor SET fecha_baja = actualizado_en WHERE NOT activo AND fecha_baja IS NULL;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "ux_agricultor_proveedor",
                schema: "terceros",
                table: "agricultor");

            migrationBuilder.DropColumn(
                name: "autofacturacion_desde",
                schema: "terceros",
                table: "agricultor");

            migrationBuilder.DropColumn(
                name: "clave_retencion",
                schema: "terceros",
                table: "agricultor");

            migrationBuilder.DropColumn(
                name: "codigo_impuesto",
                schema: "terceros",
                table: "agricultor");

            migrationBuilder.DropColumn(
                name: "fecha_baja",
                schema: "terceros",
                table: "agricultor");

            migrationBuilder.DropColumn(
                name: "fecha_baja_socio",
                schema: "terceros",
                table: "agricultor");

            migrationBuilder.DropColumn(
                name: "observaciones",
                schema: "terceros",
                table: "agricultor");

            migrationBuilder.DropColumn(
                name: "proveedor_id",
                schema: "terceros",
                table: "agricultor");

            migrationBuilder.DropColumn(
                name: "regimen",
                schema: "terceros",
                table: "agricultor");
        }
    }
}
