using AlxorCore.Nucleo.Comun;
using AlxorCore.Nucleo.Tiempo;
using AlxorCore.Terceros.Dominio;
using FluentAssertions;
using Xunit;

namespace AlxorCore.Terceros.Tests;

public sealed class RelojFijo : IReloj
{
    public DateTimeOffset AhoraUtc { get; init; } = new(2026, 1, 1, 12, 0, 0, TimeSpan.Zero);
}

public class ClienteTests
{
    private static readonly IReloj Reloj = new RelojFijo();
    private static readonly Guid Empresa = Guid.NewGuid();

    [Fact]
    public void Crear_cliente_valido_emite_evento_y_queda_activo()
    {
        var cliente = Cliente.Crear(Empresa, "Cliente SL", "B12345674", "info@cliente.es", Direccion.Vacia, 15m, Reloj);

        cliente.EsCorrecto.Should().BeTrue();
        cliente.Valor.Activo.Should().BeTrue();
        cliente.Valor.PorcentajeIrpfDefecto.Should().Be(15m);
        cliente.Valor.GrupoId.Should().Be(Empresa);
        cliente.Valor.EventosDominio.Should().ContainSingle(e => e is ClienteCreado);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData(null)]
    public void Crear_rechaza_nombre_vacio(string? nombre)
    {
        Cliente.Crear(Empresa, nombre, null, null, Direccion.Vacia, 0m, Reloj).EsFallo.Should().BeTrue();
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(61)]
    public void Crear_rechaza_irpf_fuera_de_rango(decimal irpf)
    {
        Cliente.Crear(Empresa, "Cliente", null, null, Direccion.Vacia, irpf, Reloj).EsFallo.Should().BeTrue();
    }

    [Fact]
    public void Actualizar_cambia_los_datos()
    {
        var cliente = Cliente.Crear(Empresa, "Antiguo", null, null, Direccion.Vacia, 0m, Reloj).Valor;

        var r = cliente.Actualizar("Nuevo Nombre", "12345678Z", "nuevo@x.es", Direccion.Crear("Calle 1", "28001", "Madrid", "Madrid"), 7m, Reloj);

        r.EsCorrecto.Should().BeTrue();
        cliente.Nombre.Should().Be("Nuevo Nombre");
        cliente.PorcentajeIrpfDefecto.Should().Be(7m);
        cliente.Direccion.Poblacion.Should().Be("Madrid");
    }

    [Fact]
    public void Desactivar_marca_inactivo()
    {
        var cliente = Cliente.Crear(Empresa, "Cliente", null, null, Direccion.Vacia, 0m, Reloj).Valor;
        cliente.Desactivar(Reloj);
        cliente.Activo.Should().BeFalse();
        cliente.FechaBaja.Should().Be(Reloj.AhoraUtc);
    }

    [Fact]
    public void Reactivar_vuelve_a_dar_de_alta_y_anota_la_modificacion()
    {
        var cliente = Cliente.Crear(Empresa, "Cliente", null, null, Direccion.Vacia, 0m, Reloj).Valor;
        cliente.Desactivar(Reloj);

        cliente.Reactivar(Reloj);

        cliente.Activo.Should().BeTrue();
        cliente.FechaBaja.Should().BeNull();
        cliente.ActualizadoEn.Should().Be(Reloj.AhoraUtc);
    }

    [Fact]
    public void Centros_dir3_completos_para_administracion_publica()
    {
        var cliente = Cliente.Crear(Empresa, "Ayuntamiento", "P2800000H", null, Direccion.Vacia, 0m, Reloj).Valor;

        cliente.EstablecerCentrosDir3(true, "l01280796", "LA0002982", "GE0010034");

        cliente.EsAdministracionPublica.Should().BeTrue();
        cliente.Dir3OficinaContable.Should().Be("L01280796"); // se normaliza a mayúsculas
        cliente.CentrosDir3Completos.Should().BeTrue();
    }

    [Fact]
    public void Desmarcar_administracion_publica_limpia_los_centros()
    {
        var cliente = Cliente.Crear(Empresa, "Ayuntamiento", "P2800000H", null, Direccion.Vacia, 0m, Reloj).Valor;
        cliente.EstablecerCentrosDir3(true, "L01280796", "LA0002982", "GE0010034");

        cliente.EstablecerCentrosDir3(false, "x", "y", "z");

        cliente.EsAdministracionPublica.Should().BeFalse();
        cliente.Dir3OficinaContable.Should().BeNull();
        cliente.CentrosDir3Completos.Should().BeFalse();
    }

    [Fact]
    public void Administracion_publica_sin_todos_los_centros_se_rechaza()
    {
        var cliente = Cliente.Crear(Empresa, "Ayuntamiento", "P2800000H", null, Direccion.Vacia, 0m, Reloj).Valor;

        var r = cliente.EstablecerCentrosDir3(true, "L01280796", null, null);

        r.EsFallo.Should().BeTrue();
        r.Error.Codigo.Should().Be("cliente.dir3_incompleto");
        cliente.EsAdministracionPublica.Should().BeFalse();
        cliente.CentrosDir3Completos.Should().BeFalse();
    }
}

public class CodigoTerceroTests
{
    private static readonly IReloj Reloj = new RelojFijo();
    private static readonly Guid Grupo = Guid.NewGuid();

    [Theory]
    [InlineData("1", "1")]
    [InlineData("0001", "1")]
    [InlineData("  00042  ", "42")]
    [InlineData("C-430-7", "4307")]
    [InlineData("000", null)]
    [InlineData("abc", null)]
    [InlineData("", null)]
    [InlineData(null, null)]
    public void Normaliza_el_codigo_a_su_forma_canonica(string? entrada, string? esperado) =>
        Cliente.NormalizarCodigo(entrada).Should().Be(esperado);

    [Fact]
    public void Establecer_codigo_en_cliente_lo_normaliza()
    {
        var cliente = Cliente.Crear(Grupo, "Cliente SL", null, null, Direccion.Vacia, 0m, Reloj).Valor;
        cliente.EstablecerCodigo("0007");
        cliente.Codigo.Should().Be("7");
    }

    [Fact]
    public void Establecer_codigo_en_proveedor_lo_normaliza()
    {
        var proveedor = Proveedor.Crear(Grupo, "Proveedor SL", null, null, Direccion.Vacia, 0m, FormaPago.NoIndicada, Reloj).Valor;
        proveedor.EstablecerCodigo("00013");
        proveedor.Codigo.Should().Be("13");
    }
}
