namespace AlxorCore.Facturacion.Infraestructura;

/// <summary>
/// Relleno de datos de los presupuestos que se piden por partes, para las bases ya en uso. Hasta ahora un presupuesto pasaba entero a un solo pedido, y el
/// pedido guardaba de cuál venía; ahora cada línea del pedido guarda la suya. Se ejecuta desde la migración <c>PresupuestoPorPartes</c>, antes de quitar las
/// columnas viejas, con la RLS levantada para recorrer todas las empresas. Es idempotente.
/// <list type="number">
/// <item>Cada línea de esos pedidos se empareja con la del presupuesto de su mismo artículo y descripción; si hay varias iguales, por precio y cantidad.</item>
/// <item>De un pedido en marcha cuenta como tomado lo que pide; de uno cancelado, solo lo que llegó a salir.</item>
/// <item>Lo que un presupuesto convertido no tenía en su pedido queda cerrado: ya nadie lo esperaba. Se puede volver a abrir.</item>
/// </list>
/// </summary>
public static class RellenoPresupuestosPorPartes
{
    /// <summary>Tablas que el relleno lee o escribe (para levantar su RLS mientras corre).</summary>
    public static readonly string[] Tablas = ["facturacion.presupuesto", "facturacion.linea_presupuesto", "facturacion.pedido_venta", "facturacion.linea_pedido_venta"];

