using AlxorCore.Contabilidad.Aplicacion;
using AlxorCore.Contabilidad.Dominio;
using AlxorCore.Nucleo.Aplicacion;
using AlxorCore.Nucleo.Comun;
using AlxorCore.Nucleo.Tiempo;
using FluentAssertions;
using Xunit;

namespace AlxorCore.Contabilidad.Tests;

/// <summary>El asiento de regularización de existencias y las cuentas que usa cada artículo (A3c1).</summary>
public class RegularizacionExistenciasTests
{
    private sealed class RelojFijo : IReloj
    {
        public DateTimeOffset AhoraUtc => new(2026, 12, 31, 20, 0, 0, TimeSpan.Zero);
    }

    private static readonly DateOnly Fin = new(2026, 12, 31);

    private static AlxorCore.Nucleo.Resultados.Resultado<(RegularizacionExistencias Regularizacion, Asiento Asiento)> Crear(params LineaRegularizacion[] lineas) =>
        RegularizacionExistencias.Crear(Guid.NewGuid(), Fin, MetodoValoracion.Pmp, 7, lineas, [], new RelojFijo());

    private static IEnumerable<(string, decimal, decimal)> Apuntes(Asiento a) => a.Apuntes.Select(p => (p.CuentaCodigo, p.Debe, p.Haber));

    [Fact]
    public void Da_de_baja_lo_que_habia_y_de_alta_lo_que_queda()
    {
        var (r, asiento) = Crear(new LineaRegularizacion("300", "610", 1000m, 1400m, 1400m), new LineaRegularizacion("350", "712", 0m, 500m, 500m)).Valor;

        Apuntes(asiento).Should().Equal(("610", 1000m, 0m), ("300", 0m, 1000m), ("300", 1400m, 0m), ("610", 0m, 1400m), ("350", 500m, 0m), ("712", 0m, 500m));
        asiento.Origen.Should().Be("Existencias");
        asiento.Fecha.Should().Be(Fin);
        (r.Inicial, r.Final, r.AsientoId, r.AsientoNumero, r.Estado).Should().Be((1000m, 1900m, asiento.Id, 7, EstadoRegularizacion.Contabilizada));
    }

    [Fact]
    public void Un_saldo_acreedor_en_libros_va_al_otro_lado()
    {
        var (_, asiento) = Crear(new LineaRegularizacion("300", "610", -200m, 50m, 50m)).Valor;

        Apuntes(asiento).Should().Equal(("300", 200m, 0m), ("610", 0m, 200m), ("300", 50m, 0m), ("610", 0m, 50m));
    }

    [Fact]
    public void Sin_nada_en_libros_ni_en_almacen_no_hay_asiento()
    {
        Crear(new LineaRegularizacion("300", "610", 0m, 0m, 0m)).Error.Codigo.Should().Be("existencias.sin_existencias");
        Crear().Error.Codigo.Should().Be("existencias.sin_existencias");
    }

    [Theory]
    [InlineData("390", "610")] // deterioro: no es una cuenta de existencias
    [InlineData("600", "610")]
    [InlineData("300", "600")]
    [InlineData("300", "700")]
    public void Solo_vale_el_grupo_3_contra_las_61_o_71(string cuenta, string variacion)
    {
        Crear(new LineaRegularizacion(cuenta, variacion, 0m, 10m, 10m)).Error.Codigo.Should().Be("existencias.cuenta_no_valida");
    }

    [Fact]
    public void El_final_no_puede_ser_negativo()
    {
        Crear(new LineaRegularizacion("300", "610", 0m, 10m, -10m)).Error.Codigo.Should().Be("existencias.final_negativo");
    }

    // ------------------------------------------------------------------------------ Cuentas de cada artículo

    private static NivelCuentasArticulo Nivel(string? existencias = null, string? variacion = null) => new("Nivel", false, new[]
        {
            (Uso: UsoCuentaArticulo.Existencias, Cuenta: existencias), (Uso: UsoCuentaArticulo.VariacionExistencias, Cuenta: variacion),
        }.Where(x => x.Cuenta is not null).Select(x => new CuentaDeNivel(x.Uso, null, x.Cuenta!)).ToList());

    [Fact]
    public void Sin_cuentas_propias_usa_la_de_su_clase_y_la_variacion_que_le_toca()
    {
        RegularizarExistencias.CuentasDe([], "310").Should().Be(("310", "611"));
        RegularizarExistencias.CuentasDe([Nivel(), Nivel()], "350").Should().Be(("350", "712"));
    }

    [Fact]
    public void Manda_el_nivel_mas_cercano()
    {
        RegularizarExistencias.CuentasDe([Nivel(), Nivel("30000001"), Nivel("300", "61000009")], "300").Should().Be(("30000001", "610"),
            "la variación de la familia de arriba era para la 300");
        RegularizarExistencias.CuentasDe([Nivel(variacion: "61000005"), Nivel("30000001", "61000001")], "300").Should().Be(("30000001", "61000005"));
        RegularizarExistencias.CuentasDe([Nivel(), Nivel(variacion: "71200001")], "350").Should().Be(("350", "71200001"));
    }

    [Fact]
    public void La_cuenta_del_almacen_manda_sobre_la_del_articulo()
    {
        RegularizarExistencias.CuentasDe([Nivel("30000001")], "300", "301").Should().Be(("301", "610"));
        RegularizarExistencias.CuentasDe([], "300", "350").Should().Be(("350", "712"), "la variación es la que el PGC empareja con ella");
        RegularizarExistencias.CuentasDe([Nivel(), Nivel("300", "61000009")], "300", "301").Should().Be(("301", "61000009"), "salvo que el artículo tenga la suya");
    }

    [Theory]
    [InlineData("300", "610")]
    [InlineData("31000001", "611")]
    [InlineData("327", "612")]
    [InlineData("330", "710")]
    [InlineData("340", "711")]
    [InlineData("350", "712")]
    [InlineData("360", "713")]
    public void Cada_cuenta_de_existencias_tiene_su_variacion(string cuenta, string variacion) =>
        CuentasExistencias.VariacionDe(cuenta).Should().Be(variacion);
}
