using AlxorCore.Compras.Dominio;
using AlxorCore.Documentos.Aplicacion;
using AlxorCore.Gastos.Dominio;
using static AlxorCore.Informes.Aplicacion.Analisis.FichasDeAnalisis;

namespace AlxorCore.Informes.Aplicacion.Analisis;

/// <summary>
/// Los orígenes de datos de Compras: facturas y gastos, recepciones, pedidos y devoluciones. Los importes van en euros y sin IVA; las cantidades, en la
/// unidad en la que se almacena el artículo, para que se puedan sumar y comparar los precios de cajas, palés y unidades.
/// </summary>
internal static class DatosDeCompras
{
    private const string Area = "compras";
    private const string Documento = "Documento";
    private const string Unidades = "Unidades";
    private const string Precios = "Precios";
    private const string Recuentos = "Recuentos";
    private const string Plazos = "Cumplimiento";

    private static string Neto(string linea) =>
        $"coalesce({linea}.precio_unitario, 0) * (1 - coalesce({linea}.descuento, 0) / 100) * (1 - coalesce({linea}.descuento2, 0) / 100)";

    // Un importe de una línea, con sus dos descuentos, en euros. El cambio del documento son los euros de una unidad de su divisa.
    private static string Importe(string cantidad, string documento, string linea = "l") => $"round(round({cantidad} * {Neto(linea)}, 2) * {documento}.cambio, 2)";

    // Lo que pesa y abulta una unidad de almacén: la línea lo guarda por la unidad en la que se compra.
    private static string Medidas(string linea) => $"""
        {linea}.kilos_por_unidad / nullif({linea}.factor_unidad, 0) AS kilos_por_unidad, {linea}.unidades_por_bulto * {linea}.factor_unidad AS unidades_por_bulto,
        {linea}.unidades_por_pale * {linea}.factor_unidad AS unidades_por_pale
        """;

    private static Func<string, string> CausaDeRectificacion => c => c switch
    {
        nameof(CausaRectificacionCompra.DevolucionMercancia) => "Devolución de mercancía",
        nameof(CausaRectificacionCompra.DevolucionEnvases) => "Devolución de envases y embalajes",
        nameof(CausaRectificacionCompra.DescuentoPosterior) => "Descuento o bonificación posterior",
        nameof(CausaRectificacionCompra.DiferenciaPrecio) => "Diferencia de precio",
        nameof(CausaRectificacionCompra.DiferenciaCantidad) => "Diferencia de cantidad",
        nameof(CausaRectificacionCompra.CalidadMercancia) => "Calidad de la mercancía",
        nameof(CausaRectificacionCompra.OperacionSinEfecto) => "Operación sin efecto",
        nameof(CausaRectificacionCompra.ErrorIva) => "Error en el IVA aplicado",
        nameof(CausaRectificacionCompra.ErrorDatos) => "Error en los datos de identificación",
        nameof(CausaRectificacionCompra.Otra) => "Otra causa",
        _ => c,
    };

    // El documento la guarda por su número.
    private static readonly string CausaGuardada =
        $"CASE (g.rectificacion ->> 'causa')::int {string.Join(' ', Enum.GetValues<CausaRectificacionCompra>().Select(c => $"WHEN {(int)c} THEN '{c}'"))} END";

    private const string SoloPrecio = "x.cantidad > 0 AND x.base > 0";
    private const string PrecioDeLinea = "round(x.base / x.cantidad, 6)";
    private const string PrimerPrecio = $"(array_agg({PrecioDeLinea} ORDER BY x.fecha_factura, x.documento) FILTER (WHERE {SoloPrecio}))[1]";
    private const string UltimoPrecio = $"(array_agg({PrecioDeLinea} ORDER BY x.fecha_factura DESC, x.documento DESC) FILTER (WHERE {SoloPrecio}))[1]";

    public static IReadOnlyList<DatosAnalisis> Todos { get; } = [Facturas(), Recepciones(), Pedidos(), Devoluciones()];

