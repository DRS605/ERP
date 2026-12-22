using AlxorCore.Facturacion.Aplicacion;
using AlxorCore.Facturacion.Dominio;
using AlxorCore.Nucleo.Resultados;
using FluentAssertions;
using Xunit;

namespace AlxorCore.Facturacion.Tests;

/// <summary>
/// El documento electrónico de control administrativo (DeCA): cuándo hace falta, cuándo se puede emitir y cómo se anota lo que cambia
/// después (Orden FOM/2861/2012 y Resolución de 5 de junio de 2026).
/// </summary>
public class DecaTests
{
    private static readonly DateOnly Dia = new(2026, 12, 22);
    private static readonly RelojFijo Reloj = new() { AhoraUtc = new(2026, 12, 22, 9, 30, 0, TimeSpan.Zero) };
    private static readonly RelojFijo MasTarde = new() { AhoraUtc = new(2026, 12, 22, 15, 45, 0, TimeSpan.Zero) };
    private const string Url = "https://erp.ejemplo.es/deca/empresa/clave";

    private static DatosCartaPorte Datos() => new(Dia, null, "Frutas del Sur SL", "B12345674", "C/ Mayor 1, 46001 Valencia", "Almacén de Alzira", "Mercabarna, Barcelona",
        [new("Naranja Navel calibre 3", 10, 250.5m, "L-2611", "Palé"), new("Limón Verna", 5, 30m, null, "Caja")])
    {
        TransportistaNombre = "Transportes Bajo Aragón SL", TransportistaNif = "B44000001", Matricula = "4521KBD", ConductorNombre = "Javier Lahoz", FechaCarga = Dia,
    };

    private static CartaPorte Crear(DatosCartaPorte datos, string? domicilio = "Av. del Puerto 10, 46021 Valencia") =>
        CartaPorte.Crear(Guid.NewGuid(), null, 1, "Map Technology SL", "B98765432", domicilio, datos, Reloj).Valor;

    private static CartaPorte Emitida(DatosCartaPorte? datos = null)
    {
        var c = Crear(datos ?? Datos());
        c.EmitirDeca("clave", Url, Reloj).EsCorrecto.Should().BeTrue();
        return c;
    }

    private static string Codigo(Resultado r) => r.Error.Codigo;

    private static IEnumerable<string> Cambios(CartaPorte c, int version) => c.CambiosDeca.Where(x => x.Version == version).Select(x => $"{x.Dato}: {x.Antes ?? "-"} > {x.Ahora ?? "-"}");

    [Fact]
    public void Hace_falta_en_un_transporte_contratado_desde_el_5_de_octubre_de_2026()
    {
        Crear(Datos()).EstadoDeca.Should().Be(EstadoDeca.Pendiente);
        Crear(Datos() with { FechaExpedicion = new(2026, 10, 1), FechaCarga = new(2026, 10, 5) }).EstadoDeca.Should().Be(EstadoDeca.Pendiente, "cuenta el día del transporte");
        Crear(Datos() with { FechaExpedicion = new(2026, 10, 1), FechaCarga = new(2026, 10, 4) }).EstadoDeca.Should().Be(EstadoDeca.NoNecesita, "hasta el 4 de octubre valía en papel");
        Crear(Datos() with { Modalidad = ModalidadTransporte.MediosPropios }).EstadoDeca.Should().Be(EstadoDeca.NoNecesita);
        Crear(Datos() with { Modalidad = ModalidadTransporte.Agencia }).EstadoDeca.Should().Be(EstadoDeca.NoNecesita, "lo hace la agencia, que contrata al transportista efectivo");

        var anulada = Crear(Datos());
        anulada.Anular("Viaje cancelado", Reloj).EsCorrecto.Should().BeTrue();
        anulada.EstadoDeca.Should().Be(EstadoDeca.NoNecesita);
    }

