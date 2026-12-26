using AlxorCore.Nucleo.Resultados;
using AlxorCore.Recepcion.Aplicacion;
using AlxorCore.Recepcion.Dominio;
using FluentAssertions;
using Xunit;
using static AlxorCore.Recepcion.Tests.DoblesDeRecepcion;

namespace AlxorCore.Recepcion.Tests;

public sealed class BuzonDeFacturasTests
{
    private readonly DoblesDeRecepcion _d = new();

    private BuzonComando Datos(string servidor = "imap.correo.es", string? clave = "secreta") => new(servidor, 993, SeguridadBuzon.Ssl, "facturas@empresa.es", clave, null, "Procesadas", 15, true, _d.Ana);

    private static CorreoEntrante Correo(long numero, string factura) => new("admin@plasticos.es", "Factura", default, [new FicheroEntrante($"{factura}.pdf", Pdf($"Factura nº {factura}\nTotal factura 121,00 €\n100,00 21,00"))], 1, numero);

    [Fact]
    public async Task La_contrasena_se_guarda_cifrada_y_no_se_devuelve()
    {
        var r = await _d.Configuracion.GuardarAsync(Empresa, Datos());

        (r.Valor.ConClave, r.Valor.Carpeta, r.Valor.Responsable).Should().Be((true, "INBOX", "Ana"));
        _d.Buzon!.ClaveCifrada.Should().Equal(_d.Cifrar("secreta"u8.ToArray()));
    }

    [Fact]
    public async Task Sin_indicar_la_contrasena_se_conserva_salvo_que_cambie_el_servidor()
    {
        await _d.Configuracion.GuardarAsync(Empresa, Datos());

        (await _d.Configuracion.GuardarAsync(Empresa, Datos(clave: null))).EsCorrecto.Should().BeTrue();
        (await _d.Configuracion.GuardarAsync(Empresa, Datos("otro.servidor.es", null))).Error.Codigo.Should().Be("buzon.clave");
        (await _d.Configuracion.ProbarAsync(Empresa, Datos("otro.servidor.es", null))).Error.Codigo.Should().Be("buzon.clave", "la contraseña guardada no se envía a otro servidor");
        _d.Conexiones.Should().BeEmpty();
        (await _d.Configuracion.ProbarAsync(Empresa, Datos(clave: null))).EsCorrecto.Should().BeTrue();
        _d.Conexiones.Should().ContainSingle(c => c.Clave == "secreta");
    }

    [Theory]
    [InlineData("", 993, "u", 15, "buzon.servidor")]
    [InlineData("imap.correo.es", 0, "u", 15, "buzon.puerto")]
    [InlineData("imap.correo.es", 993, " ", 15, "buzon.usuario")]
    [InlineData("imap.correo.es", 993, "u", 0, "buzon.intervalo")]
    public async Task Los_datos_del_buzon_se_comprueban(string servidor, int puerto, string usuario, int intervalo, string codigo) =>
        (await _d.Configuracion.GuardarAsync(Empresa, Datos() with { Servidor = servidor, Puerto = puerto, Usuario = usuario, IntervaloMinutos = intervalo })).Error.Codigo.Should().Be(codigo);

    [Fact]
    public async Task Revisar_recoge_los_correos_nuevos_guarda_cada_uno_y_avisa_al_responsable()
    {
        await _d.Configuracion.GuardarAsync(Empresa, Datos());
        _d.Correos.AddRange([Correo(5, "F-5"), Correo(6, "F-6")]);
        var antes = _d.Guardados;

        var r = await _d.Revisar().EjecutarAsync(Empresa);

        (r.Valor.Correos, r.Valor.Altas).Should().Be((2, 2));
        (_d.Guardados - antes).Should().Be(3, "cada correo se guarda antes de darlo por leído, y al final el estado del buzón");
        (_d.Buzon!.UltimoCorreo, _d.Buzon.UltimoError).Should().Be((6, null));
        _d.Avisos.Should().ContainSingle(a => a.Asunto == "2 facturas recibidas" && a.Mensaje.Contains("F-6") && !a.Urgente);

        // La siguiente vez no hay nada nuevo.
        (await _d.Revisar().EjecutarAsync(Empresa)).Valor.Correos.Should().Be(0);
        _d.Avisos.Should().HaveCount(1);
    }

    [Fact]
    public async Task Si_falla_a_medias_continua_donde_se_quedo()
    {
        await _d.Configuracion.GuardarAsync(Empresa, Datos());
        _d.Correos.Add(Correo(5, "F-5"));
        _d.FalloDelCorreo = Error.Conflicto("buzon.conexion", "Se ha cortado la conexión.");

        (await _d.Revisar().EjecutarAsync(Empresa)).EsFallo.Should().BeTrue();
        (_d.Facturas.Count, _d.Buzon!.UltimoCorreo, _d.Buzon.UltimoError).Should().Be((1, 5L, "Se ha cortado la conexión."));

        _d.FalloDelCorreo = null;
        _d.Correos.Add(Correo(6, "F-6"));
        (await _d.Revisar().EjecutarAsync(Empresa)).Valor.Altas.Should().Be(1);
        _d.Facturas.Should().HaveCount(2);
    }

    [Fact]
    public async Task Avisa_una_vez_cuando_falla_tres_veces_seguidas()
    {
        await _d.Configuracion.GuardarAsync(Empresa, Datos());
        _d.FalloDelCorreo = Error.Conflicto("buzon.conexion", "El servidor no responde.");

        for (var i = 0; i < 5; i++)
        {
            await _d.Revisar().EjecutarAsync(Empresa);
        }

        _d.Avisos.Should().ContainSingle(a => a.Urgente && a.Mensaje.Contains("El servidor no responde."));
    }

    [Fact]
    public async Task Se_revisa_con_su_intervalo_y_no_si_esta_desactivado()
    {
        await _d.Configuracion.GuardarAsync(Empresa, Datos());
        var ahora = new DateTimeOffset(2026, 12, 26, 10, 0, 0, TimeSpan.Zero);
        _d.Buzon!.TocaRevisar(ahora).Should().BeTrue();
        await _d.Revisar(ahora).EjecutarAsync(Empresa);
        _d.Buzon.TocaRevisar(ahora.AddMinutes(14)).Should().BeFalse();
        _d.Buzon.TocaRevisar(ahora.AddMinutes(15)).Should().BeTrue();

        await _d.Configuracion.GuardarAsync(Empresa, Datos() with { Activo = false });
        _d.Buzon.TocaRevisar(ahora.AddDays(1)).Should().BeFalse();
    }

    [Fact]
    public async Task Al_cambiar_de_buzon_se_empieza_de_nuevo()
    {
        await _d.Configuracion.GuardarAsync(Empresa, Datos());
        _d.Correos.Add(Correo(5, "F-5"));
        await _d.Revisar().EjecutarAsync(Empresa);

        await _d.Configuracion.GuardarAsync(Empresa, Datos() with { IntervaloMinutos = 5 });
        _d.Buzon!.UltimoCorreo.Should().Be(5);
        await _d.Configuracion.GuardarAsync(Empresa, Datos() with { Carpeta = "Facturas" });
        _d.Buzon.UltimoCorreo.Should().BeNull();
    }

    [Fact]
    public async Task Sin_buzon_no_hay_nada_que_revisar() => (await _d.Revisar().EjecutarAsync(Empresa)).Error.Codigo.Should().Be("buzon.sin_configurar");
}
