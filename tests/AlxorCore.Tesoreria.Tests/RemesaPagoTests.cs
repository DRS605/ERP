using System.Xml.Linq;
using AlxorCore.Nucleo.Comun;
using AlxorCore.Nucleo.Tiempo;
using AlxorCore.Tesoreria.Aplicacion;
using AlxorCore.Tesoreria.Dominio;
using FluentAssertions;
using Xunit;

namespace AlxorCore.Tesoreria.Tests;

/// <summary>Las remesas de pagos: las transferencias que agrupan facturas y abonos, sus estados y su fichero.</summary>
public class RemesaPagoTests
{
    private const string IbanA = "ES7620770024003102575766";
    private const string IbanB = "ES2000810200280001234567";
    private static readonly IReloj Reloj = new RelojFijo();
    private static readonly Guid Empresa = Guid.NewGuid();
    private static readonly Guid Envases = Guid.NewGuid();
    private static readonly DateOnly Hoy = new(2026, 1, 1);

    private static PagoDeRemesa Pago(string referencia, decimal importe, string transferencia, int plazo = 1, int de = 1, string proveedor = "Envases del Segura SL", string? iban = IbanA, DateOnly? cargo = null) =>
        new(TipoDocumentoTesoreria.Gasto, Guid.NewGuid(), plazo, de, referencia, "FC2026/00001", Envases, proveedor, Hoy.AddDays(-30), Hoy.AddDays(10), cargo ?? Hoy.AddDays(1), importe, transferencia, iban, null, null);

    private static RemesaPago Remesa(FormatoRemesaPago formato = FormatoRemesaPago.Transferencia, params PagoDeRemesa[] pagos) =>
        RemesaPago.Crear(Empresa, 7, formato, pagos, new DatosRemesaPago(null, "ES91 2100 0418 4502 0005 1332", Hoy.AddDays(1), true), new Autor(null, "Ana"), Reloj).Valor;

    private static RemesaPago DeDos() => Remesa(pagos: [Pago("E-10", 100m, "PAG00007-0001"), Pago("E-11", 50m, "PAG00007-0001"), Pago("AB-1", -20m, "PAG00007-0001"), Pago("V-3", 40m, "PAG00007-0002", 2, 3, "Plásticos Vega SL", IbanB)]);

    private static Dictionary<Guid, Guid> Pagar(RemesaPago r)
    {
        var pagos = r.PorPagar.ToDictionary(l => l.Id, _ => Guid.NewGuid());
        r.MarcarPagada(Hoy, pagos).EsCorrecto.Should().BeTrue();
        return pagos;
    }

    [Fact]
    public void Una_transferencia_reune_las_facturas_y_los_abonos_del_proveedor()
    {
        var r = DeDos();

        r.Transferencias.Select(t => (t.Identificador, t.Importe)).Should().Equal(("PAG00007-0001", 130m), ("PAG00007-0002", 40m));
        r.Transferencias[0].Concepto.Should().Be("Facturas E-10, E-11 - Abono AB-1");
        r.Transferencias[1].Concepto.Should().Be("Factura V-3 (2/3)");
        r.Transferencias[1].Primera.Descripcion.Should().Be("V-3 · plazo 2/3");
        (r.Total, r.IbanCargo, r.CreadoPor).Should().Be((170m, "ES9121000418450200051332", "Ana"));
        r.Transferencias[0].Lineas.Select(l => l.Referencia).Should().Equal("E-10", "E-11", "AB-1");
    }

    [Fact]
    public void El_concepto_que_no_cabe_remite_al_aviso_de_pago()
    {
        var muchas = Enumerable.Range(1, 12).Select(i => Pago($"FACTURA-2026/{i:D5}", 10m, "PAG00007-0001")).Append(Pago("ABONO-1", -5m, "PAG00007-0001")).ToArray();
        Remesa(pagos: muchas).Transferencias.Single().Concepto.Should().Be("12 facturas y 1 abono, según aviso de pago");
    }

