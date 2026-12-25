using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AlxorCore.Compras.Infraestructura.Persistencia.Migraciones
{
    /// <inheritdoc />
    public partial class AlbaranDeCompraCompleto : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "ix_albaran_empresa_pedido",
                schema: "compras",
                table: "albaran_compra");

            migrationBuilder.AddColumn<Guid>(
                name: "contable_id",
                schema: "compras",
                table: "albaran_compra",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "cantidad_sin_factura",
                schema: "compras",
                table: "linea_pedido",
                type: "numeric(14,3)",
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AlterColumn<Guid>(
                name: "linea_pedido_id",
                schema: "compras",
                table: "linea_albaran",
                type: "uuid",
                nullable: true,
                oldClrType: typeof(Guid),
                oldType: "uuid");

            migrationBuilder.AddColumn<decimal>(
                name: "cantidad_facturada",
                schema: "compras",
                table: "linea_albaran",
                type: "numeric(14,3)",
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<string>(
                name: "codigo_iva",
                schema: "compras",
                table: "linea_albaran",
                type: "character varying(20)",
                maxLength: 20,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "conceptos",
                schema: "compras",
                table: "linea_albaran",
                type: "jsonb",
                nullable: false,
                defaultValueSql: "'[]'::jsonb");

            migrationBuilder.AddColumn<decimal>(
                name: "descuento",
                schema: "compras",
                table: "linea_albaran",
                type: "numeric(5,2)",
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<decimal>(
                name: "descuento2",
                schema: "compras",
                table: "linea_albaran",
                type: "numeric(5,2)",
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<decimal>(
                name: "factor_unidad",
                schema: "compras",
                table: "linea_albaran",
                type: "numeric(18,6)",
                nullable: false,
                defaultValue: 1m);

            migrationBuilder.AddColumn<decimal>(
                name: "kilos_por_unidad",
                schema: "compras",
                table: "linea_albaran",
                type: "numeric(18,6)",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "pedido_id",
                schema: "compras",
                table: "linea_albaran",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "precio_unitario",
                schema: "compras",
                table: "linea_albaran",
                type: "numeric(18,6)",
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<string>(
                name: "referencia_proveedor",
                schema: "compras",
                table: "linea_albaran",
                type: "character varying(60)",
                maxLength: 60,
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "sin_valorar",
                schema: "compras",
                table: "linea_albaran",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<string>(
                name: "unidad",
                schema: "compras",
                table: "linea_albaran",
                type: "character varying(20)",
                maxLength: 20,
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "unidades_por_bulto",
                schema: "compras",
                table: "linea_albaran",
                type: "numeric(18,6)",
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "unidades_por_pale",
                schema: "compras",
                table: "linea_albaran",
                type: "numeric(18,6)",
                nullable: true);

            migrationBuilder.AlterColumn<string>(
                name: "transportista_nombre",
                schema: "compras",
                table: "albaran_compra",
                type: "character varying(200)",
                maxLength: 200,
                nullable: true,
                oldClrType: typeof(string),
                oldType: "character varying(120)",
                oldMaxLength: 120,
                oldNullable: true);

            migrationBuilder.AlterColumn<string>(
                name: "almacen_nombre",
                schema: "compras",
                table: "albaran_compra",
                type: "character varying(200)",
                maxLength: 200,
                nullable: true,
                oldClrType: typeof(string),
                oldType: "character varying(120)",
                oldMaxLength: 120,
                oldNullable: true);

            migrationBuilder.AddColumn<int>(
                name: "bultos",
                schema: "compras",
                table: "albaran_compra",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "cambio",
                schema: "compras",
                table: "albaran_compra",
                type: "numeric(24,14)",
                nullable: false,
                defaultValue: 1m);

            migrationBuilder.AddColumn<bool>(
                name: "cambio_pactado",
                schema: "compras",
                table: "albaran_compra",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "cerrado_en",
                schema: "compras",
                table: "albaran_compra",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "divisa",
                schema: "compras",
                table: "albaran_compra",
                type: "character varying(3)",
                maxLength: 3,
                nullable: false,
                defaultValue: "EUR");

            migrationBuilder.AddColumn<int>(
                name: "ejercicio",
                schema: "compras",
                table: "albaran_compra",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<string>(
                name: "estado",
                schema: "compras",
                table: "albaran_compra",
                type: "character varying(20)",
                maxLength: 20,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<Guid>(
                name: "forma_pago_id",
                schema: "compras",
                table: "albaran_compra",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "forma_pago_nombre",
                schema: "compras",
                table: "albaran_compra",
                type: "character varying(200)",
                maxLength: 200,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "motivo_cierre",
                schema: "compras",
                table: "albaran_compra",
                type: "character varying(300)",
                maxLength: 300,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "notas_internas",
                schema: "compras",
                table: "albaran_compra",
                type: "character varying(1000)",
                maxLength: 1000,
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "peso_kg",
                schema: "compras",
                table: "albaran_compra",
                type: "numeric(14,3)",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "proveedor_domicilio",
                schema: "compras",
                table: "albaran_compra",
                type: "character varying(400)",
                maxLength: 400,
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "proveedor_id",
                schema: "compras",
                table: "albaran_compra",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "proveedor_nif",
                schema: "compras",
                table: "albaran_compra",
                type: "character varying(20)",
                maxLength: 20,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "proveedor_texto",
                schema: "compras",
                table: "albaran_compra",
                type: "character varying(200)",
                maxLength: 200,
                nullable: false,
                defaultValue: "");

            migrationBuilder.CreateTable(
                name: "concepto_albaran_compra",
                schema: "compras",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    orden = table.Column<int>(type: "integer", nullable: false),
                    concepto = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    valor = table.Column<decimal>(type: "numeric(14,4)", nullable: false),
                    codigo_iva = table.Column<string>(type: "character varying(15)", maxLength: 15, nullable: false),
                    calculo = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    es_abono = table.Column<bool>(type: "boolean", nullable: false),
                    destino = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    reparto = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    @base = table.Column<string>(name: "base", type: "character varying(20)", maxLength: 20, nullable: false),
                    por_defecto = table.Column<bool>(type: "boolean", nullable: false),
                    cuenta_contable = table.Column<string>(type: "character varying(12)", maxLength: 12, nullable: true),
                    acreedor_id = table.Column<Guid>(type: "uuid", nullable: true),
                    acreedor_nombre = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    en_coste = table.Column<bool>(type: "boolean", nullable: false),
                    linea_id = table.Column<Guid>(type: "uuid", nullable: true),
                    albaran_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_concepto_albaran_compra", x => x.id);
                    table.ForeignKey(
                        name: "FK_concepto_albaran_compra_albaran_compra_albaran_id",
                        column: x => x.albaran_id,
                        principalSchema: "compras",
                        principalTable: "albaran_compra",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "facturacion_albaran_compra",
                schema: "compras",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    orden = table.Column<int>(type: "integer", nullable: false),
                    gasto_id = table.Column<Guid>(type: "uuid", nullable: false),
                    linea_id = table.Column<Guid>(type: "uuid", nullable: true),
                    concepto_id = table.Column<Guid>(type: "uuid", nullable: true),
                    cantidad = table.Column<decimal>(type: "numeric(14,3)", nullable: false),
                    importe = table.Column<decimal>(type: "numeric(14,2)", nullable: true),
                    anticipada = table.Column<bool>(type: "boolean", nullable: false),
                    albaran_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_facturacion_albaran_compra", x => x.id);
                    table.ForeignKey(
                        name: "FK_facturacion_albaran_compra_albaran_compra_albaran_id",
                        column: x => x.albaran_id,
                        principalSchema: "compras",
                        principalTable: "albaran_compra",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            // Los albaranes que ya había: el proveedor, la divisa y la forma de pago son los de su pedido, y los precios, los de sus líneas.
            migrationBuilder.Sql(AlxorCore.Persistencia.RlsSql.ConTodasLasEmpresas(["compras.albaran_compra", "compras.pedido_compra"], """
                UPDATE compras.linea_albaran l SET pedido_id = a.pedido_id FROM compras.albaran_compra a WHERE a.id = l.albaran_id;

                UPDATE compras.albaran_compra SET contable_id = id, ejercicio = EXTRACT(YEAR FROM fecha)::int, estado = 'PendienteFacturar';

                UPDATE compras.albaran_compra a SET proveedor_id = p.proveedor_id, proveedor_texto = p.proveedor_texto, proveedor_nif = p.proveedor_nif, proveedor_domicilio = p.proveedor_domicilio,
                  divisa = p.divisa, cambio = p.cambio, cambio_pactado = p.cambio_pactado, forma_pago_id = p.forma_pago_id, forma_pago_nombre = p.forma_pago_nombre
                FROM compras.pedido_compra p WHERE p.id = a.pedido_id;

                UPDATE compras.linea_albaran l SET precio_unitario = lp.precio_unitario, descuento = lp.descuento, descuento2 = lp.descuento2, unidad = lp.unidad, factor_unidad = lp.factor_unidad,
                  referencia_proveedor = lp.referencia_proveedor, codigo_iva = lp.codigo_iva, kilos_por_unidad = lp.kilos_por_unidad, unidades_por_bulto = lp.unidades_por_bulto, unidades_por_pale = lp.unidades_por_pale,
                  conceptos = COALESCE((SELECT jsonb_agg(c.valor || '{"heredado": true}'::jsonb ORDER BY c.puesto) FROM jsonb_array_elements(lp.conceptos) WITH ORDINALITY AS c(valor, puesto)), '[]'::jsonb)
                FROM compras.linea_pedido lp WHERE lp.id = l.linea_pedido_id;

                -- Lo facturado del pedido, repartido entre sus recepciones de la más antigua a la más reciente.
                INSERT INTO compras.facturacion_albaran_compra (id, orden, gasto_id, linea_id, cantidad, anticipada, albaran_id)
                SELECT gen_random_uuid(), f.orden, f.gasto_id, r.id, LEAST(f.hasta, r.hasta) - GREATEST(f.desde, r.desde), false, r.albaran_id
                FROM (SELECT x.linea_pedido_id, x.gasto_id, x.orden, SUM(x.cantidad) OVER w - x.cantidad AS desde, SUM(x.cantidad) OVER w AS hasta
                      FROM compras.facturacion_pedido_compra x WHERE x.linea_pedido_id IS NOT NULL
                      WINDOW w AS (PARTITION BY x.linea_pedido_id ORDER BY x.orden, x.id)) f
                JOIN (SELECT l.id, l.albaran_id, l.linea_pedido_id, SUM(l.cantidad) OVER w - l.cantidad AS desde, SUM(l.cantidad) OVER w AS hasta
                      FROM compras.linea_albaran l JOIN compras.albaran_compra a ON a.id = l.albaran_id
                      WINDOW w AS (PARTITION BY l.linea_pedido_id ORDER BY a.fecha, a.creado_en, a.numero, l.orden, l.id)) r
                  ON r.linea_pedido_id = f.linea_pedido_id AND f.desde < r.hasta AND r.desde < f.hasta;

                UPDATE compras.linea_albaran l SET cantidad_facturada = f.cantidad
                FROM (SELECT linea_id, SUM(cantidad) AS cantidad FROM compras.facturacion_albaran_compra GROUP BY linea_id) f WHERE f.linea_id = l.id;

                UPDATE compras.albaran_compra a SET estado = CASE WHEN l.queda <= 0 THEN 'Facturado' ELSE 'FacturadoParcial' END
                FROM (SELECT albaran_id, SUM(GREATEST(0, cantidad - cantidad_facturada)) AS queda, SUM(cantidad_facturada) AS facturado FROM compras.linea_albaran GROUP BY albaran_id) l
                WHERE l.albaran_id = a.id AND l.facturado > 0;

                -- De un pedido cancelado no se espera factura.
                UPDATE compras.linea_pedido lp SET cantidad_sin_factura = l.queda
                FROM (SELECT x.linea_pedido_id, SUM(GREATEST(0, x.cantidad - x.cantidad_facturada)) AS queda FROM compras.linea_albaran x GROUP BY x.linea_pedido_id) l, compras.pedido_compra p
                WHERE l.linea_pedido_id = lp.id AND p.id = lp.pedido_id AND p.estado = 'Cancelado';

                UPDATE compras.albaran_compra a SET estado = 'SinFactura', motivo_cierre = 'Pedido cancelado', cerrado_en = a.creado_en
                FROM compras.pedido_compra p WHERE p.id = a.pedido_id AND p.estado = 'Cancelado' AND a.estado <> 'Facturado';
                """));

            migrationBuilder.Sql("ALTER TABLE compras.albaran_compra ALTER COLUMN contable_id SET NOT NULL, ALTER COLUMN ejercicio DROP DEFAULT, ALTER COLUMN estado DROP DEFAULT, ALTER COLUMN proveedor_texto DROP DEFAULT;");

            migrationBuilder.DropColumn(
                name: "pedido_id",
                schema: "compras",
                table: "albaran_compra");

            migrationBuilder.CreateIndex(
                name: "ix_linea_albaran_pedido",
                schema: "compras",
                table: "linea_albaran",
                column: "pedido_id");

            migrationBuilder.CreateIndex(
                name: "ix_albaran_compra_empresa_fecha",
                schema: "compras",
                table: "albaran_compra",
                columns: new[] { "empresa_id", "fecha" });

            migrationBuilder.CreateIndex(
                name: "ix_albaran_compra_empresa_proveedor",
                schema: "compras",
                table: "albaran_compra",
                columns: new[] { "empresa_id", "proveedor_id" });

            // Si de versiones anteriores hay números repetidos, no se cambian: el índice queda sin la condición de único.
            migrationBuilder.Sql("""
                DO $$
                BEGIN
                  CREATE UNIQUE INDEX ux_albaran_compra_serie_numero ON compras.albaran_compra (empresa_id, serie, ejercicio, numero) NULLS NOT DISTINCT;
                EXCEPTION WHEN unique_violation THEN
                  CREATE INDEX ux_albaran_compra_serie_numero ON compras.albaran_compra (empresa_id, serie, ejercicio, numero);
                END $$;
                """);

            migrationBuilder.CreateIndex(
                name: "IX_concepto_albaran_compra_albaran_id",
                schema: "compras",
                table: "concepto_albaran_compra",
                column: "albaran_id");

            migrationBuilder.CreateIndex(
                name: "IX_facturacion_albaran_compra_albaran_id",
                schema: "compras",
                table: "facturacion_albaran_compra",
                column: "albaran_id");

            migrationBuilder.CreateIndex(
                name: "ix_facturacion_albaran_compra_gasto",
                schema: "compras",
                table: "facturacion_albaran_compra",
                column: "gasto_id");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // Antes cada albarán era de un solo pedido: los que no caben en ese modelo no se pueden conservar.
            migrationBuilder.AddColumn<Guid>(
                name: "pedido_id",
                schema: "compras",
                table: "albaran_compra",
                type: "uuid",
                nullable: true);

            migrationBuilder.Sql(AlxorCore.Persistencia.RlsSql.ConTodasLasEmpresas(["compras.albaran_compra"], """
                UPDATE compras.albaran_compra a SET pedido_id = l.pedido_id
                FROM (SELECT DISTINCT ON (albaran_id) albaran_id, pedido_id FROM compras.linea_albaran WHERE pedido_id IS NOT NULL ORDER BY albaran_id, orden) l WHERE l.albaran_id = a.id;
                DELETE FROM compras.albaran_compra WHERE pedido_id IS NULL OR estado = 'Anulado';
                DELETE FROM compras.linea_albaran WHERE linea_pedido_id IS NULL;
                UPDATE compras.albaran_compra SET transportista_nombre = LEFT(transportista_nombre, 120), almacen_nombre = LEFT(almacen_nombre, 120);
                ALTER TABLE compras.albaran_compra ALTER COLUMN pedido_id SET NOT NULL;
                """));

            migrationBuilder.DropTable(
                name: "concepto_albaran_compra",
                schema: "compras");

            migrationBuilder.DropTable(
                name: "facturacion_albaran_compra",
                schema: "compras");

            migrationBuilder.DropIndex(
                name: "ix_linea_albaran_pedido",
                schema: "compras",
                table: "linea_albaran");

            migrationBuilder.DropIndex(
                name: "ix_albaran_compra_empresa_fecha",
                schema: "compras",
                table: "albaran_compra");

            migrationBuilder.DropIndex(
                name: "ix_albaran_compra_empresa_proveedor",
                schema: "compras",
                table: "albaran_compra");

            migrationBuilder.DropIndex(
                name: "ux_albaran_compra_serie_numero",
                schema: "compras",
                table: "albaran_compra");

            migrationBuilder.DropColumn(
                name: "cantidad_sin_factura",
                schema: "compras",
                table: "linea_pedido");

            migrationBuilder.DropColumn(
                name: "cantidad_facturada",
                schema: "compras",
                table: "linea_albaran");

            migrationBuilder.DropColumn(
                name: "codigo_iva",
                schema: "compras",
                table: "linea_albaran");

            migrationBuilder.DropColumn(
                name: "conceptos",
                schema: "compras",
                table: "linea_albaran");

            migrationBuilder.DropColumn(
                name: "descuento",
                schema: "compras",
                table: "linea_albaran");

            migrationBuilder.DropColumn(
                name: "descuento2",
                schema: "compras",
                table: "linea_albaran");

            migrationBuilder.DropColumn(
                name: "factor_unidad",
                schema: "compras",
                table: "linea_albaran");

            migrationBuilder.DropColumn(
                name: "kilos_por_unidad",
                schema: "compras",
                table: "linea_albaran");

            migrationBuilder.DropColumn(
                name: "pedido_id",
                schema: "compras",
                table: "linea_albaran");

            migrationBuilder.DropColumn(
                name: "precio_unitario",
                schema: "compras",
                table: "linea_albaran");

            migrationBuilder.DropColumn(
                name: "referencia_proveedor",
                schema: "compras",
                table: "linea_albaran");

            migrationBuilder.DropColumn(
                name: "sin_valorar",
                schema: "compras",
                table: "linea_albaran");

            migrationBuilder.DropColumn(
                name: "unidad",
                schema: "compras",
                table: "linea_albaran");

            migrationBuilder.DropColumn(
                name: "unidades_por_bulto",
                schema: "compras",
                table: "linea_albaran");

            migrationBuilder.DropColumn(
                name: "unidades_por_pale",
                schema: "compras",
                table: "linea_albaran");

            migrationBuilder.DropColumn(
                name: "bultos",
                schema: "compras",
                table: "albaran_compra");

            migrationBuilder.DropColumn(
                name: "cambio",
                schema: "compras",
                table: "albaran_compra");

            migrationBuilder.DropColumn(
                name: "cambio_pactado",
                schema: "compras",
                table: "albaran_compra");

            migrationBuilder.DropColumn(
                name: "cerrado_en",
                schema: "compras",
                table: "albaran_compra");

            migrationBuilder.DropColumn(
                name: "divisa",
                schema: "compras",
                table: "albaran_compra");

            migrationBuilder.DropColumn(
                name: "ejercicio",
                schema: "compras",
                table: "albaran_compra");

            migrationBuilder.DropColumn(
                name: "estado",
                schema: "compras",
                table: "albaran_compra");

            migrationBuilder.DropColumn(
                name: "forma_pago_id",
                schema: "compras",
                table: "albaran_compra");

            migrationBuilder.DropColumn(
                name: "forma_pago_nombre",
                schema: "compras",
                table: "albaran_compra");

            migrationBuilder.DropColumn(
                name: "motivo_cierre",
                schema: "compras",
                table: "albaran_compra");

            migrationBuilder.DropColumn(
                name: "notas_internas",
                schema: "compras",
                table: "albaran_compra");

            migrationBuilder.DropColumn(
                name: "peso_kg",
                schema: "compras",
                table: "albaran_compra");

            migrationBuilder.DropColumn(
                name: "proveedor_domicilio",
                schema: "compras",
                table: "albaran_compra");

            migrationBuilder.DropColumn(
                name: "proveedor_id",
                schema: "compras",
                table: "albaran_compra");

            migrationBuilder.DropColumn(
                name: "proveedor_nif",
                schema: "compras",
                table: "albaran_compra");

            migrationBuilder.DropColumn(
                name: "proveedor_texto",
                schema: "compras",
                table: "albaran_compra");

            migrationBuilder.DropColumn(
                name: "contable_id",
                schema: "compras",
                table: "albaran_compra");

            migrationBuilder.AlterColumn<Guid>(
                name: "linea_pedido_id",
                schema: "compras",
                table: "linea_albaran",
                type: "uuid",
                nullable: false,
                oldClrType: typeof(Guid),
                oldType: "uuid",
                oldNullable: true);

            migrationBuilder.AlterColumn<string>(
                name: "transportista_nombre",
                schema: "compras",
                table: "albaran_compra",
                type: "character varying(120)",
                maxLength: 120,
                nullable: true,
                oldClrType: typeof(string),
                oldType: "character varying(200)",
                oldMaxLength: 200,
                oldNullable: true);

            migrationBuilder.AlterColumn<string>(
                name: "almacen_nombre",
                schema: "compras",
                table: "albaran_compra",
                type: "character varying(120)",
                maxLength: 120,
                nullable: true,
                oldClrType: typeof(string),
                oldType: "character varying(200)",
                oldMaxLength: 200,
                oldNullable: true);

            migrationBuilder.CreateIndex(
                name: "ix_albaran_empresa_pedido",
                schema: "compras",
                table: "albaran_compra",
                columns: new[] { "empresa_id", "pedido_id" });
        }
    }
}
