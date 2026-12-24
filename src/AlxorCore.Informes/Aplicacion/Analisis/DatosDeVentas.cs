using AlxorCore.Facturacion.Dominio;
using static AlxorCore.Informes.Aplicacion.Analisis.FichasDeAnalisis;

namespace AlxorCore.Informes.Aplicacion.Analisis;

/// <summary>Los orígenes de datos de Ventas: facturación, albaranes, pedidos, presupuestos y devoluciones. Los importes van en euros y sin IVA.</summary>
internal static class DatosDeVentas
{
    private const string Area = "ventas";
    private const string Documento = "Documento";
    private const string Unidades = "Unidades";
    private const string Recuentos = "Recuentos";
    private const string Resultado = "Resultado";

    // Un importe de una línea, con su descuento, en euros. El cambio del documento son los euros de una unidad de su divisa.
    private static string Importe(string cantidad, string documento, string linea = "l") =>
        $"round(round({cantidad} * coalesce({linea}.precio_unitario, 0) * (1 - coalesce({linea}.descuento, 0) / 100), 2) * {documento}.cambio, 2)";

    // «PV2026/00012», como lo escriben los documentos.
    private static string Numero(string doc, string ejercicio) =>
        $"CASE WHEN coalesce({doc}.serie, '') = '' THEN {doc}.numero::text ELSE {doc}.serie || {ejercicio} || '/' || lpad({doc}.numero::text, greatest(5, length({doc}.numero::text)), '0') END";

    private static string Porcentaje(string parte, string total) => $"round(100 * {parte} / nullif({total}, 0), 2)";

    /// <summary>Un tanto por ciento de cantidades, cada una por lo que vale: kilos, horas y unidades no se pueden sumar. Lo que no tiene precio, por cantidades.</summary>
    private static string PorImporte(string parte, string total) =>
        $"coalesce({Porcentaje($"sum(({parte}) * x.importe / nullif(x.pedida, 0))", $"sum(({total}) * x.importe / nullif(x.pedida, 0))")}, {Porcentaje($"sum({parte})", $"sum({total})")})";

    public static IReadOnlyList<DatosAnalisis> Todos { get; } = [Facturacion(), Albaranes(), Pedidos(), Presupuestos(), Devoluciones()];

