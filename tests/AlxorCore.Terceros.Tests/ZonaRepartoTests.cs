using AlxorCore.Nucleo.Comun;
using AlxorCore.Nucleo.Tiempo;
using AlxorCore.Terceros.Dominio;
using FluentAssertions;
using Xunit;

namespace AlxorCore.Terceros.Tests;

public class ZonaRepartoTests
{
    private static readonly IReloj Reloj = new RelojFijo();
    private static readonly Guid Grupo = Guid.NewGuid();

    private static ZonaReparto Zona(params int[] dias) =>
        ZonaReparto.Crear(Grupo, new DatosFichaZona("Ruta", null, dias), Reloj).Valor;

    [Fact]
    public void Crear_recorta_nombre_normaliza_codigo_ordena_los_dias_y_queda_activa()
    {
        var transportista = Guid.NewGuid();
        var r = ZonaReparto.Crear(Grupo, new DatosFichaZona("  Zona Norte  ", " nte ", [5, 1, 3, 1], 2, transportista, "  Salida a las 7:00 desde el muelle 2  "), Reloj);

        r.EsCorrecto.Should().BeTrue();
        r.Valor.Nombre.Should().Be("Zona Norte");
        r.Valor.Codigo.Should().Be("NTE");
        r.Valor.DiasReparto.Should().Equal(1, 3, 5);
        r.Valor.DiasMascara.Should().Be(0b10101);
        r.Valor.Orden.Should().Be(2);
        r.Valor.TransportistaId.Should().Be(transportista);
        r.Valor.Observaciones.Should().Be("Salida a las 7:00 desde el muelle 2");
        r.Valor.Activa.Should().BeTrue();
    }

    [Fact]
    public void Crear_admite_ruta_sin_dias_ni_transportista()
    {
        var z = ZonaReparto.Crear(Grupo, new DatosFichaZona("Sin día", null, null, TransportistaId: Guid.Empty, Observaciones: "  "), Reloj).Valor;

        z.DiasReparto.Should().BeEmpty();
        z.TransportistaId.Should().BeNull();
        z.Observaciones.Should().BeNull();
        z.DiasEnTexto().Should().BeEmpty();
    }

    [Fact]
    public void Crear_falla_si_el_nombre_esta_vacio_o_es_largo()
    {
        ZonaReparto.Crear(Grupo, new DatosFichaZona("   ", null, null), Reloj).Error.Codigo.Should().Be("zona_reparto.nombre_vacio");
        ZonaReparto.Crear(Grupo, new DatosFichaZona(new string('x', 101), null, null), Reloj).Error.Codigo.Should().Be("zona_reparto.nombre_largo");
    }

    [Theory]
    [InlineData(0)]
    [InlineData(8)]
    public void Crear_falla_si_un_dia_esta_fuera_de_rango(int dia)
    {
        ZonaReparto.Crear(Grupo, new DatosFichaZona("Zona", null, [1, dia]), Reloj).Error.Codigo.Should().Be("zona_reparto.dia_invalido");
    }

    [Fact]
    public void Crear_falla_con_orden_negativo_o_instrucciones_demasiado_largas()
    {
        ZonaReparto.Crear(Grupo, new DatosFichaZona("Zona", null, null, -1), Reloj).Error.Codigo.Should().Be("zona_reparto.orden_negativo");
        ZonaReparto.Crear(Grupo, new DatosFichaZona("Zona", null, null, Observaciones: new string('x', 1001)), Reloj).Error.Codigo
            .Should().Be("zona_reparto.observaciones_largas");
    }

    [Fact]
    public void Actualizar_cambia_toda_la_ficha_y_el_estado()
    {
        var z = Zona(1);
        var transportista = Guid.NewGuid();

        var r = z.Actualizar(new DatosFichaZona("Zona Sur", "sur", [2, 4], 1, transportista, "Llamar antes", Activa: false), Reloj);

        r.EsCorrecto.Should().BeTrue();
        z.Nombre.Should().Be("Zona Sur");
        z.Codigo.Should().Be("SUR");
        z.DiasReparto.Should().Equal(2, 4);
        z.Orden.Should().Be(1);
        z.TransportistaId.Should().Be(transportista);
        z.Observaciones.Should().Be("Llamar antes");
        z.Activa.Should().BeFalse();
    }

