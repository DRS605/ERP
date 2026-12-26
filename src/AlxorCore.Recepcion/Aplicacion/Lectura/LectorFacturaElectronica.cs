using System.Globalization;
using System.Xml;
using System.Xml.Linq;
using AlxorCore.Nucleo.Comun;
using AlxorCore.Recepcion.Dominio;

namespace AlxorCore.Recepcion.Aplicacion.Lectura;

/// <summary>
/// Lee facturas electrónicas en los formatos que admite la facturación entre empresas: Facturae 3.x, UBL 2.1 y CII (UN/CEFACT). Los elementos se buscan por su nombre, sin el prefijo ni el
/// espacio de nombres, porque cada programa los escribe a su manera.
/// </summary>
public static class LectorFacturaElectronica
{
    /// <summary>Las facturas que trae el fichero. Vacío si no es una factura electrónica.</summary>
    public static IReadOnlyList<FacturaLeida> Leer(byte[] contenido)
    {
        ArgumentNullException.ThrowIfNull(contenido);
        if (Raiz(contenido) is not { } raiz)
        {
            return [];
        }

        return raiz.Name.LocalName switch
        {
            "Facturae" => LectorFacturae.Leer(raiz),
            "Invoice" or "CreditNote" => [LectorUbl.Leer(raiz)],
            "CrossIndustryInvoice" or "CrossIndustryDocument" => [LectorCii.Leer(raiz)],
            _ => [],
        };
    }

    private static XElement? Raiz(byte[] contenido)
    {
        try
        {
            // Sin DTD ni referencias externas: el documento viene de fuera.
            using var flujo = new MemoryStream(contenido, writable: false);
            using var lector = XmlReader.Create(flujo, new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null, IgnoreComments = true, IgnoreProcessingInstructions = true });
            return XDocument.Load(lector).Root;
        }
        catch (Exception e) when (e is XmlException or InvalidOperationException or ArgumentException)
        {
            return null;
        }
    }

    // ---- Ayudas comunes a los tres formatos

    internal static XElement? Hijo(this XElement? e, params string[] ruta)
    {
        foreach (var nombre in ruta)
        {
            e = e?.Elements().FirstOrDefault(x => x.Name.LocalName == nombre);
        }

        return e;
    }

    internal static IEnumerable<XElement> Hijos(this XElement? e, params string[] ruta)
    {
        IEnumerable<XElement> actuales = e is null ? [] : [e];
        foreach (var nombre in ruta)
        {
            actuales = actuales.SelectMany(x => x.Elements()).Where(x => x.Name.LocalName == nombre);
        }

        return actuales;
    }

    internal static string? Texto(this XElement? e, params string[] ruta) => e.Hijo(ruta)?.Value.Trim() is { Length: > 0 } t ? t : null;

    internal static decimal? Numero(this XElement? e, params string[] ruta) => decimal.TryParse(e.Texto(ruta), NumberStyles.Float, CultureInfo.InvariantCulture, out var n) ? n : null;

    /// <summary>«2026-12-26», también con hora o zona, y «20261226».</summary>
    internal static DateOnly? Fecha(this XElement? e, params string[] ruta) => e.Texto(ruta) is not { } t ? null
        : DateOnly.TryParseExact(t.Length > 10 ? t[..10] : t, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var f)
            || DateOnly.TryParseExact(t.Length > 8 ? t[..8] : t, "yyyyMMdd", CultureInfo.InvariantCulture, DateTimeStyles.None, out f) ? f : null;

    internal static string Divisa(string? codigo) => codigo is { Length: 3 } ? codigo.ToUpperInvariant() : DivisasConocidas.Euro;

    internal static string? Una(params string?[] trozos) => string.Join(' ', trozos.Where(t => !string.IsNullOrWhiteSpace(t)).Select(t => t!.Trim())) is { Length: > 0 } t ? t : null;

    internal static IReadOnlyList<string> Distintos(IEnumerable<string?> textos) => textos.OfType<string>().Select(t => t.Trim()).Where(t => t.Length > 0).Distinct(StringComparer.OrdinalIgnoreCase).Take(100).ToList();

    /// <summary>El código UN/ECE de la unidad como se escribe en la empresa.</summary>
    internal static string? Unidad(string? codigo) => codigo?.ToUpperInvariant() switch
    {
        null or "" or "01" or "C62" or "EA" or "H87" or "NMB" or "PCE" or "ZZ" => null,
        "02" or "HUR" => "hora",
        "03" or "KGM" => "kg",
        "04" or "LTR" => "litro",
        "MTR" => "m",
        "MTK" or "33" => "m²",
        "MTQ" or "34" => "m³",
        "TNE" => "t",
        "GRM" => "g",
        "KWH" or "36" => "kWh",
        "DAY" => "día",
        "MON" => "mes",
        "XBX" or "BX" or "05" => "caja",
        "XPK" or "PK" => "paquete",
        "XPX" or "PF" => "palé",
        "XRO" or "RO" or "17" => "rollo",
        "XBG" or "BG" => "saco",
        _ => null,
    };

    /// <summary>
    /// Añade a las líneas lo que solo está en los totales: los descuentos y cargos de toda la factura, repartidos por el tipo de impuesto al que afectan. Así las líneas suman las bases que declara.
    /// </summary>
    internal static List<LineaLeida> ConGenerales(List<LineaLeida> lineas, List<ImpuestoLeido> impuestos, string? motivo)
    {
        if (lineas.Count == 0 || impuestos.Count == 0 || lineas.Exists(l => l is { Suplido: false, Porcentaje: null }))
        {
            return lineas;
        }

        var con = new List<LineaLeida>(lineas);
        foreach (var tipo in impuestos.GroupBy(i => i.Porcentaje))
        {
            var falta = Redondeo.Dos(tipo.Sum(i => i.Base) - lineas.Where(l => !l.Suplido && l.Porcentaje == tipo.Key).Sum(l => l.Importe));
            // Un par de céntimos son del redondeo de cada línea: los ajusta el total.
            if (Math.Abs(falta) > 0.05m)
            {
                con.Add(new LineaLeida(motivo ?? (falta < 0m ? "Descuento general" : "Cargo general"), 1m, falta, falta) { Porcentaje = tipo.Key });
            }
        }

        return con;
    }
}

