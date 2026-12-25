using AlxorCore.Compras.Aplicacion;
using AlxorCore.Compras.Dominio;
using AlxorCore.Nucleo.Comun;
using AlxorCore.Nucleo.Tiempo;
using FluentAssertions;
using Xunit;

namespace AlxorCore.Compras.Tests;

/// <summary>C2: los conceptos adicionales que la empresa añade siempre a sus pedidos de compra, y lo que les debe a otros por ellos cada recepción.</summary>
public sealed class ConceptoPorDefectoTests
{
    private static readonly IReloj Reloj = new RelojFijo();
    private static readonly Guid Vega = Guid.NewGuid();

    private static DatosCargo Datos(DestinoCargo destino = DestinoCargo.Aparte, decimal valor = 40m, CalculoCargo calculo = CalculoCargo.Importe, DetalleCargo? detalle = null) =>
        new("Portes", valor, string.Empty, calculo, Destino: destino) { Detalle = detalle ?? new DetalleCargo() };

    private static ConceptoPorDefecto Nuevo(AlcanceConceptoCompra alcance) => ConceptoPorDefecto.Crear(Guid.NewGuid(), Datos(), null, 10, alcance, null, Reloj).Valor;

    [Fact]
    public void Se_anade_a_los_de_su_ambito()
    {
        var suyo = Guid.NewGuid();
        var (todos, tipo, uno, aMano) = (Nuevo(new(AmbitoConceptoCompra.Global, "x", suyo)), Nuevo(new(AmbitoConceptoCompra.TipoProveedor, " Importador ")), Nuevo(new(AmbitoConceptoCompra.Proveedor, "x", suyo)), Nuevo(new(AmbitoConceptoCompra.AMano)));

        todos.Should().Match<ConceptoPorDefecto>(c => c.TipoProveedorDestino == null && c.ProveedorDestinoId == null, "lo que no es de su ámbito no se guarda");
        (todos.AplicaA(null, null), todos.AplicaA(suyo, "Importador")).Should().Be((true, true));
        (tipo.AplicaA(suyo, "IMPORTADOR"), tipo.AplicaA(suyo, "Otro"), tipo.AplicaA(null, null)).Should().Be((true, false, false));
        (uno.AplicaA(suyo, null), uno.AplicaA(Guid.NewGuid(), null), uno.AplicaA(null, null)).Should().Be((true, false, false));
        aMano.AplicaA(suyo, "Importador").Should().BeFalse();
    }

    [Theory]
    [InlineData(AmbitoConceptoCompra.TipoProveedor, "cargo.tipo_proveedor_obligatorio")]
    [InlineData(AmbitoConceptoCompra.Proveedor, "cargo.proveedor_obligatorio")]
    [InlineData((AmbitoConceptoCompra)9, "cargo.ambito_invalido")]
    public void Dice_a_quien_se_aplica(AmbitoConceptoCompra ambito, string codigo) =>
        ConceptoPorDefecto.Crear(Guid.NewGuid(), Datos(), null, 10, new(ambito, "  ", Guid.Empty), null, Reloj).Error.Codigo.Should().Be(codigo);

    [Fact]
    public void El_iva_es_solo_de_los_que_van_aparte_y_sin_el_es_el_del_proveedor()
    {
        var c = ConceptoPorDefecto.Crear(Guid.NewGuid(), Datos(), " IVA21 ", 10, new(AmbitoConceptoCompra.Global), new Dictionary<string, string?> { ["en"] = "Shipping" }, Reloj).Valor;
        (c.CodigoIva, c.Activo, c.ConceptoEnIdiomas["en"]).Should().Be(("IVA21", true, "Shipping"));

        c.Cambiar(Datos(DestinoCargo.SoloCoste, detalle: new DetalleCargo(Acreedor: new AcreedorCargo(Vega, "Transportes Vega"))), "IVA21", 20, new(AmbitoConceptoCompra.Global), null, Reloj).EsCorrecto.Should().BeTrue();
        (c.CodigoIva, c.AcreedorId, c.AcreedorNombre, c.Orden).Should().Be((null, Vega, "Transportes Vega", 20));
        c.ConceptoEnIdiomas.Should().ContainKey("en", "sin decir nada, sus traducciones se quedan");

        c.Cambiar(Datos(DestinoCargo.Suplido), null, 20, new(AmbitoConceptoCompra.Global), null, Reloj).Error.Codigo.Should().Be("cargo.suplido_compra");
        c.Destino.Should().Be(DestinoCargo.SoloCoste, "lo que no vale no cambia nada");
    }

