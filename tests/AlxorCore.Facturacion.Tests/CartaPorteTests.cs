using AlxorCore.Facturacion.Aplicacion;
using AlxorCore.Facturacion.Dominio;
using AlxorCore.Nucleo.Tiempo;
using AlxorCore.Terceros.Dominio;
using FluentAssertions;
using Xunit;

namespace AlxorCore.Facturacion.Tests;

public class CartaPorteTests
{
    private static readonly IReloj Reloj = new RelojFijo();
    private static readonly Guid Empresa = Guid.NewGuid();

    private static List<DatosLineaCartaPorte> DosLineas() => new()
    {
        new("Naranja Navel calibre 3", 10, 250.5m, "L-2611", "Palé"),
        new("Limón Verna", 5, 30m, null, "Caja"),
    };

    // Carta con todo lo que pide el documento de control: transportista con NIF, tractora y semirremolque, conductor.
    private static DatosCartaPorte Completa() => new(new DateOnly(2026, 3, 2), null, "Frutas del Sur SL", "B12345674", "C/ Mayor 1, 46001 Valencia",
        "Almacén de Alzira", "Mercabarna, Barcelona", DosLineas())
    {
        TransportistaNombre = "Transportes Bajo Aragón SL",
        TransportistaNif = "B44000001",
        Matricula = "4521 kbd",
        VehiculoDescripcion = "Cabeza tractora · Volvo FH 500",
        RequiereRemolque = true,
        MatriculaRemolque = "r-1837-bcf",
        ConductorNombre = "Javier Lahoz",
        ConductorDocumento = "12345678Z",
        FechaCarga = new DateOnly(2026, 3, 2),
        FechaEntrega = new DateOnly(2026, 3, 3),
        Portes = PortesFactura.Pagados,
        Temperatura = "0 a 4 °C",
    };

    private static CartaPorte Crear(DatosCartaPorte datos, string? serie = null, int numero = 1) =>
        CartaPorte.Crear(Empresa, serie, numero, "Map Technology SL", "B98765432", "Av. del Puerto 10, 46021 Valencia", datos, Reloj).Valor;

    private static string Codigo(AlxorCore.Nucleo.Resultados.Resultado r) => r.Error.Codigo;

    [Fact]
    public void Crear_calcula_totales_numero_y_ejercicio_y_conserva_el_orden_de_las_mercancias()
    {
        var r = CartaPorte.Crear(Empresa, null, 1, "Map Technology SL", "B98765432", "Valencia", Completa(), Reloj);

        r.EsCorrecto.Should().BeTrue();
        var c = r.Valor;
        c.TotalBultos.Should().Be(15);
        c.TotalPesoKg.Should().Be(280.5m);
        c.Ejercicio.Should().Be(2026);
        c.NumeroCompleto.Should().Be("2026/00001");
        c.Estado.Should().Be(EstadoCartaPorte.Emitida);
        c.Lineas.Select(l => l.Descripcion).Should().Equal("Naranja Navel calibre 3", "Limón Verna");
        c.Lineas.Select(l => l.Orden).Should().Equal(1, 2);
        c.Lineas[0].Embalaje.Should().Be("Palé");
        c.Lineas[0].Lote.Should().Be("L-2611");
        c.Portes.Should().Be(PortesFactura.Pagados);
        c.Temperatura.Should().Be("0 a 4 °C");
    }

    [Fact]
    public void La_serie_forma_parte_del_numero_completo()
    {
        Crear(Completa(), "cp", 7).NumeroCompleto.Should().Be("CP2026/00007");
    }

    [Fact]
    public void Las_matriculas_se_guardan_sin_espacios_ni_guiones_y_en_mayusculas()
    {
        var c = Crear(Completa());

        c.Matricula.Should().Be("4521KBD");
        c.MatriculaRemolque.Should().Be("R1837BCF");
        c.RequiereRemolque.Should().BeTrue();
    }

    [Fact]
    public void Una_carta_completa_no_tiene_datos_pendientes()
    {
        Crear(Completa()).DatosPendientes.Should().BeEmpty();
    }

    [Fact]
    public void Faltan_los_datos_del_documento_de_control_que_no_se_han_indicado()
    {
        var datos = Completa() with { TransportistaNif = null, MatriculaRemolque = null, LugarOrigen = null };
        var c = CartaPorte.Crear(Empresa, null, 1, "Map Technology SL", null, null, datos, Reloj).Valor;

        c.DatosPendientes.Should().BeEquivalentTo(
            "NIF del cargador", "domicilio del cargador", "NIF del transportista", "lugar de origen", "matrícula del semirremolque");
    }

