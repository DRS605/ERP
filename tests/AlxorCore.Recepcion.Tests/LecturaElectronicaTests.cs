using System.Text;
using AlxorCore.Recepcion.Aplicacion.Lectura;
using AlxorCore.Recepcion.Dominio;
using FluentAssertions;
using Xunit;

namespace AlxorCore.Recepcion.Tests;

public sealed class LecturaElectronicaTests
{
    internal const string Ubl = """
        <?xml version="1.0" encoding="UTF-8"?>
        <Invoice xmlns="urn:oasis:names:specification:ubl:schema:xsd:Invoice-2" xmlns:cac="urn:cac" xmlns:cbc="urn:cbc">
          <cbc:ID>F-2026-118</cbc:ID><cbc:IssueDate>2026-12-10</cbc:IssueDate><cbc:DueDate>2027-01-09</cbc:DueDate><cbc:InvoiceTypeCode>380</cbc:InvoiceTypeCode><cbc:DocumentCurrencyCode>EUR</cbc:DocumentCurrencyCode>
          <cac:OrderReference><cbc:ID>PC2026/00012</cbc:ID></cac:OrderReference>
          <cac:DespatchDocumentReference><cbc:ID>ALB-77</cbc:ID></cac:DespatchDocumentReference>
          <cac:AccountingSupplierParty><cac:Party>
            <cac:PostalAddress><cbc:StreetName>Calle Mayor 3</cbc:StreetName><cbc:CityName>Almería</cbc:CityName><cbc:PostalZone>04001</cbc:PostalZone><cac:Country><cbc:IdentificationCode>ES</cbc:IdentificationCode></cac:Country></cac:PostalAddress>
            <cac:PartyTaxScheme><cbc:CompanyID>ESB12345674</cbc:CompanyID><cac:TaxScheme><cbc:ID>VAT</cbc:ID></cac:TaxScheme></cac:PartyTaxScheme>
            <cac:PartyLegalEntity><cbc:RegistrationName>Plásticos del Sur SL</cbc:RegistrationName></cac:PartyLegalEntity>
            <cac:Contact><cbc:ElectronicMail>facturas@plasticos.es</cbc:ElectronicMail></cac:Contact>
          </cac:Party></cac:AccountingSupplierParty>
          <cac:AccountingCustomerParty><cac:Party><cac:PartyTaxScheme><cbc:CompanyID>ESA28123453</cbc:CompanyID><cac:TaxScheme><cbc:ID>VAT</cbc:ID></cac:TaxScheme></cac:PartyTaxScheme></cac:Party></cac:AccountingCustomerParty>
          <cac:PaymentMeans><cac:PayeeFinancialAccount><cbc:ID>ES9121000418450200051332</cbc:ID></cac:PayeeFinancialAccount></cac:PaymentMeans>
          <cac:AllowanceCharge><cbc:ChargeIndicator>true</cbc:ChargeIndicator><cbc:AllowanceChargeReason>Portes</cbc:AllowanceChargeReason><cbc:Amount currencyID="EUR">20.00</cbc:Amount></cac:AllowanceCharge>
          <cac:TaxTotal><cbc:TaxAmount currencyID="EUR">29.40</cbc:TaxAmount><cac:TaxSubtotal><cbc:TaxableAmount currencyID="EUR">140.00</cbc:TaxableAmount><cbc:TaxAmount currencyID="EUR">29.40</cbc:TaxAmount><cac:TaxCategory><cbc:ID>S</cbc:ID><cbc:Percent>21</cbc:Percent></cac:TaxCategory></cac:TaxSubtotal></cac:TaxTotal>
          <cac:LegalMonetaryTotal><cbc:TaxExclusiveAmount currencyID="EUR">140.00</cbc:TaxExclusiveAmount><cbc:TaxInclusiveAmount currencyID="EUR">169.40</cbc:TaxInclusiveAmount><cbc:PayableAmount currencyID="EUR">169.40</cbc:PayableAmount></cac:LegalMonetaryTotal>
          <cac:InvoiceLine><cbc:ID>1</cbc:ID><cbc:InvoicedQuantity unitCode="KGM">1000</cbc:InvoicedQuantity><cbc:LineExtensionAmount currencyID="EUR">120.00</cbc:LineExtensionAmount>
            <cac:Item><cbc:Name>Film 500</cbc:Name><cac:SellersItemIdentification><cbc:ID>F500</cbc:ID></cac:SellersItemIdentification><cac:StandardItemIdentification><cbc:ID>8412345678905</cbc:ID></cac:StandardItemIdentification><cac:ClassifiedTaxCategory><cbc:ID>S</cbc:ID><cbc:Percent>21</cbc:Percent></cac:ClassifiedTaxCategory></cac:Item>
            <cac:Price><cbc:PriceAmount currencyID="EUR">12.00</cbc:PriceAmount><cbc:BaseQuantity>100</cbc:BaseQuantity></cac:Price></cac:InvoiceLine>
        </Invoice>
        """;

