using AlxorCore.Nucleo.Comun;
using AlxorCore.Nucleo.Tiempo;
using AlxorCore.Terceros.Dominio;
using FluentAssertions;
using Xunit;

namespace AlxorCore.Terceros.Tests;

public class ContactabilidadSujetoTests
{
    private static readonly IReloj Reloj = new RelojFijo();
    private static readonly Guid Grupo = Guid.NewGuid();
    private static readonly Guid Suj = Guid.NewGuid();

    [Fact]
    public void Direccion_valida_se_crea()
    {
        var d = DireccionSujeto.Crear(Grupo, Suj, UsoDireccion.Envio, "Almacén central", Direccion.Crear("C/ Mayor 1", "44600", "Alcañiz", "Teruel"), true, Reloj);
        d.EsCorrecto.Should().BeTrue();
        d.Valor.Uso.Should().Be(UsoDireccion.Envio);
        d.Valor.Predeterminada.Should().BeTrue();
    }

    [Fact]
    public void Direccion_rechaza_sujeto_vacio()
    {
        DireccionSujeto.Crear(Grupo, Guid.Empty, UsoDireccion.Fiscal, null, Direccion.Vacia, false, Reloj).EsFallo.Should().BeTrue();
    }

    [Fact]
    public void Contacto_rechaza_nombre_vacio()
    {
        ContactoSujeto.Crear(Grupo, Suj, "  ", "Compras", "978111222", null, "a@b.es", false, Reloj).EsFallo.Should().BeTrue();
    }

    [Fact]
    public void Contacto_valido_se_crea()
    {
        var c = ContactoSujeto.Crear(Grupo, Suj, "Ana García", "Compras", "978111222", "600111222", "ana@cliente.es", true, Reloj);
        c.EsCorrecto.Should().BeTrue();
        c.Valor.Principal.Should().BeTrue();
    }

    [Fact]
    public void Cuenta_normaliza_iban_y_rechaza_corto()
    {
        var ok = CuentaBancariaSujeto.Crear(Grupo, Suj, "es76 2100 0418 4502 0005 1332", "caixesbbxxx", "Cliente SL", true, Reloj);
        ok.EsCorrecto.Should().BeTrue();
        ok.Valor.Iban.Should().Be("ES7621000418450200051332");
        ok.Valor.Bic.Should().Be("CAIXESBBXXX");

        CuentaBancariaSujeto.Crear(Grupo, Suj, "ES12", null, null, false, Reloj).EsFallo.Should().BeTrue();
        CuentaBancariaSujeto.Crear(Grupo, Suj, "  ", null, null, false, Reloj).EsFallo.Should().BeTrue();
    }
}
