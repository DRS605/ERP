using AlxorCore.Facturacion.Dominio;
using System.Globalization;
using System.Text;
using System.Xml;
using AlxorCore.Facturacion.Aplicacion;
using AlxorCore.Nucleo.Comun;
using AlxorCore.Organizacion.Aplicacion.Modelos;
using AlxorCore.Terceros.Aplicacion;

namespace AlxorCore.Api.Comun;

/// <summary>
/// Genera la <b>factura electrónica española (Facturae) versión 3.2.2</b> en XML a partir de una
/// factura emitida. Es el formato estructurado que exige la Administración (FACe) y que admiten
/// gestorías y clientes que trabajan con factura-e. Cuando el destinatario es una Administración
/// Pública, se incluyen sus <b>centros administrativos DIR3</b> (Oficina Contable, Órgano Gestor y
/// Unidad Tramitadora), que FACe usa para el enrutado del documento.
/// </summary>
/// <remarks>
/// Se genera el documento de negocio <b>sin firmar</b>. La <b>firma electrónica XAdES</b> (envuelta,
/// obligatoria para presentar en FACe) y el <b>envío al servicio web de FACe</b> son el paso
/// posterior, que solo requiere conectar el certificado de la empresa sin rehacer este XML — igual
/// que en VeriFactu, donde el envío en vivo a la AEAT queda a expensas del certificado.
/// </remarks>
public static class GeneradorXmlFacturae
{
    private const string Ns = "http://www.facturae.gob.es/formato/Versiones/Facturaev3_2_2.xml";
    private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

    /// <summary>Genera el XML Facturae 3.2.2 de la factura. <paramref name="cliente"/> aporta los centros DIR3 y el email del destinatario (puede ser nulo en tickets).</summary>
    /// <param name="medio">Con qué se paga, según su forma de pago. Null si no se sabe.</param>
    public static string Generar(FacturaDto factura, EmpresaDto emisor, ClienteDto? cliente, MedioPago? medio = null)
    {
        ArgumentNullException.ThrowIfNull(factura);
        ArgumentNullException.ThrowIfNull(emisor);

        using var texto = new TextoXmlUtf8();
        using var w = XmlWriter.Create(texto, new XmlWriterSettings { Indent = true });

        w.WriteStartDocument();
        w.WriteStartElement("fe", "Facturae", Ns); // solo la raíz va en el espacio de nombres: los demás elementos, según el esquema, sin él

        EscribirCabecera(w, factura, emisor);
        EscribirPartes(w, factura, emisor, cliente);

        Ini(w, "Invoices");
        EscribirFactura(w, factura, medio);
        w.WriteEndElement(); // Invoices

        w.WriteEndElement(); // Facturae
        w.WriteEndDocument();
        w.Flush();
        return texto.ToString();
    }

    private static void EscribirCabecera(XmlWriter w, FacturaDto factura, EmpresaDto emisor)
    {
        Ini(w, "FileHeader");
        El(w, "SchemaVersion", "3.2.2");
        El(w, "Modality", "I"); // I = factura individual
        El(w, "InvoiceIssuerType", "EM"); // EM = emisor
        Ini(w, "Batch");
        El(w, "BatchIdentifier", emisor.Nif + factura.NumeroCompleto);
        El(w, "InvoicesCount", "1");
        var (total, enEuros) = (InvoiceTotal(factura.EnSuMoneda()), EnEuros(factura, InvoiceTotal(factura)));
        EscribirImporte(w, "TotalInvoicesAmount", total, enEuros);
        EscribirImporte(w, "TotalOutstandingAmount", total, enEuros);
        EscribirImporte(w, "TotalExecutableAmount", factura.EnDivisa?.Total ?? factura.Total, EnEuros(factura, factura.Total));
        El(w, "InvoiceCurrencyCode", factura.Divisa);
        w.WriteEndElement(); // Batch
        w.WriteEndElement(); // FileHeader
    }

