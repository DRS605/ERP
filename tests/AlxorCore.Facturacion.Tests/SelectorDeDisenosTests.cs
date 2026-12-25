using AlxorCore.Catalogo.Aplicacion;
using AlxorCore.Documentos.Disenos;
using AlxorCore.Nucleo.Formulas;
using AlxorCore.Nucleo.Consultas;
using AlxorCore.Organizacion.Aplicacion.Puertos;
using AlxorCore.Organizacion.Dominio;
using AlxorCore.Terceros.Aplicacion;
using FluentAssertions;
using Xunit;

namespace AlxorCore.Facturacion.Tests;

/// <summary>Con qué diseño se imprime cada documento, y qué se lee para ello.</summary>
public sealed class SelectorDeDisenosTests
{
    private static readonly Guid Empresa = Guid.NewGuid();
    private static readonly RelojFijo Reloj = new();
    private static readonly Guid Cliente = Guid.NewGuid();
    private static readonly Guid Articulo = Guid.NewGuid();

    private readonly RepositorioEnMemoria _disenos = new();
    private readonly SeriesEnMemoria _series = new();
    private readonly Campos _campos = new();
    private readonly Clientes _clientes = new();
    private readonly Proveedores _proveedores = new();
    private readonly Articulos _articulos = new();

    private SelectorDeDisenos Selector => new(_disenos, _series, _clientes, _proveedores, _articulos, _campos);

    private DisenoImpreso Alta(string nombre, string? texto = null, TipoDocumento documento = TipoDocumento.Factura, bool correcto = true)
    {
        var contenido = new Diseno { Cuerpo = [Franja.De(new Elemento { Id = "uno", Tipo = TipoElemento.Texto, Texto = texto ?? nombre })] };
        var diseno = DisenoImpreso.Crear(Empresa, documento, nombre, contenido.EnJson(), correcto, null, Reloj).Valor;
        _disenos.Guardados.Add(diseno);
        return diseno;
    }

    private void Asignar(DisenoImpreso? diseno, SerieNumeracion? serie = null, Guid? cliente = null) =>
        _disenos.Asignadas.Add(AsignacionDiseno.Crear(Empresa, TipoDocumento.Factura, serie, cliente, diseno, Reloj).Valor);

    private static DocumentoAImprimir Factura(string numero = "FA2026/000001", Guid? cliente = null) => new(TipoImpreso.Factura, Guid.NewGuid(), numero, cliente ?? Cliente, [Articulo, null, Articulo]);

    private async Task<string?> NombreAsync(DocumentoAImprimir documento, DisenoPedido pedido = default) => (await Selector.ParaAsync(Empresa, documento, pedido)).Valor?.Nombre;

    [Fact]
    public async Task Manda_el_del_cliente_luego_el_de_la_serie_y_luego_el_de_la_empresa()
    {
        (await NombreAsync(Factura())).Should().BeNull("sin asignar ninguno se imprime con el estándar");

        Asignar(Alta("De la empresa"));
        (await NombreAsync(Factura())).Should().Be("De la empresa");

        var rectificativas = SerieNumeracion.Crear(Empresa, TipoDocumento.Rectificativa, "RT", null, Reloj).Valor;
        _series.Todas.Add(rectificativas);
        Asignar(Alta("De rectificativas"), serie: rectificativas);
        (await NombreAsync(Factura("RT2026/000003"))).Should().Be("De rectificativas");
        (await NombreAsync(Factura())).Should().Be("De la empresa");

        Asignar(Alta("Del cliente"), cliente: Cliente);
        (await NombreAsync(Factura("RT2026/000003"))).Should().Be("Del cliente");
        (await NombreAsync(Factura("RT2026/000003", Guid.NewGuid()))).Should().Be("De rectificativas");
    }

    [Fact]
    public void Todo_documento_que_se_puede_disenar_admite_guardar_su_diseno()
    {
        var disenables = Enum.GetValues<TipoImpreso>();
        disenables.Select(t => t.EnSeries()).Should().BeEquivalentTo(DisenoImpreso.Documentos);
        disenables.Should().OnlyContain(t => t.EnSeries().EnImpresos() == t);
    }

