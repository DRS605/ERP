using AlxorCore.Facturacion.Aplicacion;
using AlxorCore.Facturacion.Dominio;
using AlxorCore.Nucleo.Comun;
using AlxorCore.Nucleo.Resultados;
using AlxorCore.Nucleo.Tiempo;
using FluentAssertions;
using Xunit;

namespace AlxorCore.Facturacion.Tests;

/// <summary>Lo que se paga en nombre del cliente y se le pide en la factura: se suma al total, pero no es de la venta.</summary>
public class SuplidosTests
{
    private static readonly IReloj Reloj = new RelojFijo();
    private static readonly DateOnly Hoy = new(2026, 1, 15);
    private static readonly ClienteFacturado Cliente = new(Guid.NewGuid(), "Cliente SL", "B12345674", "Calle 1", "28001", "Madrid", "Madrid", "ES");
    private static readonly AcreedorCargo Gestoria = new(Guid.NewGuid(), "Gestoría Mar");
    private static int _numero;

    private static NumeroFactura Numero(string serie = "FA") => new(serie, 2026, Interlocked.Increment(ref _numero));

    private static NuevaLinea Linea(decimal precio = 100m, decimal cantidad = 1m) => new("Trámite", cantidad, precio, "IVA21", 21m);

    private static NuevoSuplido Tasas(decimal importe = 35.5m) => new(" Tasas de aduana ", importe, new DetalleCargo("5550001", Gestoria) { Justificante = "DUA 26ES0021" });

    private static Resultado<Factura> Emitir(decimal irpf, MonedaDocumento? moneda, params NuevoSuplido[] suplidos) =>
        Factura.Emitir(Guid.NewGuid(), Numero(), Hoy, Hoy, Cliente, [Linea()], irpf, Reloj, moneda: moneda, suplidos: suplidos);

    [Fact]
    public void Se_suma_al_total_sin_entrar_en_la_base_ni_en_el_iva_ni_en_la_retencion()
    {
        var f = Emitir(15m, null, Tasas(), new NuevoSuplido("Timbre", 2m)).Valor;

        (f.BaseImponible, f.CuotaIva, f.RetencionIrpf, f.TotalSuplidos, f.Total).Should().Be((100m, 21m, 15m, 37.5m, 143.5m));
        f.Lineas.Should().ContainSingle("un suplido no es una línea de la venta");
        f.Suplidos.Select(s => (s.Concepto, s.Justificante, s.Importe, s.CuentaContable, s.AcreedorNombre)).Should().Equal(
            ("Tasas de aduana", "DUA 26ES0021", 35.5m, "5550001", "Gestoría Mar"), ("Timbre", null, 2m, null, null));

        // En el registro de facturación no va: ni en la cuota ni en el importe total.
        f.RegistrarVerifactu("B98765431", null, Reloj.AhoraUtc);
        (f.CuotaRegistrada, f.ImporteRegistrado).Should().Be((21m, 121m));
    }

    [Fact]
    public void En_otra_moneda_cada_importe_se_pasa_a_euros()
    {
        var f = Emitir(0m, new MonedaDocumento("USD", 0.8m), Tasas(50m)).Valor;

        (f.SuplidosDivisa, f.TotalDivisa).Should().Be((50m, 171m));
        (f.TotalSuplidos, f.Total).Should().Be((40m, 136.8m));
        (f.Suplidos[0].ImporteDocumento, f.Suplidos[0].Importe).Should().Be((50m, 40m));
    }

    [Fact]
    public void Es_lo_que_se_pago_ni_un_porcentaje_ni_un_abono()
    {
        static Resultado<DatosCargo> Crear(CalculoCargo calculo = CalculoCargo.Importe, bool abono = false) => DatosCargo.Crear("Tasas", 35.5m, null, calculo, abono, DestinoCargo.Suplido);

        Crear().Valor.Should().BeEquivalentTo(new { CodigoIva = "NOSUJETO", EsSuplido = true, VaAparte = true });
        Crear(CalculoCargo.Porcentaje).Error.Codigo.Should().Be("cargo.suplido_importe");
        Crear(abono: true).Error.Codigo.Should().Be("cargo.suplido_abono");
        Crear().Valor.Con(new DetalleCargo(SinComision: true) { Justificante = " " }).Valor.Detalle.Should().Be(DetalleCargo.Ninguno, "la comisión nunca mira un suplido");
        Crear().Valor.Con(new DetalleCargo { Justificante = new string('9', 61) }).Error.Codigo.Should().Be("cargo.justificante_largo");
        Emitir(0m, null, Tasas(0m)).Error.Codigo.Should().Be("cargo.valor_invalido");
        Emitir(0m, null, new NuevoSuplido(" ", 3m)).Error.Codigo.Should().Be("cargo.concepto_obligatorio");
    }