    private static void EscribirPartes(XmlWriter w, FacturaDto factura, EmpresaDto emisor, ClienteDto? cliente)
    {
        Ini(w, "Parties");

        // --- Vendedor (la empresa) ---
        Ini(w, "SellerParty");
        EscribirIdentificacionFiscal(w, emisor.Nif, emisor.Pais);
        EscribirPersona(
            w, emisor.Nif, emisor.RazonSocial,
            emisor.Calle, emisor.CodigoPostal, emisor.Poblacion, emisor.Provincia, emisor.Pais,
            emisor.EmailContacto, centros: null);
        w.WriteEndElement(); // SellerParty

        // --- Comprador (el cliente de la factura) ---
        Ini(w, "BuyerParty");
        EscribirIdentificacionFiscal(w, factura.ClienteNif, factura.ClientePais);
        EscribirPersona(
            w, factura.ClienteNif, factura.ClienteNombre,
            factura.ClienteCalle, factura.ClienteCodigoPostal, factura.ClientePoblacion, factura.ClienteProvincia, factura.ClientePais,
            cliente?.Email, centros: cliente is { CentrosDir3Completos: true } ? cliente : null);
        w.WriteEndElement(); // BuyerParty

        w.WriteEndElement(); // Parties
    }

    private static void EscribirIdentificacionFiscal(XmlWriter w, string? nif, string pais)
    {
        Ini(w, "TaxIdentification");
        El(w, "PersonTypeCode", TipoPersona(nif));
        El(w, "ResidenceTypeCode", EsEspana(pais) ? "R" : PaisesUe.Contiene(pais) ? "U" : "E"); // residente, de otro país de la Unión o de fuera
        El(w, "TaxIdentificationNumber", nif ?? string.Empty);
        w.WriteEndElement();
    }

    private static void EscribirPersona(
        XmlWriter w, string? nif, string nombre,
        string calle, string cp, string poblacion, string provincia, string pais,
        string? email, ClienteDto? centros)
    {
        // Los centros administrativos DIR3 van antes de la entidad (orden del esquema Facturae).
        if (centros is not null)
        {
            Ini(w, "AdministrativeCentres");
            EscribirCentro(w, centros, centros.Dir3OficinaContable!, "01", "Oficina contable", calle, cp, poblacion, provincia, pais);
            EscribirCentro(w, centros, centros.Dir3OrganoGestor!, "02", "Órgano gestor", calle, cp, poblacion, provincia, pais);
            EscribirCentro(w, centros, centros.Dir3UnidadTramitadora!, "03", "Unidad tramitadora", calle, cp, poblacion, provincia, pais);
            w.WriteEndElement();
        }

        if (TipoPersona(nif) == "F")
        {
            // Persona física (autónomo): nombre y primer apellido en un único hueco disponible.
            Ini(w, "Individual");
            El(w, "Name", Recorta(nombre, 40));
            El(w, "FirstSurname", "-");
            EscribirDireccion(w, calle, cp, poblacion, provincia, pais);
            EscribirContacto(w, email);
            w.WriteEndElement();
        }
        else
        {
            Ini(w, "LegalEntity");
            El(w, "CorporateName", Recorta(nombre, 80));
            EscribirDireccion(w, calle, cp, poblacion, provincia, pais);
            EscribirContacto(w, email);
            w.WriteEndElement();
        }
    }

    private static void EscribirCentro(
        XmlWriter w, ClienteDto c, string codigo, string rol, string nombre,
        string calle, string cp, string poblacion, string provincia, string pais)
    {
        Ini(w, "AdministrativeCentre");
        El(w, "CentreCode", codigo);
        El(w, "RoleTypeCode", rol);
        El(w, "Name", nombre);
        EscribirDireccion(w, calle, cp, poblacion, provincia, pais);
        w.WriteEndElement();
    }

