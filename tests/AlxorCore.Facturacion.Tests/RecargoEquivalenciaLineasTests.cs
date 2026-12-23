using AlxorCore.Catalogo.Aplicacion;
using AlxorCore.Catalogo.Dominio;
using AlxorCore.Facturacion.Aplicacion;
using AlxorCore.Nucleo.Comun;
using AlxorCore.Nucleo.Consultas;
using FluentAssertions;
using Xunit;

namespace AlxorCore.Facturacion.Tests;

/// <summary>
/// B0-7: el recargo de equivalencia se aplica línea a línea solo a entregas de bienes con IVA. Ni los
/// servicios (por artículo o marcados en la línea) ni las líneas sin cuota de IVA lo llevan.
/// </summary>
public class RecargoEquivalenciaLineasTests
{
    private static readonly Guid IdBien = Guid.NewGuid();
    private static readonly Guid IdServicio = Guid.NewGuid();

    private sealed class ProductosFalsos : IConsultaProductos
    {
        public Task<ProductoDto?> ObtenerAsync(Guid productoId, CancellationToken ct = default) =>
            Task.FromResult<ProductoDto?>(
                productoId == IdBien ? Producto(productoId, "Caja de naranjas", TipoProducto.Bien)
                : productoId == IdServicio ? Producto(productoId, "Montaje", TipoProducto.Servicio)
                : null);

        public Task<IReadOnlyList<ProductoDto>> ListarAsync(Guid grupoId, bool incluirInactivos = false, IReadOnlyCollection<Guid>? actividadesPermitidas = null, CancellationToken ct = default) =>
            throw new NotSupportedException();

        public Task<IReadOnlyList<Guid>> IdsAsync(FiltroProductos filtro, CancellationToken ct = default) =>
            Task.FromResult<IReadOnlyList<Guid>>([]);

        public Task<PaginaResultado<ProductoDto>> BuscarAsync(Guid empresaId, FiltroProductos filtro, Paginacion paginacion, CancellationToken ct = default) =>
            throw new NotSupportedException();

        public Task<IReadOnlyDictionary<Guid, PlasticoDeArticulo>> PlasticosAsync(IReadOnlyCollection<Guid> productoIds, CancellationToken ct = default) =>
            Task.FromResult<IReadOnlyDictionary<Guid, PlasticoDeArticulo>>(new Dictionary<Guid, PlasticoDeArticulo>());

        public Task<IReadOnlyDictionary<Guid, MedidasDeArticulo>> MedidasAsync(IReadOnlyCollection<Guid> productoIds, CancellationToken ct = default) =>
            Task.FromResult<IReadOnlyDictionary<Guid, MedidasDeArticulo>>(new Dictionary<Guid, MedidasDeArticulo>());

        public Task<IReadOnlyDictionary<Guid, KitVendido>> KitsAsync(IReadOnlyCollection<Guid> productoIds, CancellationToken ct = default) =>
            Task.FromResult<IReadOnlyDictionary<Guid, KitVendido>>(new Dictionary<Guid, KitVendido>());

        public Task<IReadOnlyList<ProductoDto>> ListarVariantesAsync(Guid padreId, CancellationToken ct = default) =>
            throw new NotSupportedException();

        public Task<ProductoDto?> PorCodigoBarrasAsync(IReadOnlyList<string> claves, CancellationToken ct = default) => throw new NotSupportedException();

        public Task<ProductoDto?> PorReferenciaAsync(string referencia, CancellationToken ct = default) => throw new NotSupportedException();

        private static ProductoDto Producto(Guid id, string nombre, TipoProducto tipo) => new(
            id, null, nombre, tipo, 100m, "IVA21", 21m, "ud", true, 0m, null, false, 0m, null, 1m, null, 1m, 0m, 100m,
            SeguimientoArticulo.Ninguno, false, null, false, string.Empty, null, null);
    }

    private static async Task<List<Dominio.NuevaLinea>> ResolverAsync(bool recargo, params LineaComando[] lineas)
    {
        var r = await ResolucionLineasFactura.ResolverAsync(lineas, new ProductosFalsos(), CancellationToken.None, recargo);
        r.EsCorrecto.Should().BeTrue();
        return r.Valor;
    }

    [Fact]
    public async Task Linea_libre_de_bienes_lleva_el_recargo_de_su_tipo()
    {
        var l = await ResolverAsync(true,
            new LineaComando(1m, "Naranja", 100m, "IVA21"),
            new LineaComando(1m, "Pan", 100m, "IVA4"),
            new LineaComando(1m, "Aceite", 100m, "IVA10"));

        l.Select(x => x.PorcentajeRecargo).Should().Equal(5.2m, 0.5m, 1.4m);
    }

    [Fact]
    public async Task Sin_recargo_ninguna_linea_lo_lleva()
    {
        var l = await ResolverAsync(false, new LineaComando(1m, "Naranja", 100m, "IVA21"));

        l[0].PorcentajeRecargo.Should().Be(0m);
    }

    [Fact]
    public async Task Linea_libre_marcada_como_servicio_no_lleva_recargo()
    {
        var l = await ResolverAsync(true,
            new LineaComando(1m, "Mano de obra", 100m, "IVA21", Servicio: true),
            new LineaComando(1m, "Material", 100m, "IVA21"));

        l[0].PorcentajeRecargo.Should().Be(0m);
        l[1].PorcentajeRecargo.Should().Be(5.2m);
    }

    [Fact]
    public async Task Articulo_de_tipo_servicio_no_lleva_recargo_y_el_de_bienes_si()
    {
        var l = await ResolverAsync(true,
            new LineaComando(1m, ProductoId: IdServicio),
            new LineaComando(1m, ProductoId: IdBien));

        l[0].PorcentajeRecargo.Should().Be(0m);
        l[1].PorcentajeRecargo.Should().Be(5.2m);
    }

    [Fact]
    public async Task Linea_sin_cuota_de_iva_no_lleva_recargo()
    {
        var l = await ResolverAsync(true, new LineaComando(1m, "Exportación", 100m, "IVA0"));

        l[0].PorcentajeIva.Should().Be(0m);
        l[0].PorcentajeRecargo.Should().Be(0m);
    }

    [Fact]
    public void El_catalogo_de_impuestos_publica_el_recargo_de_cada_tipo()
    {
        CatalogoIva.Estandar.Activos.Where(i => i.Codigo is "IVA21" or "IVA10" or "IVA4" or "IVA0")
            .ToDictionary(i => i.Codigo, i => i.RecargoEquivalencia)
            .Should().BeEquivalentTo(new Dictionary<string, decimal> { ["IVA21"] = 5.2m, ["IVA10"] = 1.4m, ["IVA4"] = 0.5m, ["IVA0"] = 0m });
    }
}