    [Fact]
    public void Actualizar_con_datos_invalidos_no_cambia_nada()
    {
        var z = Zona(1);

        z.Actualizar(new DatosFichaZona("Otra", null, [9]), Reloj).EsFallo.Should().BeTrue();

        z.Nombre.Should().Be("Ruta");
        z.DiasReparto.Should().Equal(1);
    }

    [Theory]
    [InlineData("2026-12-21", "2026-12-21")] // lunes: sale ese mismo día
    [InlineData("2026-12-22", "2026-12-23")] // martes → miércoles
    [InlineData("2026-12-24", "2026-12-28")] // jueves → el lunes siguiente
    [InlineData("2026-12-27", "2026-12-28")] // domingo → lunes
    public void ProximoReparto_es_el_primer_dia_de_ruta_desde_la_fecha(string desde, string esperado)
    {
        var z = Zona(1, 3);

        z.ProximoReparto(DateOnly.Parse(desde, System.Globalization.CultureInfo.InvariantCulture))
            .Should().Be(DateOnly.Parse(esperado, System.Globalization.CultureInfo.InvariantCulture));
    }

    [Fact]
    public void ProximoReparto_entiende_el_domingo_y_es_nulo_sin_dias()
    {
        Zona(7).ProximoReparto(new DateOnly(2026, 12, 21)).Should().Be(new DateOnly(2026, 12, 27));
        Zona().ProximoReparto(new DateOnly(2026, 12, 21)).Should().BeNull();
    }

    [Fact]
    public void DiasEnTexto_enumera_los_dias_en_castellano()
    {
        Zona(5).DiasEnTexto().Should().Be("viernes");
        Zona(1, 5).DiasEnTexto().Should().Be("lunes y viernes");
        Zona(6, 1, 3).DiasEnTexto().Should().Be("lunes, miércoles y sábado");
    }

    [Fact]
    public void DiaIso_va_de_lunes_1_a_domingo_7()
    {
        ZonaReparto.DiaIso(new DateOnly(2026, 12, 21)).Should().Be(1);
        ZonaReparto.DiaIso(new DateOnly(2026, 12, 27)).Should().Be(7);
    }

    [Fact]
    public void Una_direccion_de_envio_va_en_una_zona_y_otra_de_otro_uso_no()
    {
        var zona = Guid.NewGuid();
        var envio = DireccionSujeto.Crear(Grupo, Guid.NewGuid(), UsoDireccion.Envio, "Tienda", Direccion.Crear("C/ Mayor 1", "44600", "Alcañiz", "Teruel"), false, Reloj).Valor;
        var fiscal = DireccionSujeto.Crear(Grupo, Guid.NewGuid(), UsoDireccion.Fiscal, null, Direccion.Crear("C/ Mayor 1", "44600", "Alcañiz", "Teruel"), false, Reloj).Valor;

        envio.AsignarZona(zona, Reloj).EsCorrecto.Should().BeTrue();
        envio.ZonaRepartoId.Should().Be(zona);
        fiscal.AsignarZona(zona, Reloj).Error.Codigo.Should().Be("direccion.zona_solo_envio");
        fiscal.ZonaRepartoId.Should().BeNull();
        fiscal.AsignarZona(Guid.Empty, Reloj).EsCorrecto.Should().BeTrue();
    }

    [Fact]
    public void Si_la_direccion_deja_de_ser_de_envio_sale_de_su_zona()
    {
        var d = DireccionSujeto.Crear(Grupo, Guid.NewGuid(), UsoDireccion.Envio, "Tienda", Direccion.Crear("C/ Mayor 1", "44600", "Alcañiz", "Teruel"), false, Reloj).Valor;
        d.AsignarZona(Guid.NewGuid(), Reloj);

        d.Actualizar(UsoDireccion.Facturacion, "Tienda", Direccion.Crear("C/ Mayor 1", "44600", "Alcañiz", "Teruel"), false, Reloj).EsCorrecto.Should().BeTrue();

        d.ZonaRepartoId.Should().BeNull();
    }
}