    private const string Abono = """
        <CreditNote xmlns="urn:oasis:names:specification:ubl:schema:xsd:CreditNote-2">
          <ID>AB-3</ID><IssueDate>2026-12-12</IssueDate><DocumentCurrencyCode>EUR</DocumentCurrencyCode>
          <BillingReference><InvoiceDocumentReference><ID>F-2026-118</ID><IssueDate>2026-12-10</IssueDate></InvoiceDocumentReference></BillingReference>
          <TaxTotal><TaxAmount>2.10</TaxAmount><TaxSubtotal><TaxableAmount>10.00</TaxableAmount><TaxAmount>2.10</TaxAmount><TaxCategory><Percent>21</Percent></TaxCategory></TaxSubtotal></TaxTotal>
          <LegalMonetaryTotal><TaxExclusiveAmount>10.00</TaxExclusiveAmount><TaxInclusiveAmount>12.10</TaxInclusiveAmount><PayableAmount>12.10</PayableAmount></LegalMonetaryTotal>
          <CreditNoteLine><CreditedQuantity unitCode="C62">2</CreditedQuantity><LineExtensionAmount>10.00</LineExtensionAmount><Item><Name>Film 500</Name><ClassifiedTaxCategory><Percent>21</Percent></ClassifiedTaxCategory></Item><Price><PriceAmount>5.00</PriceAmount></Price></CreditNoteLine>
        </CreditNote>
        """;

