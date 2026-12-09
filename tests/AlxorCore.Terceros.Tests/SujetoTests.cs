using AlxorCore.Nucleo.Comun;
using AlxorCore.Nucleo.Tiempo;
using AlxorCore.Terceros.Dominio;
using FluentAssertions;
using Xunit;

namespace AlxorCore.Terceros.Tests;

public class SujetoTests
{
    private static readonly IReloj Reloj = new RelojFijo();
    private static readonly Guid Grupo = Guid.NewGuid();

    [Fact]
    public void Crear_sujeto_juridico_valido_emite_evento_y_normaliza_identificador()
    {
        var sujeto = Sujeto.Crear(Grupo, TipoSujeto.Juridica, TipoIdentificadorFiscal.Nif, " b-1234 5674 ", "Cliente SL", null, null, Reloj);

        sujeto.EsCorrecto.Should().BeTrue();
        sujeto.Valor.Activo.Should().BeTrue();
        sujeto.Valor.Identificador.Should().Be("B12345674");
        sujeto.Valor.NombreCompleto.Should().Be("Cliente SL");
        sujeto.Valor.GrupoId.Should().Be(Grupo);
        sujeto.Valor.EventosDominio.Should().ContainSingle(e => e is SujetoCreado);
    }

    [Fact]
    public void NombreCompleto_de_persona_fisica_concatena_nombre_y_apellidos()
    {
        var sujeto = Sujeto.Crear(Grupo, TipoSujeto.Fisica, TipoIdentificadorFiscal.Nif, "12345678Z", "Ana", "García", "López", Reloj);

        sujeto.EsCorrecto.Should().BeTrue();
        sujeto.Valor.NombreCompleto.Should().Be("Ana García López");
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData(null)]
    public void Crear_rechaza_nombre_vacio(string? nombre)
    {
        Sujeto.Crear(Grupo, TipoSujeto.Juridica, TipoIdentificadorFiscal.Nif, "B12345674", nombre, null, null, Reloj)
            .EsFallo.Should().BeTrue();
    }

    [Fact]
    public void Crear_rechaza_identificador_vacio_cuando_hay_tipo()
    {
        var r = Sujeto.Crear(Grupo, TipoSujeto.Juridica, TipoIdentificadorFiscal.Nif, "  ", "Cliente SL", null, null, Reloj);
        r.EsFallo.Should().BeTrue();
        r.Error.Codigo.Should().Be("sujeto.identificador_vacio");
    }

    [Fact]
    public void Crear_rechaza_identificador_sin_clase()
    {
        var r = Sujeto.Crear(Grupo, TipoSujeto.Juridica, TipoIdentificadorFiscal.SinIdentificar, "B12345674", "Cliente SL", null, null, Reloj);
        r.EsFallo.Should().BeTrue();
        r.Error.Codigo.Should().Be("sujeto.identificador_sin_tipo");
    }

    [Fact]
    public void Sujeto_con_nif_iva_es_intracomunitario()
    {
        var sujeto = Sujeto.Crear(Grupo, TipoSujeto.Juridica, TipoIdentificadorFiscal.NifIva, "DE123456789", "Muster GmbH", null, null, Reloj, "DE");
        sujeto.Valor.EsIntracomunitario.Should().BeTrue();
        sujeto.Valor.PaisEmisor.Should().Be("DE");
    }

    [Fact]
    public void Consumidor_final_sin_identificar_es_valido()
    {
        var sujeto = Sujeto.Crear(Grupo, TipoSujeto.Fisica, TipoIdentificadorFiscal.SinIdentificar, null, "Consumidor final", null, null, Reloj);
        sujeto.EsCorrecto.Should().BeTrue();
        sujeto.Valor.Identificador.Should().BeNull();
    }

    [Fact]
    public void Cliente_se_vincula_y_desvincula_de_un_sujeto()
    {
        var cliente = Cliente.Crear(Grupo, "Cliente SL", "B12345674", null, Direccion.Vacia, 0m, Reloj).Valor;
        var sujetoId = Guid.NewGuid();

        cliente.VincularSujeto(sujetoId);
        cliente.SujetoId.Should().Be(sujetoId);

        cliente.VincularSujeto(null);
        cliente.SujetoId.Should().BeNull();

        cliente.VincularSujeto(Guid.Empty);
        cliente.SujetoId.Should().BeNull();
    }

    [Fact]
    public void Proveedor_se_vincula_a_un_sujeto()
    {
        var proveedor = Proveedor.Crear(Grupo, "Proveedor SL", "B12345674", null, Direccion.Vacia, 0m, FormaPago.Transferencia, Reloj).Valor;
        var sujetoId = Guid.NewGuid();

        proveedor.VincularSujeto(sujetoId);
        proveedor.SujetoId.Should().Be(sujetoId);
    }
}
