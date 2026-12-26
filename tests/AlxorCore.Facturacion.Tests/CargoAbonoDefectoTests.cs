using AlxorCore.Facturacion.Dominio;
using AlxorCore.Nucleo.Comun;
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

    private static DatosCargo Cargo(string concepto, decimal valor, CalculoCargo calculo = CalculoCargo.Importe, string iva = "IVA21") =>
        DatosCargo.Crear(concepto, valor, iva, calculo, esAbono: false).Valor;

    [Fact]
    public void Crear_valido_queda_activo()
    {
        var r = CargoAbonoDefecto.Crear(Empresa, Cargo("Recargo financiero", 3m, CalculoCargo.Porcentaje), 1, G, null, null, Reloj);
        r.EsCorrecto.Should().BeTrue();
        r.Valor.Activo.Should().BeTrue();
        r.Valor.Concepto.Should().Be("Recargo financiero");
        r.Valor.Ambito.Should().Be(AmbitoCargoAbono.Global);
    }

    [Fact]
    public void Guarda_como_se_calcula_y_a_donde_va_y_sale_marcado_como_de_la_empresa()
    {
        var datos = new DatosCargo("Transporte", 0.05m, "IVA21", CalculoCargo.PorKilo, false, DestinoCargo.EnElPrecio, RepartoCargo.PorKilos, BaseCargo.Bruto);
        CargoAbonoDefecto.Crear(Empresa, datos, 0, G, null, null, Reloj).Valor.Datos().Should().Be(datos with { PorDefecto = true });
    }

    [Fact]
    public void Actualizar_cambia_los_datos_validando()
    {
        var c = CargoAbonoDefecto.Crear(Empresa, Cargo("X", 10m), 0, G, null, null, Reloj).Valor;
        c.Actualizar(Cargo("Ecotasa", 5m, iva: "IVA10"), 2, G, null, null, Reloj).EsCorrecto.Should().BeTrue();
        c.Concepto.Should().Be("Ecotasa");
        c.CodigoIva.Should().Be("IVA10");
        c.Orden.Should().Be(2);
        c.Actualizar(Cargo("Ecotasa", 5m), 0, AmbitoCargoAbono.Cliente, null, null, Reloj).EsFallo.Should().BeTrue();
    }

    [Fact]
    public void Activar_desactiva_sin_borrar()
    {
        var c = CargoAbonoDefecto.Crear(Empresa, Cargo("X", 10m), 0, G, null, null, Reloj).Valor;
        c.Activar(false, Reloj);
        c.Activo.Should().BeFalse();
    }

    [Fact]
    public void Se_limita_a_un_articulo_o_a_una_familia_y_entonces_su_iva_es_el_de_la_linea()
    {
        var (tomate, hortalizas) = (Guid.NewGuid(), Guid.NewGuid());
        var c = CargoAbonoDefecto.Crear(Empresa, Cargo("Ecotasa", 5m) with { CodigoIva = string.Empty }, 0, G, null, null, Reloj, new ArticulosDeConcepto(tomate)).Valor;
        (c.ProductoId, c.FamiliaId, c.CodigoIva).Should().Be((tomate, null, string.Empty));
        (c.Articulos.Incluye(tomate, []), c.Articulos.Incluye(Guid.NewGuid(), [hortalizas])).Should().Be((true, false));

        c.Actualizar(Cargo("Ecotasa", 5m), 0, G, null, null, Reloj, new ArticulosDeConcepto(FamiliaId: hortalizas)).EsCorrecto.Should().BeTrue();
        (c.Articulos.Incluye(tomate, []), c.Articulos.Incluye(tomate, [Guid.NewGuid(), hortalizas])).Should().Be((false, true), "también los de sus subfamilias");

        CargoAbonoDefecto.Crear(Empresa, Cargo("Ecotasa", 5m), 0, G, null, null, Reloj, new ArticulosDeConcepto(tomate, hortalizas)).Error.Codigo.Should().Be("cargo.articulo_y_familia");
        CargoAbonoDefecto.Crear(Empresa, Cargo("Ecotasa", 5m), 0, AmbitoCargoAbono.AMano, null, null, Reloj, new ArticulosDeConcepto(tomate)).Error.Codigo.Should().Be("cargo.articulo_a_peticion");
    }

    [Fact]
    public void Ambito_tipo_cliente_exige_el_tipo_destino()
    {
        CargoAbonoDefecto.Crear(Empresa, Cargo("X", 5m), 0, AmbitoCargoAbono.TipoCliente, null, null, Reloj)
            .Error.Codigo.Should().Be("cargo.tipo_cliente_obligatorio");
        var ok = CargoAbonoDefecto.Crear(Empresa, Cargo("X", 5m), 0, AmbitoCargoAbono.TipoCliente, "Minorista", null, Reloj);
        ok.EsCorrecto.Should().BeTrue();
        ok.Valor.TipoClienteDestino.Should().Be("Minorista");
    }

    [Fact]
    public void Ambito_cliente_exige_el_cliente_destino()
    {
        CargoAbonoDefecto.Crear(Empresa, Cargo("X", 5m), 0, AmbitoCargoAbono.Cliente, null, null, Reloj)
            .Error.Codigo.Should().Be("cargo.cliente_obligatorio");
        var cli = Guid.NewGuid();
        var ok = CargoAbonoDefecto.Crear(Empresa, Cargo("X", 5m), 0, AmbitoCargoAbono.Cliente, null, cli, Reloj);
        ok.EsCorrecto.Should().BeTrue();
        ok.Valor.ClienteDestinoId.Should().Be(cli);
    }

    [Fact]
    public void AplicaA_resuelve_la_cascada_por_ambito()
    {
        var cli = Guid.NewGuid();
        var otro = Guid.NewGuid();
        var global = CargoAbonoDefecto.Crear(Empresa, Cargo("G", 5m), 0, AmbitoCargoAbono.Global, null, null, Reloj).Valor;
        var porTipo = CargoAbonoDefecto.Crear(Empresa, Cargo("T", 5m), 0, AmbitoCargoAbono.TipoCliente, "Minorista", null, Reloj).Valor;
        var porCli = CargoAbonoDefecto.Crear(Empresa, Cargo("C", 5m), 0, AmbitoCargoAbono.Cliente, null, cli, Reloj).Valor;

        global.AplicaA(cli, "Mayorista").Should().BeTrue();   // global: siempre
        porTipo.AplicaA(cli, "minorista").Should().BeTrue();  // coincide el tipo (sin distinguir mayúsculas)
        porTipo.AplicaA(cli, "Mayorista").Should().BeFalse(); // tipo distinto
        porCli.AplicaA(cli, null).Should().BeTrue();          // el cliente exacto
        porCli.AplicaA(otro, null).Should().BeFalse();        // otro cliente
    }
}