    [Fact]
    public async Task En_un_pedido_de_compra_manda_el_del_proveedor_y_luego_el_de_la_empresa()
    {
        var proveedor = Guid.NewGuid();
        DocumentoAImprimir Pedido(Guid quien) => new(TipoImpreso.PedidoCompra, Guid.NewGuid(), "PC2026/00001", null, [Articulo]) { ProveedorId = quien };
        void AsignarCompra(DisenoImpreso diseno, Guid? quien = null) => _disenos.Asignadas.Add(AsignacionDiseno.Crear(Empresa, TipoDocumento.PedidoCompra, null, quien, diseno, Reloj).Valor);

        AsignarCompra(Alta("De compras", documento: TipoDocumento.PedidoCompra));
        AsignarCompra(Alta("Del proveedor", "{Proveedor.Email} {Proveedor.Campo.zona}", TipoDocumento.PedidoCompra), proveedor);
        (await NombreAsync(Pedido(Guid.NewGuid()))).Should().Be("De compras");
        _proveedores.Lecturas.Should().Be(0, "ese diseño no usa la ficha");
        (await NombreAsync(Pedido(proveedor))).Should().Be("Del proveedor");
        (_proveedores.Lecturas, _clientes.Lecturas, _campos.Lecturas).Should().Be((1, 0, 1));
        (await NombreAsync(Factura(cliente: proveedor))).Should().BeNull("una factura no se imprime con el de los pedidos de compra");
    }

    [Fact]
    public async Task Un_cliente_puede_quedarse_con_el_estandar_aunque_la_empresa_tenga_otro()
    {
        Asignar(Alta("De la empresa"));
        Asignar(null, cliente: Cliente);
        (await NombreAsync(Factura())).Should().BeNull();
        (await NombreAsync(Factura(cliente: Guid.NewGuid()))).Should().Be("De la empresa");
    }

    [Fact]
    public async Task Al_imprimir_se_puede_pedir_otro()
    {
        Asignar(Alta("De la empresa"));
        var otro = Alta("Otro");
        (await NombreAsync(Factura(), DisenoPedido.De(otro.Id))).Should().Be("Otro");
        (await NombreAsync(Factura(), DisenoPedido.Estandar)).Should().BeNull();

        async Task<string> Falla(Guid id) => (await Selector.ParaAsync(Empresa, Factura(), DisenoPedido.De(id))).Error.Codigo;
        (await Falla(Guid.NewGuid())).Should().Be("diseno.no_encontrado");
        (await Falla(Alta("De pedidos", documento: TipoDocumento.PedidoVenta).Id)).Should().Be("diseno.documento");
        (await Falla(Alta("A medias", correcto: false).Id)).Should().Be("diseno.con_errores");
    }

    [Theory]
    [InlineData(null, false, false)]
    [InlineData(" ", false, false)]
    [InlineData("Estandar", true, false)]
    [InlineData("7f1b2f0e-6f8e-4a3e-9c0a-0d3b0a5e7c11", false, true)]
    public void El_diseno_pedido_se_lee_de_la_direccion(string? texto, bool estandar, bool conId)
    {
        var pedido = DisenoPedido.Leer(texto).Valor;
        (pedido.EsEstandar, pedido.Id is not null).Should().Be((estandar, conId));
        DisenoPedido.Leer("otro").Error.Codigo.Should().Be("diseno.pedido");
    }

    [Fact]
    public async Task Solo_lee_las_fichas_que_usa_el_diseno_y_una_vez()
    {
        Asignar(Alta("Sencillo", "Factura {Numero}"));
        await Selector.ParaAsync(Empresa, Factura());
        (_clientes.Lecturas, _articulos.Lecturas, _campos.Lecturas).Should().Be((0, 0, 0));

        var completo = Alta("Completo", "{Cliente.Telefono} {Cliente.Campo.num_socio}");
        var selector = Selector;
        var factura = Factura();
        _campos.Todos.Add(new CampoPropio("cliente", "num_socio", "Número de socio", FormatoValor.Texto));
        _campos.Valores[factura.Id] = new Dictionary<string, object?> { ["obra"] = "Nave 3" };
        for (var i = 0; i < 3; i++)
        {
            await selector.ParaAsync(Empresa, factura, DisenoPedido.De(completo.Id));
        }

        (_clientes.Lecturas, _articulos.Lecturas, _campos.Lecturas).Should().Be((1, 0, 1));
        _disenos.Lecturas.Should().Be(2, "uno por cada diseño, no por cada documento");
    }

    [Fact]
    public async Task Los_valores_de_los_campos_personalizados_llegan_por_su_ficha()
    {
        var diseno = Alta("Con campos", "{Campo.obra}");
        var factura = Factura();
        _campos.Todos.Add(new CampoPropio("factura", "obra", "Obra", FormatoValor.Texto));
        _campos.Valores[factura.Id] = new Dictionary<string, object?> { ["obra"] = "Nave 3" };
        var apoyo = (await Selector.ParaAsync(Empresa, factura, DisenoPedido.De(diseno.Id))).Valor!.Apoyo;
        apoyo.CamposPropios.Should().ContainSingle(c => c.Clave == "obra");
        apoyo.Valores[factura.Id]["obra"].Should().Be("Nave 3");
    }