    /// <summary>
    /// Las líneas de las facturas, con el mismo criterio que los demás informes de ventas: no están las anuladas, ni las que se dan a cambio de tickets
    /// ya contados, ni las que solo recuperan el IVA de un impago; y una rectificativa por sustitución resta lo de la factura a la que sustituye. Un
    /// concepto de una línea va con el artículo de su línea.
    /// </summary>
    private static DatosAnalisis Facturacion()
    {
        const string facturas = "count(DISTINCT x.documento_id) FILTER (WHERE x.signo = 1 AND x.tipo_factura <> 'Rectificativa')";
        const string comision = "coalesce(x.comision, round(x.base * co.comision_porcentaje / 100, 2), 0)";
        var kilos = Kilos("x.cantidad");
        return new DatosAnalisis(
            "ventas", "Ventas", Area,
            """
            (SELECT f.id AS documento_id, f.numero_completo AS documento, f.fecha_emision, coalesce(f.fecha_operacion, f.fecha_emision) AS fecha_operacion,
                    f.tipo_factura, f.prefijo AS serie, f.causa_rectificacion, v.signo,
                    CASE WHEN cj.id IS NULL THEN o.cliente_id ELSE cj.cliente_id END AS cliente_id, CASE WHEN cj.id IS NULL THEN o.cliente_nombre ELSE cj.cliente_nombre END AS cliente_nombre,
                    coalesce(l.entregado_a_id, cj.cliente_id, o.cliente_id) AS otro_cliente_id, coalesce(l.entregado_a_nombre, cj.cliente_nombre, o.cliente_nombre) AS otro_cliente_nombre,
                    coalesce(cj.cliente_provincia, o.cliente_provincia) AS provincia, coalesce(cj.cliente_poblacion, o.cliente_poblacion) AS poblacion, coalesce(cj.pais, o.pais) AS pais,
                    CASE WHEN o.comercial_id IS NOT NULL OR o.comision_congelada THEN o.comercial_id ELSE cc.comercial_id END AS comercial_id, o.comercial_nombre,
                    o.almacen_id, o.transportista_id, o.transportista_nombre, o.forma_pago_id, o.forma_pago_nombre, o.divisa, o.actividad_negocio_id AS actividad_id, tc.caja_id,
                    coalesce(o.centro_coste_id, CASE WHEN jsonb_array_length(o.reparto_centros) = 1 AND (o.reparto_centros -> 0 ->> 'base')::numeric = o.base_imponible
                        THEN (o.reparto_centros -> 0 ->> 'centroCosteId')::uuid END) AS centro_id, o.reparto_centros AS centros,
                    CASE WHEN tc.id IS NOT NULL OR o.mostrador IS NOT NULL THEN 'Mostrador' WHEN o.factura_recurrente_id IS NOT NULL THEN 'Periodica' WHEN l.albaran_id IS NOT NULL THEN 'Albaran'
                        WHEN l.pedido_id IS NOT NULL THEN 'Pedido' WHEN l.presupuesto_id IS NOT NULL OR o.presupuesto_id IS NOT NULL THEN 'Presupuesto' ELSE 'Directa' END AS origen,
                    coalesce(m.producto_id, l.producto_id) AS producto_id, nullif(trim(coalesce(m.descripcion, l.descripcion)), '') AS descripcion, l.descripcion AS detalle, l.codigo_iva,
                    CASE WHEN l.es_impuesto_plastico THEN 'Plastico' WHEN l.calculo_cargo IS NOT NULL THEN 'Concepto' WHEN l.producto_id IS NOT NULL THEN 'Articulo' ELSE 'Libre' END AS tipo_linea,
                    coalesce(l.pedido_numero, m.pedido_numero) AS pedido, coalesce(l.albaran_numero, m.albaran_numero) AS albaran, coalesce(l.su_referencia, o.referencia) AS referencia,
                    CASE WHEN l.es_impuesto_plastico OR l.calculo_cargo IS NOT NULL THEN 0 ELSE v.signo * l.cantidad END AS cantidad, l.precio_unitario, l.descuento,
                    l.kilos_por_unidad, l.unidades_por_bulto, l.unidades_por_pale, v.signo * round(l.cantidad * l.precio_unitario, 2) AS bruto, v.signo * l.base AS base,
                    v.signo * l.cuota_iva AS cuota, v.signo * coalesce(l.cuota_recargo, 0) AS recargo, v.signo * round(l.cantidad * coalesce(l.coste_unitario, 0), 2) AS coste,
                    CASE WHEN o.comision_congelada THEN v.signo * CASE WHEN l.sin_comision THEN 0 ELSE coalesce(round((l.base
                        - round(round(l.cantidad * coalesce(sc.importe, 0) * (1 - l.descuento / 100), 2) * coalesce(l.base / nullif(l.base_divisa, 0), 1), 2)) * l.porcentaje_comision / 100, 2), 0) END END AS comision
             FROM facturacion.factura f
             CROSS JOIN LATERAL (VALUES (f.id, 1), (CASE WHEN f.metodo_rectificacion = 'Sustitucion' THEN f.rectifica_factura_id END, -1)) v (factura_id, signo)
             JOIN facturacion.factura o ON o.id = v.factura_id
             JOIN facturacion.linea_factura l ON l.factura_id = o.id
             LEFT JOIN facturacion.linea_factura m ON m.id = l.cargo_de_linea_id
             LEFT JOIN facturacion.factura cj ON cj.id = o.canjeada_en_id
             LEFT JOIN tesoreria.turno_caja tc ON tc.id = o.turno_caja_id
             LEFT JOIN terceros.cliente cc ON cc.id = o.cliente_id
             LEFT JOIN LATERAL (SELECT sum((e ->> 'porUnidad')::numeric) AS importe FROM jsonb_array_elements(l.cargos) e WHERE (e ->> 'destino')::int = 2 AND (e ->> 'sinComision')::boolean) sc ON true
             WHERE f.empresa_id = @empresa AND f.estado <> 'Anulada' AND NOT f.es_canje AND coalesce(f.causa_rectificacion, '') NOT IN ('Concurso', 'Impago')) x
            """ + Uniones,
            [new("emision", "Fecha de factura", "x.fecha_emision"), new("operacion", "Fecha de operación", "x.fecha_operacion")],
            [
                .. Cliente("Destinatario", "r"),
                .. Articulo,
                new("tipo_linea", "Tipo de línea", "Artículo", "x.tipo_linea",
                    Escribir: Nombres(("Articulo", "Artículo"), ("Concepto", "Concepto adicional"), ("Plastico", "Impuesto del plástico"), ("Libre", "Línea sin artículo"))),
                new("concepto", "Concepto adicional", "Artículo", "CASE WHEN x.tipo_linea = 'Concepto' THEN x.detalle END"),
                new("documento", "Factura", Documento, "x.documento", EnOrden: true),
                new("tipo_documento", "Tipo de factura", Documento, "x.tipo_factura", Escribir: Nombres(("Ordinaria", "Factura"), ("Simplificada", "Factura simplificada"))),
                new("serie", "Serie", Documento, "x.serie"),
                new("causa", "Causa de rectificación", Documento, "x.causa_rectificacion", Escribir: c => Enum.TryParse<CausaRectificacion>(c, out var causa) ? ReglasRectificacion.Nombre(causa) : c),
                new("origen", "Procedencia", Documento, "x.origen", Escribir: Nombres(("Mostrador", "Venta de mostrador"), ("Periodica", "Factura periódica"), ("Albaran", "Albarán"), ("Directa", "Factura directa"))),
                new("pedido", "Pedido", Documento, "x.pedido", EnOrden: true),
                new("albaran", "Albarán", Documento, "x.albaran", EnOrden: true),
                new("referencia", "Referencia del cliente", Documento, "x.referencia"),
                new("iva", "Tipo de IVA", Documento, "x.codigo_iva", Maestro: new("catalogo.tipo_iva", null, Clave: "codigo")),
                new("caja", "Caja", Documento, "x.caja_id", Maestro: new("tesoreria.caja")),
                .. Condiciones($"coalesce(x.centro_id, CASE WHEN x.centros @> jsonb_build_array(jsonb_build_object('centroCosteId', {CentroDelArticulo})) THEN {CentroDelArticulo} END)"),
                .. Logistica,
            ],
            [
                new("base", "Base imponible", "sum(x.base)"),
                new("mercancia", "Artículos", "sum(x.base) FILTER (WHERE x.tipo_linea IN ('Articulo', 'Libre'))"),
                new("conceptos", "Conceptos adicionales", "sum(x.base) FILTER (WHERE x.tipo_linea = 'Concepto')"),
                new("plastico", "Impuesto del plástico", "sum(x.base) FILTER (WHERE x.tipo_linea = 'Plastico')"),
                new("bruto", "Importe bruto", "sum(x.bruto)"),
                new("descuento", "Descuentos", "sum(x.bruto - x.base)"),
                new("descuento_pct", "Descuento %", Porcentaje("sum(x.bruto - x.base)", "sum(x.bruto)"), FormatoDato.Porcentaje, false),
                new("cuota", "Cuota de IVA", "sum(x.cuota)"),
                new("recargo", "Recargo de equivalencia", "sum(x.recargo)"),
                new("total", "Total con impuestos", "sum(x.base + x.cuota + x.recargo)"),
                new("coste", "Coste", "sum(x.coste)", Grupo: Resultado),
                new("margen", "Margen", "sum(x.base - x.coste)", Grupo: Resultado),
                new("margen_pct", "Margen %", Porcentaje("sum(x.base - x.coste)", "sum(x.base)"), FormatoDato.Porcentaje, false, Resultado),
                new("margen_coste", "Margen sobre coste %", Porcentaje("sum(x.base - x.coste)", "sum(x.coste)"), FormatoDato.Porcentaje, false, Resultado),
                new("comision", "Comisión", $"sum({comision})", Grupo: Resultado),
                new("margen_neto", "Margen después de comisión", $"sum(x.base - x.coste - {comision})", Grupo: Resultado),
                new("cantidad", "Cantidad", "sum(x.cantidad)", FormatoDato.Cantidad, Grupo: Unidades),
                new("kilos", "Kilos", $"sum({kilos})", FormatoDato.Cantidad, Grupo: Unidades),
                new("bultos", "Bultos", $"sum({Bultos("x.cantidad")})", FormatoDato.Cantidad, Grupo: Unidades),
                new("pales", "Palés", "round(sum(x.cantidad / nullif(x.unidades_por_pale, 0)), 2)", FormatoDato.Cantidad, Grupo: Unidades),
                new("precio_medio", "Precio medio", "round(sum(x.base) / nullif(sum(x.cantidad), 0), 4)", FormatoDato.Precio, false, Unidades),
                new("precio_kilo", "Precio por kilo", $"round(sum(x.base) FILTER (WHERE x.cantidad <> 0) / nullif(sum({kilos}), 0), 4)", FormatoDato.Precio, false, Unidades),
                new("margen_kilo", "Margen por kilo", $"round(sum(x.base - x.coste) FILTER (WHERE x.cantidad <> 0) / nullif(sum({kilos}), 0), 4)", FormatoDato.Precio, false, Unidades),
                new("facturas", "Facturas", facturas, FormatoDato.Entero, false, Recuentos),
                new("rectificativas", "Rectificativas", "count(DISTINCT x.documento_id) FILTER (WHERE x.tipo_factura = 'Rectificativa')", FormatoDato.Entero, false, Recuentos),
                new("factura_media", "Importe medio por factura", $"round(sum(x.base) / nullif({facturas}, 0), 2)", FormatoDato.Importe, false, Recuentos),
                new("clientes", "Clientes", "count(DISTINCT coalesce(x.cliente_id::text, x.cliente_nombre))", FormatoDato.Entero, false, Recuentos),
                new("articulos", "Artículos distintos", "count(DISTINCT x.producto_id)", FormatoDato.Entero, false, Recuentos),
                new("lineas", "Líneas", "count(*) FILTER (WHERE x.signo = 1)", FormatoDato.Entero, Grupo: Recuentos),
            ],
            [
                new("Factura", "x.documento"),
                new("Fecha", "x.fecha_emision", FormatoDato.Fecha),
                new("Cliente", "coalesce(c.nombre, x.cliente_nombre)"),
                new("Código", "p.referencia"),
                new("Descripción", "x.detalle"),
                new("Cantidad", "x.cantidad", FormatoDato.Cantidad, true),
                new("Precio", "x.precio_unitario", FormatoDato.Precio),
                new("Descuento %", "x.descuento", FormatoDato.Porcentaje),
                new("Base imponible", "x.base", FormatoDato.Importe, true),
                new("Coste", "x.coste", FormatoDato.Importe, true),
                new("Margen", "x.base - x.coste", FormatoDato.Importe, true),
            ],
            "facturas", "x.documento_id");
    }

