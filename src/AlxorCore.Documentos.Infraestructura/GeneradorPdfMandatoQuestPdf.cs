using AlxorCore.Documentos.Aplicacion;
using AlxorCore.Nucleo.Comun;
using AlxorCore.Organizacion.Aplicacion.Modelos;
using AlxorCore.Terceros.Aplicacion;
using AlxorCore.Terceros.Dominio;
using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;

namespace AlxorCore.Documentos.Infraestructura;

/// <summary>
/// Impreso de la <b>orden de domiciliación de adeudo directo SEPA</b> (CORE) o <b>SEPA B2B</b> con el modelo
/// habitual en España: referencia de la orden, identificador y datos del acreedor, texto legal, datos del
/// deudor y de su cuenta, tipo de pago y espacio para la fecha, la localidad y la firma.
/// </summary>
internal sealed class GeneradorPdfMandatoQuestPdf : IGeneradorPdfMandato
{
    private const string TextoCore =
        "Mediante la firma de esta orden de domiciliación, el deudor autoriza (A) al acreedor a enviar instrucciones a la entidad del deudor para adeudar "
        + "su cuenta y (B) a la entidad para efectuar los adeudos en su cuenta siguiendo las instrucciones del acreedor. Como parte de sus derechos, el "
        + "deudor está legitimado al reembolso por su entidad en los términos y condiciones del contrato suscrito con la misma. La solicitud de reembolso "
        + "deberá efectuarse dentro de las ocho semanas que siguen a la fecha de adeudo en cuenta. Puede obtener información adicional sobre sus derechos "
        + "en su entidad financiera.";

    private const string TextoB2B =
        "Mediante la firma de esta orden de domiciliación, el deudor autoriza (A) al acreedor a enviar instrucciones a la entidad del deudor para adeudar "
        + "su cuenta y (B) a la entidad para efectuar los adeudos en su cuenta siguiendo las instrucciones del acreedor. Esta orden de domiciliación está "
        + "prevista para operaciones exclusivamente entre empresas y/o autónomos. El deudor no tiene derecho a que su entidad le reembolse una vez que se "
        + "haya realizado el cargo en cuenta, pero puede solicitar a su entidad que no efectúe el adeudo en la cuenta hasta la fecha debida. Podrá obtener "
        + "información detallada del procedimiento en su entidad financiera.";

    private const string PieCore =
        "TODOS LOS CAMPOS HAN DE SER CUMPLIMENTADOS OBLIGATORIAMENTE. UNA VEZ FIRMADA ESTA ORDEN DE DOMICILIACIÓN DEBE SER ENVIADA AL ACREEDOR PARA SU CUSTODIA.";

    private const string PieB2B =
        "TODOS LOS CAMPOS HAN DE SER CUMPLIMENTADOS OBLIGATORIAMENTE. UNA VEZ FIRMADA ESTA ORDEN DE DOMICILIACIÓN DEBE SER ENVIADA AL ACREEDOR PARA SU CUSTODIA. "
        + "LA ENTIDAD DEL DEUDOR REQUIERE AUTORIZACIÓN DE ÉSTE PREVIA AL CARGO EN CUENTA DE LOS ADEUDOS DIRECTOS B2B. EL DEUDOR PODRÁ GESTIONAR DICHA "
        + "AUTORIZACIÓN CON LOS MEDIOS QUE SU ENTIDAD PONGA A SU DISPOSICIÓN.";

