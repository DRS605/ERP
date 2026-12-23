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

/// <summary>Pruebas del caso de uso de <b>avisos internos</b>: envío validado, bandeja y leído.</summary>
public class AvisosCasoTests
{
    private static readonly IReloj Reloj = new RelojFijo();
    private static readonly Guid Grupo = Guid.NewGuid();
    private static readonly Guid Empresa = Guid.NewGuid();
    private static readonly Guid Ana = Guid.NewGuid();
    private static readonly Guid Beto = Guid.NewGuid();
    private static readonly Guid Caro = Guid.NewGuid();
    private static readonly Guid Externo = Guid.NewGuid();

    private static GestionAvisos Crear(out RepositorioAvisosEnMemoria repo, params (Guid Id, string Rol)[] miembros)
    {
        repo = new RepositorioAvisosEnMemoria();
        var lista = miembros.Length > 0 ? miembros : new[] { (Ana, "propietario"), (Beto, "usuario") };
        return new GestionAvisos(repo, new MembresiasFake(Empresa, Reloj, lista), new UnidadTrabajoFalsa(), Reloj);
    }

    private static EnviarAvisoComando Comando(Guid para, string asunto = "Asiento raro") =>
        new(para, asunto, "Échale un ojo al #123", PrioridadAviso.Alta, "asiento", "123", "Asiento #123", "contabilidad");

    [Fact]
    public async Task Enviar_a_un_miembro_lo_deja_en_su_bandeja_y_cuenta_como_no_leido()
    {
        var caso = Crear(out _);

        var r = await caso.EnviarAsync(Grupo, Empresa, Ana, Comando(Beto));
        r.EsCorrecto.Should().BeTrue();

        var recibidos = await caso.RecibidosAsync(Empresa, Beto, soloNoLeidos: false);
        recibidos.Should().ContainSingle(a => a.Asunto == "Asiento raro" && a.DeUsuarioId == Ana);
        (await caso.ContarNoLeidosAsync(Empresa, Beto)).Should().Be(1);
        (await caso.ContarNoLeidosAsync(Empresa, Ana)).Should().Be(0);
    }

    [Fact]
    public async Task Enviar_a_quien_no_es_miembro_falla()
    {
        var caso = Crear(out _);

        var r = await caso.EnviarAsync(Grupo, Empresa, Ana, Comando(Externo));

        r.EsFallo.Should().BeTrue();
        r.Error.Tipo.Should().Be(TipoError.Validacion);
    }

    [Fact]
    public async Task Marcar_leido_por_el_destinatario_baja_el_contador()
    {
        var caso = Crear(out _);
        var enviado = await caso.EnviarAsync(Grupo, Empresa, Ana, Comando(Beto));

        (await caso.MarcarLeidoAsync(enviado.Valor.Id, Beto)).EsCorrecto.Should().BeTrue();

        (await caso.ContarNoLeidosAsync(Empresa, Beto)).Should().Be(0);
    }

    [Fact]
    public async Task Otro_usuario_no_puede_marcar_leido_un_aviso_ajeno()
    {
        var caso = Crear(out _);
        var enviado = await caso.EnviarAsync(Grupo, Empresa, Ana, Comando(Beto));

        var r = await caso.MarcarLeidoAsync(enviado.Valor.Id, Ana);

        r.EsFallo.Should().BeTrue();
        r.Error.Tipo.Should().Be(TipoError.Prohibido);
    }

    [Fact]
    public async Task Marcar_todos_leidos_vacia_el_contador()
    {
        var caso = Crear(out _);
        await caso.EnviarAsync(Grupo, Empresa, Ana, Comando(Beto, "Uno"));
        await caso.EnviarAsync(Grupo, Empresa, Ana, Comando(Beto, "Dos"));

        var marcados = await caso.MarcarTodosLeidosAsync(Empresa, Beto);

        marcados.Should().Be(2);
        (await caso.ContarNoLeidosAsync(Empresa, Beto)).Should().Be(0);
    }

    [Fact]
    public async Task Enviados_lista_los_del_remitente()
    {
        var caso = Crear(out _);
        await caso.EnviarAsync(Grupo, Empresa, Ana, Comando(Beto, "Para Beto"));

        var enviados = await caso.EnviadosAsync(Empresa, Ana);

        enviados.Should().ContainSingle(a => a.Asunto == "Para Beto" && a.ParaUsuarioId == Beto);
    }