    /// <summary>
    /// Las líneas de las facturas de compra y los gastos registrados, con el mismo criterio que los demás informes: no están las anuladas ni las que
    /// esperan aprobación. Los suplidos no son compra. Una rectificativa por sustitución resta lo de la factura a la que sustituye, y la que solo cambia
    /// el precio no cambia las unidades compradas. Los impuestos de cada línea son los suyos y lo que ajusta el documento va con la primera.
    /// </summary>
    private static DatosAnalisis Facturas()
    {
        const string facturas = "count(DISTINCT x.documento_id) FILTER (WHERE x.signo = 1 AND x.tipo_documento <> 'Rectificativa')";
        var kilos = Kilos("x.cantidad");
        var soloPrecio = string.Join(", ", new[]
        {
            (int)CausaRectificacionCompra.DescuentoPosterior, (int)CausaRectificacionCompra.DiferenciaPrecio, (int)CausaRectificacionCompra.CalidadMercancia, (int)CausaRectificacionCompra.ErrorIva,
        });
        return new DatosAnalisis(
            "compras", "Facturas de compra y gastos", Area,
            $"""
            (SELECT q.*, q.cuota_linea + CASE WHEN row_number() OVER (PARTITION BY q.documento_id ORDER BY q.signo DESC, q.orden, q.linea_id) = 1
                        THEN q.cuota_documento - sum(q.cuota_linea) OVER (PARTITION BY q.documento_id) ELSE 0 END AS cuota
             FROM (SELECT g.id AS documento_id, l.id AS linea_id, l.orden, v.signo, {Numero("g", "g.ejercicio")} AS documento, g.numero_factura_proveedor AS su_numero, g.fecha,
                          coalesce(g.fecha_factura, g.fecha) AS fecha_factura, g.serie, g.divisa, g.proveedor_id, g.proveedor_texto AS proveedor_nombre, g.forma_pago_id, NULL::text AS forma_pago_nombre,
                          CASE WHEN g.dua IS NOT NULL THEN 'Importacion' WHEN g.rectificacion IS NOT NULL THEN 'Rectificativa' WHEN g.documento_expedido IS NOT NULL THEN g.documento_expedido
                              WHEN coalesce(g.numero_factura_proveedor, '') = '' THEN 'Gasto' ELSE 'Factura' END AS tipo_documento,
                          {CausaGuardada} AS causa, g.actividad_negocio_id AS actividad_id, coalesce(l.centro_coste_id, g.centro_coste_id) AS centro_id, g.reparto_centros AS centros,
                          coalesce(la.almacen_id, al.almacen_id, lp.almacen_id, pc.almacen_id) AS almacen_id, pc.comprador_nombre AS comprador,
                          CASE WHEN l.albaran_id IS NOT NULL THEN 'Albaran' WHEN l.pedido_id IS NOT NULL THEN 'Pedido' ELSE 'Directa' END AS origen,
                          CASE WHEN al.id IS NOT NULL THEN {Numero("al", "al.ejercicio")} END AS albaran, CASE WHEN pc.id IS NOT NULL THEN {Numero("pc", "pc.ejercicio")} END AS pedido,
                          CASE WHEN g.dua IS NOT NULL THEN 'Arancel' WHEN l.producto_id IS NOT NULL THEN 'Articulo' WHEN l.concepto_id IS NOT NULL THEN 'Concepto' ELSE 'Gasto' END AS tipo_linea,
                          l.producto_id, nullif(trim(l.descripcion), '') AS descripcion, l.codigo_iva, l.cuenta, l.precio_unitario * g.cambio AS precio_unitario, l.descuento, l.descuento2,
                          CASE WHEN l.producto_id IS NULL OR l.precio_unitario < 0 OR (NOT coalesce((g.rectificacion ->> 'sustituye')::boolean, false) AND (g.rectificacion ->> 'causa')::int IN ({soloPrecio})) THEN 0
                              ELSE v.signo * l.cantidad * coalesce(la.factor_unidad, lp.factor_unidad, ua.factor, 1) END AS cantidad,
                          coalesce(la.kilos_por_unidad / nullif(la.factor_unidad, 0), lp.kilos_por_unidad / nullif(lp.factor_unidad, 0)) AS kilos_por_unidad,
                          coalesce(la.unidades_por_bulto * la.factor_unidad, lp.unidades_por_bulto * lp.factor_unidad) AS unidades_por_bulto,
                          v.signo * round(l.cantidad * l.precio_unitario * o.cambio, 2) AS bruto, v.signo * l.base AS base, v.signo * l.no_deducible AS no_deducible,
                          CASE WHEN l.operacion = 'Interior' THEN v.signo * round(l.base * (l.porcentaje_iva + l.porcentaje_recargo) / 100, 2) ELSE 0 END AS cuota_linea, g.cuota_iva + g.cuota_recargo AS cuota_documento
                   FROM gastos.gasto g
                   CROSS JOIN LATERAL (
                       SELECT g.id AS gasto_id, 1 AS signo
                       UNION ALL
                       SELECT (f ->> 'facturaId')::uuid, -1 FROM jsonb_array_elements(g.rectificacion -> 'facturas') f WHERE (g.rectificacion ->> 'sustituye')::boolean) v
                   JOIN gastos.gasto o ON o.id = v.gasto_id
                   JOIN gastos.linea_gasto l ON l.gasto_id = o.id
                   LEFT JOIN compras.linea_albaran la ON la.id = l.linea_albaran_id
                   LEFT JOIN compras.albaran_compra al ON al.id = l.albaran_id
                   LEFT JOIN compras.linea_pedido lp ON lp.id = coalesce(l.linea_pedido_id, la.linea_pedido_id)
                   LEFT JOIN compras.pedido_compra pc ON pc.id = coalesce(l.pedido_id, la.pedido_id)
                   LEFT JOIN LATERAL (SELECT u.factor FROM catalogo.unidad_articulo u WHERE u.producto_id = l.producto_id AND lower(u.unidad) = lower(l.unidad) LIMIT 1) ua ON true
                   WHERE g.empresa_id = @empresa AND g.estado = 'Registrado' AND NOT l.suplido) q) x
            """ + UnionesDeCompra,
            [new("registro", "Fecha de registro", "x.fecha"), new("factura", "Fecha de factura", "x.fecha_factura")],
            [
                .. Proveedor,
                .. Articulo,
                new("tipo_linea", "Tipo de línea", "Artículo", "x.tipo_linea",
                    Escribir: Nombres(("Articulo", "Artículo"), ("Concepto", "Concepto adicional"), ("Arancel", "Derechos de importación"), ("Gasto", "Gasto o servicio"))),
                new("concepto", "Concepto", "Artículo", "CASE WHEN x.tipo_linea <> 'Articulo' THEN x.descripcion END"),
                new("cuenta", "Cuenta de gasto", "Artículo", "coalesce(x.cuenta, 'Según artículo o proveedor')", Maestro: new("contabilidad.cuenta", null, Clave: "codigo")),
                new("documento", "Factura", Documento, "x.documento", EnOrden: true),
                new("su_numero", "Número del proveedor", Documento, "x.su_numero"),
                new("tipo_documento", "Tipo de documento", Documento, "x.tipo_documento",
                    Escribir: Nombres(("Importacion", "Declaración de importación"), ("ReciboCompensacion", "Recibo de compensación agraria"), ("Gasto", "Gasto sin factura"))),
                new("serie", "Serie", Documento, "x.serie"),
                new("causa", "Causa de rectificación", Documento, "x.causa", Escribir: CausaDeRectificacion),
                new("origen", "Procedencia", Documento, "x.origen", Escribir: Nombres(("Albaran", "Albarán"), ("Directa", "Factura directa"))),
                new("pedido", "Pedido", Documento, "x.pedido", EnOrden: true),
                new("albaran", "Albarán", Documento, "x.albaran", EnOrden: true),
                new("comprador", "Comprador", Documento, "x.comprador"),
                new("iva", "Tipo de IVA", Documento, "x.codigo_iva", Maestro: new("catalogo.tipo_iva", null, Clave: "codigo")),
                .. Condiciones($"coalesce(x.centro_id, CASE WHEN x.centros @> jsonb_build_array(jsonb_build_object('centroCosteId', {CentroDelArticulo})) THEN {CentroDelArticulo} END)"),
                Almacen,
            ],
            [
                new("base", "Base imponible", "sum(x.base)"),
                new("mercancia", "Artículos", "sum(x.base) FILTER (WHERE x.tipo_linea = 'Articulo')"),
                new("conceptos", "Conceptos adicionales", "sum(x.base) FILTER (WHERE x.tipo_linea = 'Concepto')"),
                new("gastos", "Gastos y servicios", "sum(x.base) FILTER (WHERE x.tipo_linea IN ('Gasto', 'Arancel'))"),
                new("bruto", "Importe bruto", "sum(x.bruto)"),
                new("descuento", "Descuentos", "sum(x.bruto - x.base)"),
                new("descuento_pct", "Descuento %", Porcentaje("sum(x.bruto - x.base)", "sum(x.bruto)"), FormatoDato.Porcentaje, false),
                new("cuota", "Impuestos", "sum(x.cuota)"),
                new("total", "Total con impuestos", "sum(x.base + x.cuota)"),
                new("no_deducible", "IVA no deducible", "sum(x.no_deducible)"),
                new("coste", "Coste con IVA no deducible", "sum(x.base + x.no_deducible)"),
                new("cantidad", "Cantidad", "sum(x.cantidad)", FormatoDato.Cantidad, Grupo: Unidades),
                new("kilos", "Kilos", $"sum({kilos})", FormatoDato.Cantidad, Grupo: Unidades),
                new("bultos", "Bultos", $"sum({Bultos("x.cantidad")})", FormatoDato.Cantidad, Grupo: Unidades),
                new("precio_medio", "Precio medio", "round(sum(x.base) FILTER (WHERE x.tipo_linea = 'Articulo') / nullif(sum(x.cantidad), 0), 4)", FormatoDato.Precio, false, Precios),
                new("precio_minimo", "Precio mínimo", $"min({PrecioDeLinea}) FILTER (WHERE {SoloPrecio})", FormatoDato.Precio, false, Precios),
                new("precio_maximo", "Precio máximo", $"max({PrecioDeLinea}) FILTER (WHERE {SoloPrecio})", FormatoDato.Precio, false, Precios),
                new("primer_precio", "Primer precio", PrimerPrecio, FormatoDato.Precio, false, Precios),
                new("ultimo_precio", "Último precio", UltimoPrecio, FormatoDato.Precio, false, Precios),
                new("variacion_precio", "Variación del precio %", Porcentaje($"({UltimoPrecio} - {PrimerPrecio})", PrimerPrecio), FormatoDato.Porcentaje, false, Precios),
                new("precio_kilo", "Precio por kilo", $"round(sum(x.base) FILTER (WHERE x.tipo_linea = 'Articulo') / nullif(sum({kilos}), 0), 4)", FormatoDato.Precio, false, Precios),
                new("facturas", "Facturas", facturas, FormatoDato.Entero, false, Recuentos),
                new("rectificativas", "Rectificativas", "count(DISTINCT x.documento_id) FILTER (WHERE x.tipo_documento = 'Rectificativa')", FormatoDato.Entero, false, Recuentos),
                new("factura_media", "Importe medio por factura", $"round(sum(x.base) / nullif({facturas}, 0), 2)", FormatoDato.Importe, false, Recuentos),
                new("proveedores", "Proveedores", "count(DISTINCT coalesce(x.proveedor_id::text, x.proveedor_nombre))", FormatoDato.Entero, false, Recuentos),
                new("articulos", "Artículos distintos", "count(DISTINCT x.producto_id)", FormatoDato.Entero, false, Recuentos),
                new("lineas", "Líneas", "count(*) FILTER (WHERE x.signo = 1)", FormatoDato.Entero, Grupo: Recuentos),
            ],
            [
                new("Factura", "x.documento"),
                new("Fecha", "x.fecha", FormatoDato.Fecha),
                new("Proveedor", "coalesce(pr.nombre, x.proveedor_nombre)"),
                new("Número del proveedor", "x.su_numero"),
                new("Código", "p.referencia"),
                new("Descripción", "x.descripcion"),
                new("Cantidad", "x.cantidad", FormatoDato.Cantidad, true),
                new("Precio", $"CASE WHEN x.cantidad <> 0 THEN {PrecioDeLinea} ELSE x.precio_unitario END", FormatoDato.Precio),
                new("Base imponible", "x.base", FormatoDato.Importe, true),
                new("Impuestos", "x.cuota", FormatoDato.Importe, true),
            ],
            "facturas-compra", "x.documento_id");
    }

