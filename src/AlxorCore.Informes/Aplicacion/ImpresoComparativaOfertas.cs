using AlxorCore.Compras.Aplicacion;
using AlxorCore.Compras.Dominio;
using AlxorCore.Documentos.Aplicacion;
using AlxorCore.Nucleo.Comun;
using static AlxorCore.Informes.Aplicacion.FormatoPrecios;

namespace AlxorCore.Informes.Aplicacion;

/// <summary>La comparativa de las ofertas de una petición en papel: las condiciones de cada proveedor y, línea a línea, sus precios de menor a mayor. Es un documento interno.</summary>
public static class ImpresoComparativaOfertas
{
    /// <summary>Cómo se llama cada situación, en las pantallas y en papel.</summary>
    public static string Nombre(SituacionPeticion situacion) => situacion switch
    {
        SituacionPeticion.Respondida => "Ofertas recibidas",
        SituacionPeticion.AdjudicadaParcial => "Adjudicada en parte",
        _ => situacion.ToString(),
    };

    public static string Nombre(EstadoOferta estado) => estado switch
    {
        EstadoOferta.SinEnviar => "Sin enviar",
        EstadoOferta.Enviada => "Pendiente de respuesta",
        EstadoOferta.Recibida => "Recibida",
        _ => "No oferta",
    };

    public static FichaPdf Ficha(PeticionOfertaDto p)
    {
        ArgumentNullException.ThrowIfNull(p);
        var datos = new List<FichaPdfDato> { new("Fecha", Fecha(p.Fecha)), new("Situación", Nombre(p.Situacion)) };
        void Dato(string etiqueta, string? valor)
        {
            if (!string.IsNullOrWhiteSpace(valor))
            {
                datos.Add(new FichaPdfDato(etiqueta, valor));
            }
        }

        Dato("Asunto", p.Asunto);
        Dato("Fecha límite de respuesta", p.FechaLimite is { } limite ? Fecha(limite) : null);
        Dato("Fecha de entrega", p.FechaNecesaria is { } entrega ? Fecha(entrega) : null);
        Dato("Almacén", p.Almacen);
        Dato("Centro de coste", p.CentroCoste);
        Dato("Comprador", p.Comprador);
        Dato("Motivo del cierre", p.Situacion is SituacionPeticion.Anulada ? null : p.Motivo);
        Dato("Motivo de la anulación", p.Situacion is SituacionPeticion.Anulada ? p.Motivo : null);

        FichaPdfSeccion proveedores = new("Proveedores",
            [Col("Proveedor", 2.4f), Col("Situación", 1.5f), Col("Oferta", 1.5f), Col("Válida hasta", 1.4f), Col("Plazo", 0.9f), Col("Forma de pago", 1.6f), Importe("Portes"), Importe("Total"), Importe("Total en euros")],
            p.Ofertas.Select(Proveedor).ToList(), SinDatos: "Sin proveedores.");
        FichaPdfSeccion precios = new("Precios por línea",
            [Col("Artículo", 2.8f), Importe("Cantidad"), Col("Proveedor", 2.2f), Importe("Precio"), Importe("Dto."), Importe("Neto en euros"), Importe("Diferencia"), Col("Plazo", 0.8f), Col("Pedido", 1.4f)],
            p.Lineas.SelectMany(l => Linea(p, l)).ToList(), Nota: "Precios sin impuestos. Diferencia sobre el precio más bajo; las ofertas caducadas no se comparan.");
        return new FichaPdf("Comparativa de ofertas", p.Numero, datos, [], [proveedores, precios], p.Situacion == SituacionPeticion.Anulada ? [new FichaPdfAviso("ANULADA", TonoFichaPdf.Alerta)] : [],
            $"comparativa-{GenerarPdfFicha.Slug(p.Numero.Replace('/', '-'))}.pdf")
        {
            Texto = p.NotasInternas,
        };
    }

    private static string[] Proveedor(OfertaDto o)
    {
        var recibida = o.Estado is EstadoOferta.Recibida;
        var oferta = string.Join("\n", new[] { o.Referencia, o.Fecha is { } dia ? Fecha(dia) : null }.OfType<string>());
        return
        [
            o.Proveedor, o.Caducada ? "Caducada" : recibida && !o.Completa ? "Recibida, incompleta" : Nombre(o.Estado), oferta, Fecha(o.ValidaHasta), Plazo(o.PlazoDias), o.FormaPago ?? "",
            recibida ? Con(o.Portes, o.Divisa) : "", recibida ? Con(o.Total, o.Divisa) : "", recibida ? Redondeo.Formatear(o.TotalEuros) : "",
        ];
    }

    // Una fila por proveedor que la oferta, la más barata primero. El artículo, solo en la primera.
    private static IEnumerable<string[]> Linea(PeticionOfertaDto p, LineaPeticionDto l)
    {
        var suyos = p.Ofertas.SelectMany(o => o.Precios.Where(x => x.LineaId == l.Id).Select(x => (Oferta: o, Precio: x))).OrderBy(x => x.Precio.NetoEuros).ToList();
        string[] Articulo(bool primera) => primera ? [l.Descripcion, CantidadEscrita.Con(l.Cantidad, l.Unidad)] : ["", ""];
        if (suyos.Count == 0)
        {
            yield return [.. Articulo(true), "Sin ofertas", "", "", "", "", "", ""];
        }

        for (var i = 0; i < suyos.Count; i++)
        {
            var (o, x) = suyos[i];
            yield return
            [
                .. Articulo(i == 0), o.Proveedor, $"{Redondeo.FormatearPrecio(x.Precio)}{(o.Divisa == DivisasConocidas.Euro ? "" : $" {o.Divisa}")}",
                x.Descuento == 0m && x.Descuento2 == 0m ? "" : string.Join(" + ", new[] { x.Descuento, x.Descuento2 }.Where(d => d != 0m).Select(d => $"{Redondeo.FormatearCompacto(d)} %")),
                Redondeo.FormatearPrecio(o.Divisa == DivisasConocidas.Euro ? x.NetoEuros : Redondeo.Precio(x.NetoEuros)), x.Diferencia is not { } mas ? "Caducada" : mas == 0m ? "" : $"+{Redondeo.Formatear(mas)} %", Plazo(x.PlazoDias ?? o.PlazoDias),
                string.Join("\n", l.Pedidos.Where(y => y.OfertaId == o.Id).Select(y => y.Numero)),
            ];
        }
    }

    private static string Plazo(int? dias) => dias switch { null => "", 0 => "Inmediato", 1 => "1 día", _ => $"{dias} días" };

    private static string Con(decimal importe, string divisa) => divisa == DivisasConocidas.Euro ? Redondeo.Formatear(importe) : $"{Redondeo.Formatear(importe)} {divisa}";

    private static InformePdfColumna Col(string titulo, float peso) => new(titulo, false, peso);

    private static InformePdfColumna Importe(string titulo) => new(titulo, true, 1.1f);
}
