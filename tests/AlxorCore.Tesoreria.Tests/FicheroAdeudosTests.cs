using System.Xml.Linq;
using AlxorCore.Tesoreria.Aplicacion;
using AlxorCore.Tesoreria.Dominio;
using FluentAssertions;
using Xunit;

namespace AlxorCore.Tesoreria.Tests;

/// <summary>El fichero de adeudos al quitar alguno, las devoluciones que manda el banco y lo que cobra por cada cosa.</summary>
public class FicheroAdeudosTests
{
    private static readonly XNamespace Ns = "urn:iso:std:iso:20022:tech:xsd:pain.008.001.02";
    private static readonly DateTimeOffset Ahora = new(2026, 5, 4, 10, 30, 0, TimeSpan.FromHours(2));

    private static string Adeudo(string id, string importe, string mandato, bool cambio = false) =>
        $"<DrctDbtTxInf><PmtId><EndToEndId>{id}</EndToEndId></PmtId><InstdAmt Ccy=\"EUR\">{importe}</InstdAmt><DrctDbtTx><MndtRltdInf><MndtId>{mandato}</MndtId><DtOfSgntr>2025-01-10</DtOfSgntr>"
        + (cambio ? "<AmdmntInd>true</AmdmntInd><AmdmntInfDtls><OrgnlMndtId>VIEJO</OrgnlMndtId></AmdmntInfDtls>" : string.Empty) + "</MndtRltdInf></DrctDbtTx></DrctDbtTxInf>";

    private static string Bloque(int n, string fecha, string secuencia, int cuantos, string suma, string adeudos) =>
        $"<PmtInf><PmtInfId>REM00001-X-{n}</PmtInfId><NbOfTxs>{cuantos}</NbOfTxs><CtrlSum>{suma}</CtrlSum><PmtTpInf><SeqTp>{secuencia}</SeqTp></PmtTpInf><ReqdColltnDt>{fecha}</ReqdColltnDt><Cdtr><Nm>Empresa</Nm></Cdtr>{adeudos}</PmtInf>";

    private static string Fichero() =>
        "<?xml version=\"1.0\" encoding=\"UTF-8\"?><Document xmlns=\"urn:iso:std:iso:20022:tech:xsd:pain.008.001.02\"><CstmrDrctDbtInitn><GrpHdr><MsgId>REM00001-X</MsgId><CreDtTm>2026-05-01T08:00:00</CreDtTm><NbOfTxs>4</NbOfTxs><CtrlSum>400.50</CtrlSum></GrpHdr>"
        + Bloque(1, "2026-06-01", "FRST", 2, "150.50", Adeudo("A-1", "100.00", "M1", cambio: true) + Adeudo("B-1", "50.50", "M2"))
        + Bloque(2, "2026-07-01", "RCUR", 2, "250.00", Adeudo("A-2", "100.00", "M1") + Adeudo("A-3", "150.00", "M1")) + "</CstmrDrctDbtInitn></Document>";

