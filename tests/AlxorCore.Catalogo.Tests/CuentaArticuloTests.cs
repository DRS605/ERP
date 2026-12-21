using AlxorCore.Catalogo.Dominio;
using AlxorCore.Nucleo.Aplicacion;
using FluentAssertions;
using Xunit;

namespace AlxorCore.Catalogo.Tests;

/// <summary>Qué cuentas admite cada uso contable de un artículo o familia (A3b y A3c).</summary>
public class CuentaArticuloTests
{
    [Theory]
    [InlineData(UsoCuentaArticulo.Existencias, "300", true)]
    [InlineData(UsoCuentaArticulo.Existencias, "35000001", true)]
    [InlineData(UsoCuentaArticulo.Existencias, "390", false)]
    [InlineData(UsoCuentaArticulo.Existencias, "600", false)]
    [InlineData(UsoCuentaArticulo.VariacionExistencias, "610", true)]
    [InlineData(UsoCuentaArticulo.VariacionExistencias, "71200001", true)]
    [InlineData(UsoCuentaArticulo.VariacionExistencias, "600", false)]
    [InlineData(UsoCuentaArticulo.VariacionExistencias, "310", false)]
    [InlineData(UsoCuentaArticulo.Ventas, "300", false)]
    [InlineData(UsoCuentaArticulo.Compras, "300", true)]
    [InlineData(UsoCuentaArticulo.Consumo, "602", true)]
    [InlineData(UsoCuentaArticulo.Consumo, "62900001", true)]
    [InlineData(UsoCuentaArticulo.Consumo, "610", false)]
    [InlineData(UsoCuentaArticulo.Consumo, "700", false)]
    public void Cada_uso_admite_sus_grupos(UsoCuentaArticulo uso, string cuenta, bool vale)
    {
        var error = CuentaArticulo.Comprobar(uso, cuenta);

        (error is null).Should().Be(vale, error?.Mensaje);
        error?.Codigo.Should().Be("cuenta_articulo.grupo_no_valido");
    }

    [Theory]
    [InlineData(ClaseArticulo.Mercaderia, "300")]
    [InlineData(ClaseArticulo.MateriaPrima, "310")]
    [InlineData(ClaseArticulo.Otros, "325")]
    [InlineData(ClaseArticulo.Envase, "327")]
    [InlineData(ClaseArticulo.Semielaborado, "340")]
    [InlineData(ClaseArticulo.ProductoTerminado, "350")]
    public void Cada_clase_tiene_su_cuenta_de_existencias(ClaseArticulo clase, string cuenta) =>
        CuentaArticulo.DeExistenciasPorClase(clase).Should().Be(cuenta);
}
