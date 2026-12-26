using System.Globalization;
using AlxorCore.Documentos.Aplicacion;
using AlxorCore.Nucleo.Comun;
using static AlxorCore.Informes.Aplicacion.FormatoPrecios;

namespace AlxorCore.Informes.Aplicacion;

/// <summary>Cómo se llaman las situaciones de los documentos pendientes en pantalla, en los impresos y en las hojas de cálculo.</summary>
public static class NombrePendientes
{
    public static string De(SituacionPresupuestoPendiente situacion) => situacion switch
    {
        SituacionPresupuestoPendiente.SinEnviar => "Sin enviar",
        SituacionPresupuestoPendiente.ProximoACaducar => "Próximo a caducar",
        SituacionPresupuestoPendiente.Caducado => "Caducado",
        SituacionPresupuestoPendiente.AceptadoEnParte => "Aceptado en parte",
        _ => "Enviado",
    };

    public static string De(SituacionPedidoPendiente situacion) => situacion switch
    {
        SituacionPedidoPendiente.ConRetraso => "Con retraso",
        SituacionPedidoPendiente.Servible => "Con existencias",
        _ => "Existencias insuficientes",
    };

    public static string De(SituacionAlbaranPendiente situacion) => situacion switch
    {
        SituacionAlbaranPendiente.SinPrecio => "Sin valorar",
        SituacionAlbaranPendiente.FueraDePlazo => "Fuera de plazo",
        _ => "Por facturar",
    };

    public static string De(SituacionLineaPorRecibir situacion) => situacion switch
    {
        SituacionLineaPorRecibir.ConRetraso => "Con retraso",
        SituacionLineaPorRecibir.Prevista => "En plazo",
        SituacionLineaPorRecibir.SinFecha => "Sin fecha prevista",
        SituacionLineaPorRecibir.SinEnviar => "Pedido sin enviar",
        _ => "Facturado sin recibir",
    };

    public static string De(SituacionAlbaranPorFacturar situacion) => situacion switch
    {
        SituacionAlbaranPorFacturar.SinPrecio => "Sin valorar",
        SituacionAlbaranPorFacturar.FueraDePlazo => "Fuera de plazo",
        SituacionAlbaranPorFacturar.SinContabilizar => "Sin contabilizar",
        _ => "Por facturar",
    };

    public static string De(SituacionDevolucionPendiente situacion) => situacion switch
    {
        SituacionDevolucionPendiente.PorAbonar => "Pendiente de abono",
        SituacionDevolucionPendiente.PorReponer => "Pendiente de reposición",
        _ => "Pendiente de salida",
    };

    public static string De(AgrupacionPendientes por) => por switch
    {
        AgrupacionPendientes.Proveedor => "Por proveedor",
        AgrupacionPendientes.Comprador => "Por comprador",
        AgrupacionPendientes.Causa => "Por causa",
        AgrupacionPendientes.Cliente => "Por cliente",
        AgrupacionPendientes.Comercial => "Por comercial",
        AgrupacionPendientes.Zona => "Por zona de reparto",
        AgrupacionPendientes.Situacion => "Por situación",
        AgrupacionPendientes.Mes => "Por mes",
        AgrupacionPendientes.Entrega => "Por fecha de entrega",
        AgrupacionPendientes.Semana => "Por semana de entrega",
        AgrupacionPendientes.Articulo => "Por artículo",
        AgrupacionPendientes.Familia => "Por familia",
        AgrupacionPendientes.Almacen => "Por almacén",
        AgrupacionPendientes.Pedido => "Por pedido",
        _ => "",
    };

    /// <summary>El mismo nombre, de título de columna: «Por artículo» → «Artículo».</summary>
    public static string Columna(AgrupacionPendientes por) => De(por) is { Length: > 4 } nombre ? char.ToUpperInvariant(nombre[4]) + nombre[5..] : "";
}

/// <summary>Los documentos pendientes en papel y en hoja de cálculo.</summary>
public static class ImpresoDocumentosPendientes
{
    /// <param name="filtros">Los que se han aplicado, ya escritos. Vacío = ninguno.</param>
    /// <param name="resumen">Solo los totales de cada grupo.</param>
    public static InformePdf Presupuestos(InformePendientes<PresupuestoPendiente> datos, string filtros, bool resumen = false) => Componer(datos, "PRESUPUESTOS PENDIENTES", filtros, resumen,
        [Col("Presupuesto", 1.7f), Col("Fecha", 1.35f), Col("Validez", 1.35f), Cifra("Días", 0.7f), Col("Cliente", 3.2f), Col("Referencia", 1.7f), Col("Comercial", 1.8f), Col("Situación", 1.9f), Cifra("Importe", 1.4f)],
        p => [p.Numero, Fecha(p.Fecha), Fecha(p.Validez), Entero(p.DiasRestantes), p.Cliente, p.Referencia ?? "", p.Comercial ?? "", NombrePendientes.De(p.Situacion), Redondeo.Formatear(p.Importe)],
        (nombre, t) => ["", "", "", "", nombre, "", "", Documentos(t, "presupuesto", "presupuestos"), Redondeo.Formatear(t.Importe)]);

