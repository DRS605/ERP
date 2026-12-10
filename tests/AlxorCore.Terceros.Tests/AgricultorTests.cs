using AlxorCore.Nucleo.Comun;
using AlxorCore.Nucleo.Tiempo;
using AlxorCore.Terceros.Dominio;
using FluentAssertions;
using Xunit;

namespace AlxorCore.Terceros.Tests;

public class AgricultorTests
{
    private static readonly IReloj Reloj = new RelojFijo();
    private static readonly Guid Grupo = Guid.NewGuid();

    private static Agricultor Crear(string nombre = "Finca El Olivar", decimal irpf = 2m) =>
        Agricultor.Crear(Grupo, nombre, "12345678Z", "socio@demo.es", Direccion.Vacia, irpf, Reloj, "  ES12 3456 7890 1234 5678 9012 ").Valor;

    [Fact]
    public void Crear_recorta_nombre_normaliza_iban_y_queda_activo()
    {
        var r = Agricultor.Crear(Grupo, "  Finca El Olivar  ", " 12345678Z ", "  socio@demo.es ", Direccion.Vacia, 2m, Reloj, "es12 3456 7890 1234 5678 9012");

        r.EsCorrecto.Should().BeTrue();
        r.Valor.Nombre.Should().Be("Finca El Olivar");
        r.Valor.NifFiscal.Should().Be("12345678Z");
        r.Valor.Email.Should().Be("socio@demo.es");
        r.Valor.Iban.Should().Be("ES1234567890123456789012");
        r.Valor.PorcentajeIrpfDefecto.Should().Be(2m);
        r.Valor.Activo.Should().BeTrue();
        r.Valor.EsSocio.Should().BeFalse();
    }

    [Fact]
    public void Crear_falla_si_el_nombre_esta_vacio()
    {
        Agricultor.Crear(Grupo, "   ", null, null, Direccion.Vacia, 0m, Reloj).EsFallo.Should().BeTrue();
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(61)]
    public void Crear_falla_si_el_irpf_esta_fuera_de_rango(decimal irpf)
    {
        Agricultor.Crear(Grupo, "Finca", null, null, Direccion.Vacia, irpf, Reloj).EsFallo.Should().BeTrue();
    }

    [Theory]
    [InlineData(0)]
    [InlineData(60)]
    public void Crear_admite_los_limites_de_irpf(decimal irpf)
    {
        Agricultor.Crear(Grupo, "Finca", null, null, Direccion.Vacia, irpf, Reloj).EsCorrecto.Should().BeTrue();
    }

    [Fact]
    public void EstablecerSocio_fija_numero_cuando_es_socio()
    {
        var a = Crear();

        a.EstablecerSocio(true, "  S-0007 ");

        a.EsSocio.Should().BeTrue();
        a.NumeroSocio.Should().Be("S-0007");
    }

    [Fact]
    public void EstablecerSocio_limpia_numero_cuando_no_es_socio()
    {
        var a = Crear();
        a.EstablecerSocio(true, "S-0007");

        a.EstablecerSocio(false, "S-0007");

        a.EsSocio.Should().BeFalse();
        a.NumeroSocio.Should().BeNull();
    }

    [Fact]
    public void EstablecerCodigo_normaliza_a_digitos_sin_ceros()
    {
        var a = Crear();

        a.EstablecerCodigo("0042");

        a.Codigo.Should().Be("42");
    }

    [Fact]
    public void EstablecerFechaAlta_y_actividad_se_guardan()
    {
        var a = Crear();
        var actividad = Guid.NewGuid();
        var fecha = new DateOnly(2024, 3, 1);

        a.EstablecerFechaAlta(fecha);
        a.EstablecerActividad(actividad);
        a.EstablecerActividad(Guid.Empty);

        a.FechaAlta.Should().Be(fecha);
        a.ActividadNegocioId.Should().BeNull();
    }

    [Fact]
    public void Actualizar_cambia_datos()
    {
        var a = Crear();

        var r = a.Actualizar("Finca Nueva", "87654321X", "nuevo@demo.es", Direccion.Vacia, 1m, Reloj, "ES9121000418450200051332");

        r.EsCorrecto.Should().BeTrue();
        a.Nombre.Should().Be("Finca Nueva");
        a.NifFiscal.Should().Be("87654321X");
        a.Iban.Should().Be("ES9121000418450200051332");
        a.PorcentajeIrpfDefecto.Should().Be(1m);
    }

    [Fact]
    public void Actualizar_falla_si_el_irpf_es_invalido()
    {
        var a = Crear();

        a.Actualizar("Finca", null, null, Direccion.Vacia, 150m, Reloj).EsFallo.Should().BeTrue();
    }

    [Fact]
    public void Desactivar_marca_inactivo()
    {
        var a = Crear();

        a.Desactivar(Reloj);

        a.Activo.Should().BeFalse();
    }
}