    private static void EscribirDireccion(XmlWriter w, string calle, string cp, string poblacion, string provincia, string pais)
    {
        if (EsEspana(pais))
        {
            Ini(w, "AddressInSpain");
            El(w, "Address", Recorta(PorDefecto(calle, "-"), 80));
            El(w, "PostCode", cp?.Trim() is { Length: 5 } codigo && codigo.All(char.IsAsciiDigit) ? codigo : "00000");
            El(w, "Town", Recorta(PorDefecto(poblacion, "-"), 50));
            El(w, "Province", Recorta(PorDefecto(provincia, "-"), 20));
            El(w, "CountryCode", "ESP");
            w.WriteEndElement();
        }
        else
        {
            Ini(w, "OverseasAddress");
            El(w, "Address", Recorta(PorDefecto(calle, "-"), 80));
            El(w, "PostCodeAndTown", Recorta(PorDefecto($"{cp} {poblacion}", "-"), 50));
            El(w, "Province", Recorta(PorDefecto(provincia, "-"), 20));
            El(w, "CountryCode", CodigoPais(pais));
            w.WriteEndElement();
        }
    }

    private static void EscribirContacto(XmlWriter w, string? email)
    {
        // Un correo cortado no sirve: si no cabe en lo que admite el esquema, no va.
        if (string.IsNullOrWhiteSpace(email) || email.Trim().Length > 60)
        {
            return;
        }

        Ini(w, "ContactDetails");
        El(w, "ElectronicMail", email.Trim());
        w.WriteEndElement();
    }

    private static void EscribirFactura(XmlWriter w, FacturaDto factura, MedioPago? medio)
    {
        Ini(w, "Invoice");

        Ini(w, "InvoiceHeader");
        El(w, "InvoiceNumber", factura.NumeroCompleto);
        El(w, "InvoiceDocumentType", factura.Tipo == "Simplificada" ? "FA" : "FC");
        El(w, "InvoiceClass", factura.Tipo == "Rectificativa" ? "OR" : "OO");
        EscribirRectificacion(w, factura);
        w.WriteEndElement();

        Ini(w, "InvoiceIssueData");
        El(w, "IssueDate", factura.FechaEmision.ToString("yyyy-MM-dd", Inv));
        if (factura.FechaOperacion != factura.FechaEmision)
        {
            El(w, "OperationDate", factura.FechaOperacion.ToString("yyyy-MM-dd", Inv));
        }

        if (factura is { PeriodoDesde: { } desde, PeriodoHasta: { } hasta })
        {
            Ini(w, "InvoicingPeriod");
            El(w, "StartDate", desde.ToString("yyyy-MM-dd", Inv));
            El(w, "EndDate", hasta.ToString("yyyy-MM-dd", Inv));
            w.WriteEndElement();
        }

        El(w, "InvoiceCurrencyCode", factura.Divisa);
        if (factura.EnDivisa is not null)
        {
            // Las unidades por euro, como las publica el Banco de España, el día de la operación.
            Ini(w, "ExchangeRateDetails");
            El(w, "ExchangeRate", factura.Cambio.ToString("0.00######", Inv));
            El(w, "ExchangeRateDate", factura.FechaOperacion.ToString("yyyy-MM-dd", Inv));
            w.WriteEndElement();
        }

        El(w, "TaxCurrencyCode", "EUR");
        El(w, "LanguageName", "es");
        w.WriteEndElement();

        // IVA (y recargo de equivalencia) o IGIC repercutido, agrupado por tipo.
        Ini(w, "TaxesOutputs");
        foreach (var grupo in factura.Lineas.GroupBy(l => (Codigo: CodigoImpuesto(l), Porcentaje: l.PorcentajeIva)))
        {
            EscribirTax(
                w, factura, grupo.Key.Codigo, grupo.Key.Porcentaje,
                (grupo.Sum(l => l.BaseDivisa ?? l.Base), grupo.Sum(l => l.Base)),
                (grupo.Sum(l => l.CuotaIvaDivisa ?? l.CuotaIva), grupo.Sum(l => l.CuotaIva)),
                grupo.Where(l => l.CuotaRecargo != 0m).Select(l => l.PorcentajeRecargo).DefaultIfEmpty(0m).First(),
                (grupo.Sum(l => l.CuotaRecargoDivisa ?? l.CuotaRecargo), grupo.Sum(l => l.CuotaRecargo)));
        }

        w.WriteEndElement();

        // Retención de IRPF (impuesto retenido a nivel de factura).
        if (factura.RetencionIrpf != 0m)
        {
            Ini(w, "TaxesWithheld");
            EscribirTax(w, factura, "04", factura.PorcentajeIrpf, (factura.EnDivisa?.Base ?? factura.BaseImponible, factura.BaseImponible),
                (factura.EnDivisa?.Retencion ?? factura.RetencionIrpf, factura.RetencionIrpf), 0m, (0m, 0m));
            w.WriteEndElement();
        }

        EscribirTotales(w, factura);
        EscribirLineas(w, factura);
        EscribirCobro(w, factura, medio);
        EscribirMenciones(w, factura);

        w.WriteEndElement(); // Invoice
    }