    public static InformePdf Pedidos(InformePendientes<PedidoPendiente> datos, string filtros, bool resumen = false) => Componer(datos, "PEDIDOS PENDIENTES DE SERVIR", filtros, resumen,
        [Col("Pedido", 1.6f), Col("Entrega", 1.35f), Cifra("Retraso", 0.85f), Col("Cliente", 2.6f), Col("Artículo", 3.2f), Cifra("Pedida", 1f), Cifra("Servida", 1f), Cifra("Pendiente", 1.15f), Cifra("Disponible", 1.2f), Cifra("Kg netos", 1.05f),
            Cifra("Importe", 1.35f)],
        p =>
        [
            p.Linea.Urgente ? $"{p.Linea.Pedido} (urgente)" : p.Linea.Pedido, Fecha(p.Linea.FechaEntrega), p.DiasDeRetraso > 0 ? Entero(p.DiasDeRetraso) : "", p.Linea.Cliente,
            p.Linea.Codigo is { Length: > 0 } codigo ? $"{codigo} · {p.Linea.Descripcion}" : p.Linea.Descripcion, Cantidad(p.Linea.Pedida), Cantidad(p.Linea.Servida), ConUnidad(p.Linea.Pendiente, p.Linea.Unidad),
            p.Linea.Disponible is { } hay ? Cantidad(hay) : "", Num(p.Linea.Kilos), Redondeo.Formatear(p.Linea.Importe),
        ],
        (nombre, t) =>
        [
            "", "", "", nombre, Documentos(t, "pedido", "pedidos"), "", "", t.Cantidad is { } cantidad ? Cantidad(cantidad) : "", Num(t.Disponible), Num(t.Kilos), Redondeo.Formatear(t.Importe),
        ]);

    public static InformePdf Albaranes(InformePendientes<AlbaranPendiente> datos, string filtros, bool resumen = false) => Componer(datos, "ALBARANES PENDIENTES DE FACTURAR", filtros, resumen,
        [Col("Albarán", 1.7f), Col("Fecha", 1.35f), Cifra("Días", 0.7f), Col("Cliente", 2.9f), Col("Referencia", 1.6f), Col("Pedido", 1.7f), Col("Comercial", 1.7f), Col("Situación", 1.5f), Col("Plazo", 1.35f), Cifra("Pendiente", 1.4f)],
        a => [a.Numero, Fecha(a.Fecha), Entero(a.Dias), Recibe(a), a.Referencia ?? "", string.Join(", ", a.Pedidos.Select(p => p.Numero)), a.Comercial ?? "", NombrePendientes.De(a.Situacion), Fecha(a.Plazo), Redondeo.Formatear(a.Importe)],
        (nombre, t) => ["", "", "", nombre, "", "", "", Documentos(t, "albarán", "albaranes"), "", Redondeo.Formatear(t.Importe)]);

    public static string CsvPresupuestos(InformePendientes<PresupuestoPendiente> datos) => Hoja(datos,
        ["Presupuesto", "Fecha", "Validez", "Días restantes", "Días desde el envío", "Cliente", "Facturar a", "Referencia", "Comercial", "Zona", "Situación", "Importe"],
        p => [p.Numero, Fecha(p.Fecha), Fecha(p.Validez), Entero(p.DiasRestantes), Entero(p.DiasDesdeEnvio), p.Cliente, p.FacturarA, p.Referencia, p.Comercial, p.Zona, NombrePendientes.De(p.Situacion), Num(p.Importe)]);

    public static string CsvPedidos(InformePendientes<PedidoPendiente> datos) => Hoja(datos,
        ["Pedido", "Fecha", "Entrega", "Días de retraso", "Urgente", "Referencia", "Cliente", "Dirección de envío", "Comercial", "Zona", "Almacén", "Transportista", "Código", "Artículo", "Familia", "Unidad", "Pedida", "Servida", "Pendiente",
            "Disponible", "Falta", "Por recibir", "Kilos netos", "Importe"],
        p =>
        [
            p.Linea.Pedido, Fecha(p.Linea.Fecha), Fecha(p.Linea.FechaEntrega), Entero(p.DiasDeRetraso), p.Linea.Urgente ? "Sí" : "No", p.Linea.Referencia, p.Linea.Cliente, p.Linea.Destino?.ReplaceLineEndings(", "), p.Linea.Comercial, p.Zona,
            p.Linea.Almacen, p.Linea.Transportista, p.Linea.Codigo, p.Linea.Descripcion, p.Linea.Familia, p.Linea.Unidad, Num(p.Linea.Pedida), Num(p.Linea.Servida), Num(p.Linea.Pendiente), Num(p.Linea.Disponible), Num(p.Linea.Falta),
            Num(p.PorRecibir), Num(p.Linea.Kilos), Num(p.Linea.Importe),
        ]);

