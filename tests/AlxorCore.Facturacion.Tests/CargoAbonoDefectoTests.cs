using AlxorCore.Facturacion.Dominio;
using AlxorCore.Nucleo.Tiempo;
using FluentAssertions;
using Xunit;

namespace AlxorCore.Facturacion.Tests;

/// <summary>Pruebas de dominio del <b>cargo/abono por defecto</b> (incluida la cascada por ámbito).</summary>
public class CargoAbonoDefectoTests
{
    private static readonly IReloj Reloj = new RelojFijo();
    private static readonly Guid Empresa = Guid.NewGuid();
    private const AmbitoCargoAbono G = AmbitoCargoAbono.Global;

    [Fact]
    public void Crear_valido_queda_activo()
    {
        var r = CargoAbonoDefecto.Crear(Empresa, "Recargo financiero", 3m, "IVA21", porcentaje: true, esAbono: false, orden: 1, G, null, null, Reloj);
        r.EsCorrecto.Should().BeTrue();
        r.Valor.Activo.Should().BeTrue();
        r.Valor.Concepto.Should().Be("Recargo financiero");
        r.Valor.Ambito.Should().Be(AmbitoCargoAbono.Global);
    }

    [Fact]
    public void Concepto_e_iva_son_obligatorios()
    {
        CargoAbonoDefecto.Crear(Empresa, "  ", 10m, "IVA21", false, false, 0, G, null, null, Reloj).EsFallo.Should().BeTrue();
        CargoAbonoDefecto.Crear(Empresa, "Gastos", 10m, " ", false, false, 0, G, null, null, Reloj).EsFallo.Should().BeTrue();
    }

    [Fact]
    public void Valor_negativo_falla_y_el_porcentaje_no_supera_cien()
    {
        CargoAbonoDefecto.Crear(Empresa, "X", -1m, "IVA21", false, false, 0, G, null, null, Reloj).EsFallo.Should().BeTrue();
        CargoAbonoDefecto.Crear(Empresa, "X", 150m, "IVA21", porcentaje: true, esAbono: false, 0, G, null, null, Reloj).EsFallo.Should().BeTrue();
        CargoAbonoDefecto.Crear(Empresa, "X", 150m, "IVA21", porcentaje: false, esAbono: false, 0, G, null, null, Reloj).EsCorrecto.Should().BeTrue(); // importe fijo sí
    }

    [Fact]
    public void Actualizar_cambia_los_datos_validando()
    {
        var c = CargoAbonoDefecto.Crear(Empresa, "X", 10m, "IVA21", false, false, 0, G, null, null, Reloj).Valor;
        c.Actualizar("Ecotasa", 5m, "IVA10", porcentaje: false, esAbono: false, orden: 2, G, null, null, Reloj).EsCorrecto.Should().BeTrue();
        c.Concepto.Should().Be("Ecotasa");
        c.CodigoIva.Should().Be("IVA10");
        c.Orden.Should().Be(2);
        c.Actualizar("", 5m, "IVA10", false, false, 0, G, null, null, Reloj).EsFallo.Should().BeTrue();
    }

    [Fact]
    public void Activar_desactiva_sin_borrar()
    {
        var c = CargoAbonoDefecto.Crear(Empresa, "X", 10m, "IVA21", false, false, 0, G, null, null, Reloj).Valor;
        c.Activar(false, Reloj);
        c.Activo.Should().BeFalse();
    }

    [Fact]
    public void Ambito_tipo_cliente_exige_el_tipo_destino()
    {
        CargoAbonoDefecto.Crear(Empresa, "X", 5m, "IVA21", false, false, 0, AmbitoCargoAbono.TipoCliente, null, null, Reloj)
            .Error.Codigo.Should().Be("cargo.tipo_cliente_obligatorio");
        var ok = CargoAbonoDefecto.Crear(Empresa, "X", 5m, "IVA21", false, false, 0, AmbitoCargoAbono.TipoCliente, "Minorista", null, Reloj);
        ok.EsCorrecto.Should().BeTrue();
        ok.Valor.TipoClienteDestino.Should().Be("Minorista");
    }

    [Fact]
    public void Ambito_cliente_exige_el_cliente_destino()
    {
        CargoAbonoDefecto.Crear(Empresa, "X", 5m, "IVA21", false, false, 0, AmbitoCargoAbono.Cliente, null, null, Reloj)
            .Error.Codigo.Should().Be("cargo.cliente_obligatorio");
        var cli = Guid.NewGuid();
        var ok = CargoAbonoDefecto.Crear(Empresa, "X", 5m, "IVA21", false, false, 0, AmbitoCargoAbono.Cliente, null, cli, Reloj);
        ok.EsCorrecto.Should().BeTrue();
        ok.Valor.ClienteDestinoId.Should().Be(cli);
    }

    [Fact]
    public void AplicaA_resuelve_la_cascada_por_ambito()
    {
        var cli = Guid.NewGuid();
        var otro = Guid.NewGuid();
        var global = CargoAbonoDefecto.Crear(Empresa, "G", 5m, "IVA21", false, false, 0, AmbitoCargoAbono.Global, null, null, Reloj).Valor;
        var porTipo = CargoAbonoDefecto.Crear(Empresa, "T", 5m, "IVA21", false, false, 0, AmbitoCargoAbono.TipoCliente, "Minorista", null, Reloj).Valor;
        var porCli = CargoAbonoDefecto.Crear(Empresa, "C", 5m, "IVA21", false, false, 0, AmbitoCargoAbono.Cliente, null, cli, Reloj).Valor;

        global.AplicaA(cli, "Mayorista").Should().BeTrue();   // global: siempre
        porTipo.AplicaA(cli, "minorista").Should().BeTrue();  // coincide el tipo (sin distinguir mayúsculas)
        porTipo.AplicaA(cli, "Mayorista").Should().BeFalse(); // tipo distinto
        porCli.AplicaA(cli, null).Should().BeTrue();          // el cliente exacto
        porCli.AplicaA(otro, null).Should().BeFalse();        // otro cliente
    }
}
