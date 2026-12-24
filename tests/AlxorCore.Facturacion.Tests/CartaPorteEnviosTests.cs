using AlxorCore.Facturacion.Dominio;
using AlxorCore.Nucleo.Resultados;
using FluentAssertions;
using Xunit;

namespace AlxorCore.Facturacion.Tests;

/// <summary>
/// Una carta de porte con varios envíos (el reparto de un vehículo): el documento de control vale para todos mientras el cargador y el transportista
/// sean los mismos, y de cada uno dice su origen, su destino y su mercancía.
/// </summary>
public class CartaPorteEnviosTests
{
    private static readonly DateOnly Dia = new(2026, 12, 22);
    private static readonly RelojFijo Reloj = new() { AhoraUtc = new(2026, 12, 22, 9, 30, 0, TimeSpan.Zero) };
    private static readonly RelojFijo MasTarde = new() { AhoraUtc = new(2026, 12, 22, 15, 45, 0, TimeSpan.Zero) };

    private static DatosEnvioCarta Envio(string destinatario, string? destino, params DatosLineaCartaPorte[] lineas) => new(destinatario, destino, lineas);

    private static DatosEnvioCarta Bar() => Envio("Bar La Plaza", "Pl. Mayor 1, Teruel", new DatosLineaCartaPorte("Naranja", 10, 150m)) with { AlbaranId = AlbaranBar, AlbaranNumero = "A2026/00007" };

    private static DatosEnvioCarta Hotel() => Envio("Hotel Reina Cristina", "Paseo del Óvalo 1, Teruel", new DatosLineaCartaPorte("Limón", 4, 60m), new DatosLineaCartaPorte("Naranja", 2, 30m)) with { Referencia = "PO-88" };

    private static readonly Guid AlbaranBar = Guid.NewGuid();

    private static DatosCartaPorte Reparto(params DatosEnvioCarta[] envios) => new(Dia, "Almacén de Alzira", envios)
    {
        TransportistaNombre = "Transportes Bajo Aragón SL", TransportistaNif = "B44000001", Matricula = "4521KBD", FechaCarga = Dia, FechaEntrega = Dia, Portes = PortesFactura.Pagados,
    };

    private static Resultado<CartaPorte> Intentar(DatosCartaPorte datos) => CartaPorte.Crear(Guid.NewGuid(), null, 1, "Map Technology SL", "B98765432", "Valencia", datos, Reloj);

    private static CartaPorte Crear(DatosCartaPorte datos) => Intentar(datos).Valor;

    private static IEnumerable<string> Cambios(CartaPorte c, int version) => c.CambiosDeca.Where(x => x.Version == version).Select(x => $"{x.Dato}: {x.Antes ?? "-"} > {x.Ahora ?? "-"}");

    [Fact]
    public void Cada_envio_conserva_su_destinatario_su_destino_y_su_mercancia_y_los_totales_son_del_vehiculo()
    {
        var c = Crear(Reparto(Bar(), Hotel()));

        c.Envios.Select(e => (e.Orden, e.DestinatarioNombre, e.LugarDestino, e.AlbaranNumero, e.Referencia)).Should().Equal(
            (1, "Bar La Plaza", "Pl. Mayor 1, Teruel", "A2026/00007", null), (2, "Hotel Reina Cristina", "Paseo del Óvalo 1, Teruel", null, "PO-88"));
        c.LineasDe(c.Envios[0]).Select(l => l.Descripcion).Should().Equal("Naranja");
        c.LineasDe(c.Envios[1]).Select(l => l.Descripcion).Should().Equal("Limón", "Naranja");
        (c.TotalBultos, c.TotalPesoKg).Should().Be((16, 240m));
        c.DatosPendientes.Should().BeEmpty();
        c.EstadoDeca.Should().Be(EstadoDeca.Pendiente);
    }

    [Fact]
    public void Lo_que_un_envio_repite_de_la_carta_no_se_guarda_dos_veces_y_lo_distinto_si()
    {
        var c = Crear(Reparto(
            Bar() with { LugarOrigen = " Almacén de Alzira ", FechaEntrega = Dia, Portes = PortesFactura.Pagados },
            Hotel() with { LugarOrigen = "Almacén de Carcaixent", FechaEntrega = Dia.AddDays(1), Portes = PortesFactura.Debidos }));

        c.Envios.Select(e => (e.LugarOrigen, e.FechaEntrega, e.Portes)).Should().Equal(
            (null, null, null), ("Almacén de Carcaixent", Dia.AddDays(1), PortesFactura.Debidos));
    }

    [Fact]
    public void Con_un_solo_envio_su_origen_su_entrega_y_sus_portes_son_los_de_la_carta()
    {
        var c = Crear(Reparto(Bar() with { LugarOrigen = "Almacén de Carcaixent", FechaEntrega = Dia.AddDays(1), Portes = PortesFactura.Debidos }));

        (c.LugarOrigen, c.FechaEntrega, c.Portes).Should().Be(("Almacén de Carcaixent", Dia.AddDays(1), PortesFactura.Debidos));
        (c.Envios[0].LugarOrigen, c.Envios[0].FechaEntrega, c.Envios[0].Portes).Should().Be((null, null, null));
    }