    [Theory]
    [InlineData(ExencionDeca.Internacional)]
    [InlineData(ExencionDeca.Paqueteria)]
    [InlineData(ExencionDeca.SinAutorizacion)]
    [InlineData(ExencionDeca.Mudanza)]
    [InlineData(ExencionDeca.VehiculosAveriados)]
    public void Un_transporte_exento_no_lo_necesita_ni_le_faltan_sus_datos(ExencionDeca exencion)
    {
        var c = Crear(Datos() with { ExencionDeca = exencion, TransportistaNif = null, Matricula = null });

        c.EstadoDeca.Should().Be(EstadoDeca.NoNecesita);
        c.DatosPendientes.Should().BeEmpty();
        Codigo(c.EmitirDeca("clave", Url, Reloj)).Should().Be("cartaporte.deca_exento");
        Crear(Datos() with { ExencionDeca = exencion, Modalidad = ModalidadTransporte.Agencia }).ExencionDeca.Should().Be(ExencionDeca.Ninguna, "la exención es de un transporte por carretera");
    }

    [Fact]
    public void Al_emitirlo_queda_con_su_direccion_su_hora_y_un_ano_para_descargarlo()
    {
        var c = Emitida(Datos() with { FechaEntrega = Dia.AddDays(1), AutorizacionEspecial = " VERTE-123 " });

        c.EstadoDeca.Should().Be(EstadoDeca.Emitido);
        c.DecaUrl.Should().Be(Url);
        c.DecaEmitidoEn.Should().Be(Reloj.AhoraUtc);
        c.DecaModificadoEn.Should().BeNull();
        c.DecaVersion.Should().Be(1);
        c.CambiosDeca.Should().BeEmpty();
        c.DescargaDecaHasta.Should().Be(new DateOnly(2027, 12, 23));
        c.AutorizacionEspecial.Should().Be("VERTE-123");
        Crear(Datos()).DescargaDecaHasta.Should().BeNull();
    }

    [Theory]
    [InlineData("deca_ya_emitido")]
    [InlineData("anulada")]
    [InlineData("deca_agencia")]
    [InlineData("deca_medios_propios")]
    [InlineData("deca_incompleto")]
    [InlineData("deca_tarde")]
    [InlineData("deca_direccion")]
    public void No_se_emite_si(string codigo)
    {
        var c = codigo switch
        {
            "deca_ya_emitido" => Emitida(),
            "deca_agencia" => Crear(Datos() with { Modalidad = ModalidadTransporte.Agencia }),
            "deca_medios_propios" => Crear(Datos() with { Modalidad = ModalidadTransporte.MediosPropios }),
            "deca_incompleto" => Crear(Datos() with { Matricula = null, FechaCarga = null }, domicilio: null),
            "deca_tarde" => Crear(Datos() with { FechaCarga = Dia.AddDays(-1) }),
            _ => Crear(Datos()),
        };
        if (codigo == "anulada")
        {
            c.Anular("Viaje cancelado", Reloj);
        }

        var r = c.EmitirDeca("otra", codigo == "deca_direccion" ? "http://erp.ejemplo.es/deca" : Url, Reloj);

        Codigo(r).Should().Be("cartaporte." + codigo);
        c.DecaClave.Should().NotBe("otra");
        if (codigo == "deca_incompleto")
        {
            r.Error.Mensaje.Should().Be("Para emitir el DeCA falta: domicilio del cargador, fecha de carga, matrícula del vehículo.");
        }
    }

    [Fact]
    public void Un_cambio_despues_de_emitirlo_pide_su_motivo_y_guarda_lo_que_decia()
    {
        var c = Emitida();
        var otroCamion = Datos() with { Matricula = "9999BBB", ConductorNombre = null };

        var sinMotivo = c.Actualizar(otroCamion, MasTarde, " ");
        Codigo(sinMotivo).Should().Be("cartaporte.deca_motivo");
        sinMotivo.Error.Mensaje.Should().Be("El DeCA ya está emitido: indica por qué cambia (vehículo, conductor).");
        c.Matricula.Should().Be("4521KBD", "no se cambia nada");
        c.DecaVersion.Should().Be(1);

        c.Actualizar(otroCamion, MasTarde, " Avería del camión ").EsCorrecto.Should().BeTrue();
        c.DecaVersion.Should().Be(2);
        c.DecaUrl.Should().Be(Url, "la dirección y el código QR no cambian");
        c.DecaEmitidoEn.Should().Be(Reloj.AhoraUtc);
        c.DecaModificadoEn.Should().Be(MasTarde.AhoraUtc);
        Cambios(c, 2).Should().Equal("Vehículo: 4521KBD > 9999BBB", "Conductor: Javier Lahoz > -");
        c.CambiosDeca.Should().OnlyContain(x => x.Motivo == "Avería del camión" && x.Momento == MasTarde.AhoraUtc);

        c.Actualizar(otroCamion with { LugarDestino = "Mercamadrid, Madrid" }, MasTarde, "Cambia el destino").EsCorrecto.Should().BeTrue();
        c.DecaVersion.Should().Be(3);
        Cambios(c, 3).Should().Equal("Lugar de destino: Mercabarna, Barcelona > Mercamadrid, Madrid");
        c.CambiosDeca.Should().HaveCount(3, "lo anterior se conserva");
    }

