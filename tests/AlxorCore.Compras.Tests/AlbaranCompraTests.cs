using AlxorCore.Compras.Dominio;
using AlxorCore.Nucleo.Comun;
using AlxorCore.Nucleo.Tiempo;
using FluentAssertions;
using Xunit;

namespace AlxorCore.Compras.Tests;

/// <summary>El albarán de compra: su cabecera, sus líneas valoradas y lo que se puede hacer con él según lo que se haya facturado.</summary>
public sealed class AlbaranCompraTests
{
    private static readonly IReloj Reloj = new RelojFijo();
    private static readonly Guid Empresa = Guid.NewGuid();
    private static readonly Guid Film = Guid.NewGuid();
    private static readonly DateOnly Dia = new(2026, 8, 3);

    private static DatosLineaAlbaran Linea(string descripcion, decimal cantidad, decimal precio, decimal descuento = 0m, Guid? producto = null, Guid? id = null) =>
        new(new DatosLineaCompra(producto ?? Film, descripcion, cantidad, precio, Descuento: descuento) { LineaId = id });

    private static AlbaranCompra Nuevo(params DatosLineaAlbaran[] lineas) =>
        AlbaranCompra.Crear(Empresa, new ProveedorDelAlbaran(Guid.NewGuid(), " Plásticos del Sur "), Dia, 7, MonedaDocumento.Euro, lineas.Length == 0 ? [Linea("Film", 10m, 3m)] : lineas, Reloj, "AC").Valor;

    private static LineaDeAlbaranAFacturar De(AlbaranCompra a, int linea, decimal cantidad) => new(a.Lineas[linea], cantidad);

    [Fact]
    public void Nace_valorado_pendiente_de_facturar_y_con_su_numero()
    {
        var a = Nuevo(Linea("Film", 10m, 3m, descuento: 10m), Linea("Cinta", 4m, 1.25m));

        a.NumeroCompleto.Should().Be("AC2026/00007");
        a.ProveedorTexto.Should().Be("Plásticos del Sur");
        a.Estado.Should().Be(EstadoAlbaranCompra.PendienteFacturar);
        a.NetoLineas.Should().Be(32m);
        a.PedidoIds.Should().BeEmpty();
        a.ContableId.Should().Be(a.Id);
    }

    [Fact]
    public void Lo_contabilizado_al_recibir_se_salda_entero_aunque_se_facture_por_partes()
    {
        var a = Nuevo(Linea("Film", 7m, 0.333m));
        var partes = new List<decimal>();
        foreach (var cantidad in new[] { 2m, 2m, 3m })
        {
            partes.Add(a.Reconocido(a.Lineas[0], cantidad));
            a.Facturar(Guid.NewGuid(), [De(a, 0, cantidad)], []).EsCorrecto.Should().BeTrue();
        }

        partes.Should().Equal(0.67m, 0.66m, 1.00m);
        partes.Sum().Should().Be(a.NetoLineas);

        // En una misma factura, la línea del albarán puede venir partida en dos.
        var b = Nuevo(Linea("Film", 7m, 0.333m));
        (b.Reconocido(b.Lineas[0], 2m) + b.Reconocido(b.Lineas[0], 5m, antes: 2m)).Should().Be(b.NetoLineas);
    }

    [Fact]
    public void Sin_proveedor_o_sin_lineas_no_se_crea()
    {
        AlbaranCompra.Crear(Empresa, new ProveedorDelAlbaran(null, " "), Dia, 1, MonedaDocumento.Euro, [Linea("Film", 1m, 1m)], Reloj).Error.Codigo.Should().Be("albaran.proveedor_vacio");
        AlbaranCompra.Crear(Empresa, new ProveedorDelAlbaran(null, "Uno"), Dia, 1, MonedaDocumento.Euro, [], Reloj).Error.Codigo.Should().Be("albaran.sin_lineas");
        AlbaranCompra.Crear(Empresa, new ProveedorDelAlbaran(null, "Uno"), Dia, 1, MonedaDocumento.Euro, [Linea("Film", 0m, 1m)], Reloj).EsFallo.Should().BeTrue();
    }