    /// <summary>Qué factura corrige, por qué y en qué periodo se declaró. El esquema admite una sola: si son varias, la primera, y todas en la explicación.</summary>
    private static void EscribirRectificacion(XmlWriter w, FacturaDto factura)
    {
        if (factura.Rectificacion is not { } r)
        {
            return;
        }

        var original = r.Facturas[0];
        var (codigo, motivo) = Motivo(factura, r, original);
        var inicio = Trimestre(r.Facturas.Min(f => f.FechaDevengo));
        var fin = Trimestre(r.Facturas.Max(f => f.FechaDevengo)).AddMonths(3).AddDays(-1);
        Ini(w, "Corrective");
        El(w, "InvoiceNumber", original.Numero);
        El(w, "ReasonCode", codigo);
        El(w, "ReasonDescription", motivo);
        Ini(w, "TaxPeriod");
        El(w, "StartDate", inicio.ToString("yyyy-MM-dd", Inv));
        El(w, "EndDate", fin.ToString("yyyy-MM-dd", Inv));
        w.WriteEndElement();
        var sustituye = r.Metodo == MetodoRectificacion.Sustitucion;
        El(w, "CorrectionMethod", sustituye ? "01" : "02");
        El(w, "CorrectionMethodDescription", sustituye ? "Rectificación íntegra" : "Rectificación por diferencias");
        var varias = r.Facturas.Count > 1 ? $"Rectifica a las facturas {string.Join(", ", r.Facturas.Select(f => f.Numero))}." : null;
        if (string.Join(" ", new[] { ContenidoLegalFactura.MotivoRectificacion(factura), varias }.OfType<string>()) is { Length: > 0 } explicacion)
        {
            El(w, "AdditionalReasonDescription", Recorta(explicacion, 2500));
        }

        El(w, "InvoiceIssueDate", original.Fecha.ToString("yyyy-MM-dd", Inv));
        w.WriteEndElement();

        static DateOnly Trimestre(DateOnly dia) => new(dia.Year, ((DevengoIva.Trimestre(dia) - 1) * 3) + 1, 1);
    }

    /// <summary>El código de Facturae de la causa y su descripción, que tiene que ser la suya literal.</summary>
    private static (string Codigo, string Descripcion) Motivo(FacturaDto factura, RectificacionDto r, FacturaRectificada original) => r.Causa switch
    {
        CausaRectificacion.DevolucionEnvases => ("82", "Base imponible modificada por devolución de envases / embalajes"),
        CausaRectificacion.DescuentoPosterior => ("83", "Base imponible modificada por descuentos y bonificaciones"),
        CausaRectificacion.Concurso => ("85", "Base imponible modificada cuotas repercutidas no satisfechas. Auto de declaración de concurso"),
        CausaRectificacion.Impago => ("80", "Cálculo de cuotas repercutidas"),
        CausaRectificacion.ErrorIva => ("11", "Porcentaje impositivo a aplicar"),
        CausaRectificacion.ErrorDatosCliente when factura.ClienteNif != original.ClienteNif => ("07", "Identificación fiscal Receptor"),
        CausaRectificacion.ErrorDatosCliente when factura.ClienteNombre != original.ClienteNombre => ("05", "Nombre y apellidos/Razón Social-Receptor"),
        CausaRectificacion.ErrorDatosCliente => ("09", "Domicilio Receptor"),
        null or CausaRectificacion.Otra => ("10", "Detalle Operación"),
        _ => ("16", "Base imponible"),
    };

