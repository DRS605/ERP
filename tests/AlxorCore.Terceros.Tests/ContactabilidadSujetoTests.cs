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

    [Fact]
    public void Direccion_de_envio_con_quien_recibe_telefono_e_instrucciones()
    {
        var d = DireccionSujeto.Crear(Grupo, Suj, UsoDireccion.Envio, "Almacén El Ejido", Direccion.Crear("Ctra. de Almerimar km 2", "04 711", "El Ejido", null), true, Reloj,
            contacto: "Luis (muelle 3)", telefono: "950 48 12 12", observaciones: "Descarga de 7:00 a 14:00");
        d.EsCorrecto.Should().BeTrue();
        d.Valor.Direccion.CodigoPostal.Should().Be("04711");
        d.Valor.Direccion.Provincia.Should().Be("Almería");
        d.Valor.Contacto.Should().Be("Luis (muelle 3)");
        d.Valor.Telefono.Should().Be("950 48 12 12");
        d.Valor.Observaciones.Should().Be("Descarga de 7:00 a 14:00");
        d.Valor.Resumen().Should().Be("Almacén El Ejido — Ctra. de Almerimar km 2, 04711 El Ejido (Almería)");
    }

    [Fact]
    public void Direccion_rechaza_cp_inexistente_telefono_malo_o_vacia_y_dice_cual()
    {
        var cp = DireccionSujeto.Crear(Grupo, Suj, UsoDireccion.Envio, "Tienda", Direccion.Crear("C/ Mayor 1", "99999", "X", null), false, Reloj);
        cp.Error.Codigo.Should().Be("direccion.cp_invalido");
        cp.Error.Mensaje.Should().StartWith("Dirección «Tienda»: El código postal «99999»");

        DireccionSujeto.Crear(Grupo, Suj, UsoDireccion.Envio, null, Direccion.Crear("C/ Mayor 1", "04001", "Almería", null), false, Reloj, telefono: "sin teléfono")
            .Error.Codigo.Should().Be("contacto.telefono_invalido");
        DireccionSujeto.Crear(Grupo, Suj, UsoDireccion.Envio, null, Direccion.Vacia, false, Reloj).Error.Codigo.Should().Be("direccion.vacia");
        DireccionSujeto.Crear(Grupo, Suj, (UsoDireccion)99, null, Direccion.Crear("C/ Mayor 1", null, "Almería", null), false, Reloj).Error.Codigo.Should().Be("direccion.uso_invalido");
    }

    [Fact]
    public void Direccion_antigua_con_cp_incorrecto_se_puede_editar_sin_tocar_el_cp()
    {
        var d = DireccionSujeto.Crear(Grupo, Suj, UsoDireccion.Envio, null, Direccion.Crear("C/ Mayor 1", "04001", "Almería", null), false, Reloj).Valor;
        // Simula un dato antiguo: se cambia a un CP inexistente → falla; uno válido → pasa.
        d.Actualizar(UsoDireccion.Envio, null, Direccion.Crear("C/ Mayor 1", "99001", "Almería", null), false, Reloj).EsFallo.Should().BeTrue();
        d.Actualizar(UsoDireccion.Envio, "Nave 2", Direccion.Crear("C/ Mayor 1", "04001", "Almería", null), true, Reloj, observaciones: "Llamar antes").EsCorrecto.Should().BeTrue();
        d.Nombre.Should().Be("Nave 2");
        d.Predeterminada.Should().BeTrue();
        d.QuitarPredeterminada(Reloj);
        d.Predeterminada.Should().BeFalse();
    }

    [Fact]
    public void Contacto_con_departamento_notas_y_formatos_validados()
    {
        var c = ContactoSujeto.Crear(Grupo, Suj, "Ana García", "Jefa de compras", "950 11 22 33", "+34 600 11 22 33", "Ana@Cliente.ES", true, Reloj,
            departamento: "Compras", notas: "Mejor por la mañana");
        c.EsCorrecto.Should().BeTrue();
        c.Valor.Email.Should().Be("Ana@cliente.es");
        c.Valor.Departamento.Should().Be("Compras");
        c.Valor.Notas.Should().Be("Mejor por la mañana");

        var mal = ContactoSujeto.Crear(Grupo, Suj, "Pepe", null, null, null, "pepe@", false, Reloj);
        mal.Error.Codigo.Should().Be("contacto.email_invalido");
        mal.Error.Mensaje.Should().StartWith("Persona de contacto «Pepe»: el email «pepe@»");
        ContactoSujeto.Crear(Grupo, Suj, "Pepe", null, "123", null, null, false, Reloj).Error.Codigo.Should().Be("contacto.telefono_invalido");

        c.Valor.QuitarPrincipal(Reloj);
        c.Valor.Principal.Should().BeFalse();
    }

    [Fact]
    public void Email_con_uso_valida_formato_y_uso()
    {
        var e = EmailSujeto.Crear(Grupo, Suj, " facturas@Cliente.es ", UsoCorreo.Facturas, "Administración", Reloj);
        e.EsCorrecto.Should().BeTrue();
        e.Valor.Email.Should().Be("facturas@cliente.es");
        e.Valor.Coincide("FACTURAS@cliente.es", UsoCorreo.Facturas).Should().BeTrue();
        e.Valor.Coincide("facturas@cliente.es", UsoCorreo.Pedidos).Should().BeFalse();

        EmailSujeto.Crear(Grupo, Suj, "facturas", UsoCorreo.Facturas, null, Reloj).Error.Codigo.Should().Be("contacto.email_invalido");
        EmailSujeto.Crear(Grupo, Suj, " ", UsoCorreo.Facturas, null, Reloj).Error.Codigo.Should().Be("contacto.email_vacio");
        EmailSujeto.Crear(Grupo, Suj, "a@b.es", (UsoCorreo)42, null, Reloj).Error.Codigo.Should().Be("contacto.email_uso_invalido");
        EmailSujeto.Crear(Grupo, Guid.Empty, "a@b.es", UsoCorreo.General, null, Reloj).EsFallo.Should().BeTrue();

        e.Valor.Actualizar("pedidos@cliente.es", UsoCorreo.Pedidos, null, Reloj).EsCorrecto.Should().BeTrue();
        e.Valor.Uso.Should().Be(UsoCorreo.Pedidos);
        e.Valor.Descripcion.Should().BeNull();
    }
}