    /// <summary>Lo entregado, con su precio y su coste, se haya facturado o no.</summary>
    private static DatosAnalisis Albaranes() => new(
        "albaranes", "Albaranes", Area,
        $"""
        (SELECT a.id AS documento_id, {Numero("a", "extract(year FROM a.fecha)::int")} AS documento, a.fecha, coalesce(a.fecha_salida, a.fecha) AS fecha_salida, a.serie, a.estado, a.referencia, a.portes, a.divisa,
                a.cliente_id, a.cliente_nombre, coalesce(a.facturar_a_id, a.cliente_id) AS otro_cliente_id, coalesce(a.facturar_a_nombre, a.cliente_nombre) AS otro_cliente_nombre,
                NULL::text AS provincia, NULL::text AS poblacion, NULL::text AS pais, a.comercial_id, a.comercial_nombre, a.almacen_id, a.transportista_id, a.transportista_nombre, a.forma_pago_id, a.forma_pago_nombre,
                NULL::uuid AS actividad_id, a.centro_coste_id AS centro_id, l.producto_id, nullif(trim(l.descripcion), '') AS descripcion, l.lote, l.codigo_iva,
                CASE WHEN pv.id IS NOT NULL THEN {Numero("pv", "pv.ejercicio")} END AS pedido, l.cantidad, l.precio_unitario, l.descuento, l.kilos_por_unidad, l.unidades_por_bulto, l.unidades_por_pale, l.cantidad_devuelta AS devuelta,
                {Importe("l.cantidad", "a")} AS importe, round(l.cantidad * (coalesce(l.coste_unitario, 0) + coalesce(sc.importe, 0) * a.cambio), 2) AS coste, {Importe("least(l.cantidad, l.cantidad_facturada)", "a")} AS facturado,
                {Importe("l.cantidad_devuelta", "a")} AS importe_devuelto,
                CASE WHEN a.estado IN ('PendienteValorar', 'PendienteFacturar', 'FacturadoParcial')
                    THEN {Importe("greatest(0, l.cantidad - l.cantidad_facturada - greatest(0, l.cantidad_devuelta - l.cantidad_abonada))", "a")} ELSE 0 END AS pendiente
         FROM facturacion.albaran_venta a
         JOIN facturacion.linea_albaran_venta l ON l.albaran_venta_id = a.id
         LEFT JOIN facturacion.pedido_venta pv ON pv.id = coalesce(l.pedido_id, a.pedido_id)
         LEFT JOIN LATERAL (SELECT sum((e ->> 'porUnidad')::numeric) AS importe FROM jsonb_array_elements(l.cargos) e WHERE (e ->> 'destino')::int = 3) sc ON true
         WHERE a.empresa_id = @empresa AND a.estado <> 'Anulado') x
        """ + Uniones,
        [new("fecha", "Fecha del albarán", "x.fecha"), new("salida", "Fecha de salida", "x.fecha_salida")],
        [
            .. Cliente("Facturar a", "c"),
            .. Articulo,
            new("documento", "Albarán", Documento, "x.documento", EnOrden: true),
            new("estado", "Situación", Documento, "x.estado",
                Escribir: Nombres(("PendienteValorar", "Sin valorar"), ("PendienteFacturar", "Pendiente de facturar"), ("FacturadoParcial", "Facturado en parte"), ("SinFactura", "Cerrado sin factura"))),
            new("serie", "Serie", Documento, "x.serie"),
            new("pedido", "Pedido", Documento, "x.pedido", EnOrden: true),
            new("referencia", "Referencia del cliente", Documento, "x.referencia"),
            .. Condiciones($"coalesce(x.centro_id, {CentroDelArticulo})"),
            .. Logistica,
            new("portes", "Portes", "Logística", "x.portes"),
            new("lote", "Lote", "Logística", "x.lote"),
        ],
        [
            new("importe", "Importe", "sum(x.importe)"),
            new("facturado", "Facturado", "sum(x.facturado)"),
            new("pendiente", "Pendiente de facturar", "sum(x.pendiente)"),
            new("importe_devuelto", "Importe devuelto", "sum(x.importe_devuelto)"),
            new("coste", "Coste", "sum(x.coste)", Grupo: Resultado),
            new("margen", "Margen", "sum(x.importe - x.coste) FILTER (WHERE x.precio_unitario IS NOT NULL)", Grupo: Resultado),
            new("margen_pct", "Margen %", Porcentaje("sum(x.importe - x.coste) FILTER (WHERE x.precio_unitario IS NOT NULL)", "sum(x.importe)"), FormatoDato.Porcentaje, false, Resultado),
            new("cantidad", "Cantidad", "sum(x.cantidad)", FormatoDato.Cantidad, Grupo: Unidades),
            new("devuelta", "Cantidad devuelta", "sum(x.devuelta)", FormatoDato.Cantidad, Grupo: Unidades),
            new("kilos", "Kilos", $"sum({Kilos("x.cantidad")})", FormatoDato.Cantidad, Grupo: Unidades),
            new("bultos", "Bultos", $"sum({Bultos("x.cantidad")})", FormatoDato.Cantidad, Grupo: Unidades),
            new("pales", "Palés", "round(sum(x.cantidad / nullif(x.unidades_por_pale, 0)), 2)", FormatoDato.Cantidad, Grupo: Unidades),
            new("precio_medio", "Precio medio", "round(sum(x.importe) / nullif(sum(x.cantidad) FILTER (WHERE x.precio_unitario IS NOT NULL), 0), 4)", FormatoDato.Precio, false, Unidades),
            new("albaranes", "Albaranes", "count(DISTINCT x.documento_id)", FormatoDato.Entero, false, Recuentos),
            new("kilos_albaran", "Kilos por albarán", $"round(sum({Kilos("x.cantidad")}) / nullif(count(DISTINCT x.documento_id), 0), 2)", FormatoDato.Cantidad, false, Recuentos),
            new("clientes", "Clientes", "count(DISTINCT x.cliente_id)", FormatoDato.Entero, false, Recuentos),
            new("articulos", "Artículos distintos", "count(DISTINCT x.producto_id)", FormatoDato.Entero, false, Recuentos),
            new("sin_precio", "Líneas sin precio", "count(*) FILTER (WHERE x.precio_unitario IS NULL)", FormatoDato.Entero, Grupo: Recuentos),
        ],
        [
            new("Albarán", "x.documento"),
            new("Fecha", "x.fecha", FormatoDato.Fecha),
            new("Cliente", "coalesce(c.nombre, x.cliente_nombre)"),
            new("Código", "p.referencia"),
            new("Descripción", "x.descripcion"),
            new("Lote", "x.lote"),
            new("Cantidad", "x.cantidad", FormatoDato.Cantidad, true),
            new("Precio", "x.precio_unitario", FormatoDato.Precio),
            new("Descuento %", "x.descuento", FormatoDato.Porcentaje),
            new("Importe", "x.importe", FormatoDato.Importe, true),
            new("Pendiente de facturar", "x.pendiente", FormatoDato.Importe, true),
        ],
        "albaranes", "x.documento_id");