    [Fact]
    public void La_cabecera_se_guarda_entera_y_no_recorta_nada_en_silencio()
    {
        var a = Nuevo();
        var (almacen, transportista, centro, pago) = (Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid());
        a.EstablecerCabecera(new CabeceraAlbaranCompra
        {
            Referencia = " AL-88 ", AlmacenId = almacen, AlmacenNombre = " Central ", Incoterm = "fob", TransportistaId = transportista, TransportistaNombre = "Vega", Portes = PortesCompra.Pagados,
            Matricula = "1234 ABC", Conductor = "Juan Ruiz", FechaSalida = Dia.AddDays(-1), FechaLlegada = Dia, Bultos = 12, PesoKg = 840.5m, CentroCosteId = centro, FormaPagoId = pago, FormaPagoNombre = "30 días",
            Observaciones = "Paletizada", NotasInternas = "Falta un palé",
        }).EsCorrecto.Should().BeTrue();

        (a.Referencia, a.AlmacenId, a.AlmacenNombre, a.Incoterm, a.TransportistaNombre, a.Portes).Should().Be(("AL-88", almacen, "Central", "FOB", "Vega", PortesCompra.Pagados));
        (a.Bultos, a.PesoKg, a.CentroCosteId, a.FormaPagoNombre, a.NotasInternas).Should().Be((12, 840.5m, centro, "30 días", "Falta un palé"));

        string Falla(CabeceraAlbaranCompra c) => a.EstablecerCabecera(c).Error.Codigo;
        Falla(new CabeceraAlbaranCompra { Observaciones = new string('x', AlbaranCompra.LongitudMaximaObservaciones + 1) }).Should().Be("albaran.texto_largo");
        Falla(new CabeceraAlbaranCompra { Incoterm = "ZZZ" }).Should().Be("albaran.incoterm");
        Falla(new CabeceraAlbaranCompra { FechaSalida = Dia, FechaLlegada = Dia.AddDays(-1) }).Should().Be("albaran.fechas_transporte");
        Falla(new CabeceraAlbaranCompra { Bultos = -1 }).Should().Be("albaran.bultos");
        a.Observaciones.Should().Be("Paletizada", "un error no cambia nada");

        a.EstablecerCabecera(new CabeceraAlbaranCompra { AlmacenId = Guid.Empty, AlmacenNombre = "ignorado", CentroCosteId = Guid.Empty }).EsCorrecto.Should().BeTrue();
        (a.AlmacenId, a.AlmacenNombre, a.CentroCosteId, a.Referencia).Should().Be(((Guid?)null, (string?)null, (Guid?)null, (string?)null));
    }

    [Fact]
    public void Una_linea_sin_precio_espera_a_valorarse()
    {
        var a = Nuevo(Linea("Film", 10m, 3m), Linea("Cinta", 4m, 0m) with { SinValorar = true });
        a.Estado.Should().Be(EstadoAlbaranCompra.PendienteValorar);
        a.Facturar(Guid.NewGuid(), [De(a, 1, 4m)]).Error.Codigo.Should().Be("albaran.sin_valorar");

        a.CambiarLineas([Linea("Film", 10m, 3m, id: a.Lineas[0].Id), Linea("Cinta", 4m, 1.5m, id: a.Lineas[1].Id)]).EsCorrecto.Should().BeTrue();
        a.Estado.Should().Be(EstadoAlbaranCompra.PendienteFacturar);
        a.NetoLineas.Should().Be(36m);
    }

