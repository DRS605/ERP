using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AlxorCore.Tesoreria.Infraestructura.Persistencia.Migraciones
{
    /// <inheritdoc />
    public partial class OperacionesDeTesoreria : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            System.ArgumentNullException.ThrowIfNull(migrationBuilder);
            migrationBuilder.AddColumn<Guid>(
                name: "contable_id",
                schema: "tesoreria",
                table: "turno_caja",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "numero_vencimiento",
                schema: "tesoreria",
                table: "movimiento",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "operacion_id",
                schema: "tesoreria",
                table: "movimiento",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "operacion_id",
                schema: "tesoreria",
                table: "apunte_caja",
                type: "uuid",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "operacion",
                schema: "tesoreria",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tipo = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    serie = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    ejercicio = table.Column<int>(type: "integer", nullable: false),
                    numero = table.Column<int>(type: "integer", nullable: false),
                    numero_completo = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    fecha = table.Column<DateOnly>(type: "date", nullable: false),
                    cuenta_bancaria_id = table.Column<Guid>(type: "uuid", nullable: true),
                    caja_id = table.Column<Guid>(type: "uuid", nullable: true),
                    turno_caja_id = table.Column<Guid>(type: "uuid", nullable: true),
                    destino_cuenta_bancaria_id = table.Column<Guid>(type: "uuid", nullable: true),
                    destino_caja_id = table.Column<Guid>(type: "uuid", nullable: true),
                    destino_turno_id = table.Column<Guid>(type: "uuid", nullable: true),
                    tercero_id = table.Column<Guid>(type: "uuid", nullable: true),
                    tercero = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    medio = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: true),
                    referencia = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: true),
                    notas = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    importe = table.Column<decimal>(type: "numeric(14,2)", nullable: false),
                    importe_destino = table.Column<decimal>(type: "numeric(14,2)", nullable: false),
                    partidas = table.Column<string>(type: "jsonb", nullable: false),
                    conceptos = table.Column<string>(type: "jsonb", nullable: false),
                    estado = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    origen = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    origen_id = table.Column<Guid>(type: "uuid", nullable: true),
                    contable_id = table.Column<Guid>(type: "uuid", nullable: false),
                    registrado_por_id = table.Column<Guid>(type: "uuid", nullable: true),
                    registrado_por = table.Column<string>(type: "character varying(160)", maxLength: 160, nullable: false),
                    creado_en = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    motivo_anulacion = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    anulada_por = table.Column<string>(type: "character varying(160)", maxLength: 160, nullable: true),
                    anulada_en = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    empresa_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_operacion", x => x.id);
                    table.ForeignKey(
                        name: "fk_operacion_caja",
                        column: x => x.caja_id,
                        principalSchema: "tesoreria",
                        principalTable: "caja",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_operacion_cuenta_bancaria",
                        column: x => x.cuenta_bancaria_id,
                        principalSchema: "tesoreria",
                        principalTable: "cuenta_bancaria",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_operacion_destino_caja",
                        column: x => x.destino_caja_id,
                        principalSchema: "tesoreria",
                        principalTable: "caja",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_operacion_destino_cuenta",
                        column: x => x.destino_cuenta_bancaria_id,
                        principalSchema: "tesoreria",
                        principalTable: "cuenta_bancaria",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_operacion_destino_turno",
                        column: x => x.destino_turno_id,
                        principalSchema: "tesoreria",
                        principalTable: "turno_caja",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_operacion_turno_caja",
                        column: x => x.turno_caja_id,
                        principalSchema: "tesoreria",
                        principalTable: "turno_caja",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "ix_movimiento_operacion",
                schema: "tesoreria",
                table: "movimiento",
                column: "operacion_id",
                filter: "operacion_id IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "ix_operacion_caja",
                schema: "tesoreria",
                table: "operacion",
                column: "caja_id",
                filter: "caja_id IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "ix_operacion_cuenta_bancaria",
                schema: "tesoreria",
                table: "operacion",
                columns: new[] { "cuenta_bancaria_id", "fecha" });

            migrationBuilder.CreateIndex(
                name: "ix_operacion_destino_caja",
                schema: "tesoreria",
                table: "operacion",
                column: "destino_caja_id",
                filter: "destino_caja_id IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "ix_operacion_destino_cuenta",
                schema: "tesoreria",
                table: "operacion",
                column: "destino_cuenta_bancaria_id",
                filter: "destino_cuenta_bancaria_id IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "ix_operacion_destino_turno",
                schema: "tesoreria",
                table: "operacion",
                column: "destino_turno_id",
                filter: "destino_turno_id IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "ix_operacion_fecha",
                schema: "tesoreria",
                table: "operacion",
                columns: new[] { "empresa_id", "fecha" });

            migrationBuilder.CreateIndex(
                name: "ix_operacion_tercero",
                schema: "tesoreria",
                table: "operacion",
                column: "tercero_id",
                filter: "tercero_id IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "ix_operacion_turno_caja",
                schema: "tesoreria",
                table: "operacion",
                column: "turno_caja_id",
                filter: "turno_caja_id IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "ux_operacion_numero",
                schema: "tesoreria",
                table: "operacion",
                columns: new[] { "empresa_id", "tipo", "serie", "ejercicio", "numero" },
                unique: true);

            // El cobro de un adeudo remesado es del vencimiento que se remesó.
            migrationBuilder.Sql(AlxorCore.Persistencia.RlsSql.ConTodasLasEmpresas(
                ["tesoreria.movimiento", "tesoreria.linea_remesa_adeudos", "tesoreria.turno_caja", "tesoreria.cartera_inicial", "facturacion.factura", "gastos.gasto"], """
                  UPDATE tesoreria.movimiento m SET numero_vencimiento = l.numero_vencimiento FROM tesoreria.linea_remesa_adeudos l WHERE l.movimiento_id = m.id;

                  -- Lo cobrado y pagado hasta ahora, cada movimiento en su operación, numerado por fecha. No se sabe por qué cuenta pasó ni se contabilizó.
                  CREATE TEMP TABLE operacion_anterior ON COMMIT DROP AS
                    SELECT m.*, gen_random_uuid() AS nueva, extract(year FROM m.fecha)::int AS anio, t.caja_id AS caja,
                      row_number() OVER (PARTITION BY m.empresa_id, m.sentido, extract(year FROM m.fecha) ORDER BY m.fecha, m.creado_en, m.id)::int AS orden,
                      coalesce(f.numero_completo, CASE WHEN g.id IS NOT NULL THEN coalesce(nullif(g.serie, '') || g.ejercicio || '/' || lpad(g.numero::text, 5, '0'), g.numero_factura_proveedor, g.concepto) END,
                        c.referencia, 'Saldo inicial') AS documento,
                      coalesce(f.cliente_id, g.proveedor_id, c.tercero_id) AS quien_id, coalesce(f.cliente_nombre, g.proveedor_texto, c.tercero_nombre) AS quien,
                      CASE WHEN g.dua IS NOT NULL THEN '4756' END AS cuenta_contable
                    FROM tesoreria.movimiento m
                    LEFT JOIN tesoreria.turno_caja t ON t.id = m.turno_caja_id
                    LEFT JOIN facturacion.factura f ON m.tipo_documento = 'Factura' AND f.id = m.documento_id
                    LEFT JOIN gastos.gasto g ON m.tipo_documento = 'Gasto' AND g.id = m.documento_id
                    LEFT JOIN tesoreria.cartera_inicial c ON m.tipo_documento = 'CarteraInicial' AND c.id = m.documento_id
                    WHERE m.compensacion_id IS NULL;

                  INSERT INTO tesoreria.operacion (id, empresa_id, tipo, serie, ejercicio, numero, numero_completo, fecha, caja_id, turno_caja_id, tercero_id, tercero, medio, importe, importe_destino, partidas, conceptos,
                      estado, origen, contable_id, registrado_por, creado_en)
                    SELECT a.nueva, a.empresa_id, a.sentido, s.serie, a.anio, a.orden, s.serie || a.anio || '/' || lpad(a.orden::text, 6, '0'), a.fecha,
                      CASE WHEN coalesce(nullif(trim(a.metodo), ''), 'Efectivo') ILIKE 'Efectivo' THEN a.caja END, a.turno_caja_id, a.quien_id, left(a.quien, 200), nullif(trim(a.metodo), ''),
                      a.importe + a.diferencia_cambio, 0,
                      jsonb_build_array(jsonb_build_object('tipo', CASE a.tipo_documento WHEN 'Factura' THEN 1 WHEN 'Gasto' THEN 2 ELSE 3 END, 'documentoId', a.documento_id, 'numero', a.documento,
                        'vencimiento', a.numero_vencimiento, 'importe', a.importe, 'divisa', a.divisa, 'importeDivisa', a.importe_divisa, 'diferenciaCambio', a.diferencia_cambio,
                        'terceroId', a.quien_id, 'tercero', a.quien, 'cuenta', a.cuenta_contable)),
                      '[]'::jsonb, 'Registrada', 'Anterior', gen_random_uuid(), 'Sin especificar', a.creado_en
                    FROM operacion_anterior a CROSS JOIN LATERAL (SELECT CASE WHEN a.sentido = 'Pago' THEN 'PG' ELSE 'CB' END AS serie) s;

                  UPDATE tesoreria.movimiento m SET operacion_id = a.nueva FROM operacion_anterior a WHERE a.id = m.id;
                  DROP TABLE operacion_anterior;
                """));

            migrationBuilder.Sql(AlxorCore.Persistencia.RlsSql.Activar("tesoreria", "operacion"));
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            System.ArgumentNullException.ThrowIfNull(migrationBuilder);
            migrationBuilder.DropTable(
                name: "operacion",
                schema: "tesoreria");

            migrationBuilder.DropIndex(
                name: "ix_movimiento_operacion",
                schema: "tesoreria",
                table: "movimiento");

            migrationBuilder.DropColumn(
                name: "contable_id",
                schema: "tesoreria",
                table: "turno_caja");

            migrationBuilder.DropColumn(
                name: "numero_vencimiento",
                schema: "tesoreria",
                table: "movimiento");

            migrationBuilder.DropColumn(
                name: "operacion_id",
                schema: "tesoreria",
                table: "movimiento");

            migrationBuilder.DropColumn(
                name: "operacion_id",
                schema: "tesoreria",
                table: "apunte_caja");
        }
    }
}