    /// <summary>Cuándo y cómo se paga: cada vencimiento con su importe y, si hay que ingresar, en qué cuenta. Sin saber cómo se paga no se escribe.</summary>
    private static void EscribirCobro(XmlWriter w, FacturaDto factura, MedioPago? medio)
    {
        // Lo que se le abona al cliente no tiene plazos ni cuenta en los que pagarlo.
        if (factura.Total < 0m || CodigoMedio(medio, factura.CuentaCobro is not null) is not { } codigo)
        {
            return;
        }

        IReadOnlyList<VencimientoFacturaDto> plazos = factura.Vencimientos is { Count: > 0 } suyos ? suyos : [new VencimientoFacturaDto(1, factura.FechaVencimiento, factura.Total, factura.EnDivisa?.Total)];
        Ini(w, "PaymentDetails");
        foreach (var plazo in plazos.OrderBy(p => p.Fecha).ThenBy(p => p.Numero))
        {
            Ini(w, "Installment");
            El(w, "InstallmentDueDate", plazo.Fecha.ToString("yyyy-MM-dd", Inv));
            El(w, "InstallmentAmount", Dec(plazo.ImporteDivisa ?? plazo.Importe));
            El(w, "PaymentMeans", codigo);
            if (codigo == Transferencia && factura.CuentaCobro is { } cuenta)
            {
                Ini(w, "AccountToBeCredited");
                El(w, "IBAN", cuenta.Iban);
                w.WriteEndElement();
            }

            w.WriteEndElement();
        }

        w.WriteEndElement();
    }

    private const string Transferencia = "04";

    /// <summary>El medio de pago en los códigos de Facturae. Una transferencia tiene que decir a qué cuenta: si no se sabe, va como «especiales».</summary>
    private static string? CodigoMedio(MedioPago? medio, bool seIngresa) => medio switch
    {
        MedioPago.Efectivo => "01",
        MedioPago.Domiciliacion => "02",
        MedioPago.Pagare => "09",
        MedioPago.Cheque => "11",
        MedioPago.Compensacion => "14",
        MedioPago.Tarjeta => "19",
        _ when seIngresa => Transferencia,
        MedioPago.Transferencia or MedioPago.Otro or MedioPago.Confirming => "13",
        _ => null,
    };

    /// <summary>Las menciones de la ley: por qué no lleva IVA y las del impuesto de los envases de plástico. Cada una tiene como mucho 250 caracteres.</summary>
    private static void EscribirMenciones(XmlWriter w, FacturaDto factura)
    {
        var enLugarDe = ContenidoLegalFactura.TicketsSustituidos(factura) is { } tickets ? $"Factura emitida en sustitución de las facturas simplificadas {tickets}." : null;
        // El fichero solo admite el importe y el número de cada suplido: de qué es se dice aquí.
        var suplidos = string.Join("; ", factura.EnSuMoneda().Suplidos.Select(s => $"{(s.Justificante is null ? s.Concepto : $"{s.Concepto} ({s.Justificante})")}: {Dec(s.Importe)}"));
        var trozos = new[] { enLugarDe, factura.MencionFiscal, factura.MencionPlastico, suplidos.Length > 0 ? $"Suplidos pagados por cuenta del cliente: {suplidos}." : null }.Where(m => !string.IsNullOrWhiteSpace(m)).SelectMany(m => m!.Chunk(250)).Select(c => new string(c)).ToList();
        if (trozos.Count == 0)
        {
            return;
        }

        Ini(w, "LegalLiterals");
        foreach (var trozo in trozos)
        {
            El(w, "LegalReference", trozo);
        }

        w.WriteEndElement();
    }

