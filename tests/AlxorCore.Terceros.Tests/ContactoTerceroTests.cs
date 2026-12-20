using AlxorCore.Nucleo.Comun;
using AlxorCore.Nucleo.Tiempo;
using AlxorCore.Terceros.Aplicacion;
using AlxorCore.Terceros.Dominio;
using FluentAssertions;
using Xunit;

namespace AlxorCore.Terceros.Tests;

/// <summary>Medios de contacto del sujeto, email y domicilio de cada ficha, y a quién se envían los documentos.</summary>
public class ContactoTerceroTests
{
    private static readonly IReloj Reloj = new RelojFijo();
    private static readonly Guid Grupo = Guid.NewGuid();
    private static readonly Guid Suj = Guid.NewGuid();

    private static Sujeto NuevoSujeto() =>
        Sujeto.Crear(Grupo, TipoSujeto.Juridica, TipoIdentificadorFiscal.Nif, "B12345674", "Cliente SL", null, null, Reloj).Valor;

    [Fact]
    public void El_sujeto_guarda_telefonos_y_web_validados()
    {
        var s = NuevoSujeto();
        s.EstablecerMediosContacto(" 950 11  22 33 ", "600112233", null, "www.cliente.es", Reloj).EsCorrecto.Should().BeTrue();
        s.Telefono.Should().Be("950 11 22 33");
        s.Movil.Should().Be("600112233");
        s.Fax.Should().BeNull();
        s.Web.Should().Be("https://www.cliente.es");
    }

    [Fact]
    public void Si_un_medio_es_incorrecto_el_sujeto_no_cambia()
    {
        var s = NuevoSujeto();
        s.EstablecerMediosContacto("950112233", null, null, null, Reloj);
        var r = s.EstablecerMediosContacto("950999999", null, "fax", null, Reloj);
        r.Error.Mensaje.Should().StartWith("El fax «fax»");
        s.Telefono.Should().Be("950112233");
        s.EstablecerMediosContacto(null, null, null, "cliente", Reloj).Error.Codigo.Should().Be("contacto.web_invalida");
    }

    [Fact]
    public void El_cliente_no_se_da_de_alta_con_un_email_o_cp_incorrecto()
    {
        Cliente.Crear(Grupo, "Cliente SL", null, "facturas@cliente", Direccion.Vacia, 0, Reloj).Error.Mensaje
            .Should().StartWith("El email de facturación «facturas@cliente» no es válido");
        Cliente.Crear(Grupo, "Cliente SL", null, null, Direccion.Crear("C/ Mayor", "00100", "X", null), 0, Reloj).Error.Codigo
            .Should().Be("direccion.cp_invalido");

        var ok = Cliente.Crear(Grupo, "Cliente SL", null, " Facturas@Cliente.ES ", Direccion.Crear("C/ Mayor", "04700", "El Ejido", null), 0, Reloj).Valor;
        ok.Email.Should().Be("Facturas@cliente.es");
        ok.Direccion.Provincia.Should().Be("Almería");
    }

    [Fact]
    public void Una_ficha_antigua_con_datos_incorrectos_se_edita_sin_tocarlos()
    {
        var p = Proveedor.Crear(Grupo, "Proveedor SL", null, null, Direccion.Crear("C/ Mayor", "04700", "El Ejido", null), 0, FormaPago.Transferencia, Reloj).Valor;
        // Cambiar a un CP o email incorrecto se rechaza…
        p.Actualizar("Proveedor SL", null, "malo", p.Direccion, 0, FormaPago.Transferencia, Reloj).EsFallo.Should().BeTrue();
        p.Actualizar("Proveedor SL", null, null, Direccion.Crear("C/ Mayor", "0470", "El Ejido", null), 0, FormaPago.Transferencia, Reloj).EsFallo.Should().BeTrue();
        // …y cambiar otra cosa con el mismo CP, no.
        p.Actualizar("Proveedor Nuevo SL", null, "compras@proveedor.es", Direccion.Crear("C/ Nueva 3", "04700", "El Ejido", "Almería"), 0, FormaPago.Transferencia, Reloj)
            .EsCorrecto.Should().BeTrue();
        p.Nombre.Should().Be("Proveedor Nuevo SL");

        var a = Agricultor.Crear(Grupo, "Agricultor", null, "agricultor@correo", Direccion.Vacia, 0, Reloj);
        a.EsFallo.Should().BeTrue();
    }

