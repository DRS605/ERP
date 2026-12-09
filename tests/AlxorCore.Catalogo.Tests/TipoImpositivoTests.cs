using AlxorCore.Catalogo.Aplicacion;
using AlxorCore.Catalogo.Dominio;
using AlxorCore.Nucleo.Tiempo;
using FluentAssertions;
using Xunit;

namespace AlxorCore.Catalogo.Tests;

public class TipoImpositivoTests
{
    private static readonly IReloj Reloj = new RelojFijo();
    private static readonly Guid Empresa = Guid.NewGuid();
    private static readonly Guid TipoIva = Guid.NewGuid();

    private static TipoImpositivo Nuevo(Guid? centro, DateOnly fecha, decimal pct) =>
        TipoImpositivo.Crear(Empresa, TipoIva, centro, fecha, 1, pct, 0m, TerritorioIva.Peninsular, RegimenIva.General, LibroIva.Repercutido, true, false, null, null, null, Reloj).Valor;

    [Fact]
    public void Crear_rechaza_porcentaje_fuera_de_rango()
    {
        var r = TipoImpositivo.Crear(Empresa, TipoIva, null, new DateOnly(2024, 1, 1), 1, 150m, 0m, TerritorioIva.Peninsular, RegimenIva.General, LibroIva.Repercutido, true, false, null, null, null, Reloj);
        r.EsFallo.Should().BeTrue();
    }

    [Fact]
    public void Crear_rechaza_sin_tipo_iva()
    {
        var r = TipoImpositivo.Crear(Empresa, Guid.Empty, null, new DateOnly(2024, 1, 1), 1, 21m, 0m, TerritorioIva.Peninsular, RegimenIva.General, LibroIva.Repercutido, true, false, null, null, null, Reloj);
        r.EsFallo.Should().BeTrue();
        r.Error.Codigo.Should().Be("tipoimpositivo.tipoiva_requerido");
    }

    [Fact]
    public async Task Resolver_toma_el_tipo_vigente_a_la_fecha_de_operacion()
    {
        // 18 % hasta 31/08/2012, 21 % desde 01/09/2012.
        var repo = new RepoFalso(
            Nuevo(null, new DateOnly(2010, 1, 1), 18m),
            Nuevo(null, new DateOnly(2012, 9, 1), 21m));
        var caso = new ResolverTipoImpositivo(repo);

        (await caso.EjecutarAsync(TipoIva, null, new DateOnly(2012, 1, 15)))!.PorcentajeIva.Should().Be(18m);
        (await caso.EjecutarAsync(TipoIva, null, new DateOnly(2013, 6, 1)))!.PorcentajeIva.Should().Be(21m);
    }

    [Fact]
    public async Task Resolver_prefiere_el_tipo_del_centro_sobre_el_general()
    {
        var centro = Guid.NewGuid();
        var repo = new RepoFalso(
            Nuevo(null, new DateOnly(2012, 9, 1), 21m),      // general (IVA)
            Nuevo(centro, new DateOnly(2012, 9, 1), 7m));    // Canarias (IGIC) para ese centro
        var caso = new ResolverTipoImpositivo(repo);

        (await caso.EjecutarAsync(TipoIva, centro, new DateOnly(2024, 1, 1)))!.PorcentajeIva.Should().Be(7m);
        (await caso.EjecutarAsync(TipoIva, Guid.NewGuid(), new DateOnly(2024, 1, 1)))!.PorcentajeIva.Should().Be(21m);
    }

    [Fact]
    public async Task Resolver_devuelve_nulo_si_no_hay_tipo_anterior_a_la_fecha()
    {
        var repo = new RepoFalso(Nuevo(null, new DateOnly(2012, 9, 1), 21m));
        var caso = new ResolverTipoImpositivo(repo);
        (await caso.EjecutarAsync(TipoIva, null, new DateOnly(2010, 1, 1))).Should().BeNull();
    }

    private sealed class RepoFalso : IRepositorioTiposImpositivos
    {
        private readonly List<TipoImpositivo> _items;
        public RepoFalso(params TipoImpositivo[] items) => _items = items.ToList();
        public Task<TipoImpositivo?> ObtenerPorIdAsync(Guid id, CancellationToken ct = default) => Task.FromResult(_items.FirstOrDefault(t => t.Id == id));
        public Task<IReadOnlyList<TipoImpositivo>> ListarPorTipoIvaAsync(Guid tipoIvaId, CancellationToken ct = default) => Task.FromResult<IReadOnlyList<TipoImpositivo>>(_items.Where(t => t.TipoIvaId == tipoIvaId).ToList());
        public void Agregar(TipoImpositivo tipo) => _items.Add(tipo);
        public void Eliminar(TipoImpositivo tipo) => _items.Remove(tipo);
    }
}
