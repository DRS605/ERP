using AlxorCore.Facturacion.Dominio;
using AlxorCore.Nucleo.Comun;
using AlxorCore.Nucleo.Tiempo;
using FluentAssertions;
using Xunit;

namespace AlxorCore.Facturacion.Tests;

public class RectificativaTests
{
    private static readonly IReloj Reloj = new RelojFijo();
    private static readonly DateOnly Fecha = new(2026, 1, 15);
    private static readonly ClienteFacturado Cliente =
        new(Guid.NewGuid(), "Cliente SL", "B12345674", "Calle 1", "28001", "Madrid", "Madrid", "ES");

    private static IReadOnlyList<NuevaLinea> Lineas(decimal precio = 100m) =>
        [new NuevaLinea("Servicio corregido", 1m, precio, "IVA21", 21m)];

    private static readonly DateOnly DeAlta = new(2026, 5, 4);

    private static Factura Original() =>
        Factura.Emitir(Guid.NewGuid(), new NumeroFactura("FA", 2026, 1), Fecha, Fecha.AddDays(-3), Cliente, Lineas(), 0m, Reloj).Valor;

    private static AlxorCore.Nucleo.Resultados.Resultado<Factura> Rectificar(Factura original, DatosRectificacion datos, decimal precio = 80m, DateOnly? fecha = null) =>
        Factura.EmitirRectificativa(Guid.NewGuid(), new NumeroFactura("R", 2026, 1), fecha ?? DeAlta, Cliente, Lineas(precio), 0m, original, datos, Reloj);

    [Fact]
    public void Dice_a_que_factura_corrige_por_que_y_lo_que_sumaba()
    {
        var original = Original();
        var r = Rectificar(original, new DatosRectificacion(" Una caja rota ", CausaRectificacion.DevolucionMercancia)).Valor;

        r.TipoFactura.Should().Be(TipoFactura.Rectificativa);
        r.CodigoTipo.Should().Be("R1");
        r.RectificaFacturaId.Should().Be(original.Id);
        r.SustituyeA.Should().Be(original.Id);
        r.MotivoRectificacion.Should().Be("Una caja rota");
        r.Total.Should().Be(96.80m);
        r.Rectificadas.Should().ContainSingle().Which.Should().Be(new FacturaRectificada(original.Id, original.NumeroCompleto, Fecha, Fecha.AddDays(-3), "Cliente SL", "B12345674",
            new ImportesFactura(100m, 21m, 0m, 0m, 121m)));

        // La operación es la misma; el impuesto que cambia, de ahora.
        r.FechaOperacion.Should().Be(Fecha.AddDays(-3));
        r.FechaDevengo.Should().Be(DeAlta);
    }

    [Theory]
    [InlineData("")]
    [InlineData(null)]
    public void Sin_causa_hay_que_explicar_el_motivo_y_con_ella_no(string? motivo)
    {
        Rectificar(Original(), new DatosRectificacion(motivo)).Error.Codigo.Should().Be("rectificativa.sin_motivo");
        Rectificar(Original(), new DatosRectificacion(motivo, CausaRectificacion.DescuentoPosterior)).Valor.MotivoRectificacion.Should().BeNull();
    }

    [Theory]
    [InlineData(CausaRectificacion.DevolucionMercancia, "R1")]
    [InlineData(CausaRectificacion.DevolucionEnvases, "R1")]
    [InlineData(CausaRectificacion.DescuentoPosterior, "R1")]
    [InlineData(CausaRectificacion.CambioDePrecio, "R1")]
    [InlineData(CausaRectificacion.OperacionSinEfecto, "R1")]
    [InlineData(CausaRectificacion.ErrorIva, "R1")]
    [InlineData(CausaRectificacion.ErrorDatosCliente, "R4")]
    [InlineData(CausaRectificacion.ErrorImporte, "R4")]
    [InlineData(CausaRectificacion.Otra, "R4")]
    public void La_clave_de_Hacienda_sale_de_la_causa_y_se_puede_cambiar(CausaRectificacion causa, string clave)
    {
        Rectificar(Original(), new DatosRectificacion("Motivo", causa)).Valor.CodigoTipo.Should().Be(clave);

        var otra = clave == "R1" ? TipoRectificativa.R4 : TipoRectificativa.R1;
        Rectificar(Original(), new DatosRectificacion("Motivo", causa, otra)).Valor.CodigoTipo.Should().Be(otra.ToString());
    }

