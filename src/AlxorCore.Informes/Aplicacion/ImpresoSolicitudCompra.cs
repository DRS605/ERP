using AlxorCore.Compras.Aplicacion;
using AlxorCore.Compras.Dominio;
using AlxorCore.Documentos.Aplicacion;
using AlxorCore.Nucleo.Comun;
using AlxorCore.Nucleo.Tiempo;
using static AlxorCore.Informes.Aplicacion.FormatoPrecios;

namespace AlxorCore.Informes.Aplicacion;

/// <summary>La solicitud de compra en papel: un documento interno, con lo que hace falta, para cuándo y quién lo aprueba.</summary>
public static class ImpresoSolicitudCompra
{
    /// <summary>Cómo se llama cada situación, en las pantallas y en papel.</summary>
    public static string Nombre(SituacionSolicitud situacion) => situacion switch
    {
        SituacionSolicitud.PendienteAprobacion => "Pendiente de aprobación",
        SituacionSolicitud.PorPedir => "Por pedir",
        SituacionSolicitud.PedidaParcial => "Pedida en parte",
        _ => situacion.ToString(),
    };

    public static FichaPdf Ficha(SolicitudDto s, IReloj reloj)
    {
        ArgumentNullException.ThrowIfNull(s);
        ArgumentNullException.ThrowIfNull(reloj);
        var datos = new List<FichaPdfDato> { new("Fecha", Fecha(s.Fecha)), new("Solicitante", s.Solicitante), new("Situación", Nombre(s.Situacion)) };
        void Dato(string etiqueta, string? valor)
        {
            if (!string.IsNullOrWhiteSpace(valor))
            {
                datos.Add(new FichaPdfDato(etiqueta, valor));
            }
        }

        Dato("Fecha necesaria", s.FechaNecesaria is { } cuando ? Fecha(cuando) : null);
        Dato("Prioridad", s.Urgente ? "Urgente" : null);
        Dato("Centro de coste", s.CentroCoste);
        Dato("Almacén", s.AlmacenNombre);
        Dato("Justificación", s.Justificacion);
        var decidida = s.DecididaPor is { } quien && s.DecididaEn is { } en ? $"{quien}, {Fecha(reloj.Zona.Dia(en))}" : null;
        Dato(s.Situacion switch { SituacionSolicitud.Rechazada => "Rechazada por", SituacionSolicitud.Anulada => "Anulada por", _ => "Aprobada por" }, decidida);
        Dato("Motivo", s.MotivoDecision);

        var fechas = s.Lineas.Any(l => l.FechaNecesaria is not null);
        var pedidas = s.Lineas.Any(l => l.Pedidos.Count > 0 || l.Cerrada > 0m);
        List<InformePdfColumna> columnas = [Col("Artículo", 3.4f), Col("Proveedor sugerido", 2f)];
        List<string> totales = ["Total estimado sin impuestos", ""];
        if (fechas)
        {
            columnas.Add(Col("Necesaria", 1.1f));
            totales.Add("");
        }

        columnas.AddRange([Importe("Cantidad"), Importe("Precio estimado"), Importe("Importe")]);
        totales.AddRange(["", "", Redondeo.Formatear(s.Total)]);
        if (pedidas)
        {
            columnas.Add(Col("Pedido", 1.7f));
            totales.Add("");
        }

        string[] Fila(LineaSolicitudDto l)
        {
            List<string> celdas = [l.Descripcion, l.ProveedorTexto ?? ""];
            if (fechas)
            {
                celdas.Add(Fecha(l.FechaNecesaria ?? s.FechaNecesaria));
            }

            celdas.AddRange([CantidadEscrita.Con(l.Cantidad, l.Unidad), l.PrecioEstimado is { } precio ? Redondeo.FormatearPrecio(precio) : "", l.PrecioEstimado is null ? "" : Redondeo.Formatear(l.Importe)]);
            if (pedidas)
            {
                celdas.Add(Pedido(l));
            }

            return [.. celdas];
        }

        return new FichaPdf("Solicitud de compra", s.Numero, datos, [], [new("Líneas", columnas, s.Lineas.Select(Fila).ToList(), s.Total > 0m ? totales : null)],
            s.Situacion == SituacionSolicitud.Anulada ? [new FichaPdfAviso("ANULADA", TonoFichaPdf.Alerta)] : [], $"solicitud-{GenerarPdfFicha.Slug(s.Numero.Replace('/', '-'))}.pdf")
        {
            Texto = s.Notas,
            Firmas = ["Solicitado por", "Aprobado por"],
        };
    }

    /// <summary>Los pedidos en los que está, y lo que al final no se pide.</summary>
    private static string Pedido(LineaSolicitudDto l)
    {
        var partes = l.Pedidos.Select(p => p.Numero).ToList();
        if (l.Cerrada > 0m)
        {
            partes.Add($"Cerrado: {CantidadEscrita.Con(l.Cerrada, l.Unidad)}");
        }

        return string.Join("\n", partes);
    }

    private static InformePdfColumna Col(string titulo, float peso) => new(titulo, false, peso);

    private static InformePdfColumna Importe(string titulo) => new(titulo, true, 1.1f);
}
