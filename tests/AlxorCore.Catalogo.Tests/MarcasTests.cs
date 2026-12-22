using AlxorCore.Catalogo.Aplicacion;
using AlxorCore.Catalogo.Dominio;
using AlxorCore.Nucleo.Tiempo;
using FluentAssertions;
using Xunit;

namespace AlxorCore.Catalogo.Tests;

/// <summary>Marcas y fabricantes: cómo se reconocen, qué les falta para vender a distancia y cómo se ponen en un artículo.</summary>
public class MarcasTests
{
    private static readonly IReloj Reloj = new RelojFijo();
    private static readonly Guid Grupo = Guid.NewGuid();

    private static Fabricante Fab(DatosFabricante d) => Fabricante.Crear(Grupo, d, Reloj).Valor;

    private static string Error(DatosFabricante d) => Fabricante.Crear(Grupo, d, Reloj).Error.Codigo;

    [Fact]
    public void Una_marca_se_reconoce_sin_mirar_mayusculas_tildes_ni_espacios_y_por_sus_otras_formas()
    {
        var m = Marca.Crear(Grupo, new DatosMarca("  Peñón   Azul ", "Penon Azul, P. Azul;  p. azul ,"), Reloj).Valor;

        m.Nombre.Should().Be("Peñón Azul");
        m.Clave.Should().Be("PENON AZUL");
        m.Sinonimos.Should().Be("P. Azul", "«Penon Azul» es el mismo nombre y «p. azul» está repetida");
        m.SeLlama(NombresConSinonimos.Clave("PEÑÓN azul")).Should().BeTrue();
        m.SeLlama(NombresConSinonimos.Clave("P. AZUL")).Should().BeTrue();
        m.SeLlama(NombresConSinonimos.Clave("Azul")).Should().BeFalse();
    }

    [Fact]
    public void La_marca_exige_nombre_y_una_web_que_lo_sea()
    {
        Marca.Crear(Grupo, new DatosMarca("  "), Reloj).Error.Codigo.Should().Be("marca.nombre_vacio");
        Marca.Crear(Grupo, new DatosMarca(new string('x', 81)), Reloj).Error.Codigo.Should().Be("marca.nombre_largo");
        Marca.Crear(Grupo, new DatosMarca("Buena", Web: "no es una web"), Reloj).EsFallo.Should().BeTrue();
    }

    [Fact]
    public void Un_fabricante_de_la_UE_necesita_direccion_postal_y_electronica()
    {
        Fab(new("Conservas Rueda")).DatosPendientes.Should().Equal("dirección postal", "email o web");
        Fab(new("Conservas Rueda", Direccion: "C/ Mayor, 1", Poblacion: "Alfaro", CodigoPostal: "26540", Pais: "es")).DatosPendientes.Should().Equal("email o web");

        var completo = Fab(new("Conservas Rueda", Direccion: "C/ Mayor, 1", Poblacion: "Alfaro", CodigoPostal: "26540", Pais: "es", Web: "conservasrueda.es"));
        completo.DatosPendientes.Should().BeEmpty();
        completo.Pais.Should().Be("ES");
        completo.Provincia.Should().Be("La Rioja", "sale del código postal");
        completo.FueraDeLaUe.Should().BeFalse();
    }

    [Fact]
    public void Uno_de_fuera_de_la_UE_necesita_ademas_su_responsable_en_ella()
    {
        var datos = new DatosFabricante("Ningbo Tools", Direccion: "88 Harbour Rd", Poblacion: "Ningbo", Pais: "CN", Email: "info@ningbotools.example");
        var f = Fab(datos);
        f.FueraDeLaUe.Should().BeTrue();
        f.DatosPendientes.Should().Equal("responsable en la UE");
        Fab(datos with { ResponsableNombre = "EU Rep GmbH" }).DatosPendientes.Should().Equal("responsable en la UE");
        Fab(datos with { ResponsableNombre = "EU Rep GmbH", ResponsableDireccion = "Hauptstr. 5, Bonn", ResponsableEmail = "rep@eurep.example" }).DatosPendientes.Should().BeEmpty();
    }

    [Fact]
    public void Los_datos_del_fabricante_se_revisan()
    {
        Error(new(" ")).Should().Be("fabricante.nombre_vacio");
        Error(new("X", Pais: "ESP")).Should().Be("fabricante.pais_no_valido");
        Error(new("X", ResponsableEmail: "rep@eurep.example")).Should().Be("fabricante.responsable_sin_nombre");
        Error(new("X", Nif: new string('1', 26))).Should().Be("fabricante.texto_largo");
        Fabricante.Crear(Grupo, new("X", Email: "sin arroba"), Reloj).EsFallo.Should().BeTrue();
        Fabricante.Crear(Grupo, new("X", Pais: "ES", CodigoPostal: "99999"), Reloj).EsFallo.Should().BeTrue();
        Fabricante.Crear(Grupo, new("X", Pais: "FR", CodigoPostal: "75001"), Reloj).EsCorrecto.Should().BeTrue();
    }