    /// <summary>Lo recibido, con su precio y lo que ha costado ponerlo en el almacén, se haya facturado o no.</summary>
    private static DatosAnalisis Recepciones() => new(
        "recepciones", "Albaranes de compra", Area,
        $"""
        (SELECT a.id AS documento_id, {Numero("a", "a.ejercicio")} AS documento, a.fecha, a.serie, a.estado, a.referencia, a.portes, a.divisa, a.proveedor_id, a.proveedor_texto AS proveedor_nombre,
                coalesce(l.almacen_id, a.almacen_id) AS almacen_id, a.transportista_id, a.transportista_nombre, a.forma_pago_id, a.forma_pago_nombre, NULL::uuid AS actividad_id,
                coalesce(a.centro_coste_id, pc.centro_coste_id) AS centro_id, l.producto_id, nullif(trim(l.descripcion), '') AS descripcion, l.codigo_iva, l.pais_origen, pc.comprador_nombre AS comprador,
                CASE WHEN pc.id IS NOT NULL THEN {Numero("pc", "pc.ejercicio")} END AS pedido, CASE WHEN l.sin_valorar THEN NULL ELSE round({Neto("l")} * a.cambio / l.factor_unidad, 6) END AS precio,
                l.cantidad * l.factor_unidad AS cantidad, l.cantidad_devuelta * l.factor_unidad AS devuelta, {Medidas("l")},
                {Importe("l.cantidad", "a")} AS importe, {Importe("least(l.cantidad, l.cantidad_facturada)", "a")} AS facturado, {Importe("l.cantidad_devuelta", "a")} AS importe_devuelto,
                CASE WHEN a.estado IN ('PendienteValorar', 'PendienteFacturar', 'FacturadoParcial') THEN {Importe("greatest(0, l.cantidad - l.cantidad_facturada - l.cantidad_devuelta)", "a")} ELSE 0 END AS pendiente,
                round(l.cantidad * coalesce(l.coste_repuesto, ({Neto("l")} + coalesce(k.importe, 0)) * a.cambio), 2) + coalesce(j.importe, 0) AS coste
         FROM compras.albaran_compra a
         JOIN compras.linea_albaran l ON l.albaran_id = a.id
         LEFT JOIN compras.pedido_compra pc ON pc.id = l.pedido_id
         LEFT JOIN LATERAL (SELECT sum((e ->> 'porUnidad')::numeric) AS importe FROM jsonb_array_elements(l.conceptos) e WHERE (e ->> 'destino')::int = 3) k ON true
         LEFT JOIN LATERAL (SELECT sum((e ->> 'importe')::numeric) AS importe FROM jsonb_array_elements(a.ajustes_coste) e WHERE (e ->> 'lineaId')::uuid = l.id) j ON true
         WHERE a.empresa_id = @empresa AND a.estado <> 'Anulado') x
        """ + UnionesDeCompra,
        [new("fecha", "Fecha de recepción", "x.fecha")],
        [
            .. Proveedor,
            .. Articulo,
            new("pais_origen", "País de origen", "Artículo", "upper(coalesce(nullif(x.pais_origen, ''), p.pais_origen))", Escribir: p => Nucleo.Comun.NombresDePais.En(null, p)),
            new("documento", "Albarán", Documento, "x.documento", EnOrden: true),
            new("referencia", "Número del proveedor", Documento, "x.referencia"),
            new("estado", "Situación", Documento, "x.estado",
                Escribir: Nombres(("PendienteValorar", "Sin valorar"), ("PendienteFacturar", "Pendiente de facturar"), ("FacturadoParcial", "Facturado en parte"), ("SinFactura", "Cerrado sin factura"))),
            new("serie", "Serie", Documento, "x.serie"),
            new("pedido", "Pedido", Documento, "x.pedido", EnOrden: true),
            new("comprador", "Comprador", Documento, "x.comprador"),
            .. Condiciones($"coalesce(x.centro_id, {CentroDelArticulo})"),
            .. Logistica,
            new("portes", "Portes", "Logística", "x.portes"),
        ],
        [
            new("importe", "Importe", "sum(x.importe)"),
            new("facturado", "Facturado", "sum(x.facturado)"),
            new("pendiente", "Pendiente de facturar", "sum(x.pendiente)"),
            new("importe_devuelto", "Importe devuelto", "sum(x.importe_devuelto)"),
            new("coste", "Coste de entrada", "sum(x.coste)"),
            new("cantidad", "Cantidad", "sum(x.cantidad)", FormatoDato.Cantidad, Grupo: Unidades),
            new("devuelta", "Cantidad devuelta", "sum(x.devuelta)", FormatoDato.Cantidad, Grupo: Unidades),
            new("devuelta_pct", "Devuelto %", Porcentaje("sum(x.importe_devuelto)", "sum(x.importe)"), FormatoDato.Porcentaje, false, Unidades),
            new("kilos", "Kilos", $"sum({Kilos("x.cantidad")})", FormatoDato.Cantidad, Grupo: Unidades),
            new("bultos", "Bultos", $"sum({Bultos("x.cantidad")})", FormatoDato.Cantidad, Grupo: Unidades),
            new("pales", "Palés", "round(sum(x.cantidad / nullif(x.unidades_por_pale, 0)), 2)", FormatoDato.Cantidad, Grupo: Unidades),
            new("precio_medio", "Precio medio", "round(sum(x.importe) / nullif(sum(x.cantidad) FILTER (WHERE x.precio IS NOT NULL), 0), 4)", FormatoDato.Precio, false, Precios),
            new("coste_medio", "Coste medio de entrada", "round(sum(x.coste) FILTER (WHERE x.precio IS NOT NULL) / nullif(sum(x.cantidad) FILTER (WHERE x.precio IS NOT NULL), 0), 4)", FormatoDato.Precio, false, Precios),
            new("albaranes", "Albaranes", "count(DISTINCT x.documento_id)", FormatoDato.Entero, false, Recuentos),
            new("proveedores", "Proveedores", "count(DISTINCT x.proveedor_id)", FormatoDato.Entero, false, Recuentos),
            new("articulos", "Artículos distintos", "count(DISTINCT x.producto_id)", FormatoDato.Entero, false, Recuentos),
            new("sin_precio", "Líneas sin precio", "count(*) FILTER (WHERE x.precio IS NULL)", FormatoDato.Entero, Grupo: Recuentos),
        ],
        [
            new("Albarán", "x.documento"),
            new("Fecha", "x.fecha", FormatoDato.Fecha),
            new("Proveedor", "coalesce(pr.nombre, x.proveedor_nombre)"),
            new("Código", "p.referencia"),
            new("Descripción", "x.descripcion"),
            new("Cantidad", "x.cantidad", FormatoDato.Cantidad, true),
            new("Precio", "x.precio", FormatoDato.Precio),
            new("Importe", "x.importe", FormatoDato.Importe, true),
            new("Coste de entrada", "x.coste", FormatoDato.Importe, true),
            new("Pendiente de facturar", "x.pendiente", FormatoDato.Importe, true),
        ],
        "albaranes-compra", "x.documento_id");