    public static string CsvAlbaranes(InformePendientes<AlbaranPendiente> datos) => Hoja(datos,
        ["Albarán", "Fecha", "Días", "Cliente", "Facturar a", "Referencia", "Pedidos", "Comercial", "Zona", "Almacén", "Situación", "Líneas sin precio", "Plazo de factura", "Base", "Pendiente"],
        a =>
        [
            a.Numero, Fecha(a.Fecha), Entero(a.Dias), a.Cliente, a.Pagador, a.Referencia, string.Join(", ", a.Pedidos.Select(p => p.Numero)), a.Comercial, a.Zona, a.Almacen, NombrePendientes.De(a.Situacion), Entero(a.SinPrecio),
            Fecha(a.Plazo), Num(a.Base), Num(a.Importe),
        ]);

    /// <summary>«pedidos-pendientes-20261224.pdf».</summary>
    public static string NombreArchivo(string documentos, DateOnly hoy, string extension) => string.Create(CultureInfo.InvariantCulture, $"{documentos}-pendientes-{hoy:yyyyMMdd}.{extension}");

    internal static InformePdf Componer<T>(InformePendientes<T> datos, string titulo, string filtros, bool resumen, InformePdfColumna[] columnas, Func<T, string[]> fila, Func<string, TotalesPendientes, string[]> suma)
    {
        ArgumentNullException.ThrowIfNull(datos);
        var filas = new List<IReadOnlyList<string>>();
        var estilos = new List<string>();
        var conNombre = datos.Agrupacion != AgrupacionPendientes.Ninguna;
        var pie = string.Join(" · ", new[] { $"Al {Fecha(datos.Hoy)}", NombrePendientes.De(datos.Agrupacion), filtros, "Importes en euros, sin IVA" }.Where(p => p.Length > 0));
        if (resumen && conNombre)
        {
            return Resumido(datos, titulo, pie);
        }

        foreach (var grupo in datos.Grupos)
        {
            if (conNombre)
            {
                filas.Add(columnas.Select((_, i) => i == 0 ? grupo.Nombre : "").ToArray());
                estilos.Add(EstiloFilaInforme.Grupo);
            }

            foreach (var linea in grupo.Lineas)
            {
                filas.Add(fila(linea));
                estilos.Add("");
            }

            if (conNombre)
            {
                filas.Add(suma($"Total de {grupo.Nombre}", grupo.Totales));
                estilos.Add(EstiloFilaInforme.Subtotal);
            }
        }

        return new InformePdf(titulo, pie, columnas, filas, datos.Grupos.Count > 0 ? suma("Total", datos.Totales) : null, estilos);
    }

    /// <summary>Una fila por grupo, solo con las columnas que tienen dato.</summary>
    private static InformePdf Resumido<T>(InformePendientes<T> datos, string titulo, string pie)
    {
        var grupos = datos.Grupos.Select(g => g.Totales).ToList();
        var cifras = new (string Titulo, bool Sale, Func<TotalesPendientes, string> Valor)[]
        {
            ("Documentos", true, t => Entero(t.Documentos)),
            ("Pendiente", grupos.Exists(t => t.Cantidad is not null), t => Num(t.Cantidad)),
            ("Disponible", grupos.Exists(t => t.Disponible is not null), t => Num(t.Disponible)),
            ("Por recibir", grupos.Exists(t => t.PorRecibir is > 0m), t => Num(t.PorRecibir)),
            ("Kg netos", grupos.Exists(t => t.Kilos is not null), t => Num(t.Kilos)),
            ("Importe", true, t => Redondeo.Formatear(t.Importe)),
        }.Where(c => c.Sale).ToList();
        string[] Fila(string nombre, TotalesPendientes t) => [nombre, .. cifras.Select(c => c.Valor(t))];
        return new InformePdf(titulo, pie, [Col(NombrePendientes.Columna(datos.Agrupacion), 5f), .. cifras.Select(c => Cifra(c.Titulo, 1.4f))],
            datos.Grupos.Select(g => (IReadOnlyList<string>)Fila(g.Nombre, g.Totales)).ToList(), datos.Grupos.Count > 0 ? Fila("Total", datos.Totales) : null, Vertical: true);
    }

    internal static string Hoja<T>(InformePendientes<T> datos, string[] cabecera, Func<T, string?[]> fila)
    {
        ArgumentNullException.ThrowIfNull(datos);
        return Csv(cabecera, datos.Grupos.SelectMany(g => g.Lineas).Select(fila));
    }

    internal static string Entero(int? n) => n?.ToString(CultureInfo.InvariantCulture) ?? "";

    internal static string ConUnidad(decimal cantidad, string? unidad) => unidad is { Length: > 0 } ? $"{Cantidad(cantidad)} {unidad}" : Cantidad(cantidad);

    private static string Recibe(AlbaranPendiente a) => a.PagadorId == a.ClienteId ? a.Cliente : $"{a.Cliente} (factura a {a.Pagador})";

    internal static string Documentos(TotalesPendientes t, string uno, string varios) => t.Documentos == 1 ? $"1 {uno}" : $"{t.Documentos.ToString(CultureInfo.InvariantCulture)} {varios}";
}