    [Fact]
    public void Un_campo_personalizado_retirado_sale_vacio_en_lugar_de_escribirse_tal_cual()
    {
        IReadOnlyList<CampoPropio> vigentes = [new("factura", "obra", "Obra", FormatoValor.Texto)];
        SelectorDeDisenos.ConLosRetirados("{Campo.obra} {Cliente.Campo.socio} {Artículo.Campo.alta} {Proveedor.Campo.zona} {Campo.obra}", vigentes).Select(c => (c.Entidad, c.Clave))
            .Should().BeEquivalentTo([("factura", "obra"), ("cliente", "socio"), ("articulo", "alta"), ("proveedor", "zona")]);
    }

    // ------------------------------------------------------------------------- Dobles

    private sealed class RepositorioEnMemoria : IRepositorioDisenos
    {
        public List<DisenoImpreso> Guardados { get; } = [];

        public List<AsignacionDiseno> Asignadas { get; } = [];

        public int Lecturas { get; private set; }

        public Task<DisenoImpreso?> ObtenerAsync(Guid id, CancellationToken ct = default)
        {
            Lecturas++;
            return Task.FromResult(Guardados.Find(d => d.Id == id));
        }

        public Task<IReadOnlyList<AsignacionDiseno>> AsignacionesAsync(Guid empresaId, TipoDocumento? documento = null, CancellationToken ct = default) =>
            Task.FromResult<IReadOnlyList<AsignacionDiseno>>(Asignadas.Where(a => a.EmpresaId == empresaId && (documento is null || a.Documento == documento)).ToList());

        public Task<IReadOnlyDictionary<Guid, byte[]>> ContenidosAsync(Guid empresaId, IReadOnlyCollection<Guid> ids, CancellationToken ct = default) =>
            Task.FromResult<IReadOnlyDictionary<Guid, byte[]>>(new Dictionary<Guid, byte[]>());

        public void Agregar(DisenoImpreso diseno) => throw new NotSupportedException();

        public void Eliminar(DisenoImpreso diseno) => throw new NotSupportedException();

        public Task<IReadOnlyList<DisenoResumen>> ListarAsync(Guid empresaId, CancellationToken ct = default) => throw new NotSupportedException();

        public Task<bool> HayOtroAsync(Guid empresaId, TipoDocumento documento, string nombre, Guid? exceptoId, CancellationToken ct = default) => throw new NotSupportedException();

        public void Agregar(VersionDiseno version) => throw new NotSupportedException();

        public Task<IReadOnlyList<VersionDisenoResumen>> VersionesAsync(Guid disenoId, CancellationToken ct = default) => throw new NotSupportedException();

        public Task<VersionDiseno?> VersionAsync(Guid disenoId, int numero, CancellationToken ct = default) => throw new NotSupportedException();

        public Task PodarVersionesAsync(Guid disenoId, int anterioresA, CancellationToken ct = default) => throw new NotSupportedException();

        public void Agregar(AsignacionDiseno asignacion) => throw new NotSupportedException();

        public void Eliminar(AsignacionDiseno asignacion) => throw new NotSupportedException();

        public void Agregar(ImagenImpreso imagen) => throw new NotSupportedException();

        public void Eliminar(ImagenImpreso imagen) => throw new NotSupportedException();

        public Task<ImagenImpreso?> ImagenAsync(Guid id, CancellationToken ct = default) => throw new NotSupportedException();

        public Task<IReadOnlyList<ImagenImpresoResumen>> ImagenesAsync(Guid empresaId, CancellationToken ct = default) => throw new NotSupportedException();

        public Task<IReadOnlyList<string>> DisenosConImagenAsync(Guid empresaId, Guid imagenId, CancellationToken ct = default) => throw new NotSupportedException();
    }

    private sealed class Campos : ICamposPropios
    {
        public List<CampoPropio> Todos { get; } = [];

        public Dictionary<Guid, IReadOnlyDictionary<string, object?>> Valores { get; } = [];

        public int Lecturas { get; private set; }

        public Task<IReadOnlyList<CampoPropio>> ListarAsync(Guid empresaId, CancellationToken ct = default)
        {
            Lecturas++;
            return Task.FromResult<IReadOnlyList<CampoPropio>>(Todos);
        }

        public Task<IReadOnlyDictionary<Guid, IReadOnlyDictionary<string, object?>>> ValoresAsync(Guid empresaId, IReadOnlyCollection<Guid> fichas, CancellationToken ct = default) =>
            Task.FromResult<IReadOnlyDictionary<Guid, IReadOnlyDictionary<string, object?>>>(Valores.Where(v => fichas.Contains(v.Key)).ToDictionary(v => v.Key, v => v.Value));
    }