    [Fact]
    public void Al_quitar_el_primero_de_un_mandato_el_siguiente_hereda_su_secuencia_y_el_cambio_comunicado()
    {
        var (fichero, secuencias) = FicheroAdeudos.Quitar(Fichero(), new HashSet<string> { "A-1" }, "REM00001-Y", Ahora);

        secuencias.Should().BeEquivalentTo(new Dictionary<string, string> { ["B-1"] = "FRST", ["A-2"] = "FRST", ["A-3"] = "RCUR" });
        fichero.Should().StartWith("<?xml version=\"1.0\" encoding=\"UTF-8\"?>");
        var raiz = XDocument.Parse(fichero).Root!.Element(Ns + "CstmrDrctDbtInitn")!;
        var cabecera = raiz.Element(Ns + "GrpHdr")!;
        (cabecera.Element(Ns + "MsgId")!.Value, cabecera.Element(Ns + "NbOfTxs")!.Value, cabecera.Element(Ns + "CtrlSum")!.Value, cabecera.Element(Ns + "CreDtTm")!.Value)
            .Should().Be(("REM00001-Y", "3", "300.50", "2026-05-04T10:30:00"));

        // Un bloque por fecha y secuencia, cada uno con sus totales.
        raiz.Elements(Ns + "PmtInf").Select(b => (b.Element(Ns + "PmtInfId")!.Value, b.Element(Ns + "ReqdColltnDt")!.Value, b.Descendants(Ns + "SeqTp").Single().Value, b.Element(Ns + "CtrlSum")!.Value,
            string.Join(",", b.Descendants(Ns + "EndToEndId").Select(e => e.Value))))
            .Should().Equal(("REM00001-Y-1", "2026-06-01", "FRST", "50.50", "B-1"), ("REM00001-Y-2", "2026-07-01", "FRST", "100.00", "A-2"), ("REM00001-Y-3", "2026-07-01", "RCUR", "150.00", "A-3"));
        raiz.Elements(Ns + "PmtInf").Should().OnlyContain(b => b.Element(Ns + "Cdtr") != null);
        var heredero = raiz.Descendants(Ns + "DrctDbtTxInf").Single(x => x.Descendants(Ns + "EndToEndId").Single().Value == "A-2").Descendants(Ns + "MndtRltdInf").Single();
        heredero.Elements().Select(e => e.Name.LocalName).Should().Equal("MndtId", "DtOfSgntr", "AmdmntInd", "AmdmntInfDtls");
    }

    [Fact]
    public void Al_quitar_otro_nadie_cambia_de_secuencia()
    {
        FicheroAdeudos.Quitar(Fichero(), new HashSet<string> { "A-3" }, "REM00001-Y", Ahora).Secuencias
            .Should().BeEquivalentTo(new Dictionary<string, string> { ["A-1"] = "FRST", ["B-1"] = "FRST", ["A-2"] = "RCUR" });
    }

    private static string Informe(string cuerpo) =>
        "<?xml version=\"1.0\" encoding=\"UTF-8\"?><Document xmlns=\"urn:iso:std:iso:20022:tech:xsd:pain.002.001.03\"><CstmrPmtStsRpt><GrpHdr><MsgId>BANCO-1</MsgId><CreDtTm>2026-06-03T07:00:00</CreDtTm></GrpHdr>" + cuerpo + "</CstmrPmtStsRpt></Document>";

    [Fact]
    public void Del_fichero_del_banco_se_leen_los_adeudos_devueltos_con_su_motivo()
    {
        var leido = DevolucionesDelBanco.Leer(Informe(
            "<OrgnlGrpInfAndSts><OrgnlMsgId>REM00001-X</OrgnlMsgId><GrpSts>PART</GrpSts></OrgnlGrpInfAndSts><OrgnlPmtInfAndSts><OrgnlPmtInfId>REM00001-X-1</OrgnlPmtInfId>"
            + "<TxInfAndSts><OrgnlEndToEndId>A-1</OrgnlEndToEndId><TxSts>RJCT</TxSts><StsRsnInf><Rsn><Cd>AM04</Cd></Rsn></StsRsnInf><OrgnlTxRef><Amt><InstdAmt Ccy=\"EUR\">100.00</InstdAmt></Amt><Dbtr><Nm>Cliente Uno</Nm></Dbtr></OrgnlTxRef></TxInfAndSts>"
            + "<TxInfAndSts><OrgnlEndToEndId>B-1</OrgnlEndToEndId><TxSts>ACCP</TxSts></TxInfAndSts></OrgnlPmtInfAndSts>")).Valor;

        leido.Fecha.Should().Be(new DateOnly(2026, 6, 3));
        leido.Devoluciones.Should().ContainSingle().Which.Should().Match<DevolucionDelBanco>(d => d.Mensaje == "REM00001-X" && d.Adeudo == "A-1" && d.Codigo == "AM04" && d.Importe == 100m && d.Deudor == "Cliente Uno");
    }