    [Fact]
    public void La_de_un_ticket_es_siempre_R5_y_la_que_la_corrige_tambien()
    {
        var ticket = Factura.EmitirSimplificada(Guid.NewGuid(), new NumeroFactura("T", 2026, 1), Fecha, ClienteFacturado.Contado, Lineas(), Reloj).Valor;
        var primera = Rectificar(ticket, new DatosRectificacion("Motivo", CausaRectificacion.DevolucionMercancia)).Valor;

        primera.CodigoTipo.Should().Be("R5");
        Rectificar(primera, new DatosRectificacion("Motivo", CausaRectificacion.ErrorImporte)).Valor.CodigoTipo.Should().Be("R5");
        Rectificar(ticket, new DatosRectificacion("Motivo", CausaRectificacion.ErrorImporte, TipoRectificativa.R1)).Error.Codigo.Should().Be("rectificativa.tipo_no_valido");
        Rectificar(Original(), new DatosRectificacion("Motivo", CausaRectificacion.ErrorImporte, TipoRectificativa.R5)).Error.Codigo.Should().Be("rectificativa.tipo_no_valido");
    }

    [Theory]
    [InlineData(TipoRectificativa.R2)]
    [InlineData(TipoRectificativa.R3)]
    public void Las_claves_de_lo_que_no_se_cobra_no_son_para_corregir_una_venta(TipoRectificativa tipo) =>
        Rectificar(Original(), new DatosRectificacion("Motivo", CausaRectificacion.ErrorImporte, tipo)).Error.Codigo.Should().Be("rectificativa.tipo_no_valido");

    [Theory]
    [InlineData(CausaRectificacion.ErrorImporte, 150, true)]    // faltó IVA por un error de hecho: se debía desde entonces
    [InlineData(CausaRectificacion.ErrorImporte, 80, false)]    // sobró: se recupera ahora
    [InlineData(CausaRectificacion.CambioDePrecio, 150, false)] // el precio cambió después
    [InlineData(CausaRectificacion.ErrorIva, 150, false)]       // error de derecho
    public void El_IVA_que_falto_por_un_error_va_en_el_periodo_de_la_original(CausaRectificacion causa, int precio, bool enElDeLaOriginal) =>
        Rectificar(Original(), new DatosRectificacion("Motivo", causa), precio).Valor.FechaDevengo.Should().Be(enElDeLaOriginal ? Fecha.AddDays(-3) : DeAlta);

    [Fact]
    public void No_puede_ser_de_antes_que_la_factura_que_corrige() =>
        Rectificar(Original(), new DatosRectificacion("Motivo"), fecha: Fecha.AddDays(-1)).Error.Codigo.Should().Be("rectificativa.fecha_anterior");

    [Fact]
    public void La_huella_lleva_la_clave_con_la_que_se_declara()
    {
        var r = Rectificar(Original(), new DatosRectificacion("Motivo", CausaRectificacion.ErrorImporte)).Valor;
        var hora = new DateTimeOffset(2026, 5, 4, 10, 0, 0, TimeSpan.FromHours(2));
        r.RegistrarVerifactu("B12345674", "ABC", hora);

        r.Huella.Should().Be(Verifactu.CalcularHuella("B12345674", r.NumeroCompleto, DeAlta, "R4", r.CuotaIva, r.Total, "ABC", hora));
    }

    [Fact]
    public void En_otra_moneda_guarda_lo_que_sumaba_en_las_dos()
    {
        var original = Factura.Emitir(Guid.NewGuid(), new NumeroFactura("FA", 2026, 1), Fecha, Fecha, Cliente, Lineas(110m), 0m, Reloj, moneda: new MonedaDocumento("USD", AlxorCore.Nucleo.Comun.TasaDeCambio.DePorEuro(1.1m), true)).Valor;
        var r = Rectificar(original, new DatosRectificacion("Motivo"), 55m).Valor;

        var suya = r.Rectificadas.Should().ContainSingle().Subject;
        suya.Importes.Should().Be(new ImportesFactura(100m, 21m, 0m, 0m, 121m));
        suya.EnDivisa.Should().Be(new ImportesFactura(110m, 23.10m, 0m, 0m, 133.10m));
        r.ImportesDivisa!.Total.Should().Be(66.55m);
    }

    [Fact]
    public void MarcarRectificada_solo_una_vez()
    {
        var original = Original();
        original.MarcarRectificada().EsCorrecto.Should().BeTrue();
        original.Estado.Should().Be(EstadoFactura.Rectificada);
        // Ya rectificada: no se puede volver a rectificar.
        original.MarcarRectificada().EsFallo.Should().BeTrue();
    }
}