/// <summary>Facturae 3.0 a 3.2.2 (facturae.gob.es), con firma o sin ella.</summary>
internal static class LectorFacturae
{
    private const string Irpf = "04";

    public static IReadOnlyList<FacturaLeida> Leer(XElement raiz)
    {
        var vendedor = raiz.Hijo("Parties", "SellerParty");
        var juridica = vendedor.Hijo("LegalEntity");
        var fisica = vendedor.Hijo("Individual");
        var entidad = juridica ?? fisica;
        var espana = entidad.Hijo("AddressInSpain");
        var fuera = entidad.Hijo("OverseasAddress");
        var contacto = entidad.Hijo("ContactDetails");
        var nombre = juridica.Texto("CorporateName") ?? LectorFacturaElectronica.Una(fisica.Texto("Name"), fisica.Texto("FirstSurname") is "-" ? null : fisica.Texto("FirstSurname"), fisica.Texto("SecondSurname"));
        var domicilio = espana is not null ? new DomicilioLeido(espana.Texto("Address"), espana.Texto("PostCode"), espana.Texto("Town"), espana.Texto("Province"), "ES", contacto.Texto("ElectronicMail"), contacto.Texto("Telephone"))
            : fuera is not null ? new DomicilioLeido(fuera.Texto("Address"), null, fuera.Texto("PostCodeAndTown"), fuera.Texto("Province"), PaisDeTres(fuera.Texto("CountryCode")), contacto.Texto("ElectronicMail"), contacto.Texto("Telephone"))
            : null;
        return raiz.Hijos("Invoices", "Invoice").Select(f => Factura(f) with
        {
            Nif = vendedor.Texto("TaxIdentification", "TaxIdentificationNumber"),
            Nombre = nombre,
            Domicilio = domicilio,
            NifDestinatario = raiz.Texto("Parties", "BuyerParty", "TaxIdentification", "TaxIdentificationNumber"),
        }).ToList();
    }