    public byte[] Generar(MandatoImpresoDto impreso, EmpresaDto acreedor)
    {
        ArgumentNullException.ThrowIfNull(impreso);
        ArgumentNullException.ThrowIfNull(acreedor);

        var m = impreso.Mandato;
        var b2b = m.Esquema == EsquemaMandato.B2B;
        var color = PlantillaImpreso.ColorMarca(acreedor);
        var documento = Document.Create(contenedor =>
        {
            contenedor.Page(pagina =>
            {
                pagina.Size(PageSizes.A4);
                pagina.Margin(40);
                pagina.DefaultTextStyle(x => PlantillaImpreso.Legible(x).FontSize(10));

                pagina.Header().Row(fila =>
                {
                    fila.RelativeItem().Column(col => PlantillaImpreso.EscribirEmisor(col, acreedor, color));
                    fila.ConstantItem(250).AlignRight().Column(col =>
                    {
                        col.Item().AlignRight().Text(b2b ? "Orden de domiciliación de adeudo directo SEPA B2B" : "Orden de domiciliación de adeudo directo SEPA")
                            .Bold().FontSize(13).FontColor(color);
                        col.Item().AlignRight().Text(b2b ? "SEPA Business-to-Business Direct Debit Mandate" : "SEPA Direct Debit Mandate")
                            .Italic().FontSize(9).FontColor(Colors.Grey.Darken1);
                    });
                });

                pagina.Content().PaddingVertical(14).Column(col =>
                {
                    col.Spacing(10);
                    Campo(col.Item(), "Referencia de la orden de domiciliación", m.Referencia, destacado: true);

                    col.Item().Text("Datos del acreedor").Bold().FontColor(color);
                    col.Item().Border(1).BorderColor(Colors.Grey.Lighten2).Padding(8).Column(c =>
                    {
                        c.Spacing(4);
                        Campo(c.Item(), "Identificador del acreedor", acreedor.IdentificadorAcreedor ?? string.Empty);
                        Campo(c.Item(), "Nombre del acreedor", acreedor.RazonSocial);
                        Campo(c.Item(), "Dirección", acreedor.Calle);
                        Campo(c.Item(), "Código postal - Población - Provincia", Localidad(acreedor.CodigoPostal, acreedor.Poblacion, acreedor.Provincia));
                        Campo(c.Item(), "País", NombrePais(acreedor.Pais));
                    });

                    col.Item().Text(b2b ? TextoB2B : TextoCore).FontSize(9).LineHeight(1.3f);

                    col.Item().Text("Datos del deudor").Bold().FontColor(color);
                    col.Item().Border(1).BorderColor(Colors.Grey.Lighten2).Padding(8).Column(c =>
                    {
                        c.Spacing(4);
                        Campo(c.Item(), "Nombre del deudor", impreso.Deudor);
                        if (!string.IsNullOrWhiteSpace(impreso.NifDeudor))
                        {
                            Campo(c.Item(), "NIF del deudor", impreso.NifDeudor!);
                        }

                        Campo(c.Item(), "Dirección del deudor", impreso.Domicilio?.Calle ?? string.Empty);
                        Campo(c.Item(), "Código postal - Población - Provincia", Localidad(impreso.Domicilio?.CodigoPostal, impreso.Domicilio?.Poblacion, impreso.Domicilio?.Provincia));
                        Campo(c.Item(), "País del deudor", NombrePais(impreso.Domicilio?.Pais));
                        if (!string.IsNullOrWhiteSpace(m.Titular) && !string.Equals(m.Titular, impreso.Deudor, StringComparison.OrdinalIgnoreCase))
                        {
                            Campo(c.Item(), "Titular de la cuenta", m.Titular!);
                        }

                        Campo(c.Item(), "Swift BIC (puede contener 8 u 11 posiciones)", m.Bic ?? string.Empty);
                        Campo(c.Item(), "Número de cuenta - IBAN", m.IbanFormateado ?? string.Empty, destacado: true);
                        c.Item().PaddingTop(4).Row(r =>
                        {
                            r.ConstantItem(150).Text("Tipo de pago").FontSize(9).FontColor(Colors.Grey.Darken2);
                            r.RelativeItem().Text(t =>
                            {
                                t.Span(m.Tipo == TipoMandato.Recurrente ? "[X] " : "[  ] ").Bold();
                                t.Span("Pago recurrente      ");
                                t.Span(m.Tipo == TipoMandato.Unico ? "[X] " : "[  ] ").Bold();
                                t.Span("Pago único");
                            });
                        });
                    });

                    col.Item().PaddingTop(6).Row(fila =>
                    {
                        fila.RelativeItem().Column(c =>
                        {
                            c.Item().Text("Fecha – Localidad").FontSize(9).FontColor(Colors.Grey.Darken2);
                            c.Item().PaddingTop(4).BorderBottom(1).BorderColor(Colors.Grey.Medium).Height(22)
                                .Text(m.FechaFirma is { } f ? $"{f:dd/MM/yyyy}" : string.Empty);
                        });
                        fila.ConstantItem(24);
                        fila.RelativeItem().Column(c =>
                        {
                            c.Item().Text("Firma del deudor").FontSize(9).FontColor(Colors.Grey.Darken2);
                            c.Item().PaddingTop(4).BorderBottom(1).BorderColor(Colors.Grey.Medium).Height(60);
                        });
                    });

                    col.Item().PaddingTop(8).Text(b2b ? PieB2B : PieCore).FontSize(8).Bold();
                });

                pagina.Footer().AlignCenter().Text(t => PlantillaImpreso.EscribirPie(t, acreedor));
            });
        });

        return documento.GeneratePdf();
    }

    private static void Campo(IContainer contenedor, string etiqueta, string valor, bool destacado = false) =>
        contenedor.Row(r =>
        {
            r.ConstantItem(150).Text(etiqueta).FontSize(9).FontColor(Colors.Grey.Darken2);
            var texto = r.RelativeItem().BorderBottom(0.5f).BorderColor(Colors.Grey.Lighten1).PaddingBottom(2).Text(valor);
            if (destacado)
            {
                texto.SemiBold();
            }
        });

    private static string Localidad(string? cp, string? poblacion, string? provincia) =>
        string.Join(" - ", new[] { cp, poblacion, provincia }.Where(s => !string.IsNullOrWhiteSpace(s)));

    private static string NombrePais(string? pais) => (pais ?? string.Empty).Trim().ToUpperInvariant() switch
    {
        "" => string.Empty,
        "ES" => "España",
        "PT" => "Portugal",
        "FR" => "Francia",
        "DE" => "Alemania",
        "IT" => "Italia",
        "NL" => "Países Bajos",
        "BE" => "Bélgica",
        "GB" => "Reino Unido",
        var otro => otro,
    };
}