    private static EmailSujeto Email(string email, UsoCorreo uso, string? descripcion = null) =>
        EmailSujeto.Crear(Grupo, Suj, email, uso, descripcion, Reloj).Valor;

    private static ContactoSujeto Persona(string nombre, string? email, bool principal) =>
        ContactoSujeto.Crear(Grupo, Suj, nombre, null, null, null, email, principal, Reloj).Valor;

    [Fact]
    public void Facturas_van_al_email_de_la_ficha_y_a_los_de_facturas()
    {
        var emails = new[] { Email("info@cliente.es", UsoCorreo.General), Email("admin@cliente.es", UsoCorreo.Facturas, "Administración"), Email("almacen@cliente.es", UsoCorreo.Albaranes) };
        var lista = DestinatariosTercero.Ordenar("plataforma@cliente.es", "Ficha", emails, [Persona("Ana", "ana@cliente.es", true)], UsoCorreo.Facturas);

        lista.Where(d => d.Recomendado).Select(d => d.Email).Should().Equal("plataforma@cliente.es", "admin@cliente.es");
        lista.Select(d => d.Email).Should().Equal("plataforma@cliente.es", "admin@cliente.es", "info@cliente.es", "ana@cliente.es", "almacen@cliente.es");
        lista[1].Nombre.Should().Be("Administración");
        lista[1].Origen.Should().Be("Email de facturas");
    }

    [Fact]
    public void Cada_documento_va_a_su_email_y_si_no_hay_al_general()
    {
        var emails = new[] { Email("info@cliente.es", UsoCorreo.General), Email("almacen@cliente.es", UsoCorreo.Albaranes), Email("logistica@cliente.es", UsoCorreo.Albaranes) };

        DestinatariosTercero.Ordenar("plataforma@cliente.es", "Ficha", emails, [], UsoCorreo.Albaranes)
            .Where(d => d.Recomendado).Select(d => d.Email).Should().Equal("almacen@cliente.es", "logistica@cliente.es");
        DestinatariosTercero.Ordenar("plataforma@cliente.es", "Ficha", emails, [], UsoCorreo.Presupuestos)
            .Where(d => d.Recomendado).Select(d => d.Email).Should().Equal("info@cliente.es", "plataforma@cliente.es");
    }

    [Fact]
    public void Sin_emails_se_recomienda_el_contacto_principal_y_sin_nada_no_hay_recomendados()
    {
        var personas = new[] { Persona("Luis", "luis@cliente.es", false), Persona("Ana", "ana@cliente.es", true), Persona("Sin email", null, false) };
        var lista = DestinatariosTercero.Ordenar(null, "Ficha", [], personas, UsoCorreo.Pedidos);
        lista.Where(d => d.Recomendado).Select(d => d.Email).Should().Equal("ana@cliente.es");
        lista.Select(d => d.Email).Should().Equal("ana@cliente.es", "luis@cliente.es");
        lista[0].Origen.Should().Be("Persona de contacto principal");

        DestinatariosTercero.Ordenar(null, "Ficha", [], [], UsoCorreo.Pedidos).Should().BeEmpty();
    }

    [Fact]
    public void Un_email_repetido_aparece_una_sola_vez()
    {
        var emails = new[] { Email("admin@cliente.es", UsoCorreo.Facturas), Email("admin@cliente.es", UsoCorreo.General) };
        var lista = DestinatariosTercero.Ordenar("ADMIN@cliente.es", "Ficha", emails, [Persona("Ana", "admin@cliente.es", true)], UsoCorreo.Facturas);
        lista.Should().ContainSingle();
        lista[0].Recomendado.Should().BeTrue();
    }
}
