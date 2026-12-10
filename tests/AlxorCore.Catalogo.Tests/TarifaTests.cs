using AlxorCore.Catalogo.Dominio;
using AlxorCore.Nucleo.Tiempo;
using FluentAssertions;
using Xunit;

namespace AlxorCore.Catalogo.Tests;

public class TarifaTests
{
    private static readonly IReloj Reloj = new RelojFijo();
    private static readonly Guid Grupo = Guid.NewGuid();

    [Fact]
    public void Crear_recorta_nombre_normaliza_codigo_y_queda_activa()
    {
        var r = Tarifa.Crear(Grupo, "  Mayorista  ", " may ", true, null, null, Reloj);

        r.EsCorrecto.Should().BeTrue();
        r.Valor.Nombre.Should().Be("Mayorista");
        r.Valor.Codigo.Should().Be("MAY");
        r.Valor.EsDefecto.Should().BeTrue();
        r.Valor.Activa.Should().BeTrue();
    }

    [Fact]
    public void Crear_falla_si_el_nombre_esta_vacio()
    {
        Tarifa.Crear(Grupo, "  ", null, false, null, null, Reloj).EsFallo.Should().BeTrue();
    }

    [Fact]
    public void Crear_falla_si_la_fecha_fin_es_anterior_a_la_de_inicio()
    {
        var inicio = new DateOnly(2025, 6, 1);
        var fin = new DateOnly(2025, 5, 1);

        Tarifa.Crear(Grupo, "Temporada", null, false, inicio, fin, Reloj).EsFallo.Should().BeTrue();
    }

    [Theory]
    [InlineData(2025, 3, 15, true)]
    [InlineData(2025, 1, 1, false)]
    [InlineData(2025, 12, 31, false)]
    public void EstaVigente_respeta_el_periodo(int anio, int mes, int dia, bool esperado)
    {
        var t = Tarifa.Crear(Grupo, "Temporada", null, false, new DateOnly(2025, 2, 1), new DateOnly(2025, 11, 30), Reloj).Valor;

        t.EstaVigente(new DateOnly(anio, mes, dia)).Should().Be(esperado);
    }

    [Fact]
    public void EstaVigente_es_falso_si_esta_inactiva()
    {
        var t = Tarifa.Crear(Grupo, "T", null, false, null, null, Reloj).Valor;
        t.Actualizar("T", null, false, null, null, false, Reloj);

        t.EstaVigente(new DateOnly(2025, 6, 1)).Should().BeFalse();
    }

    [Fact]
    public void EstablecerDefecto_cambia_la_marca()
    {
        var t = Tarifa.Crear(Grupo, "T", null, true, null, null, Reloj).Valor;

        t.EstablecerDefecto(false, Reloj);

        t.EsDefecto.Should().BeFalse();
    }
}

public class PrecioTarifaTests
{
    private static readonly IReloj Reloj = new RelojFijo();
    private static readonly Guid Grupo = Guid.NewGuid();
    private static readonly Guid Tarifa = Guid.NewGuid();
    private static readonly Guid Producto = Guid.NewGuid();

    [Fact]
    public void PrecioNeto_aplica_el_descuento()
    {
        var p = PrecioTarifa.Crear(Grupo, Tarifa, Producto, 100m, 10m, Reloj).Valor;

        p.PrecioNeto.Should().Be(90m);
    }

    [Fact]
    public void PrecioNeto_sin_descuento_es_el_precio()
    {
        PrecioTarifa.Crear(Grupo, Tarifa, Producto, 49.99m, 0m, Reloj).Valor.PrecioNeto.Should().Be(49.99m);
    }

    [Fact]
    public void Crear_falla_con_precio_negativo()
    {
        PrecioTarifa.Crear(Grupo, Tarifa, Producto, -1m, 0m, Reloj).EsFallo.Should().BeTrue();
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(101)]
    public void Crear_falla_con_descuento_fuera_de_rango(decimal descuento)
    {
        PrecioTarifa.Crear(Grupo, Tarifa, Producto, 10m, descuento, Reloj).EsFallo.Should().BeTrue();
    }

    [Fact]
    public void Crear_falla_sin_producto()
    {
        PrecioTarifa.Crear(Grupo, Tarifa, Guid.Empty, 10m, 0m, Reloj).EsFallo.Should().BeTrue();
    }

    [Fact]
    public void Actualizar_cambia_precio_y_descuento()
    {
        var p = PrecioTarifa.Crear(Grupo, Tarifa, Producto, 100m, 0m, Reloj).Valor;

        p.Actualizar(80m, 25m, Reloj).EsCorrecto.Should().BeTrue();
        p.Precio.Should().Be(80m);
        p.PrecioNeto.Should().Be(60m);
    }
}