    [Fact]
    public void Sin_transportista_ni_vehiculo_faltan_ambos_y_sin_peso_falta_el_peso()
    {
        var datos = Completa() with
        {
            TransportistaNombre = null, TransportistaNif = null, Matricula = null, MatriculaRemolque = null, RequiereRemolque = false,
            Lineas = new List<DatosLineaCartaPorte> { new("Envases vacíos", 3, 0m) },
        };

        Crear(datos).DatosPendientes.Should().BeEquivalentTo("transportista", "matrícula del vehículo", "peso de la mercancía");
    }

    [Fact]
    public void Con_agencia_no_hace_falta_matricula_y_con_medios_propios_no_falta_nada()
    {
        var agencia = Completa() with { Modalidad = ModalidadTransporte.Agencia, Matricula = null, MatriculaRemolque = null, RequiereRemolque = false };
        Crear(agencia).DatosPendientes.Should().BeEmpty();

        var propios = Completa() with { Modalidad = ModalidadTransporte.MediosPropios, TransportistaNombre = null, TransportistaNif = null, Matricula = null };
        Crear(propios).DatosPendientes.Should().BeEmpty();
    }

    [Fact]
    public void Sin_matricula_no_se_guarda_la_descripcion_del_vehiculo_ni_se_pide_remolque()
    {
        var c = Crear(Completa() with { Matricula = "  ", MatriculaRemolque = null });

        c.Matricula.Should().BeNull();
        c.VehiculoDescripcion.Should().BeNull();
        c.RequiereRemolque.Should().BeFalse();
    }

    [Theory]
    [InlineData("destinatario_vacio")]
    [InlineData("sin_lineas")]
    [InlineData("cantidades")]
    [InlineData("remolque_igual")]
    [InlineData("fechas")]
    [InlineData("conductor_documento_invalido")]
    [InlineData("conductor_sin_nombre")]
    [InlineData("temperatura_larga")]
    [InlineData("modalidad_invalida")]
    public void Rechaza_datos_incoherentes(string error)
    {
        var datos = error switch
        {
            "destinatario_vacio" => Completa() with { DestinatarioNombre = "  " },
            "sin_lineas" => Completa() with { Lineas = new List<DatosLineaCartaPorte> { new("  ", 1, 1m) } },
            "cantidades" => Completa() with { Lineas = new List<DatosLineaCartaPorte> { new("Naranja", -1, 10m) } },
            "remolque_igual" => Completa() with { MatriculaRemolque = "4521-KBD" },
            "fechas" => Completa() with { FechaCarga = new DateOnly(2026, 3, 5), FechaEntrega = new DateOnly(2026, 3, 4) },
            "conductor_documento_invalido" => Completa() with { ConductorDocumento = "12345678A" },
            "conductor_sin_nombre" => Completa() with { ConductorNombre = null },
            "temperatura_larga" => Completa() with { Temperatura = new string('x', CartaPorte.LongitudMaximaTemperatura + 1) },
            "modalidad_invalida" => Completa() with { Modalidad = (ModalidadTransporte)99 },
            _ => throw new ArgumentOutOfRangeException(nameof(error)),
        };

        var r = CartaPorte.Crear(Empresa, null, 1, "Map Technology SL", null, null, datos, Reloj);

        r.EsFallo.Should().BeTrue();
        r.Error.Codigo.Should().Be("cartaporte." + error);
    }

    [Theory]
    [InlineData("X1234567L")]
    [InlineData("PA1234567")]
    [InlineData("12.345.678-z")]
    public void Acepta_DNI_NIE_o_pasaporte_del_conductor(string documento)
    {
        var r = CartaPorte.Crear(Empresa, null, 1, "Map", null, null, Completa() with { ConductorDocumento = documento }, Reloj);

        r.EsCorrecto.Should().BeTrue();
        r.Valor.ConductorDocumento.Should().NotContain(" ").And.NotContain(".").And.NotContain("-");
    }

    [Fact]
    public void Sin_fecha_de_carga_la_entrega_no_puede_ser_anterior_a_la_expedicion()
    {
        var r = CartaPorte.Crear(Empresa, null, 1, "Map", null, null, Completa() with { FechaCarga = null, FechaEntrega = new DateOnly(2026, 3, 1) }, Reloj);

        r.EsFallo.Should().BeTrue();
        r.Error.Codigo.Should().Be("cartaporte.fechas");
    }

