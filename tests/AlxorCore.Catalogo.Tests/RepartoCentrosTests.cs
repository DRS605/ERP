using AlxorCore.Nucleo.Aplicacion;
using FluentAssertions;
using Xunit;

namespace AlxorCore.Catalogo.Tests;

/// <summary>El reparto de la base de un documento entre los centros de coste de sus artículos, y qué centro vale (A3c2b).</summary>
public sealed class RepartoCentrosTests
{
    private static readonly Guid Papel = Guid.NewGuid();
    private static readonly Guid Tinta = Guid.NewGuid();
    private static readonly Guid Suelto = Guid.NewGuid();
    private static readonly Guid Oficina = Guid.NewGuid();
    private static readonly Guid Taller = Guid.NewGuid();
    private static readonly Dictionary<Guid, Guid> Centros = new() { [Papel] = Oficina, [Tinta] = Taller };

    private static LineaContabilizable Linea(Guid? producto, decimal importe, bool descuento = false) => new(producto, importe, Descuento: descuento);

    private static IReadOnlyList<ImporteCentro> Repartir(decimal total, params LineaContabilizable[] lineas) => RepartoCentros.Calcular(lineas, Centros, total);

    [Fact]
    public void Cada_articulo_va_a_su_centro_y_lo_demas_queda_sin_centro() =>
        Repartir(190m, Linea(Papel, 100m), Linea(Tinta, 50m), Linea(Papel, 20m), Linea(Suelto, 15m), Linea(null, 5m))
            .Should().Equal(new ImporteCentro(Oficina, 120m), new ImporteCentro(Taller, 50m), new ImporteCentro(null, 20m));

    [Fact]
    public void Un_descuento_rebaja_a_todos_en_proporcion_y_el_pico_va_al_mayor()
    {
        // 10 € de descuento sobre 100 + 33,33 + 33,33: 6 · 2 · 2.
        var reparto = Repartir(156.66m, Linea(Papel, 100m), Linea(Tinta, 33.33m), Linea(Suelto, 33.33m), Linea(null, -10m, descuento: true));

        reparto.Should().Equal(new ImporteCentro(Oficina, 94m), new ImporteCentro(Taller, 31.33m), new ImporteCentro(null, 31.33m));
        reparto.Sum(r => r.Base).Should().Be(156.66m);
    }

    [Fact]
    public void Un_descuento_no_aumenta_una_devolucion() =>
        Repartir(70m, Linea(Papel, 100m), Linea(Tinta, -20m), Linea(null, -10m, descuento: true))
            .Should().Equal(new ImporteCentro(Oficina, 90m), new ImporteCentro(Taller, -20m));

    [Fact]
    public void El_impuesto_de_los_envases_de_plastico_se_reparte_con_lo_vendido() =>
        Repartir(154.5m, Linea(Papel, 100m), Linea(Tinta, 50m), new(null, 4.5m, Impuesto: true)).Should().Equal(new ImporteCentro(Oficina, 103m), new ImporteCentro(Taller, 51.5m));

    [Fact]
    public void Lo_que_se_compensa_dentro_de_un_centro_no_sale() =>
        Repartir(50m, Linea(Papel, 30m), Linea(Papel, -30m), Linea(Tinta, 50m)).Should().Equal(new ImporteCentro(Taller, 50m));

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Si_ningun_articulo_tiene_centro_no_hay_reparto(bool soloTexto) =>
        Repartir(10m, soloTexto ? Linea(null, 10m) : Linea(Suelto, 10m)).Should().BeEmpty();

    [Fact]
    public async Task El_centro_indicado_manda_y_ha_de_ser_uno_activo()
    {
        var empresa = Guid.NewGuid();
        var cerrado = Guid.NewGuid();
        var imputacion = new ImputacionCentros(
            new CentrosFijos([new(Oficina, "ADM", "Oficina", true), new(cerrado, "OLD", "Nave vieja", false)]), new DeArticulos(Centros));

        (await imputacion.ComprobarAsync(empresa, null)).Should().BeNull();
        (await imputacion.ComprobarAsync(empresa, Guid.Empty)).Should().BeNull();
        (await imputacion.ComprobarAsync(empresa, Oficina)).Should().BeNull();
        (await imputacion.ComprobarAsync(empresa, Guid.NewGuid()))!.Codigo.Should().Be("centro_coste.no_valido");
        (await imputacion.ComprobarAsync(empresa, cerrado))!.Mensaje.Should().Contain("OLD · Nave vieja");
        (await imputacion.ComprobarAsync(empresa, cerrado, heredado: cerrado)).Should().BeNull("el del documento del que viene se respeta");

        LineaContabilizable[] lineas = [Linea(Papel, 10m), Linea(Tinta, 5m)];
        (await imputacion.ResolverAsync(empresa, Taller, lineas, 15m)).Should().BeEquivalentTo(new CentrosDeDocumento(Taller, []));
        (await imputacion.ResolverAsync(empresa, Guid.Empty, lineas, 15m)).Reparto.Should().HaveCount(2);
        (await imputacion.ResolverAsync(empresa, null, [Linea(null, 15m)], 15m)).Should().BeSameAs(CentrosDeDocumento.Ninguno);
        (await imputacion.DeArticuloAsync(empresa, Suelto)).Should().BeNull();
        (await imputacion.ConNombresAsync(empresa, RepartoCentros.Partes(cerrado, [], 15m))).Should().Equal(new ImporteCentroDto(cerrado, "OLD · Nave vieja", 15m));
        (await imputacion.ConNombresAsync(empresa, RepartoCentros.Partes(null, [], 15m))).Should().BeEmpty();
    }

    private sealed class CentrosFijos(IReadOnlyList<CentroCosteRef> centros) : IConsultaCentrosCoste
    {
        public Task<IReadOnlyList<CentroCosteRef>> ListarAsync(Guid empresaId, CancellationToken ct = default) => Task.FromResult(centros);

        public Task<CentroCosteRef?> ObtenerAsync(Guid empresaId, Guid id, CancellationToken ct = default) => Task.FromResult(centros.FirstOrDefault(c => c.Id == id));
    }

    private sealed class DeArticulos(Dictionary<Guid, Guid> centros) : ICentrosArticulo
    {
        public Task<IReadOnlyDictionary<Guid, Guid>> DeArticulosAsync(Guid empresaId, IReadOnlyCollection<Guid> productos, CancellationToken ct = default) =>
            Task.FromResult<IReadOnlyDictionary<Guid, Guid>>(centros.Where(c => productos.Contains(c.Key)).ToDictionary(c => c.Key, c => c.Value));
    }
}