    private static FacturaLeida Factura(XElement f)
    {
        var cabecera = f.Hijo("InvoiceHeader");
        var datos = f.Hijo("InvoiceIssueData");
        var totales = f.Hijo("InvoiceTotals");
        var corrige = cabecera.Hijo("Corrective");
        var impuestos = f.Hijos("TaxesOutputs", "Tax").Select(Impuesto).ToList();
        var retencion = f.Hijos("TaxesWithheld", "Tax").FirstOrDefault(t => t.Texto("TaxTypeCode") is Irpf or null);
        var lineas = f.Hijos("Items", "InvoiceLine").Take(FacturaLeida.MaximoLineas).Select(Linea).ToList();
        var motivos = totales.Hijos("GeneralDiscounts", "Discount").Select(d => d.Texto("DiscountReason")).Concat(totales.Hijos("GeneralSurcharges", "Charge").Select(c => c.Texto("ChargeReason"))).OfType<string>().ToList();
        lineas = LectorFacturaElectronica.ConGenerales(lineas, impuestos, motivos.Count == 1 ? motivos[0] : null);
        lineas.AddRange(totales.Hijos("ReimbursableExpenses", "ReimbursableExpenses").Select(s => (s, Importe: s.Numero("ReimbursableExpensesAmount") ?? 0m)).Where(x => x.Importe != 0m)
            .Select(x => new LineaLeida(LectorFacturaElectronica.Una("Suplido", x.s.Texto("InvoiceSeriesCode"), x.s.Texto("InvoiceNumber"))!, 1m, x.Importe, x.Importe) { Suplido = true }));
        return new FacturaLeida
        {
            Formato = FormatoFactura.Facturae,
            Numero = Numero(cabecera),
            Fecha = datos.Fecha("IssueDate"),
            FechaOperacion = datos.Fecha("OperationDate"),
            Divisa = LectorFacturaElectronica.Divisa(datos.Texto("InvoiceCurrencyCode")),
            Base = totales.Numero("TotalGrossAmountBeforeTaxes"),
            Total = Total(totales),
            PorcentajeRetencion = retencion.Numero("TaxRate"),
            Retencion = retencion.Numero("TaxAmount", "TotalAmount"),
            // OO = original, OR = original rectificativa, OC = original recapitulativa, CO/CR/CC = sus copias.
            Rectificativa = corrige is not null || cabecera.Texto("InvoiceClass") is "OR" or "CR",
            Rectifica = corrige is null ? null : new RectificacionLeida(Numero(corrige), corrige.Fecha("TaxPeriod", "StartDate") == corrige.Fecha("TaxPeriod", "EndDate") ? corrige.Fecha("TaxPeriod", "StartDate") : null,
                corrige.Texto("CorrectionMethod") == "01", corrige.Texto("ReasonDescription")),
            Impuestos = impuestos,
            Lineas = lineas,
            Vencimientos = f.Hijos("PaymentDetails", "Installment").Select(v => (Fecha: v.Fecha("InstallmentDueDate"), Importe: v.Numero("InstallmentAmount"), Iban: v.Texto("AccountToBeCredited", "IBAN")))
                .Where(v => v is { Fecha: not null, Importe: not null }).Select(v => new VencimientoLeido(v.Fecha!.Value, v.Importe!.Value, v.Iban)).ToList(),
            Pedidos = LectorFacturaElectronica.Distintos(f.Hijos("Items", "InvoiceLine").SelectMany(l => new[] { l.Texto("ReceiverTransactionReference"), l.Texto("FileReference") })),
            Albaranes = LectorFacturaElectronica.Distintos(f.Hijos("Items", "InvoiceLine", "DeliveryNotesReferences", "DeliveryNote").Select(a => a.Texto("DeliveryNoteNumber"))),
        };
    }

    /// <summary>El total de Facturae ya resta la retención, pero no suma los suplidos.</summary>
    private static decimal? Total(XElement? totales) =>
        totales.Numero("InvoiceTotal") is { } total ? Redondeo.Dos(total + (totales.Numero("TotalReimbursableExpenses") ?? 0m)) : null;

    private static string? Numero(XElement? e) => (e.Texto("InvoiceSeriesCode"), e.Texto("InvoiceNumber")) switch
    {
        (null, var numero) => numero,
        (var serie, null) => serie,
        // Hay quien repite la serie en el número.
        var (serie, numero) => numero.StartsWith(serie, StringComparison.OrdinalIgnoreCase) ? numero : char.IsLetterOrDigit(serie[^1]) && char.IsLetterOrDigit(numero[0]) ? $"{serie}/{numero}" : serie + numero,
    };