    [Fact]
    public void Lo_que_falta_dice_de_que_envio_es()
    {
        Crear(Reparto(Bar(), Hotel() with { LugarDestino = " ", Lineas = [new("Limón", 4, 0m), new("Naranja", 2, 30m)] })).DatosPendientes.Should().Equal(
            "lugar de destino del envío 2 (Hotel Reina Cristina)", "peso de Limón del envío 2 (Hotel Reina Cristina)");

        var sinOrigen = Reparto(Bar() with { LugarOrigen = "Alzira" }, Hotel() with { LugarOrigen = "Carcaixent" }) with { LugarOrigen = null };
        Crear(sinOrigen).DatosPendientes.Should().BeEmpty("cada envío dice dónde se carga");
        Crear(sinOrigen with { Envios = [sinOrigen.Envios[0], Hotel()] }).DatosPendientes.Should().Equal("lugar de origen");
    }

    [Theory]
    [InlineData("sin_envios", "La carta de porte necesita un destinatario y al menos una mercancía.")]
    [InlineData("demasiados_envios", "Una carta de porte admite 100 envíos como máximo.")]
    [InlineData("destinatario_vacio", "Envío 2: falta el destinatario.")]
    [InlineData("sin_lineas", "Envío 2: no contiene ninguna mercancía.")]
    [InlineData("fechas", "Envío 2: la entrega no puede ser anterior a la carga.")]
    [InlineData("documento_repetido", "El albarán A2026/00007 está en dos envíos de la carta.")]
    public void No_se_admite(string codigo, string mensaje)
    {
        var r = Intentar(codigo switch
        {
            "sin_envios" => Reparto(),
            "demasiados_envios" => Reparto(Enumerable.Repeat(Hotel(), CartaPorte.MaximoEnvios + 1).ToArray()),
            "destinatario_vacio" => Reparto(Bar(), Hotel() with { DestinatarioNombre = " " }),
            "sin_lineas" => Reparto(Bar(), Hotel() with { Lineas = [new(" ", 1, 1m)] }),
            "fechas" => Reparto(Bar(), Hotel() with { FechaEntrega = Dia.AddDays(-1) }),
            _ => Reparto(Bar(), Hotel(), Bar()),
        });

        (r.EsFallo, r.Error.Codigo, r.Error.Mensaje).Should().Be((true, "cartaporte." + codigo, mensaje));
    }

    [Fact]
    public void Con_el_DeCA_emitido_queda_escrito_en_que_envio_cambia_cada_cosa()
    {
        var c = Crear(Reparto(Bar(), Hotel()));
        c.EmitirDeca("clave", "https://erp.ejemplo.es/deca/empresa/clave", Reloj).EsCorrecto.Should().BeTrue();

        // Otro orden no es un cambio: el documento no dice en cuál se entregan.
        c.Actualizar(Reparto(Hotel(), Bar()), MasTarde).EsCorrecto.Should().BeTrue();
        c.DecaVersion.Should().Be(1);

        var sinMotivo = c.Actualizar(Reparto(Bar(), Hotel() with { LugarDestino = "Av. Sagunto 3, Teruel" }), MasTarde);
        (sinMotivo.Error.Codigo, sinMotivo.Error.Mensaje).Should().Be(("cartaporte.deca_motivo", "El DeCA ya está emitido: indica el motivo del cambio (envío 2 · Lugar de destino)."));

        c.Actualizar(Reparto(Bar() with { Lineas = [new("Naranja", 9, 135m)] }, Hotel() with { LugarDestino = "Av. Sagunto 3, Teruel" }), MasTarde, "Lo pide el cliente").EsCorrecto.Should().BeTrue();
        Cambios(c, 2).Should().Equal(
            "Envío 1 · Mercancía: Naranja · 10 bultos · 150 kg > Naranja · 9 bultos · 135 kg",
            "Envío 2 · Lugar de destino: Paseo del Óvalo 1, Teruel > Av. Sagunto 3, Teruel");

        // Se quita uno y se añade otro: queda escrito lo que decía.
        c.Actualizar(Reparto(Bar() with { Lineas = [new("Naranja", 9, 135m)] }, Envio("Colegio Miralbueno", "Zaragoza", new DatosLineaCartaPorte("Pera", 1, 12m))), MasTarde, "El hotel lo recoge").EsCorrecto.Should().BeTrue();
        Cambios(c, 3).Should().Equal(
            "Envío 2: - > Colegio Miralbueno · Zaragoza · Pera · 1 bulto · 12 kg",
            "Envío: PO-88 · Hotel Reina Cristina · Av. Sagunto 3, Teruel · Limón · 4 bultos · 60 kg · Naranja · 2 bultos · 30 kg > -");
    }

    [Fact]
    public void El_DeCA_se_puede_descargar_hasta_un_ano_despues_de_la_ultima_entrega()
    {
        var c = Crear(Reparto(Bar(), Hotel() with { FechaEntrega = Dia.AddDays(3) }));
        c.EmitirDeca("clave", "https://erp.ejemplo.es/deca/empresa/clave", Reloj).EsCorrecto.Should().BeTrue();
        c.DescargaDecaHasta.Should().Be(new DateOnly(2027, 12, 25));
    }
}