    [Fact]
    public void Las_mercancias_que_cambian_se_anotan_una_a_una()
    {
        var c = Emitida();
        c.Actualizar(Datos() with
        {
            Lineas = [new("Limón Verna", 4, 24m, null, "Caja"), new("Pomelo", 1, 1200.5m, null, null), new("Naranja Navel calibre 3", 10, 250.5m, "L-2611", "Palé")],
        }, MasTarde, "Falta una caja").EsCorrecto.Should().BeTrue();

        Cambios(c, 2).Should().Equal(
            "Mercancía: Limón Verna · en Caja · 5 bultos · 30 kg > Limón Verna · en Caja · 4 bultos · 24 kg",
            "Mercancía: - > Pomelo · 1 bulto · 1.200,5 kg");
    }

    [Fact]
    public void Lo_que_no_se_lee_en_el_documento_no_pide_motivo()
    {
        var c = Emitida();
        var lineas = Datos().Lineas.Reverse().ToList();

        c.Actualizar(Datos() with { Lineas = lineas, DestinatarioClienteId = Guid.NewGuid() }, MasTarde).EsCorrecto.Should().BeTrue();

        c.DecaVersion.Should().Be(1);
        c.DecaModificadoEn.Should().BeNull();
    }

    [Fact]
    public void Emitido_no_se_puede_quedar_a_medias_ni_pasar_a_una_agencia()
    {
        var c = Emitida();

        var sinMatricula = c.Actualizar(Datos() with { Matricula = null, FechaCarga = null }, MasTarde, "Motivo");
        Codigo(sinMatricula).Should().Be("cartaporte.deca_incompleto");
        sinMatricula.Error.Mensaje.Should().Be("El DeCA ya está emitido y no se puede quedar sin: fecha de carga, matrícula del vehículo.");
        Codigo(c.Actualizar(Datos() with { Modalidad = ModalidadTransporte.Agencia }, MasTarde, "Motivo")).Should().Be("cartaporte.deca_emitido");
        Codigo(c.Actualizar(Datos() with { ExencionDeca = ExencionDeca.Paqueteria }, MasTarde, "Motivo")).Should().Be("cartaporte.deca_emitido");
        Codigo(c.Actualizar(Datos() with { LugarOrigen = "Otro" }, MasTarde, new string('x', 301))).Should().Be("cartaporte.motivo_largo");
        c.DecaVersion.Should().Be(1);
    }

    [Fact]
    public void Al_anular_la_carta_su_deca_pasa_a_decir_que_esta_anulado()
    {
        var c = Emitida();
        c.Anular("Viaje cancelado", MasTarde).EsCorrecto.Should().BeTrue();

        c.DecaVersion.Should().Be(2);
        c.EstadoDeca.Should().Be(EstadoDeca.Emitido);
        c.CambiosDeca.Should().ContainSingle(x => x.Dato == "Documento" && x.Ahora == "Anulado" && x.Motivo == "Viaje cancelado");
    }

    [Fact]
    public void La_direccion_lleva_la_empresa_y_una_clave_que_no_se_repite()
    {
        var empresa = Guid.NewGuid();
        var clave = DireccionDeca.NuevaClave();
        var direccion = DireccionDeca.Componer("https://erp.ejemplo.es/", empresa, clave);

        direccion.Should().MatchRegex("^https://erp\\.ejemplo\\.es/deca/[A-Za-z0-9_-]{22}/[A-Za-z0-9_-]{22}$");
        DireccionDeca.Empresa(direccion.Split('/')[4]).Should().Be(empresa);
        DireccionDeca.NuevaClave().Should().NotBe(clave);
        foreach (var mala in new[] { null, "", "corta", new string('*', 22), new string('a', 23) })
        {
            DireccionDeca.Empresa(mala).Should().BeNull();
        }
    }
}