    private static void EscribirTotales(XmlWriter w, FacturaDto enEuros)
    {
        var factura = enEuros.EnSuMoneda();
        var invoiceTotal = InvoiceTotal(factura);

        Ini(w, "InvoiceTotals");
        El(w, "TotalGrossAmount", Dec(factura.BaseImponible));
        El(w, "TotalGrossAmountBeforeTaxes", Dec(factura.BaseImponible));
        El(w, "TotalTaxOutputs", Dec(factura.CuotaIva + factura.RecargoTotal));
        El(w, "TotalTaxesWithheld", Dec(factura.RetencionIrpf));
        El(w, "InvoiceTotal", Dec(invoiceTotal));

        // Los suplidos no son de la factura (no llevan IVA ni están en su base), pero sí de lo que hay que pagar.
        if (factura.Suplidos.Count > 0)
        {
            Ini(w, "ReimbursableExpenses");
            foreach (var s in factura.Suplidos)
            {
                Ini(w, "ReimbursableExpenses");
                if (s.Justificante is { Length: <= MaximoReferencia })
                {
                    El(w, "InvoiceNumber", s.Justificante);
                }

                El(w, "ReimbursableExpensesAmount", Dec(s.Importe));
                w.WriteEndElement();
            }

            w.WriteEndElement();
        }

        El(w, "TotalOutstandingAmount", Dec(invoiceTotal));
        El(w, "TotalExecutableAmount", Dec(factura.Total));
        if (factura.Suplidos.Count > 0)
        {
            El(w, "TotalReimbursableExpenses", Dec(factura.TotalSuplidos));
        }

        w.WriteEndElement();
    }

    private static void EscribirLineas(XmlWriter w, FacturaDto factura)
    {
        Ini(w, "Items");
        foreach (var l in factura.Lineas)
        {
            var (precio, baseLinea) = (l.PrecioDivisa ?? l.PrecioUnitario, l.BaseDivisa ?? l.Base);
            var totalCoste = Redondear(l.Cantidad * precio);
            var descuento = Redondear(totalCoste - baseLinea);

            Ini(w, "InvoiceLine");
            EscribirOrigen(w, l);
            El(w, "ItemDescription", Recorta(l.Descripcion, 2500));
            El(w, "Quantity", Cant(l.Cantidad));
            El(w, "UnitOfMeasure", l.EsImpuestoPlastico ? "03" : "01"); // 01 = unidades, 03 = kilogramos
            El(w, "UnitPriceWithoutTax", Precio(precio));
            El(w, "TotalCost", Dec(totalCoste));

            if (descuento != 0m)
            {
                Ini(w, "DiscountsAndRebates");
                Ini(w, "Discount");
                El(w, "DiscountReason", "Descuento");
                El(w, "DiscountRate", l.PorcentajeDescuento.ToString("F2", Inv));
                El(w, "DiscountAmount", Dec(descuento));
                w.WriteEndElement();
                w.WriteEndElement();
            }

            El(w, "GrossAmount", Dec(baseLinea));

            Ini(w, "TaxesOutputs");
            EscribirTax(w, factura, CodigoImpuesto(l), l.PorcentajeIva, (baseLinea, l.Base), (l.CuotaIvaDivisa ?? l.CuotaIva, l.CuotaIva), l.PorcentajeRecargo, (l.CuotaRecargoDivisa ?? l.CuotaRecargo, l.CuotaRecargo));
            w.WriteEndElement();

            var ademas = new[]
            {
                string.IsNullOrWhiteSpace(l.ReferenciaCliente) ? null : $"Su referencia: {l.ReferenciaCliente}",
                l.SuReferencia?.Length > MaximoReferencia ? $"Su pedido: {l.SuReferencia}" : null,
            }.OfType<string>().ToList();
            if (ademas.Count > 0)
            {
                El(w, "AdditionalLineItemInformation", string.Join(". ", ademas));
            }

            w.WriteEndElement(); // InvoiceLine
        }

        w.WriteEndElement(); // Items
    }

    /// <summary>Lo que admite el esquema en una referencia. Un número de pedido más largo no se recorta: va como información de la línea.</summary>
    private const int MaximoReferencia = 20;

