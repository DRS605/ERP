using System;
using AlxorCore.Persistencia;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AlxorCore.Facturacion.Infraestructura.Persistencia.Migraciones
{
    /// <inheritdoc />
    public partial class RegistrosDeFacturacion : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "es_servicio",
                schema: "facturacion",
                table: "linea_factura",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<string>(
                name: "modalidad_registro",
                schema: "facturacion",
                table: "factura",
                type: "character varying(20)",
                maxLength: 20,
                nullable: true);

            migrationBuilder.CreateTable(
                name: "registro_facturacion",
                schema: "facturacion",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    orden = table.Column<long>(type: "bigint", nullable: false),
                    clase = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    factura_id = table.Column<Guid>(type: "uuid", nullable: false),
                    nif_emisor = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    numero_factura = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: false),
                    fecha_factura = table.Column<DateOnly>(type: "date", nullable: false),
                    tipo_factura = table.Column<string>(type: "character varying(2)", maxLength: 2, nullable: true),
                    cuota_total = table.Column<decimal>(type: "numeric(14,2)", nullable: true),
                    importe_total = table.Column<decimal>(type: "numeric(14,2)", nullable: true),
                    nif_anterior = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: true),
                    numero_anterior = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: true),
                    fecha_anterior = table.Column<DateOnly>(type: "date", nullable: true),
                    huella_anterior = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: true),
                    generado_en = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    huso = table.Column<int>(type: "integer", nullable: false),
                    huella = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false),
                    modalidad = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    xml = table.Column<string>(type: "text", nullable: true),
                    empresa_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_registro_facturacion", x => x.id);
                });

            migrationBuilder.CreateIndex(
                name: "ix_registro_facturacion_empresa_factura",
                schema: "facturacion",
                table: "registro_facturacion",
                columns: new[] { "empresa_id", "factura_id" });

            migrationBuilder.CreateIndex(
                name: "ux_registro_facturacion_empresa_orden",
                schema: "facturacion",
                table: "registro_facturacion",
                columns: new[] { "empresa_id", "orden" },
                unique: true);

            migrationBuilder.Sql(RlsSql.ConTodasLasEmpresas(["facturacion.factura", "facturacion.linea_factura", "catalogo.producto", "organizacion.empresa"], Anteriores));
            migrationBuilder.Sql(RlsSql.Activar("facturacion", "registro_facturacion"));
        }

        /// <summary>
        /// Los registros que ya tenían las facturas pasan a la cadena, en el orden en que se generaron, y se marcan como servicio las líneas de un artículo que lo es.
        /// </summary>
        private const string Anteriores = """
              IF to_regclass('organizacion.empresa') IS NOT NULL THEN
                WITH registro AS (
                  SELECT 'Alta' AS clase, f.id AS factura_id, f.empresa_id, f.numero_completo, f.fecha_emision,
                         COALESCE(f.tipo_rectificativa, CASE WHEN f.es_canje THEN 'F3' WHEN f.tipo_factura = 'Simplificada' THEN 'F2' WHEN f.tipo_factura = 'Rectificativa' THEN 'R1' ELSE 'F1' END) AS tipo,
                         COALESCE(f.cuota_registrada, f.cuota_iva) AS cuota, COALESCE(f.importe_registrado, f.total) AS importe,
                         f.huella, f.huella_anterior, f.fecha_hora_gen_registro AS generado_en, f.huso_gen_registro AS huso, 1 AS paso
                  FROM facturacion.factura f WHERE f.huella IS NOT NULL
                  UNION ALL
                  SELECT 'Anulacion', f.id, f.empresa_id, f.numero_completo, f.fecha_emision, NULL, NULL, NULL,
                         f.huella_anulacion, f.huella_anterior_anulacion, f.fecha_hora_anulacion, f.huso_anulacion, 2
                  FROM facturacion.factura f WHERE f.huella_anulacion IS NOT NULL
                )
                INSERT INTO facturacion.registro_facturacion (id, empresa_id, orden, clase, factura_id, nif_emisor, numero_factura, fecha_factura, tipo_factura, cuota_total, importe_total,
                                                              nif_anterior, numero_anterior, fecha_anterior, huella_anterior, generado_en, huso, huella, modalidad)
                SELECT gen_random_uuid(), r.empresa_id, row_number() OVER (PARTITION BY r.empresa_id ORDER BY r.generado_en NULLS FIRST, r.paso, r.numero_completo), r.clase, r.factura_id,
                       e.nif, r.numero_completo, r.fecha_emision, r.tipo, r.cuota, r.importe,
                       CASE WHEN a.numero_completo IS NOT NULL THEN e.nif END, a.numero_completo, a.fecha_emision, r.huella_anterior, COALESCE(r.generado_en, 'epoch'), r.huso, r.huella,
                       COALESCE(e.modalidad_facturacion, 'NoVerifactu')
                FROM registro r
                JOIN organizacion.empresa e ON e.id = r.empresa_id
                LEFT JOIN LATERAL (SELECT x.numero_completo, x.fecha_emision FROM registro x WHERE x.empresa_id = r.empresa_id AND x.huella = r.huella_anterior LIMIT 1) a ON true;
              END IF;

              IF to_regclass('catalogo.producto') IS NOT NULL THEN
                UPDATE facturacion.linea_factura l SET es_servicio = true FROM catalogo.producto p WHERE p.id = l.producto_id AND p.tipo = 'Servicio';
              END IF;
            """;

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(RlsSql.Desactivar("facturacion", "registro_facturacion"));

            migrationBuilder.DropTable(
                name: "registro_facturacion",
                schema: "facturacion");

            migrationBuilder.DropColumn(
                name: "es_servicio",
                schema: "facturacion",
                table: "linea_factura");

            migrationBuilder.DropColumn(
                name: "modalidad_registro",
                schema: "facturacion",
                table: "factura");
        }
    }
}