    private static ImpuestoLeido Impuesto(XElement t) => new(t.Numero("TaxRate") ?? 0m, t.Numero("TaxableBase", "TotalAmount") ?? 0m, t.Numero("TaxAmount", "TotalAmount") ?? 0m,
        t.Numero("EquivalenceSurchargeAmount", "TotalAmount") ?? 0m, t.Texto("SpecialTaxableEvent", "SpecialTaxableEventReason"));

    private static LineaLeida Linea(XElement l)
    {
        var (cantidad, precio) = (l.Numero("Quantity") ?? 1m, l.Numero("UnitPriceWithoutTax") ?? 0m);
        var bruto = l.Numero("TotalCost") ?? Redondeo.Dos(cantidad * precio);
        var descuentos = l.Hijos("DiscountsAndRebates", "Discount").ToList();
        var cargos = l.Hijos("Charges", "Charge").ToList();
        var importe = l.Numero("GrossAmount") ?? bruto - descuentos.Sum(d => d.Numero("DiscountAmount") ?? 0m) + cargos.Sum(c => c.Numero("ChargeAmount") ?? 0m);
        return new LineaLeida(l.Texto("ItemDescription") ?? string.Empty, cantidad, precio, Redondeo.Dos(importe))
        {
            Referencia = l.Texto("ArticleCode"),
            Unidad = LectorFacturaElectronica.Unidad(l.Texto("UnitOfMeasure")),
            Descuento = descuentos.Count == 1 && cargos.Count == 0 ? descuentos[0].Numero("DiscountRate") ?? 0m : 0m,
            Porcentaje = l.Numero("TaxesOutputs", "Tax", "TaxRate"),
            Pedido = l.Texto("ReceiverTransactionReference") ?? l.Texto("FileReference"),
            Albaran = l.Texto("DeliveryNotesReferences", "DeliveryNote", "DeliveryNoteNumber"),
        };
    }

    /// <summary>El país en dos letras de su código de tres.</summary>
    private static string? PaisDeTres(string? codigo) => codigo is not { Length: 3 } ? codigo : codigo.ToUpperInvariant() switch
    {
        "AUT" => "AT", "BEL" => "BE", "BGR" => "BG", "CHE" => "CH", "CHN" => "CN", "CYP" => "CY", "CZE" => "CZ", "DEU" => "DE", "DNK" => "DK", "ESP" => "ES", "EST" => "EE", "FIN" => "FI", "FRA" => "FR", "GBR" => "GB",
        "GRC" => "GR", "HRV" => "HR", "HUN" => "HU", "IRL" => "IE", "ITA" => "IT", "LTU" => "LT", "LUX" => "LU", "LVA" => "LV", "MAR" => "MA", "MLT" => "MT", "NLD" => "NL", "NOR" => "NO", "POL" => "PL", "PRT" => "PT",
        "ROU" => "RO", "SVK" => "SK", "SVN" => "SI", "SWE" => "SE", "TUR" => "TR", "USA" => "US", _ => null,
    };
}

