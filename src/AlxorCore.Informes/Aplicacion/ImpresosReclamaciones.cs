using AlxorCore.Documentos.Aplicacion;
using AlxorCore.Facturacion.Aplicacion;
using AlxorCore.Facturacion.Dominio;
using AlxorCore.Nucleo.Comun;
using static AlxorCore.Informes.Aplicacion.FormatoPrecios;

namespace AlxorCore.Informes.Aplicacion;

/// <summary>La lista y el resumen de reclamaciones de los clientes, en papel y en hoja de cálculo.</summary>
public static class ImpresosReclamaciones
{
    /// <summary>El estado de una reclamación, como se lee.</summary>
    public static string Estado(EstadoReclamacionVenta estado) => estado switch
    {
        EstadoReclamacionVenta.Abierta => "Abierta",
        EstadoReclamacionVenta.EnEstudio => "En estudio",
        EstadoReclamacionVenta.PorCompensar => "Por compensar",
        EstadoReclamacionVenta.Cerrada => "Cerrada",
        EstadoReclamacionVenta.Rechazada => "No aceptada",
        EstadoReclamacionVenta.Anulada => "Anulada",
        _ => estado.ToString(),
    };

    public static string Resolucion(ResolucionReclamacion? resolucion) => resolucion switch
    {
        ResolucionReclamacion.Aceptada => "Aceptada",
        ResolucionReclamacion.EnParte => "Aceptada en parte",
        ResolucionReclamacion.Rechazada => "No aceptada",
        _ => string.Empty,
    };

    public static string Canal(CanalReclamacion canal) => canal switch
    {
        CanalReclamacion.Telefono => "Teléfono",
        CanalReclamacion.EnPersona => "En persona",
        _ => canal.ToString(),
    };

    public static InformePdf Lista(ListaReclamacionesVenta lista, string? subtitulo)
    {
        ArgumentNullException.ThrowIfNull(lista);
        var vigentes = lista.Reclamaciones.Where(r => r.Estado != EstadoReclamacionVenta.Anulada).ToList();
        return new InformePdf("Reclamaciones de clientes", subtitulo,
            [Col("Fecha", 1.35f), Col("Número", 1.6f), Col("Cliente", 1.9f), Col("Motivo", 1.6f), Col("Artículos", 1.8f), Col("De", 1.75f), Col("La lleva", 1.2f), Col("Contestar antes", 1.35f), Col("Estado", 1.2f),
                Col("Compensada con", 1.65f), Cifra("Reclamado", 1.25f), Cifra("Reconocido", 1.35f)],
            lista.Reclamaciones.Select(r => Celdas(Fecha(r.Fecha), r.NumeroCompleto, r.ClienteNombre, r.MotivoNombre, r.Articulos, Numeros([.. r.Albaranes, .. r.Facturas]), r.ResponsableNombre ?? string.Empty,
                r.Resolucion is null && r.ContestarAntesDe is { } dia ? $"{Fecha(dia)}{(r.Vencida ? " (vencida)" : string.Empty)}" : string.Empty, Estado(r.Estado), string.Join(", ", r.Compensaciones.Select(c => c.Numero)),
                Redondeo.Formatear(r.Reclamado), Redondeo.Formatear(r.Reconocido))).ToList(),
            ["Total", "", "", "", "", "", "", "", "", "", Redondeo.Formatear(vigentes.Sum(r => r.Reclamado)), Redondeo.Formatear(vigentes.Sum(r => r.Reconocido))]);
    }

    public static string CsvLista(ListaReclamacionesVenta lista)
    {
        ArgumentNullException.ThrowIfNull(lista);
        return Csv(["Fecha", "Número", "Cliente", "Se factura a", "Referencia", "Cómo llegó", "Motivo", "Lo que cuenta", "Artículos", "Albaranes", "Facturas", "La lleva", "Contestar antes", "Vencida", "Estado",
                "Resultado", "Contestada", "Días", "Compensada con", "Reclamado", "Reconocido", "Por compensar"],
            lista.Reclamaciones.Select(r => new string?[] { Fecha(r.Fecha), r.NumeroCompleto, r.ClienteNombre, r.FacturarANombre ?? r.ClienteNombre, r.Referencia, Canal(r.Canal), r.MotivoNombre, r.Descripcion, r.Articulos,
                Numeros(r.Albaranes), Numeros(r.Facturas), r.ResponsableNombre, Fecha(r.ContestarAntesDe), r.Vencida ? "Sí" : "No", Estado(r.Estado), Resolucion(r.Resolucion), Fecha(r.FechaResolucion), Num(r.Dias),
                string.Join(", ", r.Compensaciones.Select(c => c.Numero)), Num(r.Reclamado), Num(r.Reconocido), Num(r.PorCompensar) }));
    }

    /// <summary>Cómo se llama lo que junta cada fila del resumen.</summary>
    public static string Por(AgrupacionReclamaciones por) => por switch
    {
        AgrupacionReclamaciones.Articulo => "Artículo",
        AgrupacionReclamaciones.Responsable => "Quien la lleva",
        _ => por.ToString(),
    };

    public static InformePdf Resumen(ResumenReclamaciones resumen, AgrupacionReclamaciones por, string? subtitulo)
    {
        ArgumentNullException.ThrowIfNull(resumen);
        static string[] Fila(GrupoReclamaciones g) => Celdas(g.Nombre, Num(g.Total), Num(g.SinContestar), Num(g.Aceptadas), Num(g.Rechazadas), Num(g.DiasMedios), Redondeo.Formatear(g.Reclamado), Redondeo.Formatear(g.Reconocido));
        return new InformePdf($"Reclamaciones por {Por(por).ToLowerInvariant()}", subtitulo,
            [Col(Por(por), 3f), Cifra("Reclamaciones"), Cifra("Sin contestar"), Cifra("Aceptadas"), Cifra("No aceptadas"), Cifra("Días en contestar"), Cifra("Reclamado"), Cifra("Reconocido")],
            resumen.Grupos.Select(Fila).ToList(), Fila(resumen.Total));
    }

    public static string CsvResumen(ResumenReclamaciones resumen, AgrupacionReclamaciones por)
    {
        ArgumentNullException.ThrowIfNull(resumen);
        return Csv([Por(por), "Reclamaciones", "Sin contestar", "Aceptadas", "No aceptadas", "Días en contestar", "Reclamado", "Reconocido"],
            resumen.Grupos.Select(g => new string?[] { g.Nombre, Num(g.Total), Num(g.SinContestar), Num(g.Aceptadas), Num(g.Rechazadas), Num(g.DiasMedios), Num(g.Reclamado), Num(g.Reconocido) }));
    }

    private static string Numeros(IReadOnlyList<DocumentoVinculado> documentos) => string.Join(", ", documentos.Select(d => d.Numero));
}
