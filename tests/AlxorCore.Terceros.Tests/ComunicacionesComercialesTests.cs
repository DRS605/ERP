using AlxorCore.Nucleo.Tiempo;
using AlxorCore.Terceros.Aplicacion;
using AlxorCore.Terceros.Dominio;
using FluentAssertions;
using Xunit;

namespace AlxorCore.Terceros.Tests;

/// <summary>Consentimiento de comunicaciones comerciales del sujeto (art. 21 LSSI).</summary>
public class ComunicacionesComercialesTests
{
    private static readonly RelojFijo Reloj = new(); // 01/01/2026
    private static readonly DateOnly Hoy = new(2026, 1, 1);

    private static Sujeto Nuevo() =>
        Sujeto.Crear(Guid.NewGuid(), TipoSujeto.Juridica, TipoIdentificadorFiscal.Nif, "B12345674", "Cliente SL", null, null, Reloj).Valor;

    [Fact]
    public void Un_sujeto_nuevo_no_indica_nada()
    {
        var s = Nuevo();
        s.Comunicaciones.Should().Be(ComunicacionesComerciales.SinIndicar);
        s.FechaComunicaciones.Should().BeNull();
        s.OrigenComunicaciones.Should().BeNull();
    }

    [Fact]
    public void Aceptar_guarda_la_fecha_y_el_origen()
    {
        var s = Nuevo();
        var r = s.RegistrarComunicaciones(ComunicacionesComerciales.Acepta, new DateOnly(2025, 3, 12), "  Formulario web ", Reloj);

        r.EsCorrecto.Should().BeTrue();
        s.Comunicaciones.Should().Be(ComunicacionesComerciales.Acepta);
        s.FechaComunicaciones.Should().Be(new DateOnly(2025, 3, 12));
        s.OrigenComunicaciones.Should().Be("Formulario web");
        s.ActualizadoEn.Should().Be(Reloj.AhoraUtc);
    }

    [Fact]
    public void Sin_fecha_toma_la_de_hoy_al_cambiar_y_conserva_la_que_habia_si_no_cambia()
    {
        var s = Nuevo();
        s.RegistrarComunicaciones(ComunicacionesComerciales.Acepta, null, null, Reloj).EsCorrecto.Should().BeTrue();
        s.FechaComunicaciones.Should().Be(Hoy);

        var otro = Nuevo();
        otro.RegistrarComunicaciones(ComunicacionesComerciales.Acepta, new DateOnly(2024, 5, 2), "Contrato", Reloj);
        // Misma decisión sin fecha (p. ej. solo se corrige el origen): la fecha no se mueve.
        otro.RegistrarComunicaciones(ComunicacionesComerciales.Acepta, null, "Contrato firmado", Reloj).EsCorrecto.Should().BeTrue();
        otro.FechaComunicaciones.Should().Be(new DateOnly(2024, 5, 2));
        otro.OrigenComunicaciones.Should().Be("Contrato firmado");

        // Se opone: la fecha pasa a ser la de hoy.
        otro.RegistrarComunicaciones(ComunicacionesComerciales.Rechaza, null, "Email del cliente", Reloj).EsCorrecto.Should().BeTrue();
        otro.Comunicaciones.Should().Be(ComunicacionesComerciales.Rechaza);
        otro.FechaComunicaciones.Should().Be(Hoy);
    }

    [Fact]
    public void Sin_indicar_borra_la_fecha_y_el_origen()
    {
        var s = Nuevo();
        s.RegistrarComunicaciones(ComunicacionesComerciales.Rechaza, new DateOnly(2025, 1, 10), "Llamada", Reloj);
        s.RegistrarComunicaciones(ComunicacionesComerciales.SinIndicar, new DateOnly(2025, 1, 10), "Llamada", Reloj).EsCorrecto.Should().BeTrue();

        s.Comunicaciones.Should().Be(ComunicacionesComerciales.SinIndicar);
        s.FechaComunicaciones.Should().BeNull();
        s.OrigenComunicaciones.Should().BeNull();
    }

    [Fact]
    public void Rechaza_fecha_futura_origen_largo_y_valor_desconocido_sin_tocar_nada()
    {
        var s = Nuevo();
        s.RegistrarComunicaciones(ComunicacionesComerciales.Acepta, new DateOnly(2025, 6, 1), "Web", Reloj);

        var futura = s.RegistrarComunicaciones(ComunicacionesComerciales.Rechaza, Hoy.AddDays(1), null, Reloj);
        futura.EsFallo.Should().BeTrue();
        futura.Error.Codigo.Should().Be("sujeto.comunicaciones_fecha_futura");

        var largo = s.RegistrarComunicaciones(ComunicacionesComerciales.Rechaza, null, new string('x', Sujeto.LongitudMaximaOrigenComunicaciones + 1), Reloj);
        largo.Error.Codigo.Should().Be("sujeto.comunicaciones_origen_largo");

        var raro = s.RegistrarComunicaciones((ComunicacionesComerciales)7, null, null, Reloj);
        raro.Error.Codigo.Should().Be("sujeto.comunicaciones_invalido");

        s.Comunicaciones.Should().Be(ComunicacionesComerciales.Acepta);
        s.FechaComunicaciones.Should().Be(new DateOnly(2025, 6, 1));
        s.OrigenComunicaciones.Should().Be("Web");
    }

    [Fact]
    public void Se_describe_para_la_ficha_y_los_impresos()
    {
        new ConsentimientoComunicaciones(ComunicacionesComerciales.Acepta, new DateOnly(2025, 3, 12), "Formulario web").Describir()
            .Should().Be("Acepta desde el 12/03/2025 (Formulario web)");
        new ConsentimientoComunicaciones(ComunicacionesComerciales.Rechaza, new DateOnly(2025, 3, 12)).Describir().Should().Be("No acepta desde el 12/03/2025");
        new ConsentimientoComunicaciones(ComunicacionesComerciales.SinIndicar).Describir().Should().Be("Sin indicar");
    }
}