    [Fact]
    public async Task Enviar_a_un_rol_llega_a_todos_sus_miembros_con_lote_y_etiqueta()
    {
        var caso = Crear(out _, (Ana, "propietario"), (Beto, "usuario"), (Caro, "usuario"));

        var r = await caso.EnviarARolAsync(Grupo, Empresa, Ana, "usuario", "Contabilidad", Comando(Guid.Empty, "Revisad esto"));

        r.EsCorrecto.Should().BeTrue();
        r.Valor.Should().Be(2);

        var deBeto = await caso.RecibidosAsync(Empresa, Beto, soloNoLeidos: false);
        var deCaro = await caso.RecibidosAsync(Empresa, Caro, soloNoLeidos: false);
        deBeto.Should().ContainSingle(a => a.DestinoEtiqueta == "Contabilidad" && a.LoteId != null);
        deCaro.Should().ContainSingle(a => a.DestinoEtiqueta == "Contabilidad");
        deBeto[0].LoteId.Should().Be(deCaro[0].LoteId); // misma tanda
    }

    [Fact]
    public async Task Enviar_a_un_rol_excluye_al_propio_remitente()
    {
        var caso = Crear(out _, (Ana, "contable"), (Beto, "contable"));

        var r = await caso.EnviarARolAsync(Grupo, Empresa, Ana, "contable", "Contables", Comando(Guid.Empty));

        r.EsCorrecto.Should().BeTrue();
        r.Valor.Should().Be(1); // solo Beto, no Ana
        (await caso.ContarNoLeidosAsync(Empresa, Ana)).Should().Be(0);
    }

    [Fact]
    public async Task Responder_crea_un_mensaje_en_el_mismo_hilo_invirtiendo_remitente()
    {
        var caso = Crear(out _);
        var original = (await caso.EnviarAsync(Grupo, Empresa, Ana, Comando(Beto))).Valor;

        var resp = await caso.ResponderAsync(Empresa, Beto, original.Id, "Lo he mirado, cuadra.", PrioridadAviso.Normal);

        resp.EsCorrecto.Should().BeTrue();
        resp.Valor.DeUsuarioId.Should().Be(Beto);
        resp.Valor.ParaUsuarioId.Should().Be(Ana);
        resp.Valor.HiloId.Should().Be(original.HiloId);
        resp.Valor.RefTipo.Should().Be(original.RefTipo); // arrastra la referencia
    }

    [Fact]
    public async Task El_hilo_devuelve_toda_la_conversacion_de_los_dos_participantes()
    {
        var caso = Crear(out _);
        var original = (await caso.EnviarAsync(Grupo, Empresa, Ana, Comando(Beto))).Valor;
        await caso.ResponderAsync(Empresa, Beto, original.Id, "Respuesta de Beto", PrioridadAviso.Normal);
        await caso.ResponderAsync(Empresa, Ana, original.Id, "Gracias", PrioridadAviso.Normal);

        var hiloAna = await caso.HiloAsync(Empresa, Ana, original.HiloId);
        var hiloBeto = await caso.HiloAsync(Empresa, Beto, original.HiloId);

        hiloAna.Should().HaveCount(3);
        hiloBeto.Should().HaveCount(3);
        hiloAna.Select(m => m.Mensaje).Should().Contain(new[] { "Respuesta de Beto", "Gracias" });
    }

    [Fact]
    public async Task Abrir_el_hilo_marca_como_leidos_los_recibidos()
    {
        var caso = Crear(out _);
        var original = (await caso.EnviarAsync(Grupo, Empresa, Ana, Comando(Beto))).Valor;
        (await caso.ContarNoLeidosAsync(Empresa, Beto)).Should().Be(1);

        await caso.HiloAsync(Empresa, Beto, original.HiloId);

        (await caso.ContarNoLeidosAsync(Empresa, Beto)).Should().Be(0);
    }

    [Fact]
    public async Task No_puede_responder_quien_no_participa_en_la_conversacion()
    {
        var caso = Crear(out _, (Ana, "propietario"), (Beto, "usuario"), (Caro, "usuario"));
        var original = (await caso.EnviarAsync(Grupo, Empresa, Ana, Comando(Beto))).Valor;

        var r = await caso.ResponderAsync(Empresa, Caro, original.Id, "Me cuelo", PrioridadAviso.Normal);

        r.EsFallo.Should().BeTrue();
        r.Error.Tipo.Should().Be(TipoError.Prohibido);
    }

