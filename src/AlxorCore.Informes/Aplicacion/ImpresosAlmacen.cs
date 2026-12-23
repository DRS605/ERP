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
        if (d.Tipo == nameof(TipoDocumentoAlmacen.Traspaso))
        {
            return Traspaso(d);
        }

        var regularizacion = d.Tipo == nameof(TipoDocumentoAlmacen.Regularizacion);
        var registrado = d.Estado != nameof(EstadoDocumentoAlmacen.Borrador);
        var avisos = Avisos(d);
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
        return new FichaPdf(Titulo(d), d.Numero ?? "Borrador", datos, [], secciones, avisos, Archivo(d)) { Texto = d.Observaciones, Firmas = firmas };
    }

    /// <summary>El albarán de un traspaso: de dónde sale, a dónde va, quién lo lleva y, si ya ha llegado algo, qué y cuándo. No lleva importes: viaja con la mercancía.</summary>
    private static FichaPdf Traspaso(DocumentoAlmacenDto d)
    {
        var datos = new List<FichaPdfDato> { new("Fecha", Fecha(d.Fecha)), new("Motivo", d.Motivo), new("Sale de", Lugar(d.Sale, d.Almacen)), new("Va a", Lugar(d.Llega, d.AlmacenDestino ?? "")) };
        void Dato(string etiqueta, string? valor)
        {
            if (!string.IsNullOrWhiteSpace(valor))
            {
                datos.Add(new FichaPdfDato(etiqueta, valor));
            }
        }

        Dato("Transportista", d.Transportista);
        Dato("Matrícula", d.Matricula);
        Dato("Se lo lleva", d.Persona);
        Dato("Bultos", d.Bultos?.ToString(System.Globalization.CultureInfo.InvariantCulture));
        Dato("Peso", d.Peso is { } peso ? $"{peso.EnEspanol()} kg" : null);
        Dato("Referencia", d.Referencia);
        Dato("Enviado por", d.RegistradoPorNombre);

        // Qué ha llegado de cada línea solo se dice cuando ha llegado algo: hasta entonces, sitio para apuntarlo.
        var llego = d.Recepciones.Count > 0;
        var (salen, entran) = (d.Lineas.Any(l => l.Ubicacion is not null), d.Lineas.Any(l => l.UbicacionDestino is not null));
        IReadOnlyList<InformePdfColumna> columnas = [Col("Código", 1f), Col("Artículo", 3f), .. salen ? [Col("Sale de", 1.2f)] : Array.Empty<InformePdfColumna>(),
            .. entran ? [Col("Va a", 1.2f)] : Array.Empty<InformePdfColumna>(), Cifra("Cantidad"),
            .. llego ? [Cifra("Recibido"), Cifra("No llegó")] : Array.Empty<InformePdfColumna>(), Cifra("Kg")];
        var filas = d.Lineas.Select(l => (string[])[l.Codigo ?? "", Articulo(l), .. salen ? [l.Ubicacion ?? ""] : Array.Empty<string>(), .. entran ? [l.UbicacionDestino ?? ""] : Array.Empty<string>(), Con(l.Cantidad, l.Unidad),
            .. llego ? [l.Recibida.EnEspanol(), l.Cantidad == l.Recibida ? "" : (l.Cantidad - l.Recibida).EnEspanol()] : Array.Empty<string>(), l.Peso?.EnEspanol() ?? ""]).ToList();
        var secciones = new List<FichaPdfSeccion>
        {
            new("Mercancía", columnas, filas, d.Peso is { } total ? Enumerable.Repeat("", columnas.Count - 2).Prepend("Total").Append(total.EnEspanol()).ToArray() : null, SinDatos: "Sin líneas."),
        };
        if (llego)
        {
            var lineas = d.Lineas.ToDictionary(l => l.Id);
            secciones.Add(new FichaPdfSeccion("Recepción", [Col("Fecha", 1.2f), Col("Recibido por", 1.5f), Col("Qué llegó", 3.4f), Col("Observaciones", 2f)], d.Recepciones.Select(r => Celdas(Fecha(r.Fecha),
                r.Persona ?? r.Usuario ?? "", string.Join("\n", r.Lineas.Select(l => LoQueLlego(lineas.GetValueOrDefault(l.LineaId), l, r.MotivoBaja))), r.Observaciones ?? "")).ToList()));
        }

        return new FichaPdf(Titulo(d), d.Numero ?? "Borrador", datos, [], secciones, Avisos(d), Archivo(d)) { Texto = d.Observaciones, Firmas = ["Entregado en almacén", "Transportista", "Recibido por"] };
    }

    private static string LoQueLlego(LineaDocumentoAlmacenDto? linea, LineaRecepcionTraspasoDto l, string? motivoBaja)
    {
        var partes = new[]
        {
            l.Recibida > 0m ? $"{l.Recibida.EnEspanol()} recibidos{(l.Ubicacion is null ? "" : $" en {l.Ubicacion}")}" : null,
            l.Perdida > 0m ? $"{l.Perdida.EnEspanol()} de baja{(motivoBaja is null ? "" : $" ({motivoBaja})")}" : null,
            l.Devuelta > 0m ? $"{l.Devuelta.EnEspanol()} de vuelta al origen" : null,
        }.Where(p => p is not null);
        return $"{linea?.Articulo ?? "(línea)"}: {string.Join(", ", partes)}";
    }

    private static string Lugar(LugarTraspasoDto? l, string nombre) =>
        string.Join("\n", new[] { l?.Nombre ?? nombre, l?.Direccion, l?.Responsable is null && l?.Telefono is null ? null : string.Join(" · ", new[] { l.Responsable, l.Telefono }.Where(x => !string.IsNullOrWhiteSpace(x))), l?.Horario }
            .Where(x => !string.IsNullOrWhiteSpace(x)));

    private static List<FichaPdfAviso> Avisos(DocumentoAlmacenDto d) => d.Estado switch
    {
        nameof(EstadoDocumentoAlmacen.Borrador) => [new FichaPdfAviso("Borrador: todavía no se ha movido nada.")],
        nameof(EstadoDocumentoAlmacen.Anulado) => [new FichaPdfAviso($"ANULADO{(d.MotivoAnulacion is null ? "" : $": {d.MotivoAnulacion}")}", TonoFichaPdf.Alerta)],
        _ => [],
    };

    private static string Archivo(DocumentoAlmacenDto d) => $"{GenerarPdfFicha.Slug(d.Numero?.Replace('/', '-') ?? $"borrador {d.Tipo}")}.pdf";

    public static InformePdf Lista(ListaDocumentosAlmacenDto lista, string? subtitulo)
    {
        ArgumentNullException.ThrowIfNull(lista);
        return new InformePdf(lista.Documentos.Count > 0 && lista.Documentos.All(d => d.Tipo == nameof(TipoDocumentoAlmacen.Traspaso)) ? "Traspasos entre almacenes" : "Documentos de almacén", subtitulo,
            [Col("Fecha", 1.1f), Col("Número", 1.3f), Col("Tipo", 1.2f), Col("Motivo", 1.6f), Col("Almacén", 1.5f), Col("Artículos", 2.6f), Col("Estado", 1f), Cifra("Importe")],
            lista.Documentos.Select(d => Celdas(Fecha(d.Fecha), d.Numero ?? "", Tipo(d.Tipo), d.Motivo, d.AlmacenDestino is null ? d.Almacen : $"{d.Almacen} → {d.AlmacenDestino}", d.Articulos, Estado(d), Redondeo.Formatear(d.Importe))).ToList(),
            ["Total", "", "", "", "", "", "", Redondeo.Formatear(lista.Documentos.Where(d => d.Estado is nameof(EstadoDocumentoAlmacen.Registrado) or nameof(EstadoDocumentoAlmacen.Enviado)).Sum(d => d.Importe))]);
    }

    public static string CsvLista(ListaDocumentosAlmacenDto lista)
    {
        ArgumentNullException.ThrowIfNull(lista);
        return Csv(["Fecha", "Número", "Tipo", "Motivo", "Almacén", "Va a", "Artículos", "Líneas", "Estado", "Llegó", "Referencia", "Persona", "Proveedor", "Importe", "Usuario"],
            lista.Documentos.Select(d => new string?[] { Fecha(d.Fecha), d.Numero, Tipo(d.Tipo), d.Motivo, d.Almacen, d.AlmacenDestino, d.Articulos, Cantidad(d.Lineas), Estado(d), d.Llego is { } llego ? Fecha(llego) : null, d.Referencia, d.Persona, d.Proveedor,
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
        nameof(TipoDocumentoAlmacen.Traspaso) => "ALBARÁN DE TRASPASO",
        _ => EsBaja(d) ? "JUSTIFICANTE DE BAJA DE EXISTENCIAS" : "SALIDA DE ALMACÉN",
    };

    internal static string Tipo(string tipo) => tipo == nameof(TipoDocumentoAlmacen.Regularizacion) ? "Regularización" : tipo;

    private static string Estado(ResumenDocumentoAlmacenDto d) => d.Estado == nameof(EstadoDocumentoAlmacen.Enviado) ? "En camino"
        : d is { Tipo: nameof(TipoDocumentoAlmacen.Traspaso), Estado: nameof(EstadoDocumentoAlmacen.Registrado) } ? "Recibido" : d.Estado;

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

    private static string Con(decimal n, string? unidad) => CantidadEscrita.Con(n, unidad);

    private static string Csv(string[] cabecera, IEnumerable<string?[]> filas) => string.Join("\r\n", filas.Select(FormatoPrecios.Fila).Prepend(FormatoPrecios.Fila(cabecera))) + "\r\n";

    private static string[] Celdas(params string[] celdas) => celdas;

    private static InformePdfColumna Col(string titulo, float peso) => new(titulo, false, peso);

    private static InformePdfColumna Cifra(string titulo) => new(titulo, true);
}