    [Fact]
    public void Un_tanto_por_ciento_no_se_calcula_sobre_el()
    {
        var suplido = DatosCargo.Crear("Tasas", 40m, null, CalculoCargo.Importe, false, DestinoCargo.Suplido).Valor;
        var seguro = DatosCargo.Crear("Seguro", 10m, "IVA21", CalculoCargo.Porcentaje, false, @base: BaseCargo.Acumulado).Valor;

        CalculoCargos.Aparte([suplido, seguro], [new LineaParaCargos("Tomate", 10m, 10m, 0m, null)]).Select(c => (c.Cargo.Concepto, c.Importe, c.EsSuplido)).Should().Equal(("Tasas", 40m, true), ("Seguro", 10m, false));
    }

    [Fact]
    public void Al_rectificar_solo_lo_que_cambia_baja_lo_que_se_diga()
    {
        var original = Emitir(0m, null, Tasas(40m), new NuevoSuplido("Timbre", 2m)).Valor;
        var hoy = new FacturaVigente(original, []);
        Resultado<Factura> Corregir(FacturaVigente f, IReadOnlyList<NuevaLinea> lineas, decimal queda) => Factura.EmitirPorDiferencias(original.EmpresaId, Numero("R"), new DateOnly(2026, 2, 2), Cliente, lineas, [f],
            new DatosRectificacion(null, CausaRectificacion.OperacionSinEfecto), Reloj, [f.Suplidos[0].Suplido.Copia(queda - f.Suplidos[0].Importe, new LineaRectificada(original.Id, f.Suplidos[0].Suplido.Id))]);

        Corregir(hoy, [], 0m).Error.Codigo.Should().Be("rectificativa.solo_suplidos");
        var r = Corregir(hoy, hoy.Diferencia(hoy.Lineas[0], 0m), 10m).Valor;
        (r.BaseImponible, r.CuotaIva, r.TotalSuplidos, r.Total).Should().Be((-100m, -21m, -30m, -151m));
        r.Rectificadas.Single().Cambia.Should().Be(new ImportesFactura(-100m, -21m, 0m, 0m, -151m) { Suplidos = -30m });

        // Queda el timbre y lo que se ha dejado de las tasas; más no se puede quitar.
        hoy = new FacturaVigente(original, [r]);
        hoy.Suplidos.Select(s => s.Importe).Should().Equal(10m, 2m);
        (hoy.Importes.Total, hoy.Importes.Suplidos).Should().Be((12m, 12m));
        Corregir(hoy, hoy.Diferencia(hoy.Lineas[0], 1m), -5m).EsFallo.Should().BeTrue();
    }

    [Fact]
    public void Rehecha_entera_lleva_los_que_se_digan()
    {
        var original = Emitir(0m, null, Tasas(40m)).Valor;
        var r = Factura.EmitirRectificativa(original.EmpresaId, Numero("R"), new DateOnly(2026, 2, 2), Cliente, [Linea(120m)], 0m, original, new DatosRectificacion(null, CausaRectificacion.ErrorImporte), Reloj,
            [original.Suplidos[0].Copia(35m), new NuevoSuplido("Timbre", 2m)]).Valor;

        (r.BaseImponible, r.CuotaIva, r.TotalSuplidos, r.Total).Should().Be((120m, 25.2m, 37m, 182.2m));
        r.Suplidos[0].Detalle.Should().Be(original.Suplidos[0].Detalle);
        r.Importes.Menos(original.Importes).Should().Be(new ImportesFactura(20m, 4.2m, 0m, 0m, 21.2m) { Suplidos = -3m });
    }

    [Fact]
    public void Al_contabilizar_va_a_su_cuenta_y_no_a_los_ingresos()
    {
        var f = Emitir(0m, null, Tasas(), new NuevoSuplido("Timbre", 2m)).Valor;
        var doc = DocumentoContableVenta.DeFactura(f, "FacturaVenta", null, null);

        (doc.BaseImponible, doc.Total).Should().Be((100m, 158.5m));
        doc.Suplidos.Select(s => (s.Cuenta, s.Concepto, s.Importe)).Should().Equal(("5550001", "Tasas de aduana", 35.5m), (null, "Timbre", 2m));
    }
}