    [Fact]
    public void Si_se_rechaza_un_bloque_o_el_fichero_entero_vale_para_todos_los_suyos()
    {
        var bloque = DevolucionesDelBanco.Leer(Informe("<OrgnlGrpInfAndSts><OrgnlMsgId>REM00001-X</OrgnlMsgId></OrgnlGrpInfAndSts><OrgnlPmtInfAndSts><OrgnlPmtInfId>REM00001-X-2</OrgnlPmtInfId><PmtInfSts>RJCT</PmtInfSts>"
            + "<StsRsnInf><Rsn><Cd>DT01</Cd></Rsn><AddtlInf>Fecha no valida</AddtlInf></StsRsnInf></OrgnlPmtInfAndSts>")).Valor.Devoluciones.Single();
        (bloque.Bloque, bloque.Adeudo, bloque.Codigo, bloque.Detalle).Should().Be(("REM00001-X-2", (string?)null, "DT01", "Fecha no valida"));
        FicheroAdeudos.PorBloque(Fichero())["REM00001-X-2"].Should().Equal("A-2", "A-3");

        var entero = DevolucionesDelBanco.Leer(Informe("<OrgnlGrpInfAndSts><OrgnlMsgId>REM00001-X</OrgnlMsgId><GrpSts>RJCT</GrpSts><StsRsnInf><Rsn><Prtry>FMT</Prtry></Rsn></StsRsnInf></OrgnlGrpInfAndSts>")).Valor.Devoluciones.Single();
        (entero.Bloque, entero.Adeudo, entero.Codigo).Should().Be(((string?)null, (string?)null, "FMT"));
    }

    [Theory]
    [InlineData("")]
    [InlineData("no es xml")]
    [InlineData("<Document xmlns=\"urn:iso:std:iso:20022:tech:xsd:pain.008.001.02\"><CstmrDrctDbtInitn/></Document>")]
    [InlineData("<!DOCTYPE x [<!ENTITY y SYSTEM \"file:///etc/passwd\">]><Document>&y;</Document>")]
    public void Lo_que_no_es_un_fichero_de_devoluciones_se_dice(string contenido) => DevolucionesDelBanco.Leer(contenido).Error.Codigo.Should().Be("remesa.fichero_no_valido");

    [Fact]
    public void Las_comisiones_salen_de_las_condiciones_de_la_cuenta()
    {
        var c = CondicionesBancarias.Ninguna with
        {
            GastoRemesa = 3m, GestionPorcentaje = 0.1m, GestionMinimo = 0.6m, IvaComisiones = 21m, DevolucionPorcentaje = 0.5m, DevolucionMinimo = 4m, DescuentoInteres = 5m, DescuentoPorcentaje = 0.2m, DescuentoMinimo = 1m,
            DescuentoDiasMinimos = 15,
        };

        CalculoLiquidacion.Gestion(c, [100m, 2000m], primera: true).Should().Be(5.6m, "0,60 de mínimo, 2,00 del porcentaje y 3,00 de la remesa");
        CalculoLiquidacion.Gestion(c, [100m], primera: false).Should().Be(0.6m);
        CalculoLiquidacion.Iva(c, 5.6m).Should().Be(1.18m);
        CalculoLiquidacion.Devolucion(c, 100m).Should().Be(4.84m);
        CalculoLiquidacion.Devolucion(c, 2000m).Should().Be(12.1m);

        // 1.000 € a 60 días y 1.000 € a 5, que se cobran como 15.
        var hoy = new DateOnly(2026, 5, 4);
        CalculoLiquidacion.Descuento(c, [(1000m, hoy.AddDays(60)), (1000m, hoy.AddDays(5))], hoy).Should().Be((10.42m, 7m));
        CalculoLiquidacion.Descuento(CondicionesBancarias.Ninguna, [(1000m, hoy)], hoy).Should().Be((0m, 0m));
    }
}
