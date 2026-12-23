namespace AlxorCore.Facturacion.Infraestructura;

/// <summary>
/// Relleno de los albaranes de venta que ya existían cuando empezaron a llevar precio y estado. Se ejecuta una vez desde la migración
/// <c>AlbaranesConPrecioYEstado</c>, con la RLS levantada para recorrer todas las empresas. Es idempotente.
/// <list type="number">
/// <item>Cada línea toma el precio, el descuento y el IVA de su línea del pedido.</item>
/// <item>Lo que las facturas del pedido facturaron de lo entregado se anota en sus albaranes, del más antiguo al más reciente.</item>
/// <item>De ahí sale el estado: facturado, en parte o sin facturar.</item>
/// </list>
/// </summary>
public static class RellenoAlbaranes
{
    /// <summary>Tablas que el relleno lee o escribe (para levantar su RLS mientras corre).</summary>
    public static readonly string[] Tablas = ["facturacion.albaran_venta", "facturacion.pedido_venta"];

    /// <summary>Sentencias del relleno (van dentro de un bloque PL/pgSQL).</summary>
    public const string Sentencias = """
          -- 1) Precio, descuento e IVA de la línea del pedido.
          UPDATE facturacion.albaran_venta SET contable_id = id WHERE contable_id = '00000000-0000-0000-0000-000000000000';

          UPDATE facturacion.linea_albaran_venta l
             SET pedido_id = a.pedido_id, precio_unitario = lp.precio_unitario, descuento = lp.descuento, codigo_iva = lp.codigo_iva
            FROM facturacion.albaran_venta a, facturacion.linea_pedido_venta lp
           WHERE a.id = l.albaran_venta_id AND lp.id = l.linea_pedido_id AND l.codigo_iva = '';

          UPDATE facturacion.linea_albaran_venta SET codigo_iva = 'IVA21' WHERE codigo_iva = '';

          -- 2) Lo facturado de cada línea del pedido, puesto en fila, se reparte entre sus entregas, también en fila.
          WITH entregado AS (
            SELECT l.id, l.albaran_venta_id, l.linea_pedido_id, SUM(l.cantidad) OVER w - l.cantidad AS desde, SUM(l.cantidad) OVER w AS hasta
              FROM facturacion.linea_albaran_venta l
              JOIN facturacion.albaran_venta a ON a.id = l.albaran_venta_id
             WHERE a.estado = ''
            WINDOW w AS (PARTITION BY l.linea_pedido_id ORDER BY a.fecha, a.numero, a.creado_en, l.orden, l.id)
          ), facturado AS (
            SELECT f.factura_id, f.linea_pedido_id, f.orden,
                   SUM(f.cantidad - f.cantidad_servida_con_factura) OVER w - (f.cantidad - f.cantidad_servida_con_factura) AS desde,
                   SUM(f.cantidad - f.cantidad_servida_con_factura) OVER w AS hasta
              FROM facturacion.facturacion_pedido_venta f
             WHERE f.cantidad > f.cantidad_servida_con_factura
            WINDOW w AS (PARTITION BY f.linea_pedido_id ORDER BY f.orden, f.id)
          ), reparto AS (
            SELECT e.albaran_venta_id, e.id AS linea_albaran_id, f.factura_id, MIN(f.orden) AS orden,
                   SUM(LEAST(e.hasta, f.hasta) - GREATEST(e.desde, f.desde)) AS cantidad
              FROM entregado e
              JOIN facturado f ON f.linea_pedido_id = e.linea_pedido_id AND f.desde < e.hasta AND e.desde < f.hasta
             GROUP BY e.albaran_venta_id, e.id, f.factura_id
          )
          INSERT INTO facturacion.facturacion_albaran_venta (id, albaran_venta_id, orden, factura_id, linea_albaran_id, cantidad)
          SELECT gen_random_uuid(), r.albaran_venta_id, DENSE_RANK() OVER (PARTITION BY r.albaran_venta_id ORDER BY r.orden, r.factura_id), r.factura_id, r.linea_albaran_id, r.cantidad
            FROM reparto r;

          UPDATE facturacion.linea_albaran_venta l
             SET cantidad_facturada = f.cantidad
            FROM (SELECT linea_albaran_id, SUM(cantidad) AS cantidad FROM facturacion.facturacion_albaran_venta GROUP BY linea_albaran_id) f
           WHERE f.linea_albaran_id = l.id;

          -- 3) El estado que sale de ello.
          UPDATE facturacion.albaran_venta a
             SET estado = CASE
                   WHEN NOT EXISTS (SELECT 1 FROM facturacion.linea_albaran_venta l WHERE l.albaran_venta_id = a.id AND l.cantidad_facturada < l.cantidad) THEN 'Facturado'
                   WHEN EXISTS (SELECT 1 FROM facturacion.linea_albaran_venta l WHERE l.albaran_venta_id = a.id AND l.precio_unitario IS NULL) THEN 'PendienteValorar'
                   WHEN EXISTS (SELECT 1 FROM facturacion.linea_albaran_venta l WHERE l.albaran_venta_id = a.id AND l.cantidad_facturada > 0) THEN 'FacturadoParcial'
                   ELSE 'PendienteFacturar' END
           WHERE a.estado = '';
        """;
}
