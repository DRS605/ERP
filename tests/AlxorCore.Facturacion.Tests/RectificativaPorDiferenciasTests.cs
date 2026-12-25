using AlxorCore.Facturacion.Dominio;
using AlxorCore.Nucleo.Comun;
using AlxorCore.Nucleo.Resultados;
using AlxorCore.Nucleo.Tiempo;
using FluentAssertions;
using Xunit;

namespace AlxorCore.Facturacion.Tests;

/// <summary>Una rectificativa que solo lleva lo que cambia: cómo está hoy cada factura, qué se escribe para dejarla bien y qué le toca a cada una.</summary>
public class RectificativaPorDiferenciasTests
{
    private static readonly IReloj Reloj = new RelojFijo();
    private static readonly DateOnly Enero = new(2026, 1, 15);
    private static readonly DateOnly Mayo = new(2026, 5, 4);
    private static readonly ClienteFacturado Cliente = new(Guid.NewGuid(), "Cliente SL", "B12345674", "Calle 1", "28001", "Madrid", "Madrid", "ES");
    private static int _numero;

    private static NuevaLinea Linea(string descripcion, decimal cantidad, decimal precio, decimal iva = 21m, decimal descuento = 0m) =>
        new(descripcion, cantidad, precio, $"IVA{iva:0}", iva, descuento);

    private static Factura Original(DateOnly fecha, params NuevaLinea[] lineas) =>
        Factura.Emitir(Guid.NewGuid(), new NumeroFactura("FA", 2026, Interlocked.Increment(ref _numero)), fecha, fecha, Cliente, lineas, 0m, Reloj).Valor;

    private static Resultado<Factura> Corregir(IReadOnlyList<FacturaVigente> facturas, IReadOnlyList<NuevaLinea> lineas, CausaRectificacion causa = CausaRectificacion.DevolucionMercancia, DateOnly? fecha = null) =>
        Factura.EmitirPorDiferencias(Guid.NewGuid(), new NumeroFactura("R", 2026, Interlocked.Increment(ref _numero)), fecha ?? Mayo, Cliente, lineas, facturas, new DatosRectificacion(null, causa), Reloj);

    private static NuevaLinea Descuento(decimal importe, decimal iva = 21m, Guid? factura = null) =>
        Linea("Descuento", 1m, -importe, iva) with { PermiteImporteNegativo = true, Rectifica = new LineaRectificada(factura, null) };

    private static FacturaVigente Hoy(Factura factura, params Factura[] correcciones) => new(factura, correcciones);

    [Fact]
    public void Lo_que_se_quita_va_en_negativo_y_la_factura_sigue_valiendo()
    {
        var original = Original(Enero, Linea("Aceite", 10m, 20m), Linea("Portes", 1m, 15m));
        var hoy = Hoy(original);
        var r = Corregir([hoy], hoy.Diferencia(hoy.Lineas[0], 7m)).Valor;

        r.Lineas.Should().ContainSingle();
        (r.Lineas[0].Cantidad, r.Lineas[0].PrecioUnitario, r.Lineas[0].RectificaFacturaId, r.Lineas[0].RectificaLineaId).Should().Be((-3m, 20m, original.Id, original.Lineas[0].Id));
        (r.BaseImponible, r.CuotaIva, r.Total).Should().Be((-60m, -12.6m, -72.6m));
        (r.MetodoRectificacion, r.CodigoTipo, r.SustituyeA, r.RectificaFacturaId).Should().Be((MetodoRectificacion.Diferencias, "R1", null, original.Id));
        r.Rectificadas.Should().ContainSingle().Which.Cambia.Should().Be(new ImportesFactura(-60m, -12.6m, 0m, 0m, -72.6m));
        original.Estado.Should().Be(EstadoFactura.Emitida);

        // La operación es la de la original y el impuesto que baja, de ahora.
        (r.FechaOperacion, r.FechaDevengo).Should().Be((Enero, Mayo));
        Hoy(original, r).Importes.Total.Should().Be(original.Total - 72.6m);
    }