    internal const string Cii = """
        <rsm:CrossIndustryInvoice xmlns:rsm="urn:rsm" xmlns:ram="urn:ram" xmlns:udt="urn:udt">
          <rsm:ExchangedDocument><ram:ID>RE-900</ram:ID><ram:TypeCode>380</ram:TypeCode><ram:IssueDateTime><udt:DateTimeString format="102">20261201</udt:DateTimeString></ram:IssueDateTime></rsm:ExchangedDocument>
          <rsm:SupplyChainTradeTransaction>
            <ram:IncludedSupplyChainTradeLineItem><ram:SpecifiedTradeProduct><ram:BuyerAssignedID>000012</ram:BuyerAssignedID><ram:Name>Pumpe</ram:Name></ram:SpecifiedTradeProduct>
              <ram:SpecifiedLineTradeAgreement><ram:NetPriceProductTradePrice><ram:ChargeAmount>250.00</ram:ChargeAmount></ram:NetPriceProductTradePrice></ram:SpecifiedLineTradeAgreement>
              <ram:SpecifiedLineTradeDelivery><ram:BilledQuantity unitCode="H87">2</ram:BilledQuantity></ram:SpecifiedLineTradeDelivery>
              <ram:SpecifiedLineTradeSettlement><ram:ApplicableTradeTax><ram:CategoryCode>K</ram:CategoryCode><ram:RateApplicablePercent>0</ram:RateApplicablePercent></ram:ApplicableTradeTax><ram:SpecifiedTradeSettlementLineMonetarySummation><ram:LineTotalAmount>500.00</ram:LineTotalAmount></ram:SpecifiedTradeSettlementLineMonetarySummation></ram:SpecifiedLineTradeSettlement>
            </ram:IncludedSupplyChainTradeLineItem>
            <ram:ApplicableHeaderTradeAgreement><ram:SellerTradeParty><ram:Name>Pumpen GmbH</ram:Name><ram:PostalTradeAddress><ram:PostcodeCode>10115</ram:PostcodeCode><ram:LineOne>Allee 1</ram:LineOne><ram:CityName>Berlin</ram:CityName><ram:CountryID>DE</ram:CountryID></ram:PostalTradeAddress><ram:SpecifiedTaxRegistration><ram:ID schemeID="FC">12/345</ram:ID></ram:SpecifiedTaxRegistration><ram:SpecifiedTaxRegistration><ram:ID schemeID="VA">DE136695976</ram:ID></ram:SpecifiedTaxRegistration></ram:SellerTradeParty></ram:ApplicableHeaderTradeAgreement>
            <ram:ApplicableHeaderTradeDelivery><ram:DeliveryNoteReferencedDocument><ram:IssuerAssignedID>LS-44</ram:IssuerAssignedID></ram:DeliveryNoteReferencedDocument></ram:ApplicableHeaderTradeDelivery>
            <ram:ApplicableHeaderTradeSettlement><ram:InvoiceCurrencyCode>EUR</ram:InvoiceCurrencyCode><ram:ApplicableTradeTax><ram:CalculatedAmount>0.00</ram:CalculatedAmount><ram:ExemptionReason>Intra-community supply</ram:ExemptionReason><ram:BasisAmount>500.00</ram:BasisAmount><ram:RateApplicablePercent>0</ram:RateApplicablePercent></ram:ApplicableTradeTax>
              <ram:SpecifiedTradePaymentTerms><ram:DueDateDateTime><udt:DateTimeString format="102">20261231</udt:DateTimeString></ram:DueDateDateTime></ram:SpecifiedTradePaymentTerms>
              <ram:SpecifiedTradeSettlementHeaderMonetarySummation><ram:TaxBasisTotalAmount>500.00</ram:TaxBasisTotalAmount><ram:GrandTotalAmount>500.00</ram:GrandTotalAmount><ram:DuePayableAmount>500.00</ram:DuePayableAmount></ram:SpecifiedTradeSettlementHeaderMonetarySummation></ram:ApplicableHeaderTradeSettlement>
          </rsm:SupplyChainTradeTransaction>
        </rsm:CrossIndustryInvoice>
        """;

