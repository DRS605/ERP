using AlxorCore.Facturacion.Dominio;
using AlxorCore.Nucleo.Tiempo;
using FluentAssertions;
using Xunit;

namespace AlxorCore.Facturacion.Tests;

/// <summary>Pruebas de dominio del <b>cargo/abono por defecto</b>.</summary>
public class CargoAbonoDefectoTests
{
    private static readonly IReloj Reloj = new RelojFijo();
    private static readonly Guid Empresa = Guid.NewGuid();

    [Fact]
    public void Crear_valido_queda_activo()
    {
        var r = CargoAbonoDefecto.Crear(Empresa, "Recargo financiero", 3m, "IVA21", porcentaje: true, esAbono: false, orden: 1, Reloj);
        r.EsCorrecto.Should().BeTrue();
        r.Valor.Activo.Should().BeTrue();
        r.Valor.Concepto.Should().Be("Recargo financiero");
    }

    [Fact]
    public void Concepto_e_iva_son_obligatorios()
    {
        CargoAbonoDefecto.Crear(Empresa, "  ", 10m, "IVA21", false, false, 0, Reloj).EsFallo.Should().BeTrue();
        CargoAbonoDefecto.Crear(Empresa, "Gastos", 10m, " ", false, false, 0, Reloj).EsFallo.Should().BeTrue();
    }

    [Fact]
    public void Valor_negativo_falla_y_el_porcentaje_no_supera_cien()
    {
        CargoAbonoDefecto.Crear(Empresa, "X", -1m, "IVA21", false, false, 0, Reloj).EsFallo.Should().BeTrue();
        CargoAbonoDefecto.Crear(Empresa, "X", 150m, "IVA21", porcentaje: true, esAbono: false, 0, Reloj).EsFallo.Should().BeTrue();
        CargoAbonoDefecto.Crear(Empresa, "X", 150m, "IVA21", porcentaje: false, esAbono: false, 0, Reloj).EsCorrecto.Should().BeTrue(); // importe fijo sí
    }

    [Fact]
    public void Actualizar_cambia_los_datos_validando()
    {
        var c = CargoAbonoDefecto.Crear(Empresa, "X", 10m, "IVA21", false, false, 0, Reloj).Valor;
        c.Actualizar("Ecotasa", 5m, "IVA10", porcentaje: false, esAbono: false, orden: 2, Reloj).EsCorrecto.Should().BeTrue();
        c.Concepto.Should().Be("Ecotasa");
        c.CodigoIva.Should().Be("IVA10");
        c.Orden.Should().Be(2);
        c.Actualizar("", 5m, "IVA10", false, false, 0, Reloj).EsFallo.Should().BeTrue();
    }

    [Fact]
    public void Activar_desactiva_sin_borrar()
    {
        var c = CargoAbonoDefecto.Crear(Empresa, "X", 10m, "IVA21", false, false, 0, Reloj).Valor;
        c.Activar(false, Reloj);
        c.Activo.Should().BeFalse();
    }
}
