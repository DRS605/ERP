using AlxorCore.Nucleo.Aplicacion;
using AlxorCore.Nucleo.Comun;
using FluentAssertions;
using Xunit;

namespace AlxorCore.Catalogo.Tests;

/// <summary>
/// Prelación de <see cref="ResolucionIva"/>: catálogo editable de la empresa primero, respaldo estatal
/// fijo después. Es el criterio único que comparten gastos, recepción, recurrentes y contabilización.
/// </summary>
public sealed class ResolucionIvaTests
{
    private static readonly Guid Empresa = Guid.NewGuid();

    /// <summary>Resolver falso que solo conoce los códigos sembrados (simula el catálogo de la empresa).</summary>
    private sealed class ResolverFalso : IResolverIvaBasico
    {
        private readonly Dictionary<string, IvaBasico> _tipos;

        public ResolverFalso(params IvaBasico[] tipos) =>
            _tipos = tipos.ToDictionary(t => t.Codigo, StringComparer.OrdinalIgnoreCase);

        public Task<IvaBasico?> ResolverAsync(Guid empresaId, string codigo, CancellationToken ct = default) =>
            Task.FromResult(_tipos.TryGetValue(codigo, out var t) ? t : (IvaBasico?)null);
    }

    [Fact]
    public async Task Sin_resolver_usa_el_catalogo_estatal()
    {
        var r = await ResolucionIva.ResolverAsync(null, Empresa, "IVA21");

        r.EsCorrecto.Should().BeTrue();
        r.Valor.Porcentaje.Should().Be(21m);
    }

    [Fact]
    public async Task Codigo_vacio_resuelve_al_iva_general()
    {
        var r = await ResolucionIva.ResolverAsync(null, Empresa, null);

        r.EsCorrecto.Should().BeTrue();
        r.Valor.Codigo.Should().Be(Impuesto.IvaGeneral.Codigo);
        r.Valor.Porcentaje.Should().Be(21m);
    }

    [Fact]
    public async Task El_catalogo_de_la_empresa_tiene_prioridad_sobre_el_estatal()
    {
        // La empresa ha editado el IVA general al 20 %: ese porcentaje debe prevalecer.
        var resolver = new ResolverFalso(new IvaBasico("IVA21", 20m, 0m));

        var r = await ResolucionIva.ResolverAsync(resolver, Empresa, "IVA21");

        r.EsCorrecto.Should().BeTrue();
        r.Valor.Porcentaje.Should().Be(20m);
    }

    [Fact]
    public async Task Codigo_propio_de_la_empresa_se_resuelve_aunque_no_sea_estatal()
    {
        var resolver = new ResolverFalso(new IvaBasico("IVAUE", 0m, 0m));

        var r = await ResolucionIva.ResolverAsync(resolver, Empresa, "IVAUE");

        r.EsCorrecto.Should().BeTrue();
        r.Valor.Codigo.Should().Be("IVAUE");
        r.Valor.Porcentaje.Should().Be(0m);
    }

    [Fact]
    public async Task Codigo_desconocido_sin_catalogo_propio_falla_como_el_estatal()
    {
        var r = await ResolucionIva.ResolverAsync(new ResolverFalso(), Empresa, "IVA99");

        r.EsFallo.Should().BeTrue();
    }

    [Fact]
    public async Task Recargo_de_equivalencia_solo_cuando_se_pide()
    {
        var sinRecargo = await ResolucionIva.ResolverAsync(null, Empresa, "IVA21", recargoEquivalencia: false);
        var conRecargo = await ResolucionIva.ResolverAsync(null, Empresa, "IVA21", recargoEquivalencia: true);

        sinRecargo.Valor.RecargoEquivalencia.Should().Be(0m);
        conRecargo.Valor.RecargoEquivalencia.Should().Be(Impuesto.RecargoEquivalencia(21m));
    }
}