    [Fact]
    public void Al_unificar_se_anade_la_otra_forma_si_cabe()
    {
        var m = Marca.Crear(Grupo, new DatosMarca("Coca-Cola"), Reloj).Valor;
        m.AgregarSinonimo("Coca Cola", Reloj);
        m.AgregarSinonimo("COCA COLA", Reloj);
        m.AgregarSinonimo("coca-cola", Reloj);
        m.Sinonimos.Should().Be("Coca Cola");
        m.AgregarSinonimo(new string('z', 295), Reloj);
        m.Sinonimos.Should().Be("Coca Cola", "no cabe");
    }

    private sealed class RepositorioFalso : IRepositorioMarcas
    {
        public List<Marca> Marcas { get; } = [];

        public List<Fabricante> Fabricantes { get; } = [];

        /// <summary>Otra petición la crea justo antes: devuelve el id de la que ya está.</summary>
        public Dictionary<string, Guid> Adelantadas { get; } = [];

        public Task<IReadOnlyList<Marca>> MarcasAsync(CancellationToken ct = default) => Task.FromResult<IReadOnlyList<Marca>>(Marcas.ToList());

        public Task<Marca?> MarcaAsync(Guid id, CancellationToken ct = default) => Task.FromResult(Marcas.Find(m => m.Id == id));

        public void Agregar(Marca marca) => Marcas.Add(marca);

        public void Eliminar(Marca marca) => Marcas.Remove(marca);

        public Task<IReadOnlyList<Fabricante>> FabricantesAsync(CancellationToken ct = default) => Task.FromResult<IReadOnlyList<Fabricante>>(Fabricantes.ToList());

        public Task<Fabricante?> FabricanteAsync(Guid id, CancellationToken ct = default) => Task.FromResult(Fabricantes.Find(f => f.Id == id));

        public void Agregar(Fabricante fabricante) => Fabricantes.Add(fabricante);

        public void Eliminar(Fabricante fabricante) => Fabricantes.Remove(fabricante);

        public Task<Guid> InsertarSiFaltaAsync(Marca marca, CancellationToken ct = default)
        {
            if (Adelantadas.TryGetValue(marca.Clave, out var id))
            {
                return Task.FromResult(id);
            }

            Marcas.Add(marca);
            return Task.FromResult(marca.Id);
        }

        public Task<Guid> InsertarSiFaltaAsync(Fabricante fabricante, CancellationToken ct = default)
        {
            Fabricantes.Add(fabricante);
            return Task.FromResult(fabricante.Id);
        }

        public Task<IReadOnlyDictionary<Guid, int>> ArticulosPorMarcaAsync(CancellationToken ct = default) => throw new NotSupportedException();

        public Task<IReadOnlyDictionary<Guid, int>> ArticulosPorFabricanteAsync(CancellationToken ct = default) => throw new NotSupportedException();

        public Task<UsoMarcaDto> UsoAsync(Guid? marcaId, Guid? fabricanteId, int maximo, CancellationToken ct = default) => throw new NotSupportedException();

        public Task PasarMarcaAsync(Guid origen, Guid destino, string nombre, CancellationToken ct = default) => throw new NotSupportedException();

        public Task PasarFabricanteAsync(Guid origen, Guid destino, string nombre, CancellationToken ct = default) => throw new NotSupportedException();
    }

    private readonly RepositorioFalso _repositorio = new();

    private MaestroMarcas Maestro() => new(_repositorio, null!, Reloj);

    private static Producto Articulo() => Producto.Crear(Grupo, "A1", "Tomate frito", TipoProducto.Bien, 1m, 0.5m, "IVA10", "ud", Reloj).Valor;

    private static DatosProducto Datos(string? marca = null, string? fabricante = null, Guid? marcaId = null, Guid? fabricanteId = null) =>
        new("Tomate frito", 1m, Marca: marca, Fabricante: fabricante, MarcaId: marcaId, FabricanteId: fabricanteId);