/// <summary>UBL 2.1: <c>Invoice</c> y <c>CreditNote</c> (EN 16931, Peppol).</summary>
internal static class LectorUbl
{
    public static FacturaLeida Leer(XElement f)
    {
        var abono = f.Name.LocalName == "CreditNote" || f.Texto("InvoiceTypeCode") is "381" or "396";
        // Un abono trae sus importes en positivo.
        var signo = abono ? -1m : 1m;
        var vendedor = f.Hijo("AccountingSupplierParty", "Party");
        var direccion = vendedor.Hijo("PostalAddress");
        var totales = f.Hijo("LegalMonetaryTotal");
        var divisa = LectorFacturaElectronica.Divisa(f.Texto("DocumentCurrencyCode"));
        var impuestos = f.Hijos("TaxTotal").Where(t => t.Hijos("TaxSubtotal").Any()).Take(1).SelectMany(t => t.Hijos("TaxSubtotal"))
            .Select(t => new ImpuestoLeido(t.Numero("TaxCategory", "Percent") ?? t.Numero("Percent") ?? 0m, signo * (t.Numero("TaxableAmount") ?? 0m), signo * (t.Numero("TaxAmount") ?? 0m), 0m,
                t.Texto("TaxCategory", "TaxExemptionReason") ?? t.Texto("TaxCategory", "TaxExemptionReasonCode"))).ToList();
        var retencion = f.Hijo("WithholdingTaxTotal");
        var generales = f.Hijos("AllowanceCharge").Select(a => a.Texto("AllowanceChargeReason")).OfType<string>().ToList();
        var lineas = f.Hijos(f.Name.LocalName == "CreditNote" ? "CreditNoteLine" : "InvoiceLine").Take(FacturaLeida.MaximoLineas).Select(l => Linea(l, signo)).ToList();
        var original = f.Hijo("BillingReference", "InvoiceDocumentReference");
        var total = totales.Numero("TaxInclusiveAmount") ?? totales.Numero("PayableAmount");
        var retenido = retencion.Numero("TaxAmount");
        var vence = f.Fecha("DueDate") ?? f.Fecha("PaymentMeans", "PaymentDueDate");
        return new FacturaLeida
        {
            Formato = FormatoFactura.Ubl,
            Nif = vendedor.Hijos("PartyTaxScheme").FirstOrDefault(t => t.Texto("TaxScheme", "ID") is "VAT" or null).Texto("CompanyID") ?? vendedor.Texto("PartyLegalEntity", "CompanyID") ?? vendedor.Texto("PartyIdentification", "ID"),
            Nombre = vendedor.Texto("PartyLegalEntity", "RegistrationName") ?? vendedor.Texto("PartyName", "Name"),
            Domicilio = direccion is null ? null : new DomicilioLeido(LectorFacturaElectronica.Una(direccion.Texto("StreetName"), direccion.Texto("BuildingNumber")), direccion.Texto("PostalZone"), direccion.Texto("CityName"),
                direccion.Texto("CountrySubentity"), direccion.Texto("Country", "IdentificationCode"), vendedor.Texto("Contact", "ElectronicMail"), vendedor.Texto("Contact", "Telephone")),
            NifDestinatario = f.Texto("AccountingCustomerParty", "Party", "PartyTaxScheme", "CompanyID") ?? f.Texto("AccountingCustomerParty", "Party", "PartyLegalEntity", "CompanyID"),
            Numero = f.Texto("ID"),
            Fecha = f.Fecha("IssueDate"),
            FechaOperacion = f.Fecha("Delivery", "ActualDeliveryDate") ?? f.Fecha("TaxPointDate"),
            Divisa = divisa,
            Base = signo * totales.Numero("TaxExclusiveAmount"),
            // El importe con impuestos de UBL no resta la retención.
            Total = total is null ? null : signo * Redondeo.Dos(total.Value - (retenido ?? 0m)),
            PorcentajeRetencion = retencion.Numero("TaxSubtotal", "TaxCategory", "Percent"),
            Retencion = signo * retenido,
            Rectificativa = abono || f.Texto("InvoiceTypeCode") == "384" || original is not null,
            Rectifica = original is null ? null : new RectificacionLeida(original.Texto("ID"), original.Fecha("IssueDate"), f.Texto("InvoiceTypeCode") == "384", f.Texto("Note")),
            Impuestos = impuestos,
            Lineas = LectorFacturaElectronica.ConGenerales(lineas, impuestos, generales.Count == 1 ? generales[0] : null),
            Vencimientos = vence is { } dia && totales.Numero("PayableAmount") is { } aPagar ? [new VencimientoLeido(dia, signo * aPagar, f.Texto("PaymentMeans", "PayeeFinancialAccount", "ID"))] : [],
            Pedidos = LectorFacturaElectronica.Distintos([f.Texto("OrderReference", "ID"), .. lineas.Select(l => l.Pedido)]),
            Albaranes = LectorFacturaElectronica.Distintos([.. f.Hijos("DespatchDocumentReference").Select(d => d.Texto("ID")), .. lineas.Select(l => l.Albaran)]),
        };
    }