    private static DatosLineaCompra Linea(decimal cantidad, MedidasDeLinea? medidas = null) => new(Guid.NewGuid(), "Tomate", cantidad, 20m) { NuevoId = Guid.NewGuid(), CodigoIva = "IVA21", Medidas = medidas ?? new(10m, 1m, 40m) };

    [Fact]
    public void Los_automaticos_que_no_suman_nada_no_se_quedan_en_el_pedido()
    {
        DatosConceptoCompra Uno(string nombre, CalculoCargo calculo, bool porDefecto = true, DestinoCargo destino = DestinoCargo.Aparte, Guid? id = null) => new(id, new DatosCargo(nombre, 2m, "IVA21", calculo, Destino: destino, PorDefecto: porDefecto));
        List<DatosLineaCompra> lineas = [Linea(10m, new MedidasDeLinea(null, 1m, null))];
        List<DatosConceptoCompra> conceptos = [Uno("Portes", CalculoCargo.Importe), Uno("Ecotasa", CalculoCargo.PorKilo), Uno("Selección", CalculoCargo.PorKilo, destino: DestinoCargo.EnElPrecio), Uno("Manipulado", CalculoCargo.PorUnidad, destino: DestinoCargo.EnElPrecio)];

        var repartidos = ConceptosDePedido.Repartir(lineas, conceptos, null);

        repartidos.EsCorrecto.Should().BeTrue();
        ConceptosDePedido.QueNoSuman(conceptos, repartidos.Valor.Lineas).Select(c => c.Datos.Concepto).Should().Equal("Ecotasa", "Selección");
    }

    [Theory]
    [InlineData(1, new[] { 33.33, 33.34, 33.33 })]
    [InlineData(0.8, new[] { 26.66, 26.68, 26.66 })]
    public void Entre_las_recepciones_se_reparte_lo_que_factura_otro_al_centimo(double tasa, double[] importes)
    {
        List<DatosLineaCompra> lineas = [Linea(3m)];
        DatosConceptoCompra[] conceptos =
        [
            new(null, new DatosCargo("Flete", 100m, "IVA21", Destino: DestinoCargo.SoloCoste) { Detalle = new DetalleCargo(Acreedor: new AcreedorCargo(Vega, "Transportes Vega")) }),
            new(null, new DatosCargo("Seguro propio", 9m, "IVA21", Destino: DestinoCargo.SoloCoste)), new(null, new DatosCargo("Portes", 40m, "IVA21")),
        ];
        var moneda = tasa == 1 ? MonedaDocumento.Euro : new MonedaDocumento("USD", (decimal)tasa);
        var p = PedidoCompra.Crear(Guid.NewGuid(), Guid.NewGuid(), "Midwest Seeds Inc", new DateOnly(2026, 8, 1), 7, null, ConceptosDePedido.Repartir(lineas, conceptos, null).Valor.Lineas, Reloj, "PC").Valor;
        p.EstablecerMoneda(moneda).EsCorrecto.Should().BeTrue();
        p.EstablecerConceptos(conceptos).EsCorrecto.Should().BeTrue();
        AlbaranCompra Recepcion(int n) => AlbaranCompra.Crear(p.EmpresaId, new ProveedorDelAlbaran(p.ProveedorId, p.ProveedorTexto), new DateOnly(2026, 8, n), n, moneda,
            [new DatosLineaAlbaran(new DatosLineaCompra(p.Lineas[0].ProductoId, "Tomate", 1m, 10m), new OrigenDeLinea(p.Id, p.Lineas[0].Id))], Reloj, "AC").Valor;

        // Da igual en qué orden lleguen.
        var suyos = ConceptosDeTerceros.De(p, [Recepcion(3), Recepcion(1), Recepcion(2)]).ToList();

        suyos.Select(x => (double)x.Importe).Should().Equal(importes);
        suyos.Select(x => x.Fecha.Day).Should().Equal(1, 2, 3);
        suyos.Should().OnlyContain(x => x.Acreedor.Nombre == "Transportes Vega" && x.Concepto == "Flete" && x.PedidoId == p.Id && x.Proveedor == "Midwest Seeds Inc");
    }
}
