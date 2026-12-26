using AlxorCore.Documentos.Aplicacion;
using AlxorCore.Inventario.Aplicacion;
using AlxorCore.Nucleo.Comun;
using static AlxorCore.Informes.Aplicacion.FormatoPrecios;

namespace AlxorCore.Informes.Aplicacion;

/// <summary>El informe de trazabilidad de un lote en papel y en hoja de cálculo.</summary>
public static class ImpresoTrazabilidadLote
{
    public static FichaPdf Ficha(TrazabilidadLoteDto t)
    {
        ArgumentNullException.ThrowIfNull(t);
        var avisos = new List<FichaPdfAviso>();
        if (t.Retenido is { } retenido)
        {
            avisos.Add(new FichaPdfAviso($"{Mayuscula(retenido)}.", TonoFichaPdf.Alerta));
        }

        if (t.Balance.SinJustificar != 0m)
        {
            avisos.Add(new FichaPdfAviso($"Hay {ConUnidad(Math.Abs(t.Balance.SinJustificar), t.Unidad)} {(t.Balance.SinJustificar > 0m ? "de más" : "de menos")} sin movimiento que los justifique."));
        }

        if (t.Cortada)
        {
            avisos.Add(new FichaPdfAviso("Relación incompleta: se ha superado el número máximo de niveles."));
        }

        var datos = new List<FichaPdfDato>
        {
            new("Artículo", Codigo(t.Referencia, t.Articulo)),
            new("Lote", t.Lote),
            new("Caducidad", t.Caducidad is null ? "—" : Fecha(t.Caducidad)),
            new("Fabricado", t.FechaFabricacion is null ? "—" : Fecha(t.FechaFabricacion)),
            new("Lote del proveedor", t.LoteProveedor ?? "—"),
            new("Proveedor", t.Proveedor ?? "—"),
            new("Teléfono del proveedor", t.ProveedorTelefono ?? "—"),
            new("Email del proveedor", t.ProveedorEmail ?? "—"),
        };
        if (!string.IsNullOrWhiteSpace(t.Origen))
        {
            datos.Add(new FichaPdfDato("Procedencia", t.Origen));
        }

        var b = t.Balance;
        var cifras = new List<FichaPdfCifra>
        {
            new("Entradas", ConUnidad(b.Entrado, t.Unidad)),
            new("Vendido", ConUnidad(b.Vendido, t.Unidad)),
            new("Usado en fabricación", ConUnidad(b.Usado, t.Unidad)),
            new("Otras salidas", ConUnidad(b.Otros, t.Unidad)),
            new("Existencias", ConUnidad(b.Queda, t.Unidad), Tono: b.Queda > 0m && t.Retenido is null ? TonoFichaPdf.Aviso : TonoFichaPdf.Normal),
            new("Clientes con entregas", Cantidad(t.Clientes.Count)),
        };
        if (b.Devuelto != 0m)
        {
            cifras.Insert(3, new FichaPdfCifra("Devuelto a proveedores", ConUnidad(b.Devuelto, t.Unidad)));
        }

        var devuelto = new FichaPdfSeccion("Devuelto a proveedores", [Col("Fecha", 0.9f), Col("Documento", 1.4f), Col("Proveedor", 2.2f), Col("Autorización", 1.2f), Num("Cantidad")],
            t.Devoluciones.Select(d => Fila(Fecha(d.Fecha), d.Documento ?? "", d.Proveedor ?? "", d.Autorizacion ?? "", ConUnidad(d.Cantidad, t.Unidad))).ToList());
        return new FichaPdf("TRAZABILIDAD DE LOTE", $"{t.Lote} · {t.Articulo} · a {Fecha(t.Dia)}", datos, cifras,
        [
            new("Procedencia", [Col("Fecha", 0.9f), Col("Movimiento", 1.6f), Col("Documento", 1.3f), Col("Proveedor", 2.2f), Col("Albarán", 1.2f), Num("Cantidad")],
                t.Entradas.Select(e => Fila(Fecha(e.Fecha), e.Motivo ?? "", e.Documento ?? "", e.Proveedor ?? "", e.SuAlbaran ?? "", ConUnidad(e.Cantidad, t.Unidad))).ToList(), SinDatos: "No hay ninguna entrada registrada."),
            .. t.Devoluciones.Count > 0 ? [devuelto] : Array.Empty<FichaPdfSeccion>(),
            new("Componentes utilizados", Pasos("Consumo"), t.HechoCon.Select(Paso).ToList(), SinDatos: "Sin fabricación propia."),
            new("Uso en fabricación", Pasos("Fabricado"), t.UsadoEn.Select(Paso).ToList(), SinDatos: "Sin uso en fabricación."),
            new("Clientes afectados", [Col("Cliente", 2f), Col("Teléfono", 1.4f), Col("Email", 1.8f), Col("En poder del cliente", 2.6f), Col("Documentos", 1.6f)],
                t.Clientes.Select(c => Fila(c.Cliente, c.Telefono ?? "", c.Email ?? "", string.Join("\n", c.Lleva.Select(Lleva)), string.Join(", ", c.Documentos))).ToList(), SinDatos: "Sin ventas de este lote."),
            new("Ventas", [Col("Fecha", 0.9f), Col("Documento", 1.4f), Col("Cliente", 2f), Col("Artículo", 2f), Col("Lote", 1.1f), Num("Cantidad")],
                t.Ventas.Select(v => Fila(Fecha(v.Fecha), Documento(v), v.Cliente, v.Articulo, v.Lote ?? "", ConUnidad(v.Cantidad, v.Unidad))).ToList(), SinDatos: "Sin ventas de este lote."),
            new("Existencias en almacén", [Col("Artículo", 2.6f), Col("Lote", 1.3f), Num("Existencias"), Num("Reservado"), Col("Situación", 1.2f)],
                t.Queda.Select(q => Fila(q.Articulo, q.Lote, ConUnidad(q.Stock, q.Unidad), ConUnidad(q.Reservado, q.Unidad), q.Bloqueo is null ? "Disponible" : Situacion(q.Bloqueo))).ToList()),
        ], avisos, $"trazabilidad-{GenerarPdfFicha.Slug(t.Lote)}-{t.Dia:yyyyMMdd}.pdf");
    }