    [Fact]
    public void No_admite_repetidos_transferencias_sin_importe_ni_sin_cuenta()
    {
        static string Error(params PagoDeRemesa[] pagos) =>
            RemesaPago.Crear(Empresa, 1, FormatoRemesaPago.Transferencia, pagos, new DatosRemesaPago(null, IbanB, Hoy, true), new Autor(null, "Ana"), Reloj).Error.Codigo;

        var una = Pago("E-10", 100m, "1");
        Error().Should().Be("remesa.sin_pagos");
        Error(una, una).Should().Be("remesa.vencimiento_repetido");
        Error(una, Pago("AB-1", -100m, "1")).Should().Be("remesa.importe_invalido");
        Error(Pago("E-10", 100m, "1", iban: null)).Should().Be("remesa.sin_iban");
        RemesaPago.Crear(Empresa, 1, FormatoRemesaPago.Confirming, [Pago("E-10", 100m, "1", iban: null)], new DatosRemesaPago(null, IbanB, Hoy, true), new Autor(null, "Ana"), Reloj)
            .EsCorrecto.Should().BeTrue("en un confirming la entidad puede pagar al proveedor sin su cuenta");
    }

    [Fact]
    public void Pendiente_de_aprobacion_no_se_presenta_ni_se_paga()
    {
        var r = DeDos();
        r.PedirAprobacion();
        r.Presentar(Hoy).Error.Codigo.Should().Be("remesa.pendiente_aprobacion");
        r.MarcarPagada(Hoy, r.PorPagar.ToDictionary(l => l.Id, _ => Guid.NewGuid())).Error.Codigo.Should().Be("remesa.pendiente_aprobacion");
        r.Rechazar("PAG00007-0001", new DatosDevolucion(Hoy, "AC04", null, 0m)).Error.Codigo.Should().Be("remesa.pendiente_aprobacion");
        r.Aprobar();
        r.Presentar(Hoy).EsCorrecto.Should().BeTrue();

        var otra = DeDos();
        otra.PedirAprobacion();
        otra.NoAprobar(Reloj.AhoraUtc);
        otra.Aprobar();
        (otra.Estado, otra.MotivoAnulacion).Should().Be((EstadoRemesaPago.Anulada, "Aprobación rechazada"));
        otra.Lineas.Should().OnlyContain(l => l.Estado == EstadoLineaPago.Anulada);
    }

    [Fact]
    public void Presentada_ya_no_cambia_su_fichero()
    {
        var r = DeDos();
        r.Quitar(r.Lineas.Where(l => l.Referencia is "E-10" or "E-11").Select(l => l.Id).ToList()).Error.Codigo.Should().Be("remesa.importe_invalido", "solo quedaría el abono");

        r = DeDos();
        var suelta = r.Lineas.Single(l => l.Referencia == "V-3").Id;
        r.CambiarEjecucion(Hoy.AddDays(1), true, false).Valor.Should().BeFalse("no cambia nada");
        r.CambiarEjecucion(Hoy.AddDays(5), false, true).Valor.Should().BeTrue();
        r.Lineas.Should().OnlyContain(l => l.FechaCargo == Hoy.AddDays(5));
        r.Quitar([suelta]).EsCorrecto.Should().BeTrue();
        r.Presentar(Hoy).EsCorrecto.Should().BeTrue();
        r.Quitar([r.Lineas[0].Id]).Error.Codigo.Should().Be("remesa.presentada");
        r.CambiarEjecucion(Hoy.AddDays(6), false, true).Error.Codigo.Should().Be("remesa.presentada");
        r.Presentar(null).EsCorrecto.Should().BeTrue();
        r.Quitar(r.Lineas.Select(l => l.Id).ToList()).Error.Codigo.Should().Be("remesa.sin_pagos");
    }

    [Fact]
    public void Se_rechaza_la_transferencia_entera_y_se_deshace()
    {
        var r = DeDos();
        var pagos = Pagar(r);
        (r.Estado, r.FechaPago, r.FechaPresentacion).Should().Be((EstadoRemesaPago.Pagada, Hoy, Hoy));
        r.Anular("Error", Reloj).Error.Codigo.Should().Be("remesa.no_anulable");

        var (pago, rechazo) = (Guid.NewGuid(), Guid.NewGuid());
        r.Liquidar(new LiquidacionRemesa(TipoLiquidacion.Pago, Hoy, 4, 170m, 0m, 0m, 170m, pago));
        var devueltas = r.Rechazar("PAG00007-0001", new DatosDevolucion(Hoy, "ac04", null, 6m)).Valor;
        devueltas.Select(l => l.GastosRechazo).Should().Equal(6m, 0m, 0m);
        devueltas.Should().OnlyContain(l => l.CodigoRechazo == "AC04" && l.MotivoRechazo == "Cuenta cancelada");
        (r.Total, r.Estado).Should().Be((40m, EstadoRemesaPago.Pagada));
        r.Rechazar("PAG00007-0001", new DatosDevolucion(Hoy, null, null, 0m)).Error.Codigo.Should().Be("remesa.pago_rechazado");
        foreach (var l in devueltas)
        {
            l.AnotarRechazo(rechazo, Guid.NewGuid());
        }

        r.Restituir("PAG00007-0001").Error.Codigo.Should().Be("remesa.pago_no_rechazado", "el rechazo está en la cuenta");
        r.Deshacer(pago, pagos.Values).Error.Codigo.Should().Be("remesa.pago_rechazado", "antes hay que deshacer el rechazo");
        r.Deshacer(rechazo, []).Valor.Should().HaveCount(3);
        r.Total.Should().Be(170m);
        r.Deshacer(pago, pagos.Values).EsCorrecto.Should().BeTrue();
        (r.Estado, r.FechaPago, r.Liquidaciones.Count).Should().Be((EstadoRemesaPago.Generada, null, 0));
        r.Anular("Error", Reloj).EsCorrecto.Should().BeTrue();
    }