    private static LineaLeida Linea(XElement l, decimal signo)
    {
        var articulo = l.Hijo("Item");
        var cantidad = l.Hijo("InvoicedQuantity") ?? l.Hijo("CreditedQuantity");
        var cuantas = cantidad.Numero() ?? 1m;
        // El precio puede ser el de varias unidades (100 uds a 12 €).
        var precio = (l.Numero("Price", "PriceAmount") ?? 0m) / (l.Numero("Price", "BaseQuantity") is { } por && por != 0m ? por : 1m);
        var descuentos = l.Hijos("AllowanceCharge").ToList();
        return new LineaLeida(articulo.Texto("Name") ?? articulo.Texto("Description") ?? l.Texto("Note") ?? string.Empty, signo * cuantas, Redondeo.PrecioLinea(precio), signo * (l.Numero("LineExtensionAmount") ?? Redondeo.Dos(cuantas * precio)))
        {
            Referencia = articulo.Texto("SellersItemIdentification", "ID"),
            ReferenciaPropia = articulo.Texto("BuyersItemIdentification", "ID"),
            CodigoBarras = articulo.Texto("StandardItemIdentification", "ID"),
            Unidad = LectorFacturaElectronica.Unidad(cantidad?.Attribute("unitCode")?.Value),
            Descuento = descuentos.Count == 1 && descuentos[0].Texto("ChargeIndicator") == "false" ? descuentos[0].Numero("MultiplierFactorNumeric") ?? 0m : 0m,
            Porcentaje = articulo.Numero("ClassifiedTaxCategory", "Percent") ?? (articulo.Hijo("ClassifiedTaxCategory") is null ? null : 0m),
            Pedido = l.Texto("OrderLineReference", "OrderReference", "ID"),
            Albaran = l.Texto("DespatchLineReference", "DocumentReference", "ID"),
        };
    }
}

/// <summary>CII D16B (EN 16931), la que llevan dentro los PDF Factur-X y ZUGFeRD.</summary>
internal static class LectorCii
{
    public static FacturaLeida Leer(XElement f)
    {
        var documento = f.Hijo("ExchangedDocument") ?? f.Hijo("HeaderExchangedDocument");
        var operacion = f.Hijo("SupplyChainTradeTransaction") ?? f.Hijo("SpecifiedSupplyChainTradeTransaction");
        var acuerdo = operacion.Hijo("ApplicableHeaderTradeAgreement") ?? operacion.Hijo("ApplicableSupplyChainTradeAgreement");
        var entrega = operacion.Hijo("ApplicableHeaderTradeDelivery") ?? operacion.Hijo("ApplicableSupplyChainTradeDelivery");
        var pago = operacion.Hijo("ApplicableHeaderTradeSettlement") ?? operacion.Hijo("ApplicableSupplyChainTradeSettlement");
        var totales = pago.Hijo("SpecifiedTradeSettlementHeaderMonetarySummation") ?? pago.Hijo("SpecifiedTradeSettlementMonetarySummation");
        var abono = documento.Texto("TypeCode") is "381" or "396";
        var signo = abono ? -1m : 1m;
        var vendedor = acuerdo.Hijo("SellerTradeParty");
        var direccion = vendedor.Hijo("PostalTradeAddress");
        var contacto = vendedor.Hijo("DefinedTradeContact");
        var impuestos = pago.Hijos("ApplicableTradeTax").Select(t => new ImpuestoLeido(t.Numero("RateApplicablePercent") ?? t.Numero("ApplicablePercent") ?? 0m, signo * (t.Numero("BasisAmount") ?? 0m),
            signo * (t.Numero("CalculatedAmount") ?? 0m), 0m, t.Texto("ExemptionReason"))).ToList();
        var generales = pago.Hijos("SpecifiedTradeAllowanceCharge").Select(a => a.Texto("Reason")).OfType<string>().ToList();
        var lineas = operacion.Hijos("IncludedSupplyChainTradeLineItem").Take(FacturaLeida.MaximoLineas).Select(l => Linea(l, signo)).ToList();
        var original = pago.Hijo("InvoiceReferencedDocument");
        var vence = pago.Fecha("SpecifiedTradePaymentTerms", "DueDateDateTime", "DateTimeString");
        return new FacturaLeida
        {
            Formato = FormatoFactura.Cii,
            Nif = NifDe(vendedor),
            Nombre = vendedor.Texto("Name"),
            Domicilio = direccion is null ? null : new DomicilioLeido(LectorFacturaElectronica.Una(direccion.Texto("LineOne"), direccion.Texto("LineTwo")), direccion.Texto("PostcodeCode"), direccion.Texto("CityName"),
                direccion.Texto("CountrySubDivisionName"), direccion.Texto("CountryID"), contacto.Texto("EmailURIUniversalCommunication", "URIID"), contacto.Texto("TelephoneUniversalCommunication", "CompleteNumber")),
            NifDestinatario = NifDe(acuerdo.Hijo("BuyerTradeParty")),
            Numero = documento.Texto("ID"),
            Fecha = documento.Fecha("IssueDateTime", "DateTimeString"),
            FechaOperacion = entrega.Fecha("ActualDeliverySupplyChainEvent", "OccurrenceDateTime", "DateTimeString"),
            Divisa = LectorFacturaElectronica.Divisa(pago.Texto("InvoiceCurrencyCode")),
            Base = signo * totales.Numero("TaxBasisTotalAmount"),
            Total = signo * (totales.Numero("GrandTotalAmount") ?? totales.Numero("DuePayableAmount")),
            Rectificativa = abono || documento.Texto("TypeCode") == "384" || original is not null,
            Rectifica = original is null ? null : new RectificacionLeida(original.Texto("IssuerAssignedID") ?? original.Texto("ID"), original.Fecha("FormattedIssueDateTime", "DateTimeString"), documento.Texto("TypeCode") == "384", null),
            Impuestos = impuestos,
            Lineas = LectorFacturaElectronica.ConGenerales(lineas, impuestos, generales.Count == 1 ? generales[0] : null),
            Vencimientos = vence is { } dia && totales.Numero("DuePayableAmount") is { } aPagar
                ? [new VencimientoLeido(dia, signo * aPagar, pago.Texto("SpecifiedTradeSettlementPaymentMeans", "PayeePartyCreditorFinancialAccount", "IBANID"))] : [],
            Pedidos = LectorFacturaElectronica.Distintos([acuerdo.Texto("BuyerOrderReferencedDocument", "IssuerAssignedID"), .. lineas.Select(l => l.Pedido)]),
            Albaranes = LectorFacturaElectronica.Distintos([entrega.Texto("DeliveryNoteReferencedDocument", "IssuerAssignedID"), entrega.Texto("DespatchAdviceReferencedDocument", "IssuerAssignedID"), .. lineas.Select(l => l.Albaran)]),
        };
    }