    private const string Facturae = """
        <fe:Facturae xmlns:fe="http://www.facturae.gob.es/formato/Versiones/Facturaev3_2_2.xml">
          <FileHeader><SchemaVersion>3.2.2</SchemaVersion><Modality>I</Modality></FileHeader>
          <Parties>
            <SellerParty><TaxIdentification><PersonTypeCode>F</PersonTypeCode><ResidenceTypeCode>R</ResidenceTypeCode><TaxIdentificationNumber>12345678Z</TaxIdentificationNumber></TaxIdentification>
              <Individual><Name>Luisa</Name><FirstSurname>Martín</FirstSurname><SecondSurname>Ros</SecondSurname><AddressInSpain><Address>Rambla 4</Address><PostCode>04001</PostCode><Town>Almería</Town><Province>Almería</Province><CountryCode>ESP</CountryCode></AddressInSpain></Individual></SellerParty>
            <BuyerParty><TaxIdentification><TaxIdentificationNumber>A28123453</TaxIdentificationNumber></TaxIdentification></BuyerParty>
          </Parties>
          <Invoices><Invoice>
            <InvoiceHeader><InvoiceNumber>45</InvoiceNumber><InvoiceSeriesCode>A</InvoiceSeriesCode><InvoiceDocumentType>FC</InvoiceDocumentType><InvoiceClass>OO</InvoiceClass></InvoiceHeader>
            <InvoiceIssueData><IssueDate>2026-11-30</IssueDate><InvoiceCurrencyCode>EUR</InvoiceCurrencyCode></InvoiceIssueData>
            <TaxesOutputs>
              <Tax><TaxTypeCode>01</TaxTypeCode><TaxRate>21.00</TaxRate><TaxableBase><TotalAmount>900.00</TotalAmount></TaxableBase><TaxAmount><TotalAmount>189.00</TotalAmount></TaxAmount></Tax>
              <Tax><TaxTypeCode>01</TaxTypeCode><TaxRate>10.00</TaxRate><TaxableBase><TotalAmount>100.00</TotalAmount></TaxableBase><TaxAmount><TotalAmount>10.00</TotalAmount></TaxAmount></Tax>
            </TaxesOutputs>
            <TaxesWithheld><Tax><TaxTypeCode>04</TaxTypeCode><TaxRate>15.00</TaxRate><TaxableBase><TotalAmount>1000.00</TotalAmount></TaxableBase><TaxAmount><TotalAmount>150.00</TotalAmount></TaxAmount></Tax></TaxesWithheld>
            <InvoiceTotals><TotalGrossAmount>1000.00</TotalGrossAmount><TotalGrossAmountBeforeTaxes>1000.00</TotalGrossAmountBeforeTaxes><TotalTaxOutputs>199.00</TotalTaxOutputs><TotalTaxesWithheld>150.00</TotalTaxesWithheld><InvoiceTotal>1049.00</InvoiceTotal>
              <ReimbursableExpenses><ReimbursableExpenses><InvoiceNumber>REG-1</InvoiceNumber><ReimbursableExpensesAmount>30.00</ReimbursableExpensesAmount></ReimbursableExpenses></ReimbursableExpenses><TotalReimbursableExpenses>30.00</TotalReimbursableExpenses></InvoiceTotals>
            <Items>
              <InvoiceLine><ItemDescription>Asesoría</ItemDescription><Quantity>10</Quantity><UnitOfMeasure>02</UnitOfMeasure><UnitPriceWithoutTax>100.00</UnitPriceWithoutTax><TotalCost>1000.00</TotalCost><DiscountsAndRebates><Discount><DiscountReason>Dto</DiscountReason><DiscountRate>10.00</DiscountRate><DiscountAmount>100.00</DiscountAmount></Discount></DiscountsAndRebates><GrossAmount>900.00</GrossAmount><TaxesOutputs><Tax><TaxRate>21.00</TaxRate></Tax></TaxesOutputs></InvoiceLine>
              <InvoiceLine><ItemDescription>Desplazamiento</ItemDescription><Quantity>1</Quantity><UnitPriceWithoutTax>100.00</UnitPriceWithoutTax><TotalCost>100.00</TotalCost><GrossAmount>100.00</GrossAmount><TaxesOutputs><Tax><TaxRate>10.00</TaxRate></Tax></TaxesOutputs></InvoiceLine>
            </Items>
            <PaymentDetails><Installment><InstallmentDueDate>2026-12-30</InstallmentDueDate><InstallmentAmount>1079.00</InstallmentAmount></Installment></PaymentDetails>
          </Invoice></Invoices>
        </fe:Facturae>
        """;

    internal static byte[] Bytes(string xml) => Encoding.UTF8.GetBytes(xml);

    private static FacturaLeida Una(string xml) => LectorFacturaElectronica.Leer(Bytes(xml)).Should().ContainSingle().Subject;

    [Fact]
    public void Ubl_con_portes_generales_pedido_y_albaran()
    {
        var f = Una(Ubl);
        (f.Formato, f.Electronica, f.Numero, f.Fecha, f.Nif, f.Nombre, f.NifDestinatario).Should().Be((FormatoFactura.Ubl, true, "F-2026-118", new DateOnly(2026, 12, 10), "ESB12345674", "Plásticos del Sur SL", "ESA28123453"));
        (f.Base, f.Total, f.Divisa, f.Rectificativa).Should().Be((140m, 169.40m, "EUR", false));
        f.Domicilio.Should().Be(new DomicilioLeido("Calle Mayor 3", "04001", "Almería", null, "ES", "facturas@plasticos.es", null));
        f.Impuestos.Should().Equal(new ImpuestoLeido(21m, 140m, 29.40m, 0m, null));
        f.Pedidos.Should().Equal("PC2026/00012");
        f.Albaranes.Should().Equal("ALB-77");
        f.Vencimientos.Should().Equal(new VencimientoLeido(new DateOnly(2027, 1, 9), 169.40m, "ES9121000418450200051332"));

        // El precio es el de cien kilos; los portes de toda la factura pasan a ser una línea.
        f.Lineas.Should().HaveCount(2);
        f.Lineas[0].Should().Be(new LineaLeida("Film 500", 1000m, 0.12m, 120m) { Referencia = "F500", CodigoBarras = "8412345678905", Unidad = "kg", Porcentaje = 21m });
        f.Lineas[1].Should().Be(new LineaLeida("Portes", 1m, 20m, 20m) { Porcentaje = 21m });
    }

