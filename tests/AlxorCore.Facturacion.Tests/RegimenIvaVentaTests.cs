using AlxorCore.Catalogo.Aplicacion;
using AlxorCore.Catalogo.Dominio;
using AlxorCore.Facturacion.Aplicacion;
using AlxorCore.Nucleo.Consultas;
using AlxorCore.Terceros.Dominio;
using FluentAssertions;
using Xunit;

namespace AlxorCore.Facturacion.Tests;

/// <summary>
/// T3b: el régimen de IVA de la ficha del cliente fija el IVA de las líneas que llevarían cuota de sus
/// documentos de venta; las que ya van sin cuota (exentas, no sujetas) se quedan como están.
/// </summary>
public class RegimenIvaVentaTests
{
    private static readonly Guid Empresa = Guid.NewGuid();

    private static readonly IvaResuelto Intra = new("INTRA", 0m, 0m, ClaseIva.Intracomunitario, 0m, "Entrega intracomunitaria exenta (art. 25 Ley 37/1992).");

    private sealed class SinProductos : IConsultaProductos
    {
        public Task<ProductoDto?> ObtenerAsync(Guid productoId, CancellationToken ct = default) => Task.FromResult<ProductoDto?>(null);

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
    }

    /// <summary>Catálogo de la empresa: los cuatro tipos fijos más NOSUJETO e INTRA.</summary>
    private sealed class CatalogoEmpresa : IResolverIvaEmpresa
    {
        public Task<IvaResuelto?> ResolverAsync(Guid empresaId, string codigo, CancellationToken ct = default) => Task.FromResult(codigo switch
        {
            "IVA21" => new IvaResuelto("IVA21", 21m, 5.2m, ClaseIva.Ordinario, 21m, null),
            "IVA10" => new IvaResuelto("IVA10", 10m, 1.4m, ClaseIva.Ordinario, 10m, null),
            "NOSUJETO" => new IvaResuelto("NOSUJETO", 0m, 0m, ClaseIva.NoSujeto, 0m, "No sujeta."),
            "INTRA" => Intra,
            _ => (IvaResuelto?)null,
        });
    }

    private sealed class IvaPorClaseFijo(IvaResuelto? resultado) : IIvaPorClase
    {
        public ClaseIva? Pedida { get; private set; }

        public Task<IvaResuelto?> PorClaseAsync(Guid empresaId, ClaseIva clase, CancellationToken ct = default)
        {
            Pedida = clase;
            return Task.FromResult(resultado);
        }
    }

    private static Terceros.Aplicacion.ClienteDto Cliente(RegimenIvaCliente regimen) => new(
        Guid.NewGuid(), "Vendite SRL", null, "X1234567L", null, string.Empty, string.Empty, string.Empty, string.Empty, "IT", 0m, true, false,
        null, null, null, "IT12345678901", null, null, null, RegimenIva: regimen);

    [Theory]
    [InlineData(RegimenIvaCliente.Intracomunitario, ClaseIva.Intracomunitario)]
    [InlineData(RegimenIvaCliente.Exportacion, ClaseIva.Exportacion)]
    [InlineData(RegimenIvaCliente.Exento, ClaseIva.Exento)]
    [InlineData(RegimenIvaCliente.InversionSujetoPasivo, ClaseIva.InversionSujetoPasivo)]
    public void Cada_regimen_especial_tiene_su_clase_de_iva(RegimenIvaCliente regimen, ClaseIva clase)
    {
        RegimenIvaVenta.Clase(regimen).Should().Be(clase);
    }

    [Fact]
    public async Task El_regimen_general_no_impone_nada_ni_consulta_el_catalogo()
    {
        var porClase = new IvaPorClaseFijo(Intra);

        var r = await RegimenIvaVenta.ResolverAsync(Empresa, Cliente(RegimenIvaCliente.General), porClase, CancellationToken.None);

        r.EsCorrecto.Should().BeTrue();
        r.Valor.Should().BeNull();
        porClase.Pedida.Should().BeNull();
    }

    [Fact]
    public async Task Sin_tipo_activo_de_la_clase_falla_con_un_mensaje_que_dice_que_hacer()
    {
        var r = await RegimenIvaVenta.ResolverAsync(Empresa, Cliente(RegimenIvaCliente.Exportacion), new IvaPorClaseFijo(null), CancellationToken.None);

        r.EsFallo.Should().BeTrue();
        r.Error.Codigo.Should().Be("venta.regimen_iva_sin_tipo");
        r.Error.Mensaje.Should().Contain("Vendite SRL").And.Contain("exportación").And.Contain("Tipos de IVA");
    }

    [Fact]
    public async Task Las_lineas_con_cuota_pasan_al_tipo_del_regimen_sin_recargo_y_las_demas_se_quedan()
    {
        var r = await ResolucionLineasFactura.ResolverAsync(
            [new LineaComando(1m, "Tomate", 100m, "IVA10"), new LineaComando(1m, "Caja", 100m, "IVA21"), new LineaComando(1m, "Tasa", 10m, "NOSUJETO")],
            new SinProductos(), CancellationToken.None, recargoEquivalencia: true, Empresa, new CatalogoEmpresa(), ivaRegimen: Intra);

        r.EsCorrecto.Should().BeTrue();
        r.Valor.Select(l => l.CodigoIva).Should().Equal("INTRA", "INTRA", "NOSUJETO");
        r.Valor.Should().OnlyContain(l => l.PorcentajeIva == 0m && l.PorcentajeRecargo == 0m);
    }

    [Fact]
    public async Task Sin_regimen_cada_linea_conserva_su_iva()
    {
        var r = await ResolucionLineasFactura.ResolverAsync(
            [new LineaComando(1m, "Tomate", 100m, "IVA10")], new SinProductos(), CancellationToken.None, false, Empresa, new CatalogoEmpresa());

        r.Valor.Single().CodigoIva.Should().Be("IVA10");
        r.Valor.Single().PorcentajeIva.Should().Be(10m);
    }

    [Fact]
    public async Task En_el_pedido_el_codigo_de_la_linea_sigue_la_misma_regla()
    {
        var catalogo = new CatalogoEmpresa();

        (await RegimenIvaVenta.CodigoLineaAsync(Empresa, "IVA21", Intra, catalogo, CancellationToken.None)).Should().Be("INTRA");
        (await RegimenIvaVenta.CodigoLineaAsync(Empresa, "IVA4", Intra, catalogo, CancellationToken.None)).Should().Be("INTRA"); // fuera del catálogo: tipo fijo 4 %
        (await RegimenIvaVenta.CodigoLineaAsync(Empresa, "NOSUJETO", Intra, catalogo, CancellationToken.None)).Should().Be("NOSUJETO");
        (await RegimenIvaVenta.CodigoLineaAsync(Empresa, "IVA21", null, catalogo, CancellationToken.None)).Should().Be("IVA21");
    }
}