    /// <summary>La cartera de pedidos: lo pedido, lo servido y lo que falta, con el nivel de servicio. Los borradores no están.</summary>
    private static DatosAnalisis Pedidos() => new(
        "pedidos", "Pedidos", Area,
        $"""
        (SELECT q.*, {Importe("q.pedida", "q", "q")} AS importe, {Importe("q.servida", "q", "q")} AS importe_servido,
                {Importe("q.pendiente", "q", "q")} AS importe_pendiente, {Importe("q.anulada", "q", "q")} AS importe_anulado,
                {Importe("q.por_facturar", "q", "q")} AS importe_por_facturar
         FROM (SELECT a.id AS documento_id, {Numero("a", "a.ejercicio")} AS documento, a.fecha, a.fecha_entrega, a.serie, a.estado, a.referencia, a.portes, a.divisa, a.cambio, a.urgente, a.via,
                      a.cliente_id, a.cliente_nombre, coalesce(a.facturar_a_id, a.cliente_id) AS otro_cliente_id, coalesce(a.facturar_a_nombre, a.cliente_nombre) AS otro_cliente_nombre,
                      NULL::text AS provincia, NULL::text AS poblacion, NULL::text AS pais, a.comercial_id, a.comercial_nombre, a.almacen_id, a.transportista_id, a.transportista_nombre, a.forma_pago_id, a.forma_pago_nombre,
                      NULL::uuid AS actividad_id, a.centro_coste_id AS centro_id, l.producto_id, nullif(trim(l.descripcion), '') AS descripcion, l.precio_unitario, l.descuento,
                      l.kilos_por_unidad, l.unidades_por_bulto, l.unidades_por_pale, l.cantidad AS pedida, l.cantidad_servida AS servida,
                      CASE WHEN a.estado = 'Cancelado' THEN greatest(0, l.cantidad - l.cantidad_servida) ELSE l.cantidad_anulada END AS anulada,
                      CASE WHEN a.estado = 'Cancelado' THEN 0 ELSE greatest(0, l.cantidad - l.cantidad_servida - l.cantidad_anulada) END AS pendiente,
                      CASE WHEN a.estado = 'Cancelado' THEN 0 ELSE greatest(0, l.cantidad - l.cantidad_anulada - l.cantidad_facturada - l.cantidad_sin_factura) END AS por_facturar,
                      e.entregada, e.en_plazo, e.dias
               FROM facturacion.pedido_venta a
               JOIN facturacion.linea_pedido_venta l ON l.pedido_venta_id = a.id
               LEFT JOIN LATERAL (
                   SELECT sum(la.cantidad) FILTER (WHERE a.fecha_entrega IS NOT NULL) AS entregada, sum(la.cantidad) FILTER (WHERE coalesce(av.fecha_llegada, av.fecha) <= a.fecha_entrega) AS en_plazo,
                          sum(la.cantidad * (av.fecha - a.fecha)) / nullif(sum(la.cantidad), 0) AS dias
                   FROM facturacion.linea_albaran_venta la JOIN facturacion.albaran_venta av ON av.id = la.albaran_venta_id
                   WHERE la.pedido_id = a.id AND la.linea_pedido_id = l.id AND av.estado <> 'Anulado') e ON true
               WHERE a.empresa_id = @empresa AND a.estado <> 'Borrador') q) x
        """ + Uniones,
        [new("fecha", "Fecha del pedido", "x.fecha"), new("entrega", "Fecha de entrega", "x.fecha_entrega", Prevista: true)],
        [
            .. Cliente("Facturar a", "c"),
            .. Articulo,
            new("documento", "Pedido", Documento, "x.documento", EnOrden: true),
            new("estado", "Situación", Documento, "CASE WHEN x.estado IN ('Confirmado', 'Servido') AND x.pendiente > 0 THEN CASE WHEN x.fecha_entrega < @hoy THEN 'Retraso' ELSE 'Pendiente' END WHEN x.estado = 'Cancelado' THEN 'Cancelado' ELSE 'Servida' END",
                Escribir: Nombres(("Retraso", "Pendiente con retraso"), ("Pendiente", "Pendiente de servir"), ("Servida", "Servido"))),
            new("serie", "Serie", Documento, "x.serie"),
            new("via", "Vía de entrada", Documento, "x.via", Escribir: Nombres(("Telefono", "Teléfono"), ("Email", "Correo electrónico"))),
            new("urgente", "Urgente", Documento, "CASE WHEN x.urgente THEN 'Sí' ELSE 'No' END"),
            new("referencia", "Referencia del cliente", Documento, "x.referencia"),
            .. Condiciones($"coalesce(x.centro_id, {CentroDelArticulo})"),
            .. Logistica,
            new("portes", "Portes", "Logística", "x.portes"),
        ],
        [
            new("importe", "Importe pedido", "sum(x.importe)"),
            new("servido", "Importe servido", "sum(x.importe_servido)"),
            new("pendiente", "Pendiente de servir", "sum(x.importe_pendiente)"),
            new("por_facturar", "Pendiente de facturar", "sum(x.importe_por_facturar)"),
            new("anulado", "Importe anulado", "sum(x.importe_anulado)"),
            new("cantidad", "Cantidad pedida", "sum(x.pedida)", FormatoDato.Cantidad, Grupo: Unidades),
            new("cantidad_servida", "Cantidad servida", "sum(x.servida)", FormatoDato.Cantidad, Grupo: Unidades),
            new("cantidad_pendiente", "Cantidad pendiente", "sum(x.pendiente)", FormatoDato.Cantidad, Grupo: Unidades),
            new("cantidad_anulada", "Cantidad anulada", "sum(x.anulada)", FormatoDato.Cantidad, Grupo: Unidades),
            new("kilos", "Kilos pedidos", $"sum({Kilos("x.pedida")})", FormatoDato.Cantidad, Grupo: Unidades),
            new("kilos_pendientes", "Kilos pendientes", $"sum({Kilos("x.pendiente")})", FormatoDato.Cantidad, Grupo: Unidades),
            new("bultos", "Bultos pedidos", $"sum({Bultos("x.pedida")})", FormatoDato.Cantidad, Grupo: Unidades),
            new("servicio", "Nivel de servicio %", PorImporte("x.servida", "x.pedida - x.anulada"), FormatoDato.Porcentaje, false, "Servicio"),
            new("en_plazo", "Servido en plazo %", PorImporte("coalesce(x.en_plazo, 0)", "x.entregada"), FormatoDato.Porcentaje, false, "Servicio"),
            new("dias", "Plazo medio de entrega (días)", "round(sum(x.dias * x.importe_servido) / nullif(sum(x.importe_servido) FILTER (WHERE x.dias IS NOT NULL), 0), 1)", FormatoDato.Cantidad, false, "Servicio"),
            new("pedidos", "Pedidos", "count(DISTINCT x.documento_id)", FormatoDato.Entero, false, Recuentos),
            new("pedido_medio", "Importe medio por pedido", "round(sum(x.importe) / nullif(count(DISTINCT x.documento_id), 0), 2)", FormatoDato.Importe, false, Recuentos),
            new("clientes", "Clientes", "count(DISTINCT x.cliente_id)", FormatoDato.Entero, false, Recuentos),
            new("articulos", "Artículos distintos", "count(DISTINCT x.producto_id)", FormatoDato.Entero, false, Recuentos),
        ],
        [
            new("Pedido", "x.documento"),
            new("Fecha", "x.fecha", FormatoDato.Fecha),
            new("Entrega", "x.fecha_entrega", FormatoDato.Fecha),
            new("Cliente", "coalesce(c.nombre, x.cliente_nombre)"),
            new("Código", "p.referencia"),
            new("Descripción", "x.descripcion"),
            new("Pedida", "x.pedida", FormatoDato.Cantidad, true),
            new("Servida", "x.servida", FormatoDato.Cantidad, true),
            new("Pendiente", "x.pendiente", FormatoDato.Cantidad, true),
            new("Precio", "x.precio_unitario", FormatoDato.Precio),
            new("Importe", "x.importe", FormatoDato.Importe, true),
        ],
        "pedidos-venta", "x.documento_id");

