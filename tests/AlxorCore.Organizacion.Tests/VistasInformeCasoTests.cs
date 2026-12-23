using AlxorCore.Nucleo.Aplicacion;
using AlxorCore.Nucleo.Resultados;
using AlxorCore.Nucleo.Tiempo;
using AlxorCore.Organizacion.Aplicacion.CasosDeUso;
using AlxorCore.Organizacion.Aplicacion.Puertos;
using AlxorCore.Organizacion.Dominio;
using AlxorCore.Organizacion.Tests.Dominio;
using FluentAssertions;
using Xunit;

namespace AlxorCore.Organizacion.Tests;

/// <summary>Pruebas del caso de uso de <b>vistas de informe</b>: visibilidad, permisos y predeterminada.</summary>
public class VistasInformeCasoTests
{
    private static readonly Guid Grupo = Guid.NewGuid();
    private static readonly Guid Empresa = Guid.NewGuid();
    private static readonly Guid Ana = Guid.NewGuid();
    private static readonly Guid Beto = Guid.NewGuid();

    private static GestionVistasInforme Crear(out RepositorioVistasEnMemoria repo)
    {
        repo = new RepositorioVistasEnMemoria();
        return new GestionVistasInforme(repo, new UnidadTrabajoFalsa(), new RelojFijo());
    }

    [Fact]
    public async Task Listar_devuelve_las_propias_y_las_compartidas_pero_no_las_ajenas()
    {
        var caso = Crear(out _);
        await caso.CrearAsync(Grupo, Empresa, Ana, "pagos", "De Ana", "{}", compartir: false, predeterminada: false, puedeCompartir: false);
        await caso.CrearAsync(Grupo, Empresa, Beto, "pagos", "De Beto", "{}", compartir: false, predeterminada: false, puedeCompartir: false);
        await caso.CrearAsync(Grupo, Empresa, Beto, "pagos", "Plantilla", "{}", compartir: true, predeterminada: false, puedeCompartir: true);

        var vistasAna = await caso.ListarAsync(Empresa, Ana, "pagos");

        vistasAna.Select(v => v.Nombre).Should().BeEquivalentTo(new[] { "De Ana", "Plantilla" });
        vistasAna.Single(v => v.Nombre == "Plantilla").Compartida.Should().BeTrue();
        vistasAna.Single(v => v.Nombre == "De Ana").Mia.Should().BeTrue();
    }

    [Fact]
    public async Task Compartir_sin_permiso_esta_prohibido()
    {
        var caso = Crear(out _);

        var r = await caso.CrearAsync(Grupo, Empresa, Ana, "pagos", "Plantilla", "{}", compartir: true, predeterminada: false, puedeCompartir: false);

        r.EsFallo.Should().BeTrue();
        r.Error.Tipo.Should().Be(TipoError.Prohibido);
    }

    [Fact]
    public async Task Solo_una_vista_privada_queda_predeterminada_por_pantalla()
    {
        var caso = Crear(out var repo);
        await caso.CrearAsync(Grupo, Empresa, Ana, "pagos", "Primera", "{}", compartir: false, predeterminada: true, puedeCompartir: false);
        await caso.CrearAsync(Grupo, Empresa, Ana, "pagos", "Segunda", "{}", compartir: false, predeterminada: true, puedeCompartir: false);

        var predeterminadas = repo.Todas.Where(v => v.UsuarioId == Ana && v.EsPredeterminada).ToList();

        predeterminadas.Should().ContainSingle();
        predeterminadas[0].Nombre.Should().Be("Segunda");
    }

    [Fact]
    public async Task No_se_puede_modificar_la_vista_privada_de_otro_usuario()
    {
        var caso = Crear(out var repo);
        var creada = await caso.CrearAsync(Grupo, Empresa, Beto, "pagos", "De Beto", "{}", compartir: false, predeterminada: false, puedeCompartir: false);
        var id = creada.Valor.Id;

        var r = await caso.ActualizarAsync(id, Ana, puedeCompartir: true, "Hackeada", "{}", predeterminada: false);

        r.EsFallo.Should().BeTrue();
        r.Error.Tipo.Should().Be(TipoError.Prohibido);
        repo.Todas.Single(v => v.Id == id).Nombre.Should().Be("De Beto");
    }

    [Fact]
    public async Task Eliminar_plantilla_de_empresa_requiere_permiso()
    {
        var caso = Crear(out _);
        var creada = await caso.CrearAsync(Grupo, Empresa, Beto, "pagos", "Plantilla", "{}", compartir: true, predeterminada: false, puedeCompartir: true);
        var id = creada.Valor.Id;

        (await caso.EliminarAsync(id, Ana, puedeCompartir: false)).Error.Tipo.Should().Be(TipoError.Prohibido);
        (await caso.EliminarAsync(id, Ana, puedeCompartir: true)).EsCorrecto.Should().BeTrue();
    }

    private sealed class RepositorioVistasEnMemoria : IRepositorioVistasInforme
    {
        private readonly List<VistaInforme> _datos = new();

        public IReadOnlyList<VistaInforme> Todas => _datos;

        public void Agregar(VistaInforme vista) => _datos.Add(vista);

        public void Eliminar(VistaInforme vista) => _datos.Remove(vista);

        public Task<VistaInforme?> ObtenerAsync(Guid id, CancellationToken ct = default) =>
            Task.FromResult(_datos.SingleOrDefault(v => v.Id == id));

        public Task<IReadOnlyList<VistaInforme>> ListarVisiblesAsync(Guid empresaId, Guid usuarioId, string pantalla, CancellationToken ct = default) =>
            Task.FromResult<IReadOnlyList<VistaInforme>>(_datos
                .Where(v => v.EmpresaId == empresaId && v.Pantalla == pantalla && (v.UsuarioId == usuarioId || v.UsuarioId == null))
                .ToList());

        public Task<IReadOnlyList<VistaInforme>> ListarPrivadasAsync(Guid empresaId, Guid usuarioId, string pantalla, CancellationToken ct = default) =>
            Task.FromResult<IReadOnlyList<VistaInforme>>(_datos
                .Where(v => v.EmpresaId == empresaId && v.Pantalla == pantalla && v.UsuarioId == usuarioId)
                .ToList());
    }

    private sealed class UnidadTrabajoFalsa : IUnidadDeTrabajoOrganizacion
    {
        public Task<int> GuardarCambiosAsync(CancellationToken ct = default) => Task.FromResult(0);
        public Task BloquearAsync(string clave, CancellationToken ct = default) => Task.CompletedTask;
    }
}