    /// <summary>El pedido nuestro o, si no lo hubo, el presupuesto, el pedido del cliente y el albarán de los que sale la línea, en el orden del esquema.</summary>
    private static void EscribirOrigen(XmlWriter w, LineaFacturaDto l)
    {
        if ((l.PedidoNumero ?? l.PresupuestoNumero) is { Length: > 0 and <= MaximoReferencia } nuestro)
        {
            El(w, "IssuerTransactionReference", nuestro);
        }

        if (l.SuReferencia is { Length: > 0 and <= MaximoReferencia })
        {
            El(w, "ReceiverTransactionReference", l.SuReferencia);
        }

        if (string.IsNullOrWhiteSpace(l.AlbaranNumero))
        {
            return;
        }

        Ini(w, "DeliveryNotesReferences");
        Ini(w, "DeliveryNote");
        El(w, "DeliveryNoteNumber", Recorta(l.AlbaranNumero, 30));
        if (l.AlbaranFecha is { } dia)
        {
            El(w, "DeliveryNoteDate", dia.ToString("yyyy-MM-dd", Inv));
        }

        w.WriteEndElement();
        w.WriteEndElement();
    }

    /// <summary>TaxTypeCode de Facturae: 01 = IVA, 03 = IGIC.</summary>
    private static string CodigoImpuesto(LineaFacturaDto linea) => Impuesto.EsIgic(linea.CodigoIva) ? "03" : "01";

    /// <summary>Un impuesto: su base y su cuota en la moneda de la factura y, si no es el euro, también en euros.</summary>
    private static void EscribirTax(XmlWriter w, FacturaDto factura, string tipo, decimal tasa, (decimal Suya, decimal Euros) baseImp, (decimal Suya, decimal Euros) cuota, decimal tasaRecargo,
        (decimal Suya, decimal Euros) recargo)
    {
        Ini(w, "Tax");
        El(w, "TaxTypeCode", tipo);
        El(w, "TaxRate", tasa.ToString("F2", Inv));
        EscribirImporte(w, "TaxableBase", baseImp.Suya, EnEuros(factura, baseImp.Euros));
        EscribirImporte(w, "TaxAmount", cuota.Suya, EnEuros(factura, cuota.Euros));
        if (recargo.Suya > 0m)
        {
            El(w, "EquivalenceSurcharge", tasaRecargo.ToString("F2", Inv));
            EscribirImporte(w, "EquivalenceSurchargeAmount", recargo.Suya, EnEuros(factura, recargo.Euros));
        }

        w.WriteEndElement(); // Tax
    }

    private static void EscribirImporte(XmlWriter w, string nombre, decimal importe, decimal? enEuros)
    {
        Ini(w, nombre);
        El(w, "TotalAmount", Dec(importe));
        if (enEuros is { } euros)
        {
            El(w, "EquivalentInEuros", Dec(euros));
        }

        w.WriteEndElement();
    }

    /// <summary>El contravalor que hay que decir. Null si la factura ya está en euros.</summary>
    private static decimal? EnEuros(FacturaDto factura, decimal importe) => factura.EnDivisa is null ? null : importe;

    // --- Utilidades ---
    /// <summary>Como lo define Facturae: la base y los impuestos repercutidos menos los retenidos. Los suplidos solo están en lo que hay que pagar.</summary>
    private static decimal InvoiceTotal(FacturaDto f) => Redondear(f.BaseImponible + f.CuotaIva + f.RecargoTotal - f.RetencionIrpf);

    private static void Ini(XmlWriter w, string nombre) => w.WriteStartElement(nombre);

    private static void El(XmlWriter w, string nombre, string valor) => w.WriteElementString(nombre, valor);

    private static string Dec(decimal v) => Redondear(v).ToString("F2", Inv);

    private static string Cant(decimal v) => v.ToString("0.######", Inv);

    private static string Precio(decimal v) => Math.Round(v, 6, MidpointRounding.AwayFromZero).ToString("0.000000", Inv);

    private static decimal Redondear(decimal v) => Math.Round(v, 2, MidpointRounding.AwayFromZero);

    private static bool EsEspana(string? pais) => string.IsNullOrWhiteSpace(pais) || pais.Trim().ToUpperInvariant() is "ES" or "ESP";

    private static string PorDefecto(string valor, string defecto) => string.IsNullOrWhiteSpace(valor) ? defecto : valor.Trim();

    private static string Recorta(string valor, int max)
    {
        var limpio = (valor ?? string.Empty).Trim();
        return limpio.Length > max ? limpio[..max] : limpio;
    }

