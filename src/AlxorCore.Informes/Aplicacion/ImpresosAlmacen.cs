using AlxorCore.Documentos.Aplicacion;
using AlxorCore.Inventario.Aplicacion;
using AlxorCore.Inventario.Dominio;
using AlxorCore.Nucleo.Aplicacion;
using AlxorCore.Nucleo.Comun;
using static AlxorCore.Informes.Aplicacion.FormatoPrecios;

namespace AlxorCore.Informes.Aplicacion;

/// <summary>Los documentos y los movimientos de almacén, en papel y en hoja de cálculo.</summary>
public static class ImpresosAlmacen
{
    /// <summary>El documento, con sitio para firmar. Lo que se da de baja por merma, caducidad, rotura o robo sale como justificante de baja.</summary>
    public static FichaPdf Documento(DocumentoAlmacenDto d)
    {
        ArgumentNullException.ThrowIfNull(d);
        var regularizacion = d.Tipo == nameof(TipoDocumentoAlmacen.Regularizacion);
        var registrado = d.Estado != nameof(EstadoDocumentoAlmacen.Borrador);
        var avisos = new List<FichaPdfAviso>();
        if (!registrado)
        {
            avisos.Add(new FichaPdfAviso("Borrador: todavía no se ha movido nada."));
        }
        else if (d.Estado == nameof(EstadoDocumentoAlmacen.Anulado))
        {
            avisos.Add(new FichaPdfAviso($"ANULADO{(d.MotivoAnulacion is null ? "" : $": {d.MotivoAnulacion}")}", TonoFichaPdf.Alerta));
        }

        var datos = new List<FichaPdfDato>
        {
            new("Fecha", Fecha(d.Fecha)),
            new("Almacén", d.Almacen),
            new("Motivo", d.Motivo),
        };
        void Dato(string etiqueta, string? valor)
        {
            if (!string.IsNullOrWhiteSpace(valor))
            {
                datos.Add(new FichaPdfDato(etiqueta, valor));
            }
        }

        Dato("Proveedor", d.Proveedor);
        Dato("Su documento", d.Referencia);
        Dato(d.Tipo == nameof(TipoDocumentoAlmacen.Entrada) ? "Lo trae" : "Se lo lleva", d.Persona);
        Dato("Centro de coste", d.CentroCoste);
        Dato("Proyecto", d.Proyecto);
        Dato("Registrado por", d.RegistradoPorNombre);

        IReadOnlyList<InformePdfColumna> columnas = regularizacion
            ? [Col("Código", 1f), Col("Artículo", 3f), Col("Ubicación", 1f), Cifra("Había"), Cifra("Hay"), Cifra("Diferencia"), Cifra("Importe")]
            : [Col("Código", 1f), Col("Artículo", 3f), Col("Ubicación", 1f), Cifra("Cantidad"), Cifra("Coste"), Cifra("Importe")];
        var filas = d.Lineas.Select(l => regularizacion
            ? Celdas(l.Codigo ?? "", Articulo(l), l.Ubicacion ?? "", l.Habia is { } habia ? habia.EnEspanol() : "", Con(l.Cantidad, l.Unidad), l.Habia is null ? "" : ConSigno(l.Variacion), Importe(l, registrado))
            : Celdas(l.Codigo ?? "", Articulo(l), l.Ubicacion ?? "", Con(l.Cantidad, l.Unidad), l.CosteUnitario is { } coste ? Redondeo.FormatearPrecio(coste) : "", Importe(l, registrado))).ToList();
        var totales = registrado || d.Importe != 0m ? Enumerable.Repeat("", columnas.Count - 2).Prepend("Total").Append(Redondeo.Formatear(d.Importe)).ToArray() : null;
        var secciones = new List<FichaPdfSeccion> { new(regularizacion ? "Lo que se ha corregido" : "Mercancía", columnas, filas, totales, SinDatos: "Sin líneas.") };

        var firmas = d.Tipo switch
        {
            nameof(TipoDocumentoAlmacen.Entrada) => (string[])["Entregado por", "Recibido en almacén"],
            nameof(TipoDocumentoAlmacen.Regularizacion) => ["Contado por", "Visto bueno"],
            nameof(TipoDocumentoAlmacen.Consumo) => ["Entregado en almacén", "Recibido por"],
            _ => EsBaja(d) ? ["Responsable de almacén", "Visto bueno"] : ["Entregado en almacén", "Recibido por"],
        };
        var numero = d.Numero ?? "Borrador";
        return new FichaPdf(Titulo(d), numero, datos, [], secciones, avisos, $"{GenerarPdfFicha.Slug(d.Numero?.Replace('/', '-') ?? $"borrador {d.Tipo}")}.pdf")
        {
            Texto = d.Observaciones,
            Firmas = firmas,
        };
    }

    public static InformePdf Lista(ListaDocumentosAlmacenDto lista, string? subtitulo)
    {
        ArgumentNullException.ThrowIfNull(lista);
        return new InformePdf("Documentos de almacén", subtitulo,
            [Col("Fecha", 1.1f), Col("Número", 1.3f), Col("Tipo", 1.2f), Col("Motivo", 1.6f), Col("Almacén", 1.5f), Col("Artículos", 2.6f), Col("Estado", 1f), Cifra("Importe")],
            lista.Documentos.Select(d => Celdas(Fecha(d.Fecha), d.Numero ?? "", Tipo(d.Tipo), d.Motivo, d.Almacen, d.Articulos, d.Estado, Redondeo.Formatear(d.Importe))).ToList(),
            ["Total", "", "", "", "", "", "", Redondeo.Formatear(lista.Documentos.Where(d => d.Estado == nameof(EstadoDocumentoAlmacen.Registrado)).Sum(d => d.Importe))]);
    }