    [Fact]
    public async Task Enviar_a_un_rol_sin_miembros_falla()
    {
        var caso = Crear(out _, (Ana, "propietario"));

        var r = await caso.EnviarARolAsync(Grupo, Empresa, Ana, "usuario", "Usuarios", Comando(Guid.Empty));

        r.EsFallo.Should().BeTrue();
        r.Error.Tipo.Should().Be(TipoError.Validacion);
    }

    private sealed class RepositorioAvisosEnMemoria : IRepositorioAvisos
    {
        private readonly List<Aviso> _datos = new();

        public void Agregar(Aviso aviso) => _datos.Add(aviso);

        public Task<Aviso?> ObtenerAsync(Guid id, CancellationToken ct = default) =>
            Task.FromResult(_datos.SingleOrDefault(a => a.Id == id));

        public Task<IReadOnlyList<Aviso>> RecibidosAsync(Guid empresaId, Guid usuarioId, bool soloNoLeidos, int limite, CancellationToken ct = default) =>
            Task.FromResult<IReadOnlyList<Aviso>>(_datos
                .Where(a => a.EmpresaId == empresaId && a.ParaUsuarioId == usuarioId && (!soloNoLeidos || !a.Leido))
                .OrderByDescending(a => a.CreadoEn).Take(limite).ToList());

        public Task<IReadOnlyList<Aviso>> EnviadosAsync(Guid empresaId, Guid usuarioId, int limite, CancellationToken ct = default) =>
            Task.FromResult<IReadOnlyList<Aviso>>(_datos
                .Where(a => a.EmpresaId == empresaId && a.DeUsuarioId == usuarioId)
                .OrderByDescending(a => a.CreadoEn).Take(limite).ToList());

        public Task<int> ContarNoLeidosAsync(Guid empresaId, Guid usuarioId, CancellationToken ct = default) =>
            Task.FromResult(_datos.Count(a => a.EmpresaId == empresaId && a.ParaUsuarioId == usuarioId && !a.Leido));

        public Task<IReadOnlyList<Aviso>> NoLeidosParaMarcarAsync(Guid empresaId, Guid usuarioId, CancellationToken ct = default) =>
            Task.FromResult<IReadOnlyList<Aviso>>(_datos
                .Where(a => a.EmpresaId == empresaId && a.ParaUsuarioId == usuarioId && !a.Leido).ToList());

        public Task<IReadOnlyList<Aviso>> PorHiloAsync(Guid empresaId, Guid hiloId, Guid usuarioId, CancellationToken ct = default) =>
            Task.FromResult<IReadOnlyList<Aviso>>(_datos
                .Where(a => a.EmpresaId == empresaId && a.HiloId == hiloId && (a.DeUsuarioId == usuarioId || a.ParaUsuarioId == usuarioId))
                .OrderBy(a => a.CreadoEn).ToList());
    }

    private sealed class MembresiasFake : IRepositorioMembresias
    {
        private readonly Guid _empresa;
        private readonly IReloj _reloj;
        private readonly Dictionary<Guid, string> _miembros;

        public MembresiasFake(Guid empresa, IReloj reloj, IEnumerable<(Guid Id, string Rol)> miembros)
        {
            _empresa = empresa;
            _reloj = reloj;
            _miembros = miembros.ToDictionary(m => m.Id, m => m.Rol);
        }

        public Task<Membresia?> ObtenerAsync(Guid usuarioId, Guid empresaId, CancellationToken ct = default) =>
            Task.FromResult(empresaId == _empresa && _miembros.TryGetValue(usuarioId, out var rol)
                ? Membresia.Crear(usuarioId, empresaId, rol, _reloj)
                : null);

        public void Agregar(Membresia membresia) => throw new NotSupportedException();

        public Task<IReadOnlyList<Membresia>> ListarPorEmpresaAsync(Guid empresaId, CancellationToken ct = default) =>
            Task.FromResult<IReadOnlyList<Membresia>>(empresaId == _empresa
                ? _miembros.Select(kv => Membresia.Crear(kv.Key, empresaId, kv.Value, _reloj)).ToList()
                : new List<Membresia>());
    }

    private sealed class UnidadTrabajoFalsa : IUnidadDeTrabajoOrganizacion
    {
        public Task<int> GuardarCambiosAsync(CancellationToken ct = default) => Task.FromResult(0);
        public Task BloquearAsync(string clave, CancellationToken ct = default) => Task.CompletedTask;
    }
}