    /// <summary>Tipo de persona Facturae: F = física (NIF de persona), J = jurídica (resto). Sin NIF se asume jurídica.</summary>
    private static string TipoPersona(string? nif)
    {
        if (string.IsNullOrWhiteSpace(nif))
        {
            return "J";
        }

        var primera = char.ToUpperInvariant(nif.Trim()[0]);

        // NIF de persona física: empieza por dígito (DNI) o por las letras de NIE/especiales.
        return char.IsDigit(primera) || primera is 'X' or 'Y' or 'Z' or 'K' or 'L' or 'M' ? "F" : "J";
    }

    /// <summary>El código de tres letras del país, que es el que usa Facturae, a partir del de dos.</summary>
    private static string CodigoPais(string pais)
    {
        var p = pais.Trim().ToUpperInvariant();
        return p.Length == 3 ? p : Paises.GetValueOrDefault(p switch { "UK" or "XI" => "GB", "EL" => "GR", _ => p }, p);
    }

    /// <summary>ISO 3166-1: las dos letras de cada país seguidas de sus tres.</summary>
    private static readonly Dictionary<string, string> Paises = (
        "ADAND AEARE AFAFG AGATG AIAIA ALALB AMARM AOAGO ARARG ASASM ATAUT AUAUS AWABW AZAZE BABIH BBBRB BDBGD BEBEL BFBFA BGBGR BHBHR BIBDI " +
        "BJBEN BMBMU BNBRN BOBOL BRBRA BSBHS BTBTN BWBWA BYBLR BZBLZ CACAN CDCOD CFCAF CGCOG CHCHE CICIV CKCOK CLCHL CMCMR CNCHN COCOL CRCRI " +
        "CUCUB CVCPV CYCYP CZCZE DEDEU DJDJI DKDNK DMDMA DODOM DZDZA ECECU EEEST EGEGY EHESH ERERI ESESP ETETH FIFIN FJFJI FKFLK FMFSM FOFRO " +
        "FRFRA GAGAB GBGBR GDGRD GEGEO GFGUF GGGGY GHGHA GIGIB GLGRL GMGMB GNGIN GPGLP GQGNQ GRGRC GTGTM GUGUM GWGNB GYGUY HKHKG HNHND HRHRV " +
        "HTHTI HUHUN IDIDN IEIRL ILISR IMIMN ININD IQIRQ IRIRN ISISL ITITA JEJEY JMJAM JOJOR JPJPN KEKEN KGKGZ KHKHM KIKIR KMCOM KNKNA KPPRK " +
        "KRKOR KWKWT KYCYM KZKAZ LALAO LBLBN LCLCA LILIE LKLKA LRLBR LSLSO LTLTU LULUX LVLVA LYLBY MAMAR MCMCO MDMDA MEMNE MGMDG MHMHL MKMKD " +
        "MLMLI MMMMR MNMNG MOMAC MPMNP MQMTQ MRMRT MSMSR MTMLT MUMUS MVMDV MWMWI MXMEX MYMYS MZMOZ NANAM NCNCL NENER NFNFK NGNGA NINIC NLNLD " +
        "NONOR NPNPL NRNRU NUNIU NZNZL OMOMN PAPAN PEPER PFPYF PGPNG PHPHL PKPAK PLPOL PMSPM PNPCN PRPRI PSPSE PTPRT PWPLW PYPRY QAQAT REREU " +
        "ROROU RSSRB RURUS RWRWA SASAU SBSLB SCSYC SDSDN SESWE SGSGP SHSHN SISVN SJSJM SKSVK SLSLE SMSMR SNSEN SOSOM SRSUR STSTP SVSLV SYSYR " +
        "SZSWZ TCTCA TDTCD TGTGO THTHA TJTJK TKTKL TLTLS TMTKM TNTUN TOTON TRTUR TTTTO TVTUV TWTWN TZTZA UAUKR UGUGA USUSA UYURY UZUZB VAVAT " +
        "VCVCT VEVEN VGVGB VIVIR VNVNM VUVUT WFWLF WSWSM YEYEM YTMYT ZAZAF ZMZMB ZWZWE")
        .Split(' ').ToDictionary(p => p[..2], p => p[2..], StringComparer.Ordinal);
}
