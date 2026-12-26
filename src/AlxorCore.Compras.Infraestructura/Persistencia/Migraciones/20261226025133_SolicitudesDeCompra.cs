using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AlxorCore.Compras.Infraestructura.Persistencia.Migraciones
{
    /// <summary>La solicitud de compra se numera y dice quién, para cuándo y para qué; cada línea de pedido se liga a la línea solicitada.</summary>
    public partial class SolicitudesDeCompra : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            ArgumentNullException.ThrowIfNull(migrationBuilder);
            migrationBuilder.AddColumn<string>(
                name: "motivo_decision",
                schema: "compras",
                table: "solicitud_compra",
                type: "character varying(200)",
                maxLength: 200,
                nullable: true);

            migrationBuilder.AlterColumn<string>(
                name: "notas",
                schema: "compras",
                table: "solicitud_compra",
                type: "character varying(1000)",
                maxLength: 1000,
                nullable: true,
                oldClrType: typeof(string),
                oldType: "character varying(500)",
                oldMaxLength: 500,
                oldNullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "almacen_id",
                schema: "compras",
                table: "solicitud_compra",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "almacen_nombre",
                schema: "compras",
                table: "solicitud_compra",
                type: "character varying(200)",
                maxLength: 200,
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "centro_coste_id",
                schema: "compras",
                table: "solicitud_compra",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "decidida_en",
                schema: "compras",
                table: "solicitud_compra",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "decidida_por",
                schema: "compras",
                table: "solicitud_compra",
                type: "character varying(160)",
                maxLength: 160,
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "ejercicio",
                schema: "compras",
                table: "solicitud_compra",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<DateOnly>(
                name: "fecha",
                schema: "compras",
                table: "solicitud_compra",
                type: "date",
                nullable: false,
                defaultValue: new DateOnly(1, 1, 1));

            migrationBuilder.AddColumn<DateOnly>(
                name: "fecha_necesaria",
                schema: "compras",
                table: "solicitud_compra",
                type: "date",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "justificacion",
                schema: "compras",
                table: "solicitud_compra",
                type: "character varying(500)",
                maxLength: 500,
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "numero",
                schema: "compras",
                table: "solicitud_compra",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<string>(
                name: "serie",
                schema: "compras",
                table: "solicitud_compra",
                type: "character varying(10)",
                maxLength: 10,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<string>(
                name: "solicitante",
                schema: "compras",
                table: "solicitud_compra",
                type: "character varying(160)",
                maxLength: 160,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<Guid>(
                name: "solicitante_id",
                schema: "compras",
                table: "solicitud_compra",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "urgente",
                schema: "compras",
                table: "solicitud_compra",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<decimal>(
                name: "cantidad_cerrada",
                schema: "compras",
                table: "linea_solicitud",
                type: "numeric(14,3)",
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<decimal>(
                name: "factor_unidad",
                schema: "compras",
                table: "linea_solicitud",
                type: "numeric(18,6)",
                nullable: false,
                defaultValue: 1m);

            migrationBuilder.AddColumn<DateOnly>(
                name: "fecha_necesaria",
                schema: "compras",
                table: "linea_solicitud",
                type: "date",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "motivo_cerrada",
                schema: "compras",
                table: "linea_solicitud",
                type: "character varying(200)",
                maxLength: 200,
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "precio_estimado",
                schema: "compras",
                table: "linea_solicitud",
                type: "numeric(18,6)",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "producto_id",
                schema: "compras",
                table: "linea_solicitud",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "proveedor_id",
                schema: "compras",
                table: "linea_solicitud",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "proveedor_texto",
                schema: "compras",
                table: "linea_solicitud",
                type: "character varying(200)",
                maxLength: 200,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "unidad",
                schema: "compras",
                table: "linea_solicitud",
                type: "character varying(20)",
                maxLength: 20,
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "linea_solicitud_id",
                schema: "compras",
                table: "linea_pedido",
                type: "uuid",
                nullable: true);

            // Las que ya había: se numeran por orden en la serie general, su proveedor pasa a las líneas y cada línea de pedido se liga a la que pedía.
            migrationBuilder.Sql(AlxorCore.Persistencia.RlsSql.ConTodasLasEmpresas(["compras.solicitud_compra", "compras.pedido_compra"], """
                  UPDATE compras.solicitud_compra s SET fecha = n.fecha, ejercicio = extract(year FROM n.fecha), numero = n.numero, serie = 'SC', solicitante = 'Sin especificar',
                      motivo_decision = CASE WHEN s.estado = 'Rechazada' THEN left(s.notas, 200) END
                    FROM (SELECT id, fecha, row_number() OVER (PARTITION BY empresa_id, extract(year FROM fecha) ORDER BY creado_en, id) AS numero
                          FROM (SELECT id, empresa_id, creado_en, (creado_en AT TIME ZONE 'Europe/Madrid')::date AS fecha FROM compras.solicitud_compra) f) n
                    WHERE n.id = s.id;
                  UPDATE compras.linea_solicitud l SET proveedor_texto = nullif(btrim(s.proveedor_sugerido), '') FROM compras.solicitud_compra s WHERE s.id = l.solicitud_id;
                  UPDATE compras.linea_pedido lp SET linea_solicitud_id = m.linea_solicitud
                    FROM (SELECT DISTINCT ON (p.id) p.id, l.id AS linea_solicitud
                          FROM (SELECT x.id, pc.solicitud_origen_id AS solicitud, lower(btrim(x.descripcion)) AS que, row_number() OVER (PARTITION BY x.pedido_id, lower(btrim(x.descripcion)) ORDER BY x.orden, x.id) AS puesto
                                FROM compras.linea_pedido x JOIN compras.pedido_compra pc ON pc.id = x.pedido_id WHERE pc.solicitud_origen_id IS NOT NULL) p
                          JOIN (SELECT id, solicitud_id, lower(btrim(descripcion)) AS que, row_number() OVER (PARTITION BY solicitud_id, lower(btrim(descripcion)) ORDER BY orden, id) AS puesto
                                FROM compras.linea_solicitud) l ON l.solicitud_id = p.solicitud AND l.que = p.que AND l.puesto = p.puesto) m
                    WHERE m.id = lp.id;
                  -- Las que cambiaron de descripción al pedirlas, por su puesto entre las que quedan sin ligar.
                  UPDATE compras.linea_pedido lp SET linea_solicitud_id = m.linea_solicitud
                    FROM (SELECT p.id, l.id AS linea_solicitud
                          FROM (SELECT x.id, pc.solicitud_origen_id AS solicitud, row_number() OVER (PARTITION BY pc.solicitud_origen_id ORDER BY pc.numero, x.orden, x.id) AS puesto
                                FROM compras.linea_pedido x JOIN compras.pedido_compra pc ON pc.id = x.pedido_id WHERE pc.solicitud_origen_id IS NOT NULL AND x.linea_solicitud_id IS NULL) p
                          JOIN (SELECT y.id, y.solicitud_id, row_number() OVER (PARTITION BY y.solicitud_id ORDER BY y.orden, y.id) AS puesto FROM compras.linea_solicitud y
                                WHERE NOT EXISTS (SELECT 1 FROM compras.linea_pedido x WHERE x.linea_solicitud_id = y.id)) l ON l.solicitud_id = p.solicitud AND l.puesto = p.puesto) m
                    WHERE m.id = lp.id;
                  -- Una convertida estaba acabada: lo que no conste en su pedido no vuelve a quedar por pedir.
                  UPDATE compras.linea_solicitud l SET cantidad_cerrada = greatest(0, l.cantidad - coalesce(p.cantidad, 0)),
                      motivo_cerrada = CASE WHEN l.cantidad > coalesce(p.cantidad, 0) THEN (SELECT left('Pedida en ' || string_agg(coalesce(pc.serie, 'PC') || pc.ejercicio || '/' || lpad(pc.numero::text, greatest(5, length(pc.numero::text)), '0'), ', ' ORDER BY pc.fecha), 200)
                          FROM compras.pedido_compra pc WHERE pc.solicitud_origen_id = l.solicitud_id) END
                    FROM compras.solicitud_compra s, compras.linea_solicitud y
                      LEFT JOIN (SELECT x.linea_solicitud_id, sum((x.cantidad - x.cantidad_anulada) * x.factor_unidad) AS cantidad FROM compras.linea_pedido x JOIN compras.pedido_compra pc ON pc.id = x.pedido_id
                                 WHERE x.linea_solicitud_id IS NOT NULL AND pc.estado <> 'Cancelado' GROUP BY x.linea_solicitud_id) p ON p.linea_solicitud_id = y.id
                    WHERE s.id = l.solicitud_id AND y.id = l.id AND s.estado = 'Convertida';
                  UPDATE compras.solicitud_compra SET estado = 'Aprobada' WHERE estado = 'Convertida';
                """));

            migrationBuilder.DropColumn(
                name: "proveedor_sugerido",
                schema: "compras",
                table: "solicitud_compra");

            migrationBuilder.DropColumn(
                name: "solicitud_origen_id",
                schema: "compras",
                table: "pedido_compra");

            migrationBuilder.CreateIndex(
                name: "ux_solicitud_serie_numero",
                schema: "compras",
                table: "solicitud_compra",
                columns: new[] { "empresa_id", "serie", "ejercicio", "numero" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_linea_pedido_solicitud",
                schema: "compras",
                table: "linea_pedido",
                column: "linea_solicitud_id",
                filter: "linea_solicitud_id IS NOT NULL");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            ArgumentNullException.ThrowIfNull(migrationBuilder);
            migrationBuilder.DropIndex(
                name: "ux_solicitud_serie_numero",
                schema: "compras",
                table: "solicitud_compra");

            migrationBuilder.DropIndex(
                name: "ix_linea_pedido_solicitud",
                schema: "compras",
                table: "linea_pedido");

            migrationBuilder.AddColumn<string>(
                name: "proveedor_sugerido",
                schema: "compras",
                table: "solicitud_compra",
                type: "character varying(200)",
                maxLength: 200,
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "solicitud_origen_id",
                schema: "compras",
                table: "pedido_compra",
                type: "uuid",
                nullable: true);

            migrationBuilder.Sql(AlxorCore.Persistencia.RlsSql.ConTodasLasEmpresas(["compras.solicitud_compra", "compras.pedido_compra"], """
                  UPDATE compras.pedido_compra p SET solicitud_origen_id = o.solicitud_id
                    FROM (SELECT DISTINCT ON (lp.pedido_id) lp.pedido_id, l.solicitud_id FROM compras.linea_pedido lp JOIN compras.linea_solicitud l ON l.id = lp.linea_solicitud_id ORDER BY lp.pedido_id, lp.orden) o
                    WHERE o.pedido_id = p.id;
                  UPDATE compras.solicitud_compra s SET notas = left(s.notas, 500), proveedor_sugerido = (SELECT l.proveedor_texto FROM compras.linea_solicitud l WHERE l.solicitud_id = s.id AND l.proveedor_texto IS NOT NULL ORDER BY l.orden LIMIT 1),
                      estado = CASE s.estado WHEN 'PendienteAprobacion' THEN 'Borrador' WHEN 'Anulada' THEN 'Rechazada'
                        WHEN 'Aprobada' THEN CASE WHEN EXISTS (SELECT 1 FROM compras.pedido_compra p WHERE p.solicitud_origen_id = s.id) THEN 'Convertida' ELSE 'Aprobada' END ELSE s.estado END;
                """));

            migrationBuilder.DropColumn(
                name: "almacen_id",
                schema: "compras",
                table: "solicitud_compra");

            migrationBuilder.DropColumn(
                name: "almacen_nombre",
                schema: "compras",
                table: "solicitud_compra");

            migrationBuilder.DropColumn(
                name: "centro_coste_id",
                schema: "compras",
                table: "solicitud_compra");

            migrationBuilder.DropColumn(
                name: "decidida_en",
                schema: "compras",
                table: "solicitud_compra");

            migrationBuilder.DropColumn(
                name: "decidida_por",
                schema: "compras",
                table: "solicitud_compra");

            migrationBuilder.DropColumn(
                name: "ejercicio",
                schema: "compras",
                table: "solicitud_compra");

            migrationBuilder.DropColumn(
                name: "fecha",
                schema: "compras",
                table: "solicitud_compra");

            migrationBuilder.DropColumn(
                name: "fecha_necesaria",
                schema: "compras",
                table: "solicitud_compra");

            migrationBuilder.DropColumn(
                name: "justificacion",
                schema: "compras",
                table: "solicitud_compra");

            migrationBuilder.DropColumn(
                name: "numero",
                schema: "compras",
                table: "solicitud_compra");

            migrationBuilder.DropColumn(
                name: "serie",
                schema: "compras",
                table: "solicitud_compra");

            migrationBuilder.DropColumn(
                name: "motivo_decision",
                schema: "compras",
                table: "solicitud_compra");

            migrationBuilder.DropColumn(
                name: "solicitante",
                schema: "compras",
                table: "solicitud_compra");

            migrationBuilder.DropColumn(
                name: "solicitante_id",
                schema: "compras",
                table: "solicitud_compra");

            migrationBuilder.DropColumn(
                name: "urgente",
                schema: "compras",
                table: "solicitud_compra");

            migrationBuilder.DropColumn(
                name: "cantidad_cerrada",
                schema: "compras",
                table: "linea_solicitud");

            migrationBuilder.DropColumn(
                name: "factor_unidad",
                schema: "compras",
                table: "linea_solicitud");

            migrationBuilder.DropColumn(
                name: "fecha_necesaria",
                schema: "compras",
                table: "linea_solicitud");

            migrationBuilder.DropColumn(
                name: "motivo_cerrada",
                schema: "compras",
                table: "linea_solicitud");

            migrationBuilder.DropColumn(
                name: "precio_estimado",
                schema: "compras",
                table: "linea_solicitud");

            migrationBuilder.DropColumn(
                name: "producto_id",
                schema: "compras",
                table: "linea_solicitud");

            migrationBuilder.DropColumn(
                name: "proveedor_id",
                schema: "compras",
                table: "linea_solicitud");

            migrationBuilder.DropColumn(
                name: "proveedor_texto",
                schema: "compras",
                table: "linea_solicitud");

            migrationBuilder.DropColumn(
                name: "unidad",
                schema: "compras",
                table: "linea_solicitud");

            migrationBuilder.DropColumn(
                name: "linea_solicitud_id",
                schema: "compras",
                table: "linea_pedido");

            migrationBuilder.AlterColumn<string>(
                name: "notas",
                schema: "compras",
                table: "solicitud_compra",
                type: "character varying(500)",
                maxLength: 500,
                nullable: true,
                oldClrType: typeof(string),
                oldType: "character varying(1000)",
                oldMaxLength: 1000,
                oldNullable: true);
        }
    }
}
