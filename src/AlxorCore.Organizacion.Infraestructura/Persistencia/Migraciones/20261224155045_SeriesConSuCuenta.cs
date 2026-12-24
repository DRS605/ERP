using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AlxorCore.Organizacion.Infraestructura.Persistencia.Migraciones
{
    /// <summary>
    /// Una serie deja de ser una fila por año con su contador: es una sola, con su nombre y cómo se cuenta, y el número lo da cada módulo mirando sus documentos.
    /// Las que ya se usaban se quedan, cada una con los documentos que numera: las de tickets y rectificativas estaban apuntadas como de facturas.
    /// </summary>
    public partial class SeriesConSuCuenta : Migration
    {
        private static readonly string[] Tablas = ["organizacion.empresa", "organizacion.serie_numeracion", "organizacion.asignacion_serie", "facturacion.factura", "facturacion.presupuesto",
            "facturacion.pedido_venta", "facturacion.albaran_venta", "facturacion.devolucion_venta", "facturacion.reclamacion_venta", "facturacion.carta_porte", "facturacion.factura_recurrente",
            "compras.pedido_compra", "compras.albaran_compra", "gastos.gasto", "tesoreria.caja"];

        // Las demás tablas pueden no estar aún (una base de datos nueva) o no tener todavía la columna (una que lleva tiempo sin actualizar).
        private const string Unificar = """
              DECLARE d record;
              BEGIN
                CREATE TEMP TABLE _documento (tipo text PRIMARY KEY, prefijo text, nombre text, sin_prefijo boolean) ON COMMIT DROP;
                INSERT INTO _documento VALUES
                  ('Factura', 'FA', 'Facturas', false), ('Rectificativa', 'R', 'Facturas rectificativas', false), ('Ticket', 'T', 'Tickets', false), ('Presupuesto', 'P', 'Presupuestos', false),
                  ('PedidoVenta', 'PV', 'Pedidos de venta', true), ('AlbaranVenta', 'AV', 'Albaranes de venta', true), ('DevolucionVenta', 'DV', 'Devoluciones de clientes', false),
                  ('ReclamacionVenta', 'RC', 'Reclamaciones de clientes', false), ('CartaPorte', 'CP', 'Cartas de porte', true), ('PedidoCompra', 'PC', 'Pedidos de compra', true),
                  ('AlbaranCompra', 'AC', 'Albaranes de compra', true), ('ReciboCompensacion', 'RC', 'Recibos de compensación', false), ('Autofactura', 'AF', 'Autofacturas', false);

                -- Todas las que se usan o están puestas en algún sitio.
                CREATE TEMP TABLE _serie (empresa_id uuid, tipo text, prefijo text, peso bigint, creado_en timestamptz) ON COMMIT DROP;
                INSERT INTO _serie SELECT empresa_id, CASE WHEN tipo_documento = 'Factura' AND prefijo = 'T' THEN 'Ticket' WHEN tipo_documento = 'Factura' AND prefijo = 'R' THEN 'Rectificativa'
                  ELSE tipo_documento END, prefijo, 1, min(creado_en) FROM organizacion.serie_numeracion GROUP BY 1, 2, 3;
                INSERT INTO _serie SELECT empresa_id, tipo_documento, upper(trim(prefijo)), 3, now() FROM organizacion.asignacion_serie GROUP BY 1, 2, 3;

                FOR d IN SELECT * FROM (VALUES
                  ('facturacion', 'factura', 'tipo_factura', 'prefijo', $q$CASE tipo_factura WHEN 'Simplificada' THEN 'Ticket' WHEN 'Rectificativa' THEN 'Rectificativa' ELSE 'Factura' END$q$, 1000000),
                  ('facturacion', 'presupuesto', 'numero_completo', $q$substring(numero_completo from '^(.*)\d{4}/\d+( v\d+)?$')$q$, $q$'Presupuesto'$q$, 1000000),
                  ('facturacion', 'pedido_venta', 'serie', 'serie', $q$'PedidoVenta'$q$, 1000000),
                  ('facturacion', 'albaran_venta', 'serie', 'serie', $q$'AlbaranVenta'$q$, 1000000),
                  ('facturacion', 'devolucion_venta', 'serie', 'serie', $q$'DevolucionVenta'$q$, 1000000),
                  ('facturacion', 'reclamacion_venta', 'serie', 'serie', $q$'ReclamacionVenta'$q$, 1000000),
                  ('facturacion', 'carta_porte', 'serie', 'serie', $q$'CartaPorte'$q$, 1000000),
                  ('compras', 'pedido_compra', 'serie', 'serie', $q$'PedidoCompra'$q$, 1000000),
                  ('compras', 'albaran_compra', 'serie', 'serie', $q$'AlbaranCompra'$q$, 1000000),
                  ('facturacion', 'factura_recurrente', 'serie', 'serie', $q$'Factura'$q$, 2),
                  ('tesoreria', 'caja', 'serie_tickets', 'serie_tickets', $q$'Ticket'$q$, 2),
                  ('tesoreria', 'caja', 'serie_facturas', 'serie_facturas', $q$'Factura'$q$, 2)) v (esquema, tabla, columna, prefijo, tipo, peso)
                LOOP
                  IF EXISTS (SELECT 1 FROM information_schema.columns WHERE table_schema = d.esquema AND table_name = d.tabla AND column_name = d.columna) THEN
                    EXECUTE format('INSERT INTO _serie SELECT empresa_id, %s, upper(trim(%s)), %s + count(*), now() FROM %I.%I WHERE coalesce(trim(%s), '''') <> '''' GROUP BY 1, 2, 3',
                      d.tipo, d.prefijo, d.peso, d.esquema, d.tabla, d.prefijo);
                  END IF;
                END LOOP;

                -- Con el mismo prefijo, los tickets, las facturas y las rectificativas no pueden ser de dos: se la queda quien más la ha usado.
                DELETE FROM _serie WHERE prefijo = '' OR length(prefijo) > 10;
                CREATE TEMP TABLE _nueva (empresa_id uuid, tipo text, prefijo text, creado_en timestamptz) ON COMMIT DROP;
                INSERT INTO _nueva SELECT DISTINCT ON (empresa_id, prefijo, cuenta) empresa_id, tipo, prefijo, antes
                  FROM (SELECT empresa_id, tipo, prefijo, max(peso) AS peso, min(creado_en) AS antes, CASE WHEN tipo IN ('Ticket', 'Rectificativa') THEN 'Factura' ELSE tipo END AS cuenta
                        FROM _serie GROUP BY 1, 2, 3) c
                  ORDER BY empresa_id, prefijo, cuenta, peso DESC, tipo;

                -- La que estaba puesta para unos documentos que van en otra serie no se puede usar: se numeran con la general.
                UPDATE organizacion.asignacion_serie SET prefijo = upper(trim(prefijo)) WHERE prefijo <> upper(trim(prefijo));
                DELETE FROM organizacion.asignacion_serie a WHERE NOT EXISTS (SELECT 1 FROM _nueva n WHERE n.empresa_id = a.empresa_id AND n.tipo = a.tipo_documento AND n.prefijo = a.prefijo);

                -- Las que tiene toda empresa. Los pedidos y albaranes que se numeraban sin nada delante siguen igual.
                INSERT INTO _nueva SELECT e.id, d2.tipo, CASE WHEN d2.sin_prefijo THEN ''
                    WHEN EXISTS (SELECT 1 FROM _nueva o WHERE o.empresa_id = e.id AND o.prefijo = d2.prefijo AND o.tipo <> d2.tipo AND o.tipo IN ('Factura', 'Ticket', 'Rectificativa'))
                      AND d2.tipo IN ('Factura', 'Ticket', 'Rectificativa') THEN d2.prefijo || '-2' ELSE d2.prefijo END, now()
                  FROM organizacion.empresa e CROSS JOIN _documento d2
                  WHERE NOT EXISTS (SELECT 1 FROM organizacion.asignacion_serie a WHERE a.empresa_id = e.id AND a.tipo_documento = d2.tipo AND a.ambito = 'Empresa')
                    AND (d2.sin_prefijo OR NOT EXISTS (SELECT 1 FROM _nueva n WHERE n.empresa_id = e.id AND n.tipo = d2.tipo AND n.prefijo = d2.prefijo));
                INSERT INTO organizacion.asignacion_serie (id, empresa_id, tipo_documento, ambito, tercero_id, prefijo, creado_en)
                  SELECT gen_random_uuid(), n.empresa_id, n.tipo, 'Empresa', '00000000-0000-0000-0000-000000000000', '', now() FROM _nueva n WHERE n.prefijo = '';

                DELETE FROM organizacion.serie_numeracion;
                INSERT INTO organizacion.serie_numeracion (id, empresa_id, tipo_documento, prefijo, nombre, creado_en)
                  SELECT gen_random_uuid(), n.empresa_id, n.tipo, n.prefijo, d2.nombre, n.creado_en FROM _nueva n JOIN _documento d2 ON d2.tipo = n.tipo
                  WHERE EXISTS (SELECT 1 FROM organizacion.empresa e WHERE e.id = n.empresa_id);
              END;
            """;

        // El contador de antes, en el siguiente al último que se ha dado.
        private const string Repartir = """
              DECLARE d record;
              BEGIN
                DELETE FROM organizacion.serie_numeracion;
                DELETE FROM organizacion.asignacion_serie WHERE prefijo = '' OR ambito = 'Centro' OR tipo_documento = 'CartaPorte';
                FOR d IN SELECT * FROM (VALUES
                  ('facturacion', 'factura', 'Factura', 'prefijo', 'ejercicio', 'numero', 'true'),
                  ('facturacion', 'devolucion_venta', 'DevolucionVenta', 'serie', 'ejercicio', 'numero', 'true'),
                  ('facturacion', 'reclamacion_venta', 'ReclamacionVenta', 'serie', 'ejercicio', 'numero', 'true'),
                  ('gastos', 'gasto', 'ReciboCompensacion', $q$substring(numero_factura_proveedor from '^(.*)\d{4}/\d+$')$q$, $q$substring(numero_factura_proveedor from '(\d{4})/\d+$')::int$q$,
                    $q$substring(numero_factura_proveedor from '/(\d+)$')::bigint$q$, $q$documento_expedido = 'ReciboCompensacion'$q$),
                  ('gastos', 'gasto', 'Autofactura', $q$substring(numero_factura_proveedor from '^(.*)\d{4}/\d+$')$q$, $q$substring(numero_factura_proveedor from '(\d{4})/\d+$')::int$q$,
                    $q$substring(numero_factura_proveedor from '/(\d+)$')::bigint$q$, $q$documento_expedido = 'Autofactura'$q$)) v (esquema, tabla, tipo, prefijo, ejercicio, numero, cuales)
                LOOP
                  IF to_regclass(format('%I.%I', d.esquema, d.tabla)) IS NOT NULL THEN
                    EXECUTE format('INSERT INTO organizacion.serie_numeracion (id, empresa_id, tipo_documento, prefijo, ejercicio, siguiente_numero, creado_en)
                      SELECT gen_random_uuid(), empresa_id, %L, p, a, max(n) + 1, now() FROM (SELECT empresa_id, %s AS p, %s AS a, %s AS n FROM %I.%I WHERE %s) t
                      WHERE p IS NOT NULL GROUP BY empresa_id, p, a', d.tipo, d.prefijo, d.ejercicio, d.numero, d.esquema, d.tabla, d.cuales);
                  END IF;
                END LOOP;
              END;
            """;

        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            System.ArgumentNullException.ThrowIfNull(migrationBuilder);

            migrationBuilder.DropIndex(
                name: "ux_serie_empresa_tipo_ejercicio_prefijo",
                schema: "organizacion",
                table: "serie_numeracion");

            migrationBuilder.AddColumn<bool>(
                name: "activa",
                schema: "organizacion",
                table: "serie_numeracion",
                type: "boolean",
                nullable: false,
                defaultValue: true);

            migrationBuilder.AddColumn<string>(
                name: "inicios",
                schema: "organizacion",
                table: "serie_numeracion",
                type: "jsonb",
                nullable: false,
                defaultValueSql: "'[]'::jsonb");

            migrationBuilder.AddColumn<string>(
                name: "nombre",
                schema: "organizacion",
                table: "serie_numeracion",
                type: "character varying(80)",
                maxLength: 80,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<bool>(
                name: "reinicia_cada_anio",
                schema: "organizacion",
                table: "serie_numeracion",
                type: "boolean",
                nullable: false,
                defaultValue: true);

            migrationBuilder.AddColumn<bool>(
                name: "se_elige",
                schema: "organizacion",
                table: "serie_numeracion",
                type: "boolean",
                nullable: false,
                defaultValue: true);

            migrationBuilder.DropColumn(
                name: "ejercicio",
                schema: "organizacion",
                table: "serie_numeracion");

            migrationBuilder.DropColumn(
                name: "siguiente_numero",
                schema: "organizacion",
                table: "serie_numeracion");

            migrationBuilder.Sql(AlxorCore.Persistencia.RlsSql.ConTodasLasEmpresas(Tablas, Unificar));

            migrationBuilder.CreateIndex(
                name: "ux_serie_numeracion_empresa_tipo_prefijo",
                schema: "organizacion",
                table: "serie_numeracion",
                columns: new[] { "empresa_id", "tipo_documento", "prefijo" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            System.ArgumentNullException.ThrowIfNull(migrationBuilder);

            migrationBuilder.DropIndex(
                name: "ux_serie_numeracion_empresa_tipo_prefijo",
                schema: "organizacion",
                table: "serie_numeracion");

            migrationBuilder.DropColumn(
                name: "activa",
                schema: "organizacion",
                table: "serie_numeracion");

            migrationBuilder.DropColumn(
                name: "inicios",
                schema: "organizacion",
                table: "serie_numeracion");

            migrationBuilder.DropColumn(
                name: "nombre",
                schema: "organizacion",
                table: "serie_numeracion");

            migrationBuilder.DropColumn(
                name: "reinicia_cada_anio",
                schema: "organizacion",
                table: "serie_numeracion");

            migrationBuilder.DropColumn(
                name: "se_elige",
                schema: "organizacion",
                table: "serie_numeracion");

            migrationBuilder.AddColumn<int>(
                name: "ejercicio",
                schema: "organizacion",
                table: "serie_numeracion",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<long>(
                name: "siguiente_numero",
                schema: "organizacion",
                table: "serie_numeracion",
                type: "bigint",
                nullable: false,
                defaultValue: 0L);

            migrationBuilder.Sql(AlxorCore.Persistencia.RlsSql.ConTodasLasEmpresas(Tablas, Repartir));

            migrationBuilder.CreateIndex(
                name: "ux_serie_empresa_tipo_ejercicio_prefijo",
                schema: "organizacion",
                table: "serie_numeracion",
                columns: new[] { "empresa_id", "tipo_documento", "ejercicio", "prefijo" },
                unique: true);
        }
    }
}