    /// <summary>Todo en una tabla, con una columna que dice de qué parte es cada fila.</summary>
    public static string Csv(TrazabilidadLoteDto t)
    {
        ArgumentNullException.ThrowIfNull(t);
        var filas = new List<string> { FormatoPrecios.Fila(["Apartado", "Nivel", "Fecha", "Artículo", "Lote", "Lote del proveedor", "Cantidad", "Unidad", "Movimiento", "Documento", "Tercero", "Teléfono", "Email", "Dirección de envío"]) };
        filas.AddRange(t.Entradas.Select(e => FormatoPrecios.Fila(["Entrada", "", Fecha(e.Fecha), t.Articulo, t.Lote, t.LoteProveedor, Cantidad(e.Cantidad), t.Unidad, e.Motivo,
            string.Join(" · ", new[] { e.Documento, e.SuAlbaran }.Where(x => !string.IsNullOrWhiteSpace(x))), e.Proveedor, t.ProveedorTelefono, t.ProveedorEmail, ""])));
        filas.AddRange(t.Devoluciones.Select(d => FormatoPrecios.Fila(["Devolución a proveedor", "", Fecha(d.Fecha), t.Articulo, t.Lote, t.LoteProveedor, Cantidad(-d.Cantidad), t.Unidad, "Devolución a proveedor",
            string.Join(" · ", new[] { d.Documento, d.Autorizacion }.Where(x => !string.IsNullOrWhiteSpace(x))), d.Proveedor, "", "", ""])));
        filas.AddRange(t.HechoCon.Select(p => DePaso("Fabricado con", p)));
        filas.AddRange(t.UsadoEn.Select(p => DePaso("Usado en", p)));
        var contactos = t.Clientes.Where(c => c.ClienteId is not null).ToDictionary(c => c.ClienteId!.Value);
        filas.AddRange(t.Ventas.Select(v =>
        {
            var c = v.ClienteId is { } id ? contactos.GetValueOrDefault(id) : null;
            return FormatoPrecios.Fila(["Venta", "", Fecha(v.Fecha), v.Articulo, v.Lote, "", Cantidad(v.Cantidad), v.Unidad, "Venta", Documento(v), v.Cliente, c?.Telefono, c?.Email, v.DireccionEnvio]);
        }));
        filas.AddRange(t.Queda.Select(q => FormatoPrecios.Fila(["Existencias", "", Fecha(t.Dia), q.Articulo, q.Lote, "", Cantidad(q.Stock), q.Unidad, q.Bloqueo is null ? "Disponible" : Situacion(q.Bloqueo), "", "", "", "", ""])));
        return string.Join("\r\n", filas) + "\r\n";
    }

    private static string DePaso(string apartado, PasoTrazabilidad p) =>
        FormatoPrecios.Fila([apartado, Cantidad(p.Nivel), Fecha(p.Fecha), p.Articulo, p.Lote, p.LoteProveedor, Cantidad(p.Cantidad), p.Unidad, p.Motivo, p.Documento, p.Origen, "", "", ""]);

    private static InformePdfColumna[] Pasos(string cantidad) =>
        [Col("Artículo", 2.6f), Col("Lote", 1.2f), Col("Procedencia", 2.2f), Col("Documento", 1.2f), Col("Fecha", 0.9f), Num(cantidad)];

    private static string[] Paso(PasoTrazabilidad p) =>
        // Los niveles de dentro van sangrados: lo que se gastó para hacer lo de encima.
        Fila(new string(' ', (p.Nivel - 1) * 4) + p.Articulo, p.Lote ?? "sin lote", p.Origen ?? "", p.Documento ?? p.Motivo ?? "", Fecha(p.Fecha), ConUnidad(p.Cantidad, p.Unidad));

    private static string Lleva(LlevadoPorClienteDto l) => $"{ConUnidad(l.Cantidad, l.Unidad)} · {l.Articulo}{(l.Lote is null ? "" : $" · {l.Lote}")}";

    internal static string Documento(VentaDeLoteDto v) => v.TipoDocumento switch
    {
        "Albaran" => $"Albarán {v.Documento}",
        "Factura" or "Ticket" => $"{v.TipoDocumento} {v.Documento}",
        _ => v.Documento ?? "",
    };

    internal static string Situacion(string bloqueo) => bloqueo switch { "Cuarentena" => "En cuarentena", "Retirada" => "Retirado del mercado", _ => "Bloqueado" };

    private static string ConUnidad(decimal n, string? unidad) => string.IsNullOrWhiteSpace(unidad) ? Cantidad(n) : $"{Cantidad(n)} {CantidadEscrita.Unidad(n, unidad)}";

    private static string Codigo(string? codigo, string nombre) => string.IsNullOrWhiteSpace(codigo) ? nombre : $"{codigo} · {nombre}";

    private static string Mayuscula(string texto) => char.ToUpperInvariant(texto[0]) + texto[1..];

    private static string[] Fila(params string[] celdas) => celdas;

    private static InformePdfColumna Col(string titulo, float peso) => new(titulo, false, peso);

    private static InformePdfColumna Num(string titulo) => new(titulo, true);
}