    [Fact]
    public void Otro_precio_quita_la_linea_y_pone_la_buena_y_se_puede_volver_a_corregir()
    {
        var original = Original(Enero, Linea("Aceite", 10m, 20m));
        var hoy = Hoy(original);
        var primera = Corregir([hoy], hoy.Diferencia(hoy.Lineas[0], 10m, Linea("Aceite", 1m, 18m)), CausaRectificacion.CambioDePrecio).Valor;
        primera.Lineas.Select(l => (l.Cantidad, l.PrecioUnitario)).Should().Equal((-10m, 20m), (10m, 18m));
        primera.BaseImponible.Should().Be(-20m);

        // Ya vale 18 €: lo que se devuelva después, a 18.
        hoy = Hoy(original, primera);
        hoy.Lineas.Should().ContainSingle();
        (hoy.Lineas[0].Id, hoy.Lineas[0].Cantidad, hoy.Lineas[0].Linea.PrecioDocumento, hoy.Lineas[0].Base).Should().Be((original.Lineas[0].Id, 10m, 18m, 180m));
        var segunda = Corregir([hoy], hoy.Diferencia(hoy.Lineas[0], 8m)).Valor;
        segunda.BaseImponible.Should().Be(-36m);

        // Quitada del todo, sigue en la lista por si hay que volver a ponerla.
        hoy = Hoy(original, primera, segunda);
        var tercera = Corregir([hoy], hoy.Diferencia(hoy.Lineas[0], 0m)).Valor;
        hoy = Hoy(original, segunda, tercera, primera);
        (hoy.Lineas.Single().Cantidad, hoy.Importes.Total, hoy.Importes.Base).Should().Be((0m, 0m, 0m));
        hoy.Diferencia(hoy.Lineas[0], 0m).Should().BeEmpty();
        hoy.Diferencia(hoy.Lineas[0], 3m).Should().ContainSingle(l => l.Cantidad == 3m && l.PrecioUnitario == 18m);
    }

    [Fact]
    public void Lo_que_anadio_una_rectificativa_tambien_se_corrige_y_solo_cuentan_las_que_valen()
    {
        var original = Original(Enero, Linea("Aceite", 10m, 20m));
        var anadida = Corregir([Hoy(original)], [Linea("Tapones", 5m, 2m) with { Rectifica = new LineaRectificada(original.Id, null) }], CausaRectificacion.ErrorImporte).Valor;
        var hoy = Hoy(original, anadida);
        hoy.Lineas.Select(l => (l.Linea.Descripcion, l.Cantidad)).Should().Equal(("Aceite", 10m), ("Tapones", 5m));

        var quita = Corregir([hoy], hoy.Diferencia(hoy.Lineas[1], 1m)).Valor;
        quita.Lineas[0].RectificaLineaId.Should().Be(anadida.Lineas[0].Id);
        Hoy(original, anadida, quita).Lineas[1].Cantidad.Should().Be(1m);

        // La de otra factura no le quita nada a esta.
        Hoy(Original(Enero, Linea("Vino", 1m, 5m)), anadida, quita).Correcciones.Should().BeEmpty();
    }

    [Fact]
    public void Un_descuento_de_todas_se_reparte_por_lo_que_queda_en_cada_una_con_ese_IVA()
    {
        var una = Original(Enero, Linea("Aceite", 10m, 10m), Linea("Libro", 1m, 50m, 4m));
        var otra = Original(Mayo.AddDays(-10), Linea("Aceite", 20m, 10m));
        var primero = Hoy(una);

        // De la primera se devuelve la mitad: quedan 50 € al 21 % en ella y 200 en la otra, así que le toca la quinta parte. Los céntimos, a la última.
        var r = Corregir([primero, Hoy(otra)], [.. primero.Diferencia(primero.Lineas[0], 5m), Descuento(10.01m)], CausaRectificacion.DescuentoPosterior).Valor;
        r.Rectificadas.Select(x => x.Cambia!.Base).Should().Equal(-52m, -8.01m);
        r.Rectificadas.Sum(x => x.Cambia!.Total).Should().Be(r.Total);
        r.RectificaFacturaId.Should().BeNull();
        r.FechaOperacion.Should().Be(otra.FechaOperacion);

        // El del 4 % es entero de la única que lo lleva.
        Corregir([primero, Hoy(otra)], [Descuento(5m, 4m)], CausaRectificacion.DescuentoPosterior).Valor.Rectificadas.Select(x => x.Cambia!.Base).Should().Equal(-5m, 0m);
    }

    [Fact]
    public void No_se_quita_mas_de_lo_que_queda_ni_en_total_ni_con_un_IVA()
    {
        var una = Original(Enero, Linea("Aceite", 10m, 10m), Linea("Libro", 1m, 50m, 4m));
        var otra = Original(Enero, Linea("Aceite", 20m, 10m));
        Error Rechazo(IReadOnlyList<FacturaVigente> facturas, params NuevaLinea[] lineas) => Corregir(facturas, lineas, CausaRectificacion.DescuentoPosterior).Error;

        Rechazo([Hoy(una)], Descuento(51m, 4m, una.Id)).Codigo.Should().Be("rectificativa.quita_de_mas");
        Rechazo([Hoy(una), Hoy(otra)], Descuento(51m, 4m)).Mensaje.Should().Contain("con un IVA del 4 %").And.Contain("50,00");
        Rechazo([Hoy(una), Hoy(otra)], Descuento(301m)).Mensaje.Should().Contain("300,00");
        Corregir([Hoy(una), Hoy(otra)], [Descuento(300m)], CausaRectificacion.DescuentoPosterior).EsCorrecto.Should().BeTrue();

        // Lo que le quitó un descuento común también cuenta: ya solo le quedan 40 €.
        var comun = Corregir([Hoy(una), Hoy(otra)], [Descuento(300m), Descuento(10m, 4m)], CausaRectificacion.DescuentoPosterior).Valor;
        Rechazo([Hoy(una, comun)], Descuento(45m, 4m, una.Id)).Mensaje.Should().Contain(una.NumeroCompleto).And.Contain("40,00");
        Corregir([Hoy(una, comun)], [Descuento(40m, 4m, una.Id)], CausaRectificacion.DescuentoPosterior).EsCorrecto.Should().BeTrue();
    }