    private sealed class SeriesEnMemoria : IRepositorioSeries
    {
        public List<SerieNumeracion> Todas { get; } = [];

        public Task<IReadOnlyList<SerieNumeracion>> ListarAsync(Guid empresaId, CancellationToken ct = default) => Task.FromResult<IReadOnlyList<SerieNumeracion>>(Todas);

        public void Agregar(SerieNumeracion serie) => throw new NotSupportedException();

        public void Eliminar(SerieNumeracion serie) => throw new NotSupportedException();

        public Task<SerieNumeracion?> ObtenerAsync(Guid id, CancellationToken ct = default) => throw new NotSupportedException();
    }

    private sealed class Clientes : IConsultaClientes
    {
        public int Lecturas { get; private set; }

        public Task<ClienteDto?> ObtenerAsync(Guid clienteId, CancellationToken ct = default)
        {
            Lecturas++;
            return Task.FromResult<ClienteDto?>(null);
        }

        public Task<IReadOnlyList<ClienteDto>> ListarAsync(Guid grupoId, bool incluirInactivos = false, IReadOnlyCollection<Guid>? actividadesPermitidas = null, CancellationToken ct = default) =>
            throw new NotSupportedException();

        public Task<IReadOnlyList<ClienteFacturadoAOtro>> FacturadosAAsync(Guid clienteId, CancellationToken ct = default) => throw new NotSupportedException();

        public Task<PaginaResultado<ClienteDto>> BuscarAsync(Guid grupoId, FiltroTerceros filtro, Paginacion paginacion, CancellationToken ct = default) => throw new NotSupportedException();
    }

    private sealed class Proveedores : IConsultaProveedores
    {
        public int Lecturas { get; private set; }

        public Task<ProveedorDto?> ObtenerAsync(Guid proveedorId, CancellationToken ct = default)
        {
            Lecturas++;
            return Task.FromResult<ProveedorDto?>(null);
        }

        public Task<IReadOnlyList<ProveedorDto>> ListarAsync(Guid grupoId, bool incluirInactivos = false, IReadOnlyCollection<Guid>? actividadesPermitidas = null, CancellationToken ct = default) =>
            throw new NotSupportedException();

        public Task<PaginaResultado<ProveedorDto>> BuscarAsync(Guid grupoId, FiltroTerceros filtro, Paginacion paginacion, CancellationToken ct = default) => throw new NotSupportedException();
    }

    private sealed class Articulos : IConsultaProductos
    {
        public int Lecturas { get; private set; }

        public Task<ProductoDto?> ObtenerAsync(Guid productoId, CancellationToken ct = default)
        {
            Lecturas++;
            return Task.FromResult<ProductoDto?>(null);
        }

        public Task<IReadOnlyList<ProductoDto>> ListarAsync(Guid grupoId, bool incluirInactivos = false, IReadOnlyCollection<Guid>? actividadesPermitidas = null, CancellationToken ct = default) =>
            throw new NotSupportedException();

        public Task<PaginaResultado<ProductoDto>> BuscarAsync(Guid empresaId, FiltroProductos filtro, Paginacion paginacion, CancellationToken ct = default) => throw new NotSupportedException();

        public Task<IReadOnlyList<Guid>> IdsAsync(FiltroProductos filtro, CancellationToken ct = default) => throw new NotSupportedException();

        public Task<IReadOnlyList<ProductoDto>> ListarVariantesAsync(Guid padreId, CancellationToken ct = default) => throw new NotSupportedException();

        public Task<IReadOnlyDictionary<Guid, KitVendido>> KitsAsync(IReadOnlyCollection<Guid> productoIds, CancellationToken ct = default) => throw new NotSupportedException();

        public Task<IReadOnlyDictionary<Guid, MedidasDeArticulo>> MedidasAsync(IReadOnlyCollection<Guid> productoIds, CancellationToken ct = default) => throw new NotSupportedException();

        public Task<IReadOnlyDictionary<Guid, PlasticoDeArticulo>> PlasticosAsync(IReadOnlyCollection<Guid> productoIds, CancellationToken ct = default) => throw new NotSupportedException();

        public Task<ProductoDto?> PorCodigoBarrasAsync(IReadOnlyList<string> claves, CancellationToken ct = default) => throw new NotSupportedException();

        public Task<ProductoDto?> PorReferenciaAsync(string referencia, CancellationToken ct = default) => throw new NotSupportedException();
    }
}
