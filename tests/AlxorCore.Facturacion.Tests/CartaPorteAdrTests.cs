using AlxorCore.Catalogo.Dominio;
using AlxorCore.Facturacion.Dominio;
using AlxorCore.Nucleo.Tiempo;
using FluentAssertions;
using Xunit;

namespace AlxorCore.Facturacion.Tests;

/// <summary>Mercancías peligrosas en la carta de porte: lo que suma el vehículo y lo que falta para circular con ellas.</summary>
public class CartaPorteAdrTests
{
    private static readonly IReloj Reloj = new RelojFijo();
    private static readonly DateOnly Dia = new(2026, 3, 2);

    private static DatosLineaCartaPorte Linea(AdrLineaCarta? adr, decimal peso = 100m, int bultos = 5, string? embalaje = "Bidón") => new("Mercancía", bultos, peso, null, embalaje, Adr: adr);

    private static AdrLineaCarta Pintura(decimal? litros, int? categoria = 2, RegimenAdr regimen = RegimenAdr.Completo) =>
        new($"UN 1263 PINTURA, 3, {(categoria == 3 ? "III" : "II")}, (D/E)", null, categoria, litros, MedidaAdr.Litros, regimen);

    private static CartaPorte Carta(IEnumerable<DatosLineaCartaPorte> lineas, ModalidadTransporte modalidad = ModalidadTransporte.Carretera, string? conductor = "Javier Lahoz", DateOnly? adrHasta = null) =>
        CartaPorte.Crear(Guid.NewGuid(), null, 1, "Map Technology SL", "B98765432", "Valencia", DatosCarta.DeUnEnvio(Dia, "Frutas del Sur SL", null, null, "Alzira", "Teruel", lineas.ToList()) with
        {
            Modalidad = modalidad, TransportistaNombre = "Transportes Bajo Aragón SL", TransportistaNif = "B44000001", Matricula = "4521KBD", ConductorNombre = conductor, ConductorAdrHasta = adrHasta, FechaCarga = Dia,
        }, Reloj).Valor;

    private static string? Error(AdrLineaCarta adr) => CartaPorte.Crear(Guid.NewGuid(), null, 1, "Map", null, null, DatosCarta.DeUnEnvio(Dia, "X", null, null, "A", "B", [Linea(null), Linea(adr)]), Reloj) is { EsFallo: true } r ? r.Error.Codigo : null;

    [Fact]
    public void Suma_por_categoria_de_transporte_lo_que_cumple_el_ADR()
    {
        var c = Carta([Linea(Pintura(160m)), Linea(Pintura(100m, 3)), Linea(new("UN 3480 BATERÍAS DE IÓN LITIO, 9, (E)", null, 2, 20m)), Linea(Pintura(500m, regimen: RegimenAdr.CantidadLimitada), 640.5m), Linea(null)]);

        c.Adr!.Categorias.Should().Equal(new CategoriaAdrCarta(2, 160m, 20m, 540m), new CategoriaAdrCarta(3, 100m, 0m, 100m));
        (c.Adr.Puntos, c.Adr.PideAdr, c.Adr.ExentoPorCantidad, c.Adr.KilosLimitada).Should().Be((640m, false, true, 640.5m));
        c.Lineas[0].AdrNumeroOnu.Should().Be("1263", "se lee del texto");
        c.DatosPendientes.Should().BeEmpty("no pasa del límite: vale cualquier conductor");
        Carta([Linea(null)]).Adr.Should().BeNull();
    }

    [Theory]
    [InlineData(2, 333.0, false)]
    [InlineData(2, 333.334, true)]
    [InlineData(3, 1000.0, false)]
    [InlineData(1, 20.1, true)]
    [InlineData(4, 90000.0, false)]
    [InlineData(0, 0.1, true)]
    public void Pide_todo_el_ADR_al_pasar_de_mil_puntos_o_con_categoria_cero(int categoria, double kilos, bool pide) =>
        Carta([Linea(new("UN 1789 ÁCIDO CLORHÍDRICO, 8, II, (E)", null, categoria, (decimal)kilos))]).Adr!.PideAdr.Should().Be(pide);

    [Fact]
    public void El_cloro_y_el_amoniaco_cuentan_veinte_por_kilo() =>
        Carta([Linea(new("UN 1005 AMONIACO ANHIDRO, 2.3 (8), (C/D)", null, 1, 50m))]).Adr!.Puntos.Should().Be(1000m);

    [Fact]
    public void Con_todo_el_ADR_el_conductor_ha_de_tener_el_certificado_en_vigor_el_dia_de_la_carga()
    {
        DatosLineaCartaPorte[] mucha = [Linea(Pintura(400m))];
        Carta(mucha, conductor: null).DatosPendientes.Should().Equal("conductor con certificado ADR");
        Carta(mucha).DatosPendientes.Should().Equal("certificado ADR del conductor");
        Carta(mucha, adrHasta: Dia.AddDays(-1)).DatosPendientes.Should().Equal("certificado ADR del conductor en vigor (caduca el 01/03/2026)");
        Carta(mucha, adrHasta: Dia).DatosPendientes.Should().BeEmpty();

        Carta(mucha, ModalidadTransporte.MediosPropios).DatosPendientes.Should().Equal(["certificado ADR del conductor"], "el ADR se pide también con medios propios");
        Carta(mucha, ModalidadTransporte.Agencia, conductor: null).DatosPendientes.Should().BeEmpty("el conductor lo pone la agencia");
    }

    [Fact]
    public void Faltan_la_cantidad_la_categoria_y_los_bultos_de_lo_que_cumple_el_ADR()
    {
        Carta([Linea(Pintura(null, null), bultos: 0)]).DatosPendientes.Should().Equal("litros de UN 1263", "categoría de transporte de UN 1263", "bultos de UN 1263");
        Carta([Linea(Pintura(10m), bultos: 0, embalaje: "granel")]).DatosPendientes.Should().BeEmpty("a granel no hay bultos");
        Carta([Linea(Pintura(null, null, RegimenAdr.Exento), bultos: 0), Linea(Pintura(null, null, RegimenAdr.CantidadLimitada))]).DatosPendientes.Should().BeEmpty();
    }

    [Fact]
    public void Rechaza_lo_que_no_se_puede_guardar()
    {
        Error(new("  ")).Should().Be("cartaporte.adr_sin_texto");
        Error(new(new string('x', LineaCartaPorte.LongitudMaximaAdr + 1))).Should().Be("cartaporte.adr_largo");
        Error(new("UN 1263 PINTURA", Categoria: 5)).Should().Be("cartaporte.adr_categoria");
        Error(new("UN 1263 PINTURA", Cantidad: -1m)).Should().Be("cartaporte.adr_cantidad");
        Error(new("UN 1263 PINTURA", Regimen: 0)).Should().Be("cartaporte.adr_no_valido");
        Error(Pintura(1m)).Should().BeNull();
    }

    [Fact]
    public void El_volumen_suma_lo_que_se_sabe_y_la_cantidad_lleva_su_unidad()
    {
        var c = Carta([new("Pintura", 2, 30m, Cantidad: 8m, Unidad: " bote ", VolumenM3: 0.0634m), new("Disolvente", 1, 5m, Unidad: "lata")]);
        c.TotalVolumenM3.Should().Be(0.063m);
        (c.Lineas[0].Cantidad, c.Lineas[0].Unidad, c.Lineas[1].Unidad).Should().Be((8m, "bote", null));
        Carta([Linea(null)]).TotalVolumenM3.Should().BeNull();
    }
}