    [Fact]
    public void Un_rechazo_antes_del_cargo_se_restituye()
    {
        var r = DeDos();
        r.Rechazar("PAG00007-0002", new DatosDevolucion(Hoy, "AC01", "La cuenta no existe", 0m)).Valor.Single().MotivoRechazo.Should().Be("La cuenta no existe");
        (r.FechaPresentacion, r.PorPagar.Count()).Should().Be((Hoy, 3));
        r.Restituir("PAG00007-0002").Valor.Should().ContainSingle();
        r.PorPagar.Should().HaveCount(4);
        MotivosRechazoPago.RevisarCuenta("AC01").Should().BeTrue();
        MotivosRechazoPago.RevisarCuenta("AM04").Should().BeFalse();
    }

    [Fact]
    public void Un_confirming_se_carga_en_el_vencimiento_de_cada_factura()
    {
        RemesaPago.CargoDe(FormatoRemesaPago.Confirming, Hoy.AddDays(60), Hoy).Should().Be(Hoy.AddDays(60));
        RemesaPago.CargoDe(FormatoRemesaPago.Confirming, Hoy.AddDays(-5), Hoy).Should().Be(Hoy);
        RemesaPago.CargoDe(FormatoRemesaPago.Transferencia, Hoy.AddDays(60), Hoy).Should().Be(Hoy);
    }

    [Theory]
    [InlineData(VersionSepa.V2009, "urn:iso:std:iso:20022:tech:xsd:pain.001.001.03", "BIC")]
    [InlineData(VersionSepa.V2019, "urn:iso:std:iso:20022:tech:xsd:pain.001.001.09", "BICFI")]
    public void El_fichero_SEPA_lleva_una_transferencia_por_proveedor_en_la_version_de_la_entidad(VersionSepa version, string espacio, string bic)
    {
        var xml = XDocument.Parse(FicheroTransferencias.Construir(DeDos(), new OrdenanteDePagos("Cítricos & Peñíscola S.L.", "B12345674001", "ES9121000418450200051332", "CAIXESBBXXX", version), "PAG00007-1", Reloj.AhoraUtc));
        XNamespace n = espacio;
        xml.Root!.Name.Should().Be(n + "Document");
        string[] Todos(string nombre) => xml.Descendants(n + nombre).Select(e => e.Value).ToArray();

        Todos("NbOfTxs").Should().Equal("2", "2");
        Todos("CtrlSum").Should().Equal("170.00", "170.00");
        Todos("InstdAmt").Should().Equal("130.00", "40.00");
        Todos("EndToEndId").Should().Equal("PAG00007-0001", "PAG00007-0002");
        Todos("Ustrd").Should().Equal("Facturas E-10, E-11 - Abono AB-1", "Factura V-3 (2/3)");
        xml.Descendants(n + "InitgPty").Single().Element(n + "Nm")!.Value.Should().Be("Citricos + Peniscola S.L.");
        xml.Descendants(n + "DbtrAgt").Descendants(n + bic).Single().Value.Should().Be("CAIXESBBXXX");
        Todos("ReqdExctnDt").Should().Equal("2026-01-02");
        xml.Descendants(n + "ReqdExctnDt").Single().HasElements.Should().Be(version == VersionSepa.V2019);
        Todos("BtchBookg").Should().Equal("true");
        Todos("LclInstrm").Should().BeEmpty();

        var (leido, suya) = VersionesSepa.Leer(FicheroTransferencias.Construir(DeDos(), new OrdenanteDePagos("Cítricos", "B1", IbanA, null, version), "M", Reloj.AhoraUtc));
        suya.Should().Be(version);
        leido.Root!.Name.NamespaceName.Should().EndWith("pain.001.001.03");
    }
}