    [Fact]
    public void Un_error_que_sube_la_cuota_va_en_el_periodo_de_la_original_y_si_son_de_varios_cada_una_aparte()
    {
        var una = Original(Enero, Linea("Aceite", 10m, 10m));
        var otra = Original(Mayo.AddDays(-3), Linea("Aceite", 10m, 10m));
        NuevaLinea Falta(Factura f) => Linea("Aceite", 1m, 10m) with { Rectifica = new LineaRectificada(f.Id, null) };

        Corregir([Hoy(una)], [Falta(una)], CausaRectificacion.ErrorImporte).Valor.FechaDevengo.Should().Be(Enero);
        Corregir([Hoy(una)], [Falta(una)], CausaRectificacion.CambioDePrecio).Valor.FechaDevengo.Should().Be(Mayo);
        Corregir([Hoy(una), Hoy(otra)], [Falta(una), Falta(otra)], CausaRectificacion.ErrorImporte).Error.Codigo.Should().Be("rectificativa.varios_periodos");
        Corregir([Hoy(una), Hoy(otra)], [Falta(una), Falta(otra)], CausaRectificacion.CambioDePrecio).EsCorrecto.Should().BeTrue();
    }

    [Fact]
    public void Lo_que_no_se_puede_corregir_asi_dice_por_que()
    {
        var original = Original(Enero, Linea("Aceite", 10m, 10m));
        var hoy = Hoy(original);
        var quita = hoy.Diferencia(hoy.Lineas[0], 9m);
        var primera = Corregir([hoy], quita).Valor;

        Corregir([Hoy(primera)], quita).Error.Codigo.Should().Be("rectificativa.es_diferencia");
        Corregir([hoy], []).Error.Codigo.Should().Be("rectificativa.sin_cambios");
        Corregir([], quita).Error.Codigo.Should().Be("rectificativa.sin_facturas");
        Corregir([hoy], quita, CausaRectificacion.ErrorDatosCliente).Error.Codigo.Should().Be("rectificativa.datos_cliente");
        Corregir([hoy], quita, fecha: Enero.AddDays(-1)).Error.Codigo.Should().Be("rectificativa.fecha_anterior");

        var deOtro = Factura.Emitir(Guid.NewGuid(), new NumeroFactura("FA", 2026, 999), Enero, Enero, Cliente with { ClienteId = Guid.NewGuid() }, [Linea("Aceite", 1m, 1m)], 0m, Reloj).Valor;
        Corregir([hoy, Hoy(deOtro)], quita).Error.Codigo.Should().Be("rectificativa.varios_clientes");
        var conRetencion = Factura.Emitir(Guid.NewGuid(), new NumeroFactura("FA", 2026, 998), Enero, Enero, Cliente, [Linea("Aceite", 1m, 1m)], 15m, Reloj).Valor;
        Corregir([hoy, Hoy(conRetencion)], quita).Error.Codigo.Should().Be("rectificativa.varias_retenciones");
    }

    [Fact]
    public void En_otra_moneda_cada_factura_cambia_en_la_suya_y_en_euros()
    {
        var moneda = new MonedaDocumento("USD", AlxorCore.Nucleo.Comun.TasaDeCambio.DePorEuro(1.25m));
        var original = Factura.Emitir(Guid.NewGuid(), new NumeroFactura("FA", 2026, 500), Enero, Enero, Cliente, [Linea("Aceite", 10m, 10m, 0m)], 0m, Reloj, moneda: moneda).Valor;
        var hoy = Hoy(original);
        var r = Corregir([hoy], hoy.Diferencia(hoy.Lineas[0], 5m)).Valor;

        (r.Divisa, r.TotalDivisa, r.Total).Should().Be(("USD", -50m, -40m));
        (r.Rectificadas[0].Cambia!.Total, r.Rectificadas[0].CambiaEnDivisa!.Total).Should().Be((-40m, -50m));
        (Hoy(original, r).ImportesDocumento.Total, Hoy(original, r).Importes.Total).Should().Be((50m, 40m));
        Corregir([hoy], [Descuento(101m, 0m, original.Id)]).Error.Mensaje.Should().Contain("USD");
    }
}