    [Fact]
    public async Task Un_nombre_que_existe_no_se_duplica_y_uno_nuevo_se_crea_al_guardar()
    {
        var bonnysa = Marca.Crear(Grupo, new DatosMarca("Bonnysa", "Bony"), Reloj).Valor;
        _repositorio.Marcas.Add(bonnysa);
        var maestro = Maestro();
        var (uno, dos, tres) = (Articulo(), Articulo(), Articulo());

        (await maestro.AplicarAsync(uno, Datos(" BONNYSA "))).EsCorrecto.Should().BeTrue();
        (await maestro.AplicarAsync(dos, Datos("Orlando", "Heinz"))).EsCorrecto.Should().BeTrue();
        (await maestro.AplicarAsync(tres, Datos("orlando"))).EsCorrecto.Should().BeTrue();
        uno.MarcaId.Should().Be(bonnysa.Id);
        uno.Marca.Should().Be("Bonnysa", "el nombre es el del maestro");
        tres.MarcaId.Should().Be(dos.MarcaId!.Value, "dos filas de un fichero con la misma marca nueva la comparten");
        _repositorio.Marcas.Should().ContainSingle("aún no se ha guardado");

        await maestro.GuardarNuevasAsync([uno, tres]);
        _repositorio.Marcas.Select(m => m.Nombre).Should().Equal("Bonnysa", "Orlando");
        _repositorio.Fabricantes.Should().BeEmpty("el artículo que lo llevaba no se guarda");
    }

    [Fact]
    public async Task Si_otra_peticion_la_crea_a_la_vez_se_usa_la_suya()
    {
        var maestro = Maestro();
        var articulo = Articulo();
        await maestro.AplicarAsync(articulo, Datos("Orlando"));
        var suya = _repositorio.Adelantadas["ORLANDO"] = Guid.NewGuid();
        await maestro.GuardarNuevasAsync([articulo]);
        articulo.MarcaId.Should().Be(suya);
        articulo.Marca.Should().Be("Orlando");
    }

    [Fact]
    public async Task Al_poner_la_marca_toma_su_fabricante_si_no_lleva_otro()
    {
        var heinz = Fab(new("Heinz"));
        var orlando = Marca.Crear(Grupo, new DatosMarca("Orlando", FabricanteId: heinz.Id), Reloj).Valor;
        _repositorio.Fabricantes.Add(heinz);
        _repositorio.Marcas.Add(orlando);

        var articulo = Articulo();
        await Maestro().AplicarAsync(articulo, Datos(marcaId: orlando.Id));
        (articulo.Marca, articulo.Fabricante, articulo.FabricanteId).Should().Be(("Orlando", "Heinz", heinz.Id));

        // Se le quita a propósito: no vuelve a ponerse mientras no cambie la marca.
        await Maestro().AplicarAsync(articulo, Datos("Orlando", null, orlando.Id));
        articulo.FabricanteId.Should().BeNull();

        var otro = Articulo();
        await Maestro().AplicarAsync(otro, Datos("Orlando", "Cooperativa"));
        otro.Fabricante.Should().Be("Cooperativa");
    }

    [Fact]
    public async Task Manda_el_id_si_cambia_y_si_no_el_nombre()
    {
        var a = Marca.Crear(Grupo, new DatosMarca("Alfa"), Reloj).Valor;
        var b = Marca.Crear(Grupo, new DatosMarca("Beta"), Reloj).Valor;
        _repositorio.Marcas.AddRange([a, b]);
        var articulo = Articulo();
        var maestro = Maestro();
        await maestro.AplicarAsync(articulo, Datos(marcaId: a.Id));

        await maestro.AplicarAsync(articulo, Datos("Alfa", marcaId: b.Id));
        articulo.Marca.Should().Be("Beta", "se ha cambiado el id");
        await maestro.AplicarAsync(articulo, Datos("alfa", marcaId: b.Id));
        articulo.MarcaId.Should().Be(a.Id, "se ha cambiado el nombre");
        await maestro.AplicarAsync(articulo, Datos("Alfa", marcaId: null));
        articulo.MarcaId.Should().BeNull("se ha quitado el id");
        articulo.Marca.Should().BeNull();
        await maestro.AplicarAsync(articulo, Datos("Beta"));
        await maestro.AplicarAsync(articulo, Datos("  ", marcaId: b.Id));
        articulo.MarcaId.Should().BeNull("se ha borrado el nombre");
        (await maestro.AplicarAsync(articulo, Datos(marcaId: Guid.NewGuid()))).Error.Codigo.Should().Be("producto.marca_no_valida");
    }

    [Fact]
    public async Task Una_de_baja_solo_vale_si_ya_la_llevaba()
    {
        var a = Marca.Crear(Grupo, new DatosMarca("Alfa", "Alpha"), Reloj).Valor;
        _repositorio.Marcas.Add(a);
        var antiguo = Articulo();
        await Maestro().AplicarAsync(antiguo, Datos("Alfa"));
        a.CambiarEstado(false, Reloj);

        (await Maestro().AplicarAsync(antiguo, Datos("Alfa", marcaId: a.Id))).EsCorrecto.Should().BeTrue();
        (await Maestro().AplicarAsync(antiguo, Datos("Alpha", marcaId: a.Id))).EsCorrecto.Should().BeTrue("es la misma, escrita de otra forma");
        antiguo.MarcaId.Should().Be(a.Id);
        (await Maestro().AplicarAsync(Articulo(), Datos("Alfa"))).Error.Codigo.Should().Be("marca.de_baja");
    }
}