    [Fact]
    public void Facturado_en_parte_solo_cambia_el_precio_de_lo_que_queda()
    {
        var a = Nuevo(Linea("Film", 10m, 3m), Linea("Cinta", 4m, 1m));
        var (film, cinta) = (a.Lineas[0].Id, a.Lineas[1].Id);
        a.Facturar(Guid.NewGuid(), [De(a, 0, 6m)]).EsCorrecto.Should().BeTrue();
        a.Estado.Should().Be(EstadoAlbaranCompra.FacturadoParcial);

        a.CambiarLineas([Linea("Film", 10m, 3m, id: film), Linea("Cinta", 4m, 1.2m, id: cinta)]).EsCorrecto.Should().BeTrue();
        a.Lineas[1].PrecioUnitario.Should().Be(1.2m);
        a.CambiarLineas([Linea("Film", 10m, 3.5m, id: film), Linea("Cinta", 4m, 1.2m, id: cinta)]).Error.Codigo.Should().Be("albaran.facturado");
        a.CambiarLineas([Linea("Film", 10m, 3m, id: film), Linea("Cinta", 5m, 1.2m, id: cinta)]).Error.Codigo.Should().Be("albaran.facturado");
        a.CambiarLineas([Linea("Film", 10m, 3m, id: film)]).Error.Codigo.Should().Be("albaran.facturado");
        a.CambiarFecha(Dia.AddDays(1)).Error.Codigo.Should().Be("albaran.fecha_facturado");
        a.EstablecerMoneda(new MonedaDocumento("USD", 0.9m)).Error.Codigo.Should().Be("albaran.divisa_facturado");
        a.PuedeAnularse().Error.Codigo.Should().Be("albaran.facturado");
    }

    [Fact]
    public void Las_lineas_se_cambian_se_quitan_y_se_anaden_mientras_no_este_facturado()
    {
        var a = Nuevo(Linea("Film", 10m, 3m), Linea("Cinta", 4m, 1m));
        var film = a.Lineas[0].Id;

        a.CambiarLineas([Linea("Precinto", 2m, 5m), Linea("Film", 8m, 3m, id: film)]).EsCorrecto.Should().BeTrue();

        a.Lineas.Select(l => (l.Descripcion, l.Cantidad)).Should().Equal(("Precinto", 2m), ("Film", 8m));
        a.Lineas[1].Id.Should().Be(film);
        a.CambiarLineas([Linea("Otra", 1m, 1m, id: Guid.NewGuid())]).Error.Codigo.Should().Be("albaran.linea_desconocida");
        a.CambiarFecha(new DateOnly(2027, 1, 2)).Error.Codigo.Should().Be("albaran.otro_anio");
        a.CambiarFecha(Dia.AddDays(2)).Valor.Should().BeTrue();
    }

    [Fact]
    public void Anular_la_factura_lo_devuelve_a_pendiente()
    {
        var a = Nuevo();
        var gasto = Guid.NewGuid();
        a.Facturar(gasto, [De(a, 0, 10m)]).EsCorrecto.Should().BeTrue();
        a.Estado.Should().Be(EstadoAlbaranCompra.Facturado);
        a.GastoIds.Should().Equal(gasto);
        a.PuedeCambiarse().Error.Codigo.Should().Be("albaran.facturado");
        a.Facturar(Guid.NewGuid(), [De(a, 0, 1m)]).Error.Codigo.Should().Be("albaran.factura_invalida");

        a.LiberarGasto(gasto).Should().ContainSingle();
        a.Estado.Should().Be(EstadoAlbaranCompra.PendienteFacturar);
        a.LiberarGasto(gasto).Should().BeEmpty();
    }

