namespace AlxorCore.Inventario.Infraestructura;

/// <summary>
/// Traslado del stock «simple» de Catálogo (existencia_simple y su histórico movimiento_stock) al libro
/// único de existencias de Inventario. Lo ejecuta la migración <c>UnificarLibroExistencias</c>.
/// <list type="bullet">
/// <item>Artículos sin existencias en Inventario: su histórico pasa, movimiento a movimiento (fecha, tipo y
/// motivo), al almacén por defecto de su empresa, y su cantidad queda como existencia general de ese
/// almacén. Si el histórico no suma la cantidad (datos tocados a mano), un ajuste de cuadre lo deja dicho.
/// Si la empresa no tiene almacén activo propio ni compartido, se da de alta el «Almacén general».</item>
/// <item>Artículos con existencias en los dos libros: se conserva el inventario por almacenes, que es el que
/// sabe dónde está cada cosa, y si las cifras no coincidían se anota un ajuste de 0 con las dos para que se
/// revise con un recuento.</item>
/// </list>
/// Son sentencias PL/pgSQL para el bloque de <c>RlsSql.ConTodasLasEmpresas</c> con <see cref="Tablas"/>.
/// </summary>
public static class UnificacionStock
{
    public static readonly string[] Tablas =
    [
        "organizacion.empresa",
        "catalogo.existencia_simple",
        "catalogo.movimiento_stock",
        "inventario.almacen",
        "inventario.existencia",
        "inventario.movimiento_inventario",
    ];

    public const string Sentencias = """
          DECLARE
            emp record;
            alm uuid;
          BEGIN
            -- 1) Artículos con stock simple y sin existencias en Inventario.
            FOR emp IN
              SELECT DISTINCT es.empresa_id
                FROM catalogo.existencia_simple es
               WHERE NOT EXISTS (SELECT 1 FROM inventario.existencia e
                                  WHERE e.empresa_id = es.empresa_id AND e.producto_id = es.producto_id)
            LOOP
              -- Almacén por defecto: el primero activo propio por código y, si no, el compartido del grupo.
              alm := NULL;
              SELECT a.id INTO alm FROM inventario.almacen a
               WHERE a.empresa_id = emp.empresa_id AND a.activo
               ORDER BY a.codigo LIMIT 1;
              IF alm IS NULL THEN
                SELECT a.id INTO alm FROM inventario.almacen a
                  JOIN organizacion.empresa em ON em.id = emp.empresa_id
                 WHERE a.es_compartido AND a.grupo_id = em.grupo_id AND a.activo
                 ORDER BY a.codigo LIMIT 1;
              END IF;
              IF alm IS NULL THEN
                alm := gen_random_uuid();
                INSERT INTO inventario.almacen (id, empresa_id, grupo_id, es_compartido, codigo, nombre, activo)
                VALUES (alm, emp.empresa_id,
                        COALESCE((SELECT em.grupo_id FROM organizacion.empresa em WHERE em.id = emp.empresa_id), emp.empresa_id),
                        false, 'GEN-' || upper(substr(replace(emp.empresa_id::text, '-', ''), 1, 6)), 'Almacén general', true);
              END IF;

              -- El histórico, movimiento a movimiento.
              INSERT INTO inventario.movimiento_inventario
                     (id, empresa_id, producto_id, almacen_id, ubicacion_id, tipo, cantidad, fecha, motivo, referencia, lote, creado_en)
              SELECT gen_random_uuid(), m.empresa_id, m.producto_id, alm, NULL, m.tipo, m.cantidad,
                     (m.creado_en AT TIME ZONE 'Europe/Madrid')::date, m.motivo, NULL, NULL, m.creado_en
                FROM catalogo.movimiento_stock m
                JOIN catalogo.existencia_simple es ON es.empresa_id = m.empresa_id AND es.producto_id = m.producto_id
               WHERE m.empresa_id = emp.empresa_id
                 AND NOT EXISTS (SELECT 1 FROM inventario.existencia e
                                  WHERE e.empresa_id = es.empresa_id AND e.producto_id = es.producto_id);

              -- Ajuste de cuadre si el histórico no suma la cantidad.
              INSERT INTO inventario.movimiento_inventario
                     (id, empresa_id, producto_id, almacen_id, ubicacion_id, tipo, cantidad, fecha, motivo, referencia, lote, creado_en)
              SELECT gen_random_uuid(), es.empresa_id, es.producto_id, alm, NULL, 'Ajuste',
                     es.cantidad - COALESCE(h.suma, 0), (now() AT TIME ZONE 'Europe/Madrid')::date,
                     'Unificación del stock: cuadre con el stock de la ficha', NULL, NULL, now()
                FROM catalogo.existencia_simple es
                LEFT JOIN (SELECT producto_id, SUM(cantidad) AS suma FROM catalogo.movimiento_stock
                            WHERE empresa_id = emp.empresa_id GROUP BY producto_id) h ON h.producto_id = es.producto_id
               WHERE es.empresa_id = emp.empresa_id
                 AND es.cantidad <> COALESCE(h.suma, 0)
                 AND NOT EXISTS (SELECT 1 FROM inventario.existencia e
                                  WHERE e.empresa_id = es.empresa_id AND e.producto_id = es.producto_id);

              -- La cantidad, como existencia general del almacén (va la última: cierra el «sin existencias»).
              INSERT INTO inventario.existencia (id, empresa_id, producto_id, almacen_id, ubicacion_id, lote, cantidad)
              SELECT gen_random_uuid(), es.empresa_id, es.producto_id, alm, NULL, NULL, es.cantidad
                FROM catalogo.existencia_simple es
               WHERE es.empresa_id = emp.empresa_id
                 AND NOT EXISTS (SELECT 1 FROM inventario.existencia e
                                  WHERE e.empresa_id = es.empresa_id AND e.producto_id = es.producto_id);
            END LOOP;

            -- 2) Artículos con existencias en los dos libros que no coincidían: manda el inventario por
            --    almacenes; se anota la diferencia para revisarla con un recuento.
            INSERT INTO inventario.movimiento_inventario
                   (id, empresa_id, producto_id, almacen_id, ubicacion_id, tipo, cantidad, fecha, motivo, referencia, lote, creado_en)
            SELECT gen_random_uuid(), es.empresa_id, es.producto_id, inv.almacen_id, NULL, 'Ajuste', 0,
                   (now() AT TIME ZONE 'Europe/Madrid')::date,
                   left('Unificación del stock: se conserva el inventario por almacenes (' || trim_scale(inv.total)
                        || '); la ficha decía ' || trim_scale(es.cantidad) || '. Revisa con un recuento.', 200),
                   NULL, NULL, now()
              FROM catalogo.existencia_simple es
              JOIN (SELECT empresa_id, producto_id, SUM(cantidad) AS total, (array_agg(almacen_id ORDER BY cantidad DESC))[1] AS almacen_id
                      FROM inventario.existencia GROUP BY empresa_id, producto_id) inv
                ON inv.empresa_id = es.empresa_id AND inv.producto_id = es.producto_id
             WHERE es.cantidad <> inv.total
               AND NOT EXISTS (SELECT 1 FROM inventario.movimiento_inventario m
                                WHERE m.empresa_id = es.empresa_id AND m.producto_id = es.producto_id
                                  AND m.motivo LIKE 'Unificación del stock:%');
          END;
        """;
}