    /// <summary>
    /// Lo ofertado y lo que se ha aceptado, rechazado o caducado, sin las versiones sustituidas. Los conceptos que van aparte son una línea más: su
    /// importe es lo que falta para la base del presupuesto.
    /// </summary>
    private static DatosAnalisis Presupuestos() => new(
        "presupuestos", "Presupuestos", Area,
        $"""
        (SELECT a.id AS documento_id, a.numero_completo AS documento, a.fecha, a.validez, a.serie, a.referencia, a.portes, a.divisa,
                CASE WHEN a.estado IN ('Borrador', 'Enviado') AND a.validez < @hoy THEN 'Caducado' ELSE a.estado END AS estado, a.motivo_rechazo,
                a.cliente_id, a.cliente_nombre, coalesce(a.facturar_a_id, a.cliente_id) AS otro_cliente_id, coalesce(a.facturar_a_nombre, a.cliente_nombre) AS otro_cliente_nombre,
                NULL::text AS provincia, NULL::text AS poblacion, NULL::text AS pais, a.comercial_id, a.comercial_nombre, a.almacen_id, a.transportista_id, a.transportista_nombre, a.forma_pago_id, a.forma_pago_nombre,
                NULL::uuid AS actividad_id, a.centro_coste_id AS centro_id, l.producto_id, nullif(trim(l.descripcion), '') AS descripcion, l.precio_unitario, l.descuento, l.kilos_por_unidad, l.unidades_por_bulto, l.unidades_por_pale,
                l.cantidad, round(l.base * a.cambio, 2) AS importe,
                CASE WHEN a.estado = 'Aceptado' THEN round(l.base * a.cambio * CASE WHEN l.cantidad = 0 THEN 1 ELSE (l.cantidad - l.cantidad_cerrada) / l.cantidad END, 2) ELSE 0 END AS aceptado
         FROM facturacion.presupuesto a
         JOIN (SELECT presupuesto_id, producto_id, descripcion, precio_unitario, descuento, kilos_por_unidad, unidades_por_bulto, unidades_por_pale, cantidad, cantidad_cerrada, base FROM facturacion.linea_presupuesto
               UNION ALL
               SELECT s.id, NULL, 'Conceptos adicionales', NULL, 0, NULL, NULL, NULL, 0, 0, s.base_imponible - coalesce((SELECT sum(t.base) FROM facturacion.linea_presupuesto t WHERE t.presupuesto_id = s.id), 0)
               FROM facturacion.presupuesto s WHERE EXISTS (SELECT 1 FROM facturacion.linea_cargo_presupuesto k WHERE k.presupuesto_id = s.id AND k.destino = 'Aparte')) l ON l.presupuesto_id = a.id
         WHERE a.empresa_id = @empresa AND a.estado <> 'Sustituido') x
        """ + Uniones,
        [new("fecha", "Fecha del presupuesto", "x.fecha"), new("validez", "Fecha de validez", "x.validez", Prevista: true)],
        [
            .. Cliente("Facturar a", "c"),
            .. Articulo,
            new("documento", "Presupuesto", Documento, "x.documento", EnOrden: true),
            new("estado", "Situación", Documento, "x.estado"),
            new("motivo", "Motivo de rechazo", Documento, "nullif(trim(x.motivo_rechazo), '')"),
            new("serie", "Serie", Documento, "x.serie"),
            new("referencia", "Referencia del cliente", Documento, "x.referencia"),
            .. Condiciones($"coalesce(x.centro_id, {CentroDelArticulo})"),
            .. Logistica,
        ],
        [
            new("importe", "Importe ofertado", "sum(x.importe)"),
            new("aceptado", "Importe aceptado", "sum(x.aceptado)"),
            new("rechazado", "Importe rechazado", "sum(x.importe) FILTER (WHERE x.estado = 'Rechazado')"),
            new("caducado", "Importe caducado", "sum(x.importe) FILTER (WHERE x.estado = 'Caducado')"),
            new("en_curso", "Pendiente de respuesta", "sum(x.importe) FILTER (WHERE x.estado IN ('Borrador', 'Enviado'))"),
            new("conversion", "Conversión %", Porcentaje("sum(x.aceptado)", "sum(x.importe)"), FormatoDato.Porcentaje, false, "Conversión"),
            new("conversion_numero", "Presupuestos aceptados %", Porcentaje("count(DISTINCT x.documento_id) FILTER (WHERE x.estado = 'Aceptado')", "count(DISTINCT x.documento_id)"), FormatoDato.Porcentaje, false, "Conversión"),
            new("cantidad", "Cantidad", "sum(x.cantidad)", FormatoDato.Cantidad, Grupo: Unidades),
            new("kilos", "Kilos", $"sum({Kilos("x.cantidad")})", FormatoDato.Cantidad, Grupo: Unidades),
            new("presupuestos", "Presupuestos", "count(DISTINCT x.documento_id)", FormatoDato.Entero, false, Recuentos),
            new("aceptados", "Presupuestos aceptados", "count(DISTINCT x.documento_id) FILTER (WHERE x.estado = 'Aceptado')", FormatoDato.Entero, false, Recuentos),
            new("presupuesto_medio", "Importe medio por presupuesto", "round(sum(x.importe) / nullif(count(DISTINCT x.documento_id), 0), 2)", FormatoDato.Importe, false, Recuentos),
            new("clientes", "Clientes", "count(DISTINCT x.cliente_id)", FormatoDato.Entero, false, Recuentos),
        ],
        [
            new("Presupuesto", "x.documento"),
            new("Fecha", "x.fecha", FormatoDato.Fecha),
            new("Validez", "x.validez", FormatoDato.Fecha),
            new("Cliente", "coalesce(c.nombre, x.cliente_nombre)"),
            new("Código", "p.referencia"),
            new("Descripción", "x.descripcion"),
            new("Cantidad", "x.cantidad", FormatoDato.Cantidad, true),
            new("Precio", "x.precio_unitario", FormatoDato.Precio),
            new("Descuento %", "x.descuento", FormatoDato.Porcentaje),
            new("Importe", "x.importe", FormatoDato.Importe, true),
            new("Aceptado", "x.aceptado", FormatoDato.Importe, true),
        ],
        "presupuestos", "x.documento_id");