    [Fact]
    public void Un_abono_ubl_resta_y_dice_que_factura_rectifica()
    {
        var f = Una(Abono);
        (f.Rectificativa, f.Base, f.Total).Should().Be((true, -10m, -12.10m));
        f.Rectifica.Should().Be(new RectificacionLeida("F-2026-118", new DateOnly(2026, 12, 10), false, null));
        f.Lineas.Should().ContainSingle().Which.Should().Be(new LineaLeida("Film 500", -2m, 5m, -10m) { Porcentaje = 21m });
        f.Impuestos.Should().Equal(new ImpuestoLeido(21m, -10m, -2.10m, 0m, null));
    }

    [Fact]
    public void Cii_de_un_proveedor_de_la_union()
    {
        var f = Una(Cii);
        (f.Formato, f.Numero, f.Fecha, f.Nif, f.Nombre, f.Base, f.Total).Should().Be((FormatoFactura.Cii, "RE-900", new DateOnly(2026, 12, 1), "DE136695976", "Pumpen GmbH", 500m, 500m));
        f.Domicilio!.Pais.Should().Be("DE");
        f.Albaranes.Should().Equal("LS-44");
        f.Impuestos.Should().Equal(new ImpuestoLeido(0m, 500m, 0m, 0m, "Intra-community supply"));
        f.Lineas.Should().ContainSingle().Which.Should().Be(new LineaLeida("Pumpe", 2m, 250m, 500m) { ReferenciaPropia = "000012", Porcentaje = 0m });
        f.Vencimientos.Should().ContainSingle(v => v.Fecha == new DateOnly(2026, 12, 31));
    }

    [Fact]
    public void Facturae_de_un_profesional_con_dos_tipos_retencion_y_suplido()
    {
        var f = Una(Facturae);
        (f.Formato, f.Numero, f.Nif, f.Nombre).Should().Be((FormatoFactura.Facturae, "A/45", "12345678Z", "Luisa Martín Ros"));
        (f.Base, f.PorcentajeRetencion, f.Retencion).Should().Be((1000m, 15m, 150m));
        f.Total.Should().Be(1079m, "el total ya resta la retención y los suplidos se pagan aparte");
        f.Impuestos.Select(i => (i.Porcentaje, i.Base, i.Cuota)).Should().Equal((21m, 900m, 189m), (10m, 100m, 10m));
        f.Lineas.Should().HaveCount(3);
        f.Lineas[0].Should().Be(new LineaLeida("Asesoría", 10m, 100m, 900m) { Unidad = "hora", Descuento = 10m, Porcentaje = 21m });
        f.Lineas[2].Should().Be(new LineaLeida("Suplido REG-1", 1m, 30m, 30m) { Suplido = true });
        f.Vencimientos.Should().Equal(new VencimientoLeido(new DateOnly(2026, 12, 30), 1079m, null));
    }

    [Theory]
    [InlineData("<catalogo><articulo/></catalogo>")]
    [InlineData("no es xml")]
    [InlineData("<!DOCTYPE x [<!ENTITY e SYSTEM \"file:///etc/passwd\">]><Invoice><ID>&e;</ID></Invoice>")]
    public void Lo_que_no_es_una_factura_electronica_no_se_lee(string contenido) => LectorFacturaElectronica.Leer(Bytes(contenido)).Should().BeEmpty();
}