    private static string? NifDe(XElement? parte) =>
        parte.Hijos("SpecifiedTaxRegistration", "ID").OrderBy(x => x.Attribute("schemeID")?.Value == "VA" ? 0 : 1).Select(x => x.Texto()).FirstOrDefault(x => x is not null) ?? parte.Texto("SpecifiedLegalOrganization", "ID");

    private static LineaLeida Linea(XElement l, decimal signo)
    {
        var articulo = l.Hijo("SpecifiedTradeProduct");
        var acuerdo = l.Hijo("SpecifiedLineTradeAgreement") ?? l.Hijo("SpecifiedSupplyChainTradeAgreement");
        var entrega = l.Hijo("SpecifiedLineTradeDelivery") ?? l.Hijo("SpecifiedSupplyChainTradeDelivery");
        var pago = l.Hijo("SpecifiedLineTradeSettlement") ?? l.Hijo("SpecifiedSupplyChainTradeSettlement");
        var cantidad = entrega.Hijo("BilledQuantity");
        var cuantas = cantidad.Numero() ?? 1m;
        var neto = acuerdo.Hijo("NetPriceProductTradePrice");
        var precio = (neto.Numero("ChargeAmount") ?? 0m) / (neto.Numero("BasisQuantity") is { } por && por != 0m ? por : 1m);
        return new LineaLeida(articulo.Texto("Name") ?? articulo.Texto("Description") ?? string.Empty, signo * cuantas, Redondeo.PrecioLinea(precio),
            signo * (pago.Numero("SpecifiedTradeSettlementLineMonetarySummation", "LineTotalAmount") ?? Redondeo.Dos(cuantas * precio)))
        {
            Referencia = articulo.Texto("SellerAssignedID"),
            ReferenciaPropia = articulo.Texto("BuyerAssignedID"),
            CodigoBarras = articulo.Texto("GlobalID"),
            Unidad = LectorFacturaElectronica.Unidad(cantidad?.Attribute("unitCode")?.Value),
            Porcentaje = pago.Numero("ApplicableTradeTax", "RateApplicablePercent") ?? pago.Numero("ApplicableTradeTax", "ApplicablePercent") ?? (pago.Hijo("ApplicableTradeTax") is null ? null : 0m),
            Pedido = acuerdo.Texto("BuyerOrderReferencedDocument", "IssuerAssignedID"),
            Albaran = entrega.Texto("DeliveryNoteReferencedDocument", "IssuerAssignedID") ?? entrega.Texto("DespatchAdviceReferencedDocument", "IssuerAssignedID"),
        };
    }
}
