namespace AlxorCore.Facturacion.Infraestructura;

/// <summary>
/// Relleno de datos de B0-10 (facturar lo entregado y presupuesto de un solo uso) para las bases ya en
/// uso. Se ejecuta una vez desde la migración <c>FacturacionPorEntregasYPresupuestoUnico</c>, con la RLS
/// levantada para recorrer todas las empresas. Es idempotente.
/// <list type="number">
/// <item>Pedidos cuya factura ya está anulada: vuelven a estar pendientes de facturar (antes la anulación
///   los dejaba «Facturado» para siempre). Igual con el presupuesto aceptado con esa factura y con el
///   proyecto facturado con ella.</item>
/// <item>Pedidos facturados: se anota lo que su factura facturó de cada línea (para poder deshacerlo si se
///   anula) y lo que salió con la propia factura se da por servido.</item>
/// <item>Presupuestos convertidos en pedido que seguían en borrador (se podían volver a convertir o
///   facturar): pasan a aceptados, enlazados a su primer pedido no cancelado.</item>
/// </list>
/// </summary>
public static class RellenoFacturacionPedidos
{
    /// <summary>Tablas que el relleno lee o escribe (para levantar su RLS mientras corre).</summary>
    public static readonly string[] Tablas =
    [
        "facturacion.factura", "facturacion.pedido_venta", "facturacion.linea_pedido_venta",
        "facturacion.facturacion_pedido_venta", "facturacion.presupuesto", "proyectos.proyecto",
    ];

    /// <summary>Sentencias del relleno (van dentro de un bloque PL/pgSQL).</summary>
    public const string Sentencias = """
          -- 1) Lo facturado con una factura ya anulada vuelve a estar pendiente.
          UPDATE facturacion.linea_pedido_venta lp
             SET cantidad_facturada = 0
            FROM facturacion.pedido_venta p
            JOIN facturacion.factura f ON f.id = p.factura_id
           WHERE lp.pedido_venta_id = p.id
             AND f.estado = 'Anulada'
             AND NOT EXISTS (SELECT 1 FROM facturacion.facturacion_pedido_venta x WHERE x.pedido_venta_id = p.id);

          UPDATE facturacion.pedido_venta p
             SET estado = CASE WHEN EXISTS (SELECT 1 FROM facturacion.linea_pedido_venta lp
                                             WHERE lp.pedido_venta_id = p.id AND lp.cantidad_servida > 0)
                               THEN 'Servido' ELSE 'Confirmado' END,
                 factura_id = NULL
            FROM facturacion.factura f
           WHERE f.id = p.factura_id
             AND f.estado = 'Anulada'
             AND p.estado <> 'Cancelado'
             AND NOT EXISTS (SELECT 1 FROM facturacion.facturacion_pedido_venta x WHERE x.pedido_venta_id = p.id);

          UPDATE facturacion.presupuesto pr
             SET estado = 'Borrador', factura_id = NULL
            FROM facturacion.factura f
           WHERE f.id = pr.factura_id
             AND f.estado = 'Anulada'
             AND pr.estado = 'Aceptado';

          IF to_regclass('proyectos.proyecto') IS NOT NULL THEN
            EXECUTE 'UPDATE proyectos.proyecto pr SET factura_id = NULL, importe_facturado = 0
                       FROM facturacion.factura f WHERE f.id = pr.factura_id AND f.estado = ''Anulada''';
          END IF;

          -- 2) Lo que facturó cada factura de pedido vigente; lo que no tenía albarán salió con ella.
          INSERT INTO facturacion.facturacion_pedido_venta
                 (id, pedido_venta_id, orden, factura_id, linea_pedido_id, cantidad, cantidad_servida_con_factura)
          SELECT gen_random_uuid(), p.id, 1, p.factura_id, lp.id, lp.cantidad_facturada,
                 GREATEST(lp.cantidad_facturada - LEAST(lp.cantidad_servida, lp.cantidad_facturada), 0)
            FROM facturacion.pedido_venta p
            JOIN facturacion.linea_pedido_venta lp ON lp.pedido_venta_id = p.id
           WHERE p.factura_id IS NOT NULL
             AND lp.cantidad_facturada > 0
             AND NOT EXISTS (SELECT 1 FROM facturacion.facturacion_pedido_venta x WHERE x.pedido_venta_id = p.id);

          UPDATE facturacion.linea_pedido_venta lp
             SET cantidad_servida = lp.cantidad_facturada
            FROM facturacion.pedido_venta p
           WHERE lp.pedido_venta_id = p.id
             AND p.factura_id IS NOT NULL
             AND lp.cantidad_servida < lp.cantidad_facturada;

          UPDATE facturacion.pedido_venta
             SET factura_cargos_id = factura_id
           WHERE factura_id IS NOT NULL
             AND factura_cargos_id IS NULL;

          -- 3) Presupuestos ya convertidos en pedido: aceptados (no se convierten ni se facturan otra vez).
          UPDATE facturacion.presupuesto pr
             SET estado = 'Aceptado',
                 pedido_venta_id = (SELECT p.id FROM facturacion.pedido_venta p
                                     WHERE p.presupuesto_origen_id = pr.id AND p.estado <> 'Cancelado'
                                     ORDER BY p.creado_en LIMIT 1)
           WHERE pr.estado = 'Borrador'
             AND EXISTS (SELECT 1 FROM facturacion.pedido_venta p
                          WHERE p.presupuesto_origen_id = pr.id AND p.estado <> 'Cancelado');
        """;
}