    /// <summary>Lo pedido en firme, lo recibido y lo que falta, con el cumplimiento de cada proveedor en cantidad y en plazo.</summary>
    private static DatosAnalisis Pedidos() => new(
        "pedidos_compra", "Pedidos de compra", Area,
        $"""
        (SELECT q.*, q.pedida0 * q.factor_unidad AS pedida, q.recibida0 * q.factor_unidad AS recibida, q.anulada0 * q.factor_unidad AS anulada, q.pendiente0 * q.factor_unidad AS pendiente,
                q.kilos0 / nullif(q.factor_unidad, 0) AS kilos_por_unidad, q.bulto0 * q.factor_unidad AS unidades_por_bulto, q.pale0 * q.factor_unidad AS unidades_por_pale,
                {Importe("q.pedida0", "q", "q")} AS importe, {Importe("q.recibida0", "q", "q")} AS importe_recibido, {Importe("q.pendiente0", "q", "q")} AS importe_pendiente,
                {Importe("q.anulada0", "q", "q")} AS importe_anulado, {Importe("q.por_facturar", "q", "q")} AS importe_por_facturar
         FROM (SELECT a.id AS documento_id, {Numero("a", "a.ejercicio")} AS documento, a.fecha, coalesce(l.fecha_prevista, a.fecha_prevista) AS fecha_prevista, a.serie, a.estado, a.referencia, a.portes, a.divisa, a.cambio,
                      a.proveedor_id, a.proveedor_texto AS proveedor_nombre, a.comprador_nombre AS comprador, coalesce(l.almacen_id, a.almacen_id) AS almacen_id, a.transportista_id, a.transportista_nombre,
                      a.forma_pago_id, a.forma_pago_nombre, NULL::uuid AS actividad_id, a.centro_coste_id AS centro_id, l.producto_id, nullif(trim(l.descripcion), '') AS descripcion, l.precio_unitario, l.descuento, l.descuento2,
                      l.factor_unidad, l.kilos_por_unidad AS kilos0, l.unidades_por_bulto AS bulto0, l.unidades_por_pale AS pale0, l.cantidad AS pedida0, l.cantidad_recibida AS recibida0,
                      CASE WHEN a.estado = 'Cancelado' THEN greatest(0, l.cantidad - l.cantidad_recibida) ELSE l.cantidad_anulada END AS anulada0,
                      CASE WHEN a.estado = 'Cancelado' OR (a.estado = 'Facturado' AND l.producto_id IS NULL) THEN 0 ELSE greatest(0, l.cantidad - l.cantidad_recibida - l.cantidad_anulada) END AS pendiente0,
                      CASE WHEN a.estado IN ('Cancelado', 'Facturado') THEN 0 ELSE greatest(0, greatest(l.cantidad - l.cantidad_anulada, l.cantidad_recibida) - l.cantidad_facturada - l.cantidad_sin_factura) END AS por_facturar,
                      e.entregada, e.en_plazo, e.dias, e.retraso
               FROM compras.pedido_compra a
               JOIN compras.linea_pedido l ON l.pedido_id = a.id
               LEFT JOIN LATERAL (
                   SELECT sum(la.cantidad) FILTER (WHERE s.prevista IS NOT NULL) AS entregada, sum(la.cantidad) FILTER (WHERE ac.fecha <= s.prevista) AS en_plazo,
                          sum(la.cantidad * (ac.fecha - a.fecha)) / nullif(sum(la.cantidad), 0) AS dias, sum(la.cantidad * greatest(0, ac.fecha - s.prevista)) / nullif(sum(la.cantidad) FILTER (WHERE s.prevista IS NOT NULL), 0) AS retraso
                   FROM compras.linea_albaran la JOIN compras.albaran_compra ac ON ac.id = la.albaran_id CROSS JOIN (SELECT coalesce(l.fecha_prevista, a.fecha_prevista) AS prevista) s
                   WHERE la.linea_pedido_id = l.id AND ac.estado <> 'Anulado') e ON true
               WHERE a.empresa_id = @empresa AND a.estado NOT IN ('Borrador', 'PendienteAprobacion')) q) x
        """ + UnionesDeCompra,
        [new("fecha", "Fecha del pedido", "x.fecha"), new("prevista", "Fecha prevista de entrega", "x.fecha_prevista", Prevista: true)],
        [
            .. Proveedor,
            .. Articulo,
            new("documento", "Pedido", Documento, "x.documento", EnOrden: true),
            new("estado", "Situación", Documento, "CASE WHEN x.pendiente > 0 THEN CASE WHEN x.fecha_prevista < @hoy THEN 'Retraso' ELSE 'Pendiente' END WHEN x.recibida = 0 AND x.anulada > 0 THEN 'Anulado' ELSE 'Recibido' END",
                Escribir: Nombres(("Retraso", "Pendiente con retraso"), ("Pendiente", "Pendiente de recibir"))),
            new("serie", "Serie", Documento, "x.serie"),
            new("referencia", "Referencia del proveedor", Documento, "x.referencia"),
            new("comprador", "Comprador", Documento, "x.comprador"),
            .. Condiciones($"coalesce(x.centro_id, {CentroDelArticulo})"),
            .. Logistica,
            new("portes", "Portes", "Logística", "x.portes"),
        ],
        [
            new("importe", "Importe pedido", "sum(x.importe)"),
            new("recibido", "Importe recibido", "sum(x.importe_recibido)"),
            new("pendiente", "Pendiente de recibir", "sum(x.importe_pendiente)"),
            new("por_facturar", "Pendiente de facturar", "sum(x.importe_por_facturar)"),
            new("anulado", "Importe anulado", "sum(x.importe_anulado)"),
            new("cantidad", "Cantidad pedida", "sum(x.pedida)", FormatoDato.Cantidad, Grupo: Unidades),
            new("cantidad_recibida", "Cantidad recibida", "sum(x.recibida)", FormatoDato.Cantidad, Grupo: Unidades),
            new("cantidad_pendiente", "Cantidad pendiente", "sum(x.pendiente)", FormatoDato.Cantidad, Grupo: Unidades),
            new("cantidad_anulada", "Cantidad anulada", "sum(x.anulada)", FormatoDato.Cantidad, Grupo: Unidades),
            new("kilos", "Kilos pedidos", $"sum({Kilos("x.pedida")})", FormatoDato.Cantidad, Grupo: Unidades),
            new("kilos_pendientes", "Kilos pendientes", $"sum({Kilos("x.pendiente")})", FormatoDato.Cantidad, Grupo: Unidades),
            new("cumplimiento", "Recibido %", PorImporte("x.recibida", "x.pedida - x.anulada"), FormatoDato.Porcentaje, false, Plazos),
            new("en_plazo", "Recibido en plazo %", PorImporte("coalesce(x.en_plazo, 0) * x.factor_unidad", "x.entregada * x.factor_unidad"), FormatoDato.Porcentaje, false, Plazos),
            new("dias", "Plazo medio de entrega (días)", "round(sum(x.dias * x.importe_recibido) / nullif(sum(x.importe_recibido) FILTER (WHERE x.dias IS NOT NULL), 0), 1)", FormatoDato.Cantidad, false, Plazos),
            new("retraso", "Retraso medio (días)", "round(sum(x.retraso * x.importe_recibido) / nullif(sum(x.importe_recibido) FILTER (WHERE x.retraso IS NOT NULL), 0), 1)", FormatoDato.Cantidad, false, Plazos),
            new("pedidos", "Pedidos", "count(DISTINCT x.documento_id)", FormatoDato.Entero, false, Recuentos),
            new("pedido_medio", "Importe medio por pedido", "round(sum(x.importe) / nullif(count(DISTINCT x.documento_id), 0), 2)", FormatoDato.Importe, false, Recuentos),
            new("proveedores", "Proveedores", "count(DISTINCT coalesce(x.proveedor_id::text, x.proveedor_nombre))", FormatoDato.Entero, false, Recuentos),
            new("articulos", "Artículos distintos", "count(DISTINCT x.producto_id)", FormatoDato.Entero, false, Recuentos),
        ],
        [
            new("Pedido", "x.documento"),
            new("Fecha", "x.fecha", FormatoDato.Fecha),
            new("Entrega prevista", "x.fecha_prevista", FormatoDato.Fecha),
            new("Proveedor", "coalesce(pr.nombre, x.proveedor_nombre)"),
            new("Código", "p.referencia"),
            new("Descripción", "x.descripcion"),
            new("Pedida", "x.pedida", FormatoDato.Cantidad, true),
            new("Recibida", "x.recibida", FormatoDato.Cantidad, true),
            new("Pendiente", "x.pendiente", FormatoDato.Cantidad, true),
            new("Importe", "x.importe", FormatoDato.Importe, true),
        ],
        "pedidos-compra", "x.documento_id");