    [Fact]
    public void Cerrado_sin_factura_no_se_factura_ni_se_cambia_hasta_reabrirlo()
    {
        var a = Nuevo();
        a.CerrarSinFactura(" ", Reloj.AhoraUtc).Error.Codigo.Should().Be("albaran.sin_motivo");
        a.CerrarSinFactura("Muestras", Reloj.AhoraUtc).EsCorrecto.Should().BeTrue();
        (a.Estado, a.MotivoCierre, a.CerradoEn).Should().Be((EstadoAlbaranCompra.SinFactura, "Muestras", Reloj.AhoraUtc));

        a.Facturar(Guid.NewGuid(), [De(a, 0, 1m)]).Error.Codigo.Should().Be("albaran.cerrado");
        a.PuedeCambiarse().Error.Codigo.Should().Be("albaran.cerrado");
        a.Reabrir().EsCorrecto.Should().BeTrue();
        (a.Estado, a.MotivoCierre).Should().Be((EstadoAlbaranCompra.PendienteFacturar, (string?)null));
        a.Reabrir().Error.Codigo.Should().Be("albaran.no_cerrado");
    }

    [Fact]
    public void Si_se_anula_la_factura_de_uno_cerrado_se_reabre()
    {
        var a = Nuevo();
        var gasto = Guid.NewGuid();
        a.Facturar(gasto, [De(a, 0, 6m)]).EsCorrecto.Should().BeTrue();
        a.CerrarSinFactura("El resto era de regalo", Reloj.AhoraUtc).EsCorrecto.Should().BeTrue();

        a.LiberarGasto(gasto).Should().ContainSingle();

        a.Estado.Should().Be(EstadoAlbaranCompra.PendienteFacturar);
        a.Lineas[0].PendienteFacturar.Should().Be(10m);
    }

    [Fact]
    public void Lo_que_llego_despues_de_su_factura_nace_facturado_y_se_puede_anular()
    {
        var a = Nuevo(Linea("Film", 10m, 3m), Linea("Cinta", 4m, 1m));
        var gasto = Guid.NewGuid();
        a.AnotarAnticipado(gasto, a.Lineas[0].Id, 10m);

        a.Estado.Should().Be(EstadoAlbaranCompra.FacturadoParcial);
        a.Anticipado(a.Lineas[0]).Should().Be(10m);
        a.CambiarLineas([Linea("Film", 9m, 3m, id: a.Lineas[0].Id), Linea("Cinta", 4m, 1m, id: a.Lineas[1].Id)]).Error.Codigo.Should().Be("albaran.facturado");
        a.Anular(null, Reloj.AhoraUtc).Error.Codigo.Should().Be("albaran.sin_motivo");
        a.Anular("Entrada repetida", Reloj.AhoraUtc).EsCorrecto.Should().BeTrue();

        a.Estado.Should().Be(EstadoAlbaranCompra.Anulado);
        a.Facturaciones.Should().BeEmpty();
        a.PuedeAnularse().Error.Codigo.Should().Be("albaran.anulado");
        a.Reabrir().EsFallo.Should().BeTrue();
    }

    [Fact]
    public void Sus_conceptos_adicionales_se_facturan_y_despues_ya_no_cambian()
    {
        var a = Nuevo();
        a.EstablecerConceptos([new DatosConceptoCompra(null, new DatosCargo("Portes", 25m, "IVA21"))]).EsCorrecto.Should().BeTrue();
        a.Total.Should().Be(55m);
        var portes = a.Conceptos.Single();

        a.EstablecerConceptos([new DatosConceptoCompra(portes.Id, new DatosCargo("Portes", 30m, "IVA21"))]).EsCorrecto.Should().BeTrue();
        a.Conceptos.Single().Id.Should().Be(portes.Id);
        a.EstablecerConceptos([new DatosConceptoCompra(Guid.NewGuid(), new DatosCargo("Otro", 1m, "IVA21"))]).Error.Codigo.Should().Be("albaran.concepto_desconocido");

        a.Facturar(Guid.NewGuid(), [De(a, 0, 5m)]).EsCorrecto.Should().BeTrue();
        a.EstablecerConceptos([]).Error.Codigo.Should().Be("albaran.concepto_facturado");
    }

    [Fact]
    public void Renovar_su_contabilidad_devuelve_el_asiento_que_hay_que_deshacer()
    {
        var a = Nuevo();
        a.RenovarContable().Should().Be(a.Id);
        a.ContableId.Should().NotBe(a.Id);
    }
}