    /// <summary>Lo que devuelven los clientes o no les llega, con su motivo y lo que se les ha abonado.</summary>
    private static DatosAnalisis Devoluciones() => new(
        "devoluciones", "Devoluciones", Area,
        $"""
        (SELECT a.id AS documento_id, {Numero("a", "a.ejercicio")} AS documento, a.fecha, a.fecha_recepcion, a.serie, a.estado, a.referencia, a.es_falta, a.divisa, a.reclamacion_numero,
                a.cliente_id, a.cliente_nombre, coalesce(a.facturar_a_id, a.cliente_id) AS otro_cliente_id, coalesce(a.facturar_a_nombre, a.cliente_nombre) AS otro_cliente_nombre,
                NULL::text AS provincia, NULL::text AS poblacion, NULL::text AS pais, cc.comercial_id, NULL::text AS comercial_nombre, a.almacen_id, a.transportista_id, a.transportista_nombre,
                NULL::uuid AS actividad_id, coalesce(l.motivo_id, a.motivo_id) AS motivo_id, coalesce(l.motivo_nombre, a.motivo_nombre) AS motivo_nombre, l.destino, l.lote, l.albaran_numero AS albaran, l.factura_numero AS factura,
                l.producto_id, nullif(trim(l.descripcion), '') AS descripcion, l.precio_unitario, l.descuento, l.kilos_por_unidad, l.unidades_por_bulto, l.unidades_por_pale, l.cantidad,
                {Importe("l.cantidad", "a")} AS importe, {Importe("l.cantidad_abonada", "a")} AS abonado, {Importe("l.cantidad_descontada", "a")} AS descontado,
                CASE WHEN a.estado IN ('PorRecibir', 'PorAbonar') THEN {Importe("greatest(0, l.cantidad - l.cantidad_abonada - l.cantidad_descontada)", "a")} ELSE 0 END AS pendiente
         FROM facturacion.devolucion_venta a
         JOIN facturacion.linea_devolucion_venta l ON l.devolucion_venta_id = a.id
         LEFT JOIN terceros.cliente cc ON cc.id = a.cliente_id
         WHERE a.empresa_id = @empresa AND a.estado <> 'Anulada') x
        """ + Uniones,
        [new("fecha", "Fecha de la devolución", "x.fecha"), new("recepcion", "Fecha de recepción", "x.fecha_recepcion")],
        [
            .. Cliente("Facturar a", "c"),
            .. Articulo,
            new("motivo", "Motivo", Documento, "coalesce(x.motivo_id::text, x.motivo_nombre)", Maestro: new("facturacion.motivo_incidencia")),
            new("destino", "Destino de la mercancía", Documento, "x.destino", Escribir: Nombres(("Almacen", "Almacén"), ("Revision", "Revisión"), ("NoVuelve", "No se recibe"))),
            new("tipo", "Tipo de incidencia", Documento, "CASE WHEN x.es_falta THEN 'Mercancía no entregada' ELSE 'Devolución' END"),
            new("estado", "Situación", Documento, "x.estado",
                Escribir: Nombres(("PorRecibir", "Pendiente de recibir"), ("PorAbonar", "Pendiente de abonar"), ("Descontada", "Descontada antes de facturar"), ("SinAbono", "Cerrada sin abono"))),
            new("documento", "Devolución", Documento, "x.documento", EnOrden: true),
            new("albaran", "Albarán", Documento, "x.albaran", EnOrden: true),
            new("factura", "Factura", Documento, "x.factura", EnOrden: true),
            new("reclamacion", "Reclamación", Documento, "x.reclamacion_numero", EnOrden: true),
            .. Logistica,
            new("lote", "Lote", "Logística", "x.lote"),
        ],
        [
            new("importe", "Importe devuelto", "sum(x.importe)"),
            new("abonado", "Importe abonado", "sum(x.abonado)"),
            new("descontado", "Descontado antes de facturar", "sum(x.descontado)"),
            new("pendiente", "Pendiente de abonar", "sum(x.pendiente)"),
            new("cantidad", "Cantidad", "sum(x.cantidad)", FormatoDato.Cantidad, Grupo: Unidades),
            new("kilos", "Kilos", $"sum({Kilos("x.cantidad")})", FormatoDato.Cantidad, Grupo: Unidades),
            new("devoluciones", "Devoluciones", "count(DISTINCT x.documento_id)", FormatoDato.Entero, false, Recuentos),
            new("clientes", "Clientes", "count(DISTINCT x.cliente_id)", FormatoDato.Entero, false, Recuentos),
            new("articulos", "Artículos distintos", "count(DISTINCT x.producto_id)", FormatoDato.Entero, false, Recuentos),
        ],
        [
            new("Devolución", "x.documento"),
            new("Fecha", "x.fecha", FormatoDato.Fecha),
            new("Cliente", "coalesce(c.nombre, x.cliente_nombre)"),
            new("Código", "p.referencia"),
            new("Descripción", "x.descripcion"),
            new("Motivo", "x.motivo_nombre"),
            new("Lote", "x.lote"),
            new("Cantidad", "x.cantidad", FormatoDato.Cantidad, true),
            new("Precio", "x.precio_unitario", FormatoDato.Precio),
            new("Importe", "x.importe", FormatoDato.Importe, true),
            new("Pendiente de abonar", "x.pendiente", FormatoDato.Importe, true),
        ],
        "devoluciones", "x.documento_id");
}