    /// <summary>Lo que se devuelve a los proveedores, con su causa y lo que han abonado o repuesto.</summary>
    private static DatosAnalisis Devoluciones() => new(
        "devoluciones_compra", "Devoluciones a proveedores", Area,
        $"""
        (SELECT a.id AS documento_id, {Numero("a", "a.ejercicio")} AS documento, a.fecha, a.fecha_salida, a.serie, a.estado, a.compensacion, coalesce(l.causa, a.causa) AS causa, a.autorizacion, a.referencia, a.divisa,
                a.proveedor_id, a.proveedor_texto AS proveedor_nombre, coalesce(l.almacen_id, a.almacen_id) AS almacen_id, a.transportista_id, a.transportista_nombre, NULL::uuid AS actividad_id, l.albaran_numero AS albaran,
                l.producto_id, nullif(trim(l.descripcion), '') AS descripcion, round({Neto("l")} * a.cambio / l.factor_unidad, 6) AS precio, l.cantidad * l.factor_unidad AS cantidad, {Medidas("l")},
                {Importe("l.cantidad", "a")} AS importe, {Importe("l.cantidad_abonada", "a")} AS abonado, {Importe("l.cantidad_descontada", "a")} AS descontado, {Importe("l.cantidad_repuesta", "a")} AS repuesto,
                CASE WHEN a.estado IN ('Preparada', 'PorAbonar', 'PorReponer') THEN {Importe("greatest(0, l.cantidad - l.cantidad_abonada - l.cantidad_descontada - l.cantidad_repuesta)", "a")} ELSE 0 END AS pendiente
         FROM compras.devolucion_compra a
         JOIN compras.linea_devolucion_compra l ON l.devolucion_id = a.id
         WHERE a.empresa_id = @empresa AND a.estado <> 'Anulada') x
        """ + UnionesDeCompra,
        [new("fecha", "Fecha de la devolución", "x.fecha"), new("salida", "Fecha de salida", "x.fecha_salida")],
        [
            .. Proveedor,
            .. Articulo,
            new("causa", "Causa", Documento, "x.causa", Escribir: c => Enum.TryParse<CausaDevolucionCompra>(c, out var causa) ? GenerarPdfDevolucionCompra.NombreDe(causa) : c),
            new("compensacion", "Compensación", Documento, "x.compensacion", Escribir: Nombres(("Reposicion", "Reposición"))),
            new("estado", "Situación", Documento, "x.estado",
                Escribir: Nombres(("Preparada", "Pendiente de salida"), ("PorAbonar", "Pendiente de abono"), ("PorReponer", "Pendiente de reposición"), ("Descontada", "Descontada antes de facturar"))),
            new("documento", "Devolución", Documento, "x.documento", EnOrden: true),
            new("albaran", "Albarán", Documento, "x.albaran", EnOrden: true),
            new("serie", "Serie", Documento, "x.serie"),
            new("autorizacion", "Autorización del proveedor", Documento, "x.autorizacion"),
            .. Logistica,
        ],
        [
            new("importe", "Importe devuelto", "sum(x.importe)"),
            new("abonado", "Importe abonado", "sum(x.abonado)"),
            new("descontado", "Descontado antes de facturar", "sum(x.descontado)"),
            new("repuesto", "Importe repuesto", "sum(x.repuesto)"),
            new("pendiente", "Pendiente de compensar", "sum(x.pendiente)"),
            new("cantidad", "Cantidad", "sum(x.cantidad)", FormatoDato.Cantidad, Grupo: Unidades),
            new("kilos", "Kilos", $"sum({Kilos("x.cantidad")})", FormatoDato.Cantidad, Grupo: Unidades),
            new("devoluciones", "Devoluciones", "count(DISTINCT x.documento_id)", FormatoDato.Entero, false, Recuentos),
            new("proveedores", "Proveedores", "count(DISTINCT x.proveedor_id)", FormatoDato.Entero, false, Recuentos),
            new("articulos", "Artículos distintos", "count(DISTINCT x.producto_id)", FormatoDato.Entero, false, Recuentos),
        ],
        [
            new("Devolución", "x.documento"),
            new("Fecha", "x.fecha", FormatoDato.Fecha),
            new("Proveedor", "coalesce(pr.nombre, x.proveedor_nombre)"),
            new("Código", "p.referencia"),
            new("Descripción", "x.descripcion"),
            new("Albarán", "x.albaran"),
            new("Cantidad", "x.cantidad", FormatoDato.Cantidad, true),
            new("Precio", "x.precio", FormatoDato.Precio),
            new("Importe", "x.importe", FormatoDato.Importe, true),
            new("Pendiente de compensar", "x.pendiente", FormatoDato.Importe, true),
        ],
        "devoluciones-compra", "x.documento_id");
}
