using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AlxorCore.Gastos.Infraestructura.Persistencia.Migraciones
{
    /// <summary>
    /// La factura de compra pasa a tener líneas, cada una con su impuesto, y su número de registro. Las que ya había se numeran por fecha en la serie FC, y sus líneas salen del
    /// reparto por artículos con el que se contabilizaron o, si no lo tienen, del concepto. Sus importes no cambian.
    /// </summary>
    public partial class FacturaDeCompraConLineas : Migration
    {
        private const string Completar = """
              UPDATE gastos.gasto g SET serie = 'FC', ejercicio = n.anio, numero = n.orden, contable_id = g.id, fecha_factura = g.fecha, total_divisa = g.total, igic = g.codigo_iva ILIKE 'IGIC%'
                FROM (SELECT id, extract(year FROM fecha)::int AS anio, row_number() OVER (PARTITION BY empresa_id, extract(year FROM fecha) ORDER BY fecha, creado_en, id)::int AS orden FROM gastos.gasto) n
                WHERE n.id = g.id;

              CREATE TEMP TABLE _operacion (empresa_id uuid, codigo text, operacion text, numero int) ON COMMIT DROP;
              CREATE TEMP TABLE _articulo (id uuid, nombre text) ON COMMIT DROP;
              IF to_regclass('catalogo.tipo_iva') IS NOT NULL THEN
                EXECUTE $q$INSERT INTO _operacion SELECT empresa_id, upper(codigo), v.operacion, v.numero FROM catalogo.tipo_iva t JOIN (VALUES ('Intracomunitario', 'Intracomunitaria', 1),
                  ('InversionSujetoPasivo', 'InversionSujetoPasivo', 2), ('Importacion', 'Importacion', 3), ('AgriculturaCompensacion', 'Agricultura', 4), ('Exento', 'Exenta', 5),
                  ('NoSujeto', 'NoSujeta', 6)) v (clase, operacion, numero) ON v.clase = t.clase$q$;
              END IF;
              IF to_regclass('catalogo.producto') IS NOT NULL THEN
                EXECUTE $q$INSERT INTO _articulo SELECT id, nombre FROM catalogo.producto$q$;
              END IF;
              INSERT INTO _operacion SELECT DISTINCT empresa_id, upper(codigo_iva), 'Agricultura', 4 FROM gastos.gasto g WHERE codigo_iva ILIKE 'REAGP%'
                AND NOT EXISTS (SELECT 1 FROM _operacion o WHERE o.empresa_id = g.empresa_id AND o.codigo = upper(g.codigo_iva));

              UPDATE gastos.gasto g SET desglose = jsonb_build_array(jsonb_build_object('codigoIva', g.codigo_iva, 'porcentajeIva', g.porcentaje_iva, 'porcentajeRecargo', 0,
                  'operacion', coalesce((SELECT o.numero FROM _operacion o WHERE o.empresa_id = g.empresa_id AND o.codigo = upper(g.codigo_iva)), 0), 'porcentajeDeducible', 100,
                  'base', g.base_imponible, 'cuota', g.cuota_iva, 'recargo', 0, 'cuotaDeducible', g.cuota_iva));

              INSERT INTO gastos.linea_gasto (id, gasto_id, orden, producto_id, descripcion, cantidad, precio_unitario, descuento, descuento2, importe, base, codigo_iva, porcentaje_iva, porcentaje_recargo,
                  operacion, porcentaje_deducible, no_deducible, suplido, base_reconocida, cuenta)
                SELECT gen_random_uuid(), g.id, l.orden, a.id, left(coalesce(a.nombre, g.concepto), 300), 1, l.base, 0, 0, l.base, l.base, g.codigo_iva, g.porcentaje_iva, 0,
                  coalesce((SELECT o.operacion FROM _operacion o WHERE o.empresa_id = g.empresa_id AND o.codigo = upper(g.codigo_iva)), 'Interior'), 100, 0, false, l.reconocida, l.cuenta
                FROM gastos.gasto g CROSS JOIN LATERAL (
                  SELECT t.orden::int AS orden, (t.v ->> 'productoId')::uuid AS producto, (t.v ->> 'base')::numeric AS base, coalesce((t.v ->> 'baseReconocida')::numeric, 0) AS reconocida, t.v ->> 'cuenta' AS cuenta
                    FROM jsonb_array_elements(g.reparto_contable) WITH ORDINALITY t (v, orden)
                    WHERE (SELECT coalesce(sum((x ->> 'base')::numeric), 0) FROM jsonb_array_elements(g.reparto_contable) x) = g.base_imponible
                  UNION ALL
                  SELECT 1, NULL, g.base_imponible, 0, NULL
                    WHERE jsonb_array_length(g.reparto_contable) = 0 OR (SELECT coalesce(sum((x ->> 'base')::numeric), 0) FROM jsonb_array_elements(g.reparto_contable) x) <> g.base_imponible) l
                LEFT JOIN _articulo a ON a.id = l.producto;

              ALTER TABLE gastos.gasto ALTER COLUMN serie DROP DEFAULT, ALTER COLUMN ejercicio DROP DEFAULT, ALTER COLUMN numero DROP DEFAULT, ALTER COLUMN contable_id DROP DEFAULT,
                ALTER COLUMN fecha_factura DROP DEFAULT, ALTER COLUMN total_divisa DROP DEFAULT;
            """;

        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<decimal>(
                name: "importe_divisa",
                schema: "gastos",
                table: "vencimiento_gasto",
                type: "numeric(14,2)",
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "cambio",
                schema: "gastos",
                table: "gasto",
                type: "numeric(24,14)",
                nullable: false,
                defaultValue: 1m);

            migrationBuilder.AddColumn<bool>(
                name: "cambio_pactado",
                schema: "gastos",
                table: "gasto",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<Guid>(
                name: "contable_id",
                schema: "gastos",
                table: "gasto",
                type: "uuid",
                nullable: false,
                defaultValue: new Guid("00000000-0000-0000-0000-000000000000"));

            migrationBuilder.AddColumn<decimal>(
                name: "cuota_autoliquidada",
                schema: "gastos",
                table: "gasto",
                type: "numeric(14,2)",
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<decimal>(
                name: "cuota_recargo",
                schema: "gastos",
                table: "gasto",
                type: "numeric(14,2)",
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<string>(
                name: "desglose",
                schema: "gastos",
                table: "gasto",
                type: "jsonb",
                nullable: false,
                defaultValueSql: "'[]'::jsonb");

            migrationBuilder.AddColumn<string>(
                name: "divisa",
                schema: "gastos",
                table: "gasto",
                type: "character varying(3)",
                maxLength: 3,
                nullable: false,
                defaultValue: "EUR");

            migrationBuilder.AddColumn<int>(
                name: "ejercicio",
                schema: "gastos",
                table: "gasto",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<DateOnly>(
                name: "fecha_factura",
                schema: "gastos",
                table: "gasto",
                type: "date",
                nullable: false,
                defaultValue: new DateOnly(1, 1, 1));

            migrationBuilder.AddColumn<DateOnly>(
                name: "fecha_operacion",
                schema: "gastos",
                table: "gasto",
                type: "date",
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "igic",
                schema: "gastos",
                table: "gasto",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<decimal>(
                name: "no_deducible",
                schema: "gastos",
                table: "gasto",
                type: "numeric(14,2)",
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<string>(
                name: "notas_internas",
                schema: "gastos",
                table: "gasto",
                type: "character varying(2000)",
                maxLength: 2000,
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "numero",
                schema: "gastos",
                table: "gasto",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<string>(
                name: "registrado_por",
                schema: "gastos",
                table: "gasto",
                type: "character varying(200)",
                maxLength: 200,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "serie",
                schema: "gastos",
                table: "gasto",
                type: "character varying(10)",
                maxLength: 10,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<decimal>(
                name: "suplidos",
                schema: "gastos",
                table: "gasto",
                type: "numeric(14,2)",
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<decimal>(
                name: "total_divisa",
                schema: "gastos",
                table: "gasto",
                type: "numeric(14,2)",
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.CreateTable(
                name: "linea_gasto",
                schema: "gastos",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    orden = table.Column<int>(type: "integer", nullable: false),
                    producto_id = table.Column<Guid>(type: "uuid", nullable: true),
                    descripcion = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: false),
                    referencia_proveedor = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: true),
                    cantidad = table.Column<decimal>(type: "numeric(14,3)", nullable: false),
                    unidad = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: true),
                    precio_unitario = table.Column<decimal>(type: "numeric(16,6)", nullable: false),
                    descuento = table.Column<decimal>(type: "numeric(5,2)", nullable: false),
                    descuento2 = table.Column<decimal>(type: "numeric(5,2)", nullable: false),
                    importe = table.Column<decimal>(type: "numeric(14,2)", nullable: false),
                    @base = table.Column<decimal>(name: "base", type: "numeric(14,2)", nullable: false),
                    codigo_iva = table.Column<string>(type: "character varying(15)", maxLength: 15, nullable: false),
                    porcentaje_iva = table.Column<decimal>(type: "numeric(5,2)", nullable: false),
                    porcentaje_recargo = table.Column<decimal>(type: "numeric(5,2)", nullable: false),
                    operacion = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    porcentaje_deducible = table.Column<decimal>(type: "numeric(5,2)", nullable: false),
                    no_deducible = table.Column<decimal>(type: "numeric(14,2)", nullable: false),
                    cuenta = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: true),
                    centro_coste_id = table.Column<Guid>(type: "uuid", nullable: true),
                    suplido = table.Column<bool>(type: "boolean", nullable: false),
                    albaran_id = table.Column<Guid>(type: "uuid", nullable: true),
                    linea_albaran_id = table.Column<Guid>(type: "uuid", nullable: true),
                    pedido_id = table.Column<Guid>(type: "uuid", nullable: true),
                    linea_pedido_id = table.Column<Guid>(type: "uuid", nullable: true),
                    concepto_id = table.Column<Guid>(type: "uuid", nullable: true),
                    origen_documento = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: true),
                    base_reconocida = table.Column<decimal>(type: "numeric(14,2)", nullable: false),
                    gasto_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_linea_gasto", x => x.id);
                    table.ForeignKey(
                        name: "FK_linea_gasto_gasto_gasto_id",
                        column: x => x.gasto_id,
                        principalSchema: "gastos",
                        principalTable: "gasto",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.Sql(AlxorCore.Persistencia.RlsSql.ConTodasLasEmpresas(["gastos.gasto", "catalogo.tipo_iva", "catalogo.producto"], Completar));

            migrationBuilder.CreateIndex(
                name: "ix_gasto_numero_factura",
                schema: "gastos",
                table: "gasto",
                columns: new[] { "empresa_id", "numero_factura_proveedor" });

            migrationBuilder.CreateIndex(
                name: "ux_gasto_registro",
                schema: "gastos",
                table: "gasto",
                columns: new[] { "empresa_id", "serie", "ejercicio", "numero" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_linea_gasto_albaran",
                schema: "gastos",
                table: "linea_gasto",
                column: "albaran_id");

            migrationBuilder.CreateIndex(
                name: "ix_linea_gasto_gasto",
                schema: "gastos",
                table: "linea_gasto",
                column: "gasto_id");

            migrationBuilder.CreateIndex(
                name: "ix_linea_gasto_pedido",
                schema: "gastos",
                table: "linea_gasto",
                column: "pedido_id");

            migrationBuilder.CreateIndex(
                name: "ix_linea_gasto_producto",
                schema: "gastos",
                table: "linea_gasto",
                column: "producto_id");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "linea_gasto",
                schema: "gastos");

            migrationBuilder.DropIndex(
                name: "ix_gasto_numero_factura",
                schema: "gastos",
                table: "gasto");

            migrationBuilder.DropIndex(
                name: "ux_gasto_registro",
                schema: "gastos",
                table: "gasto");

            migrationBuilder.DropColumn(
                name: "importe_divisa",
                schema: "gastos",
                table: "vencimiento_gasto");

            migrationBuilder.DropColumn(
                name: "cambio",
                schema: "gastos",
                table: "gasto");

            migrationBuilder.DropColumn(
                name: "cambio_pactado",
                schema: "gastos",
                table: "gasto");

            migrationBuilder.DropColumn(
                name: "contable_id",
                schema: "gastos",
                table: "gasto");

            migrationBuilder.DropColumn(
                name: "cuota_autoliquidada",
                schema: "gastos",
                table: "gasto");

            migrationBuilder.DropColumn(
                name: "cuota_recargo",
                schema: "gastos",
                table: "gasto");

            migrationBuilder.DropColumn(
                name: "desglose",
                schema: "gastos",
                table: "gasto");

            migrationBuilder.DropColumn(
                name: "divisa",
                schema: "gastos",
                table: "gasto");

            migrationBuilder.DropColumn(
                name: "ejercicio",
                schema: "gastos",
                table: "gasto");

            migrationBuilder.DropColumn(
                name: "fecha_factura",
                schema: "gastos",
                table: "gasto");

            migrationBuilder.DropColumn(
                name: "fecha_operacion",
                schema: "gastos",
                table: "gasto");

            migrationBuilder.DropColumn(
                name: "igic",
                schema: "gastos",
                table: "gasto");

            migrationBuilder.DropColumn(
                name: "no_deducible",
                schema: "gastos",
                table: "gasto");

            migrationBuilder.DropColumn(
                name: "notas_internas",
                schema: "gastos",
                table: "gasto");

            migrationBuilder.DropColumn(
                name: "numero",
                schema: "gastos",
                table: "gasto");

            migrationBuilder.DropColumn(
                name: "registrado_por",
                schema: "gastos",
                table: "gasto");

            migrationBuilder.DropColumn(
                name: "serie",
                schema: "gastos",
                table: "gasto");

            migrationBuilder.DropColumn(
                name: "suplidos",
                schema: "gastos",
                table: "gasto");

            migrationBuilder.DropColumn(
                name: "total_divisa",
                schema: "gastos",
                table: "gasto");
        }
    }
}