    [Fact]
    public void El_peso_se_redondea_a_gramos()
    {
        var c = Crear(Completa() with { Lineas = new List<DatosLineaCartaPorte> { new("Uva", 1, 12.34567m) } });

        c.TotalPesoKg.Should().Be(12.346m);
    }

    [Fact]
    public void Actualizar_cambia_los_datos_y_conserva_numero_y_cargador()
    {
        var c = Crear(Completa(), "cp", 3);
        var datos = Completa() with
        {
            DestinatarioNombre = "Hortalizas del Norte SA",
            Matricula = "9999 ZZZ",
            Lineas = new List<DatosLineaCartaPorte> { new("Caqui", 20, 400m, null, "Palé") },
        };

        var r = c.Actualizar(datos, Reloj);

        r.EsCorrecto.Should().BeTrue();
        c.NumeroCompleto.Should().Be("CP2026/00003");
        c.RemitenteNombre.Should().Be("Map Technology SL");
        c.DestinatarioNombre.Should().Be("Hortalizas del Norte SA");
        c.Matricula.Should().Be("9999ZZZ");
        c.Lineas.Should().ContainSingle().Which.Descripcion.Should().Be("Caqui");
        c.TotalPesoKg.Should().Be(400m);
    }

    [Fact]
    public void Actualizar_no_puede_cambiar_el_ejercicio_del_numero()
    {
        var c = Crear(Completa());

        var r = c.Actualizar(Completa() with { FechaExpedicion = new DateOnly(2027, 1, 2) }, Reloj);

        r.EsFallo.Should().BeTrue();
        Codigo(r).Should().Be("cartaporte.ejercicio");
    }

    [Fact]
    public void Anular_pide_motivo_y_deja_la_carta_sin_pendientes_ni_edicion()
    {
        var c = Crear(Completa() with { TransportistaNif = null });
        c.DatosPendientes.Should().NotBeEmpty();

        Codigo(c.Anular("  ", Reloj)).Should().Be("cartaporte.motivo_vacio");
        Codigo(c.Anular(new string('m', CartaPorte.LongitudMaximaMotivo + 1), Reloj)).Should().Be("cartaporte.motivo_largo");

        c.Anular("Camión averiado: sale otra carta", Reloj).EsCorrecto.Should().BeTrue();

        c.Estado.Should().Be(EstadoCartaPorte.Anulada);
        c.MotivoAnulacion.Should().Be("Camión averiado: sale otra carta");
        c.AnuladaEn.Should().Be(Reloj.AhoraUtc);
        c.DatosPendientes.Should().BeEmpty();
        Codigo(c.Actualizar(Completa(), Reloj)).Should().Be("cartaporte.anulada");
        Codigo(c.Anular("otra vez", Reloj)).Should().Be("cartaporte.ya_anulada");
    }

    [Theory]
    [InlineData("C/ Mayor 1", "46001", "Valencia", "Valencia", "ES", "C/ Mayor 1, 46001 Valencia")]
    [InlineData("Pol. Ind. El Pla", "46600", "Alzira", "Valencia", "ES", "Pol. Ind. El Pla, 46600 Alzira (Valencia)")]
    [InlineData("Rue de Rivoli 5", "75001", "Paris", null, "fr", "Rue de Rivoli 5, 75001 Paris, FR")]
    [InlineData(null, null, null, "Teruel", "ES", "Teruel")]
    [InlineData(" ", "", null, null, "ES", null)]
    public void El_domicilio_se_escribe_en_una_linea(string? calle, string? cp, string? poblacion, string? provincia, string? pais, string? esperado)
    {
        ResolutorCartaPorte.Domicilio(calle, cp, poblacion, provincia, pais).Should().Be(esperado);
    }

    [Theory]
    [InlineData(TipoTransportista.Agencia, ModalidadTransporte.Agencia)]
    [InlineData(TipoTransportista.Carretera, ModalidadTransporte.Carretera)]
    [InlineData(TipoTransportista.Propio, ModalidadTransporte.MediosPropios)]
    public void La_clase_de_transportista_da_la_modalidad(TipoTransportista tipo, ModalidadTransporte modalidad)
    {
        ResolutorCartaPorte.Modalidad(tipo).Should().Be(modalidad);
    }
}