    public static string CsvLista(ListaDocumentosAlmacenDto lista)
    {
        ArgumentNullException.ThrowIfNull(lista);
        return Csv(["Fecha", "Número", "Tipo", "Motivo", "Almacén", "Artículos", "Líneas", "Estado", "Referencia", "Persona", "Proveedor", "Importe", "Usuario"],
            lista.Documentos.Select(d => new string?[] { Fecha(d.Fecha), d.Numero, Tipo(d.Tipo), d.Motivo, d.Almacen, d.Articulos, Cantidad(d.Lineas), d.Estado, d.Referencia, d.Persona, d.Proveedor,
                Num(d.Importe), d.Usuario }));
    }

    public static InformePdf Movimientos(ListaMovimientosDto lista, string? subtitulo)
    {
        ArgumentNullException.ThrowIfNull(lista);
        return new InformePdf("Movimientos de almacén", subtitulo,
            [Col("Fecha", 1.2f), Col("Movimiento", 1.4f), Col("Artículo", 2.6f), Col("Almacén", 1.5f), Col("Lote", 1.1f), Cifra("Cantidad"), Cifra("Importe"), Col("Motivo", 1.7f), Col("Documento", 1.4f), Col("Usuario", 1.2f)],
            lista.Movimientos.Select(m => Celdas(Fecha(m.Fecha), Movimiento(m.Tipo), m.Codigo is null ? m.Articulo : $"{m.Codigo} · {m.Articulo}",
                m.Ubicacion is null ? m.Almacen : $"{m.Almacen} · {m.Ubicacion}", m.Lote ?? "", Con(m.Cantidad, m.Unidad), m.Importe is { } importe ? Redondeo.Formatear(importe) : "",
                m.Motivo ?? "", m.Referencia ?? "", m.Usuario ?? "")).ToList(), null);
    }

    public static string CsvMovimientos(ListaMovimientosDto lista)
    {
        ArgumentNullException.ThrowIfNull(lista);
        return Csv(["Fecha", "Movimiento", "Código", "Artículo", "Almacén", "Ubicación", "Lote", "Cantidad", "Unidad", "Coste", "Importe", "Coste estimado", "Motivo", "Documento", "Usuario", "Anulado"],
            lista.Movimientos.Select(m => new string?[] { Fecha(m.Fecha), Movimiento(m.Tipo), m.Codigo, m.Articulo, m.Almacen, m.Ubicacion, m.Lote, Num(m.Cantidad), m.Unidad, Num(m.CosteUnitario),
                Num(m.Importe), m.CosteUnitario is null ? "" : m.CosteEstimado ? "Sí" : "No", m.Motivo, m.Referencia, m.Usuario, m.Anulado ? "Sí" : m.Anula ? "Es la anulación" : "" }));
    }

    private static bool EsBaja(DocumentoAlmacenDto d) => d.Tipo == nameof(TipoDocumentoAlmacen.Salida)
        && d.Clase is nameof(ClaseMotivoAlmacen.Merma) or nameof(ClaseMotivoAlmacen.Caducidad) or nameof(ClaseMotivoAlmacen.Rotura) or nameof(ClaseMotivoAlmacen.Robo);

    private static string Titulo(DocumentoAlmacenDto d) => d.Tipo switch
    {
        nameof(TipoDocumentoAlmacen.Entrada) => "ENTRADA DE ALMACÉN",
        nameof(TipoDocumentoAlmacen.Regularizacion) => "REGULARIZACIÓN DE EXISTENCIAS",
        nameof(TipoDocumentoAlmacen.Consumo) => "VALE DE CONSUMO",
        _ => EsBaja(d) ? "JUSTIFICANTE DE BAJA DE EXISTENCIAS" : "SALIDA DE ALMACÉN",
    };

    internal static string Tipo(string tipo) => tipo == nameof(TipoDocumentoAlmacen.Regularizacion) ? "Regularización" : tipo;

    internal static string Movimiento(string tipo) => tipo switch
    {
        nameof(TipoMovimientoInventario.TraspasoSalida) => "Traspaso (sale)",
        nameof(TipoMovimientoInventario.TraspasoEntrada) => "Traspaso (entra)",
        nameof(TipoMovimientoInventario.DevolucionVenta) => "Devolución de venta",
        _ => tipo,
    };

    private static string Articulo(LineaDocumentoAlmacenDto l) => string.Join("\n", new[]
    {
        l.Articulo,
        l.Lote is null ? null : $"Lote {l.Lote}{(l.Caducidad is null ? "" : $" · caduca el {Fecha(l.Caducidad)}")}",
        l.CentroCoste is null ? null : $"Centro: {l.CentroCoste}",
        l.Observaciones,
    }.Where(x => !string.IsNullOrWhiteSpace(x)));

    private static string Importe(LineaDocumentoAlmacenDto l, bool registrado) => registrado || l.Importe != 0m ? Redondeo.Formatear(l.Importe) : "";

    private static string ConSigno(decimal n) => (n > 0m ? "+" : "") + n.EnEspanol();

    private static string Con(decimal n, string? unidad) => string.IsNullOrWhiteSpace(unidad) ? n.EnEspanol() : $"{n.EnEspanol()} {unidad}";

    private static string Csv(string[] cabecera, IEnumerable<string?[]> filas) => string.Join("\r\n", filas.Select(FormatoPrecios.Fila).Prepend(FormatoPrecios.Fila(cabecera))) + "\r\n";

    private static string[] Celdas(params string[] celdas) => celdas;

    private static InformePdfColumna Col(string titulo, float peso) => new(titulo, false, peso);

    private static InformePdfColumna Cifra(string titulo) => new(titulo, true);
}