    /// <summary>Sentencias del relleno (van dentro de un bloque PL/pgSQL).</summary>
    public const string Sentencias = """
          -- 1) De qué línea del presupuesto sale cada una del pedido.
          WITH del_pedido AS (
              SELECT lp.id, p.presupuesto_origen_id AS presupuesto_id, coalesce(lp.producto_id::text, '') AS articulo, lower(btrim(lp.descripcion)) AS descripcion,
                     row_number() OVER (PARTITION BY lp.pedido_venta_id, coalesce(lp.producto_id::text, ''), lower(btrim(lp.descripcion)) ORDER BY lp.precio_unitario, lp.cantidad, lp.orden, lp.id) AS puesto
                FROM facturacion.linea_pedido_venta lp
                JOIN facturacion.pedido_venta p ON p.id = lp.pedido_venta_id
               WHERE p.presupuesto_origen_id IS NOT NULL
          ), del_presupuesto AS (
              SELECT l.id, l.presupuesto_id, coalesce(l.producto_id::text, '') AS articulo, lower(btrim(l.descripcion)) AS descripcion,
                     row_number() OVER (PARTITION BY l.presupuesto_id, coalesce(l.producto_id::text, ''), lower(btrim(l.descripcion)) ORDER BY l.precio_unitario, l.cantidad, l.orden, l.id) AS puesto
                FROM facturacion.linea_presupuesto l
          )
          UPDATE facturacion.linea_pedido_venta lp
             SET presupuesto_id = s.presupuesto_id, linea_presupuesto_id = s.id
            FROM del_pedido d
            JOIN del_presupuesto s USING (presupuesto_id, articulo, descripcion, puesto)
           WHERE lp.id = d.id
             AND lp.presupuesto_id IS NULL;

          -- De los que no se reconoce ninguna línea se conserva al menos de qué presupuesto venían.
          UPDATE facturacion.linea_pedido_venta lp
             SET presupuesto_id = p.presupuesto_origen_id
            FROM facturacion.pedido_venta p
           WHERE p.id = lp.pedido_venta_id
             AND p.presupuesto_origen_id IS NOT NULL
             AND NOT EXISTS (SELECT 1 FROM facturacion.linea_pedido_venta x WHERE x.pedido_venta_id = p.id AND x.presupuesto_id IS NOT NULL);

          -- 2) Lo que toma cada pedido, primero el que está en marcha, sin que entre todos pasen de lo que se ofreció y no se ha entregado directamente.
          WITH quiere AS (
              SELECT lp.id, l.id AS linea, greatest(l.cantidad - l.cantidad_servida, 0) AS hay,
                     CASE WHEN p.estado = 'Cancelado' THEN least(lp.cantidad, greatest(lp.cantidad_servida, lp.cantidad_facturada + lp.cantidad_sin_factura)) ELSE lp.cantidad END AS cantidad,
                     row_number() OVER (PARTITION BY l.id ORDER BY (pr.pedido_venta_id IS DISTINCT FROM p.id), p.creado_en, lp.id) AS puesto
                FROM facturacion.linea_pedido_venta lp
                JOIN facturacion.pedido_venta p ON p.id = lp.pedido_venta_id
                JOIN facturacion.linea_presupuesto l ON l.id = lp.linea_presupuesto_id
                JOIN facturacion.presupuesto pr ON pr.id = l.presupuesto_id
               WHERE p.presupuesto_origen_id = pr.id
                 AND pr.estado IN ('Borrador', 'Enviado', 'Aceptado')
                 AND pr.factura_id IS NULL
          ), toma AS (
              SELECT id, least(cantidad, greatest(hay - coalesce(sum(cantidad) OVER (PARTITION BY linea ORDER BY puesto ROWS BETWEEN UNBOUNDED PRECEDING AND 1 PRECEDING), 0), 0)) AS cantidad
                FROM quiere
          )
          UPDATE facturacion.linea_pedido_venta lp
             SET cantidad_presupuesto = t.cantidad
            FROM toma t
           WHERE lp.id = t.id;

          UPDATE facturacion.linea_presupuesto l
             SET cantidad_pedida = t.cantidad
            FROM (SELECT linea_presupuesto_id AS id, sum(cantidad_presupuesto) AS cantidad FROM facturacion.linea_pedido_venta WHERE linea_presupuesto_id IS NOT NULL GROUP BY linea_presupuesto_id) t
           WHERE l.id = t.id
             AND EXISTS (SELECT 1 FROM facturacion.pedido_venta p WHERE p.presupuesto_origen_id = l.presupuesto_id);

          -- 3) Lo que un presupuesto convertido no tenía en su pedido ya no se esperaba.
          UPDATE facturacion.linea_presupuesto l
             SET cantidad_cerrada = l.cantidad - l.cantidad_servida - l.cantidad_pedida, motivo_cerrada = 'No se incluyó en el pedido'
            FROM facturacion.presupuesto pr
           WHERE pr.id = l.presupuesto_id
             AND pr.estado = 'Aceptado'
             AND pr.pedido_venta_id IS NOT NULL
             AND l.cantidad > l.cantidad_servida + l.cantidad_pedida + l.cantidad_cerrada;

          -- Uno que se dejó pendiente al cancelar su pedido, pero del que ya se había entregado algo, está aceptado.
          UPDATE facturacion.presupuesto pr
             SET estado = 'Aceptado'
           WHERE pr.estado IN ('Borrador', 'Enviado')
             AND EXISTS (SELECT 1 FROM facturacion.linea_presupuesto l WHERE l.presupuesto_id = pr.id AND l.cantidad_pedida > 0);

          -- Los cargos de importe fijo se cobran con su pedido.
          UPDATE facturacion.presupuesto pr
             SET pedido_cargos_id = pr.pedido_venta_id
           WHERE pr.pedido_venta_id IS NOT NULL
             AND EXISTS (SELECT 1 FROM facturacion.linea_presupuesto l WHERE l.presupuesto_id = pr.id AND l.cantidad_pedida > 0);
        """;

    /// <summary>Al volver atrás, cada pedido vuelve a guardar un solo presupuesto y cada presupuesto un solo pedido: el primero de cada uno.</summary>
    public const string VueltaAtras = """
          UPDATE facturacion.pedido_venta p
             SET presupuesto_origen_id = (SELECT lp.presupuesto_id FROM facturacion.linea_pedido_venta lp WHERE lp.pedido_venta_id = p.id AND lp.presupuesto_id IS NOT NULL ORDER BY lp.orden, lp.id LIMIT 1)
           WHERE EXISTS (SELECT 1 FROM facturacion.linea_pedido_venta lp WHERE lp.pedido_venta_id = p.id AND lp.presupuesto_id IS NOT NULL);

          UPDATE facturacion.presupuesto pr
             SET pedido_venta_id = (SELECT p.id FROM facturacion.linea_pedido_venta lp JOIN facturacion.pedido_venta p ON p.id = lp.pedido_venta_id
                                     WHERE lp.presupuesto_id = pr.id AND lp.cantidad_presupuesto > 0 ORDER BY p.creado_en, p.id LIMIT 1)
           WHERE pr.estado = 'Aceptado'
             AND pr.factura_id IS NULL;
        """;
}
