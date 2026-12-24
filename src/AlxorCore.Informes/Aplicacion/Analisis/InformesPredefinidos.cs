namespace AlxorCore.Informes.Aplicacion.Analisis;

/// <summary>Un informe listo para abrir, que después se puede cambiar y guardar con otro nombre.</summary>
/// <param name="Periodo">El que se pone al abrirlo: «anio», «mes», «trimestre», «doce_meses» o «todo».</param>
/// <param name="Consulta">Sin fechas: las pone el periodo.</param>
public sealed record InformePredefinido(string Clave, string Nombre, string Periodo, ConsultaAnalisis Consulta);

/// <summary>Los informes de cada origen de datos.</summary>
public static class InformesPredefinidos
{
    private const string Anio = "anio";
    private const string DoceMeses = "doce_meses";
    private const string Todo = "todo";

    public static IReadOnlyList<InformePredefinido> Todos { get; } =
    [
        // Ventas
        new("ventas-cliente", "Ventas por cliente", Anio,
            new("ventas", ["cliente"], ["base", "margen"], Comparar: Comparacion.AnioAnterior, Participacion: true)),
        new("ventas-articulo", "Ventas por artículo", Anio, new("ventas", ["articulo"], ["base", "cantidad", "kilos", "precio_medio", "margen", "margen_pct"], Participacion: true)),
        new("ventas-familia", "Ventas por familia", Anio, new("ventas", ["familia_principal", "familia"], ["base", "cantidad", "kilos", "margen", "margen_pct"], Participacion: true)),
        new("ventas-marca", "Ventas por marca", Anio, new("ventas", ["marca", "articulo"], ["base", "cantidad", "margen", "margen_pct"], Participacion: true)),
        new("ventas-comercial", "Ventas por comercial", Anio, new("ventas", ["comercial", "cliente"], ["base", "margen", "margen_pct", "comision", "margen_neto"], Participacion: true)),
        new("ventas-zona", "Ventas por zona y provincia", Anio, new("ventas", ["zona", "provincia"], ["base", "kilos", "clientes", "margen", "margen_pct"], Participacion: true)),
        new("ventas-tipo-cliente", "Ventas por tipo de cliente", Anio, new("ventas", ["tipo_cliente", "cliente"], ["base", "facturas", "factura_media", "margen", "margen_pct"], Participacion: true)),
        new("ventas-mercado", "Ventas por mercado y país", Anio, new("ventas", ["mercado", "pais"], ["base", "cuota", "total", "clientes"], Participacion: true)),
        new("evolucion-mensual", "Evolución mensual de ventas", Anio, new("ventas", ["mes"], ["base", "margen", "facturas"], Comparar: Comparacion.AnioAnterior)),
        new("ventas-cliente-mes", "Ventas por cliente y mes", Anio, new("ventas", ["cliente"], ["base"], Columna: "mes")),
        new("ventas-familia-mes", "Ventas por familia y mes", Anio, new("ventas", ["familia"], ["base"], Columna: "mes")),
        new("unidades-articulo-mes", "Unidades por artículo y mes", Anio, new("ventas", ["articulo"], ["cantidad"], Columna: "mes")),
        new("variacion-cliente", "Variación de ventas por cliente", Anio,
            new("ventas", ["cliente"], ["base", "margen"], Comparar: Comparacion.AnioAnterior, Orden: "base", Ascendente: true, OrdenSobre: OrdenSobre.Diferencia)),
        new("abc-clientes", "Análisis ABC de clientes", DoceMeses, new("ventas", ["cliente"], ["base", "margen", "margen_pct"], Participacion: true, Abc: true)),
        new("abc-articulos", "Análisis ABC de artículos", DoceMeses, new("ventas", ["articulo"], ["base", "cantidad", "margen", "margen_pct"], Participacion: true, Abc: true)),
        new("margen-articulo", "Rentabilidad por artículo", Anio, new("ventas", ["familia", "articulo"], ["margen", "margen_pct", "margen_coste", "base", "coste", "margen_kilo"], Orden: "margen")),
        new("descuentos-cliente", "Descuentos por cliente", Anio, new("ventas", ["cliente", "articulo"], ["descuento", "descuento_pct", "bruto", "base"], Orden: "descuento")),
        new("conceptos-adicionales", "Conceptos adicionales facturados", Anio,
            new("ventas", ["concepto", "cliente"], ["conceptos", "facturas"], Filtros: [new FiltroAnalisis("tipo_linea", Valores: ["Concepto"])])),
        new("rectificativas-causa", "Rectificativas por causa", Anio,
            new("ventas", ["causa", "cliente"], ["base", "rectificativas"], Filtros: [new FiltroAnalisis("tipo_documento", Valores: ["Rectificativa"])], Orden: "base", Ascendente: true)),
        new("mostrador", "Ventas de mostrador por caja", "mes",
            new("ventas", ["caja", "dia"], ["total", "base", "facturas", "factura_media"], Filtros: [new FiltroAnalisis("origen", Valores: ["Mostrador"])])),

        // Albaranes
        new("entregas-cliente", "Entregas por cliente", Anio, new("albaranes", ["cliente"], ["importe", "facturado", "pendiente", "kilos", "albaranes"])),
        new("entregas-transportista", "Entregas por transportista", Anio, new("albaranes", ["transportista", "zona"], ["albaranes", "kilos", "bultos", "pales", "kilos_albaran"])),
        new("entregas-almacen", "Entregas por almacén y mes", Anio, new("albaranes", ["almacen"], ["kilos"], Columna: "mes")),
        new("margen-albaran", "Margen por albarán", "mes", new("albaranes", ["cliente", "documento"], ["importe", "coste", "margen", "margen_pct"])),

        // Pedidos
        new("pedidos-mes", "Evolución mensual de pedidos", Anio, new("pedidos", ["mes"], ["importe", "pedidos", "pedido_medio"], Comparar: Comparacion.AnioAnterior)),
        new("cartera-entrega", "Cartera por fecha de entrega", Todo, new("pedidos", ["semana", "cliente"], ["pendiente", "cantidad_pendiente", "kilos_pendientes"], Fecha: "entrega",
            Condiciones: [new CondicionAnalisis("cantidad_pendiente", OperadorCondicion.MayorQue, 0m)])),
        new("servicio-cliente", "Nivel de servicio por cliente", Anio, new("pedidos", ["cliente"], ["servicio", "en_plazo", "dias", "importe", "pendiente", "pedidos"], Orden: "importe")),
        new("servicio-articulo", "Nivel de servicio por artículo", Anio, new("pedidos", ["articulo"], ["servicio", "en_plazo", "cantidad", "cantidad_servida", "cantidad_pendiente", "cantidad_anulada"], Orden: "cantidad")),
        new("pedidos-via", "Pedidos por vía de entrada", Anio, new("pedidos", ["via"], ["pedidos", "importe", "pedido_medio"])),

        // Presupuestos
        new("conversion-comercial", "Conversión de presupuestos por comercial", Anio, new("presupuestos", ["comercial", "cliente"], ["importe", "aceptado", "conversion", "rechazado", "caducado", "en_curso"])),
        new("conversion-mes", "Conversión de presupuestos por mes", Anio, new("presupuestos", ["mes"], ["presupuestos", "aceptados", "conversion_numero", "importe", "aceptado", "conversion"])),
        new("motivos-rechazo", "Presupuestos rechazados por motivo", Anio, new("presupuestos", ["motivo", "cliente"], ["importe", "presupuestos"], Filtros: [new FiltroAnalisis("estado", Valores: ["Rechazado"])])),

        // Devoluciones
        new("devoluciones-motivo", "Devoluciones por motivo", Anio, new("devoluciones", ["motivo", "articulo"], ["importe", "cantidad", "devoluciones"], Participacion: true)),
        new("devoluciones-cliente", "Devoluciones por cliente", Anio, new("devoluciones", ["cliente"], ["importe", "abonado", "pendiente", "devoluciones"])),
        new("devoluciones-articulo", "Devoluciones por artículo", Anio, new("devoluciones", ["articulo", "motivo"], ["cantidad", "kilos", "importe"], Orden: "importe")),
    ];

    /// <summary>Los de un área.</summary>
    public static IReadOnlyList<InformePredefinido> De(string? area) => Todos.Where(i => area is null || OrigenesAnalisis.Buscar(i.Consulta.Datos)?.Area == area).ToList();
}
