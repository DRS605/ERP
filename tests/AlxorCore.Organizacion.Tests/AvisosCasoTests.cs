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
        return new GestionAvisos(repo, new MembresiasFake(Empresa, Reloj, lista), new UnidadTrabajoFalsa(), Reloj, new AjustesFalsos());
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

    [Theory]
    [InlineData("Ninguno", PrioridadAviso.Alta, "Aprobacion", EstadoCorreoAviso.NoProcede)]
    [InlineData("Importantes", PrioridadAviso.Alta, "asiento", EstadoCorreoAviso.Pendiente)]
    [InlineData("Importantes", PrioridadAviso.Normal, "Aprobacion", EstadoCorreoAviso.Pendiente)]
    [InlineData("Importantes", PrioridadAviso.Normal, "asiento", EstadoCorreoAviso.NoProcede)]
    [InlineData("Todos", PrioridadAviso.Normal, null, EstadoCorreoAviso.Pendiente)]
    public async Task Va_por_correo_segun_lo_que_diga_la_empresa(string deLaEmpresa, PrioridadAviso prioridad, string? referencia, EstadoCorreoAviso esperado)
    {
        var repo = new RepositorioAvisosEnMemoria();
        var caso = new GestionAvisos(repo, new MembresiasFake(Empresa, Reloj, [(Ana, "propietario"), (Beto, "usuario")]), new UnidadTrabajoFalsa(), Reloj, new AjustesFalsos(deLaEmpresa));

        await caso.EnviarAsync(Grupo, Empresa, Ana, new(Beto, "Asunto", "Mensaje", prioridad, referencia));
        await caso.EnviarARolAsync(Grupo, Empresa, Ana, "usuario", "Usuarios", new(Guid.Empty, "Asunto", "Mensaje", prioridad, referencia));

        (await repo.RecibidosAsync(Empresa, Beto, false, 10)).Should().HaveCount(2).And.OnlyContain(a => a.Correo == esperado);
    }

    [Fact]
    public async Task Manda_lo_que_elige_cada_usuario()
    {
        var membresias = new MembresiasFake(Empresa, Reloj, [(Ana, "propietario"), (Beto, "usuario")]);
        var repo = new RepositorioAvisosEnMemoria();
        var caso = new GestionAvisos(repo, membresias, new UnidadTrabajoFalsa(), Reloj, new AjustesFalsos("Ninguno"));

        (await caso.CambiarPreferenciaAsync(Grupo, Empresa, Beto, AvisosPorCorreo.Todos)).Valor.Should().Be(new PreferenciaAvisos(AvisosPorCorreo.Todos, AvisosPorCorreo.Ninguno));
        var primero = (await caso.EnviarAsync(Grupo, Empresa, Ana, new(Beto, "Asunto", "Mensaje"))).Valor;
        (await repo.ObtenerAsync(primero.Id))!.Correo.Should().Be(EstadoCorreoAviso.Pendiente);

        // Ana sigue la de la empresa: la respuesta no le llega por correo.
        var respuesta = (await caso.ResponderAsync(Empresa, Beto, primero.Id, "Visto", PrioridadAviso.Alta)).Valor;
        (await repo.ObtenerAsync(respuesta.Id))!.Correo.Should().Be(EstadoCorreoAviso.NoProcede);
        (await caso.PreferenciaAsync(Grupo, Empresa, Externo)).Error.Codigo.Should().Be("aviso.usuario_no_miembro");
    }

    [Fact]
    public void El_correo_que_no_sale_se_reintenta_y_acaba_en_fallido()
    {
        var aviso = Aviso.Crear(Grupo, Empresa, Ana, Beto, "Asunto", "Mensaje", PrioridadAviso.Alta, null, null, null, null, Reloj).Valor;
        aviso.EnviarPorCorreo(AvisosPorCorreo.Importantes);
        var ahora = Reloj.AhoraUtc;

        aviso.CorreoNoAdmitido(ahora);
        aviso.CorreoDesde.Should().Be(ahora.AddMinutes(5));
        for (var i = 0; i < 3; i++)
        {
            aviso.CorreoNoAdmitido(ahora);
        }

        aviso.CorreoDesde.Should().Be(ahora.AddHours(4));
        aviso.SigueEnElCorreo(ahora.AddHours(4)).Should().BeTrue();
        aviso.CorreoNoAdmitido(ahora);
        (aviso.Correo, aviso.CorreoDesde).Should().Be((EstadoCorreoAviso.Fallido, null));
    }

    [Fact]
    public void Un_aviso_leido_o_antiguo_ya_no_se_manda_por_correo()
    {
        Aviso Nuevo()
        {
            var aviso = Aviso.Crear(Grupo, Empresa, Ana, Beto, "Asunto", "Mensaje", PrioridadAviso.Alta, null, null, null, null, Reloj).Valor;
            aviso.EnviarPorCorreo(AvisosPorCorreo.Todos);
            return aviso;
        }

        var leido = Nuevo();
        leido.MarcarLeido(Reloj);
        leido.SigueEnElCorreo(Reloj.AhoraUtc).Should().BeFalse();
        leido.Correo.Should().Be(EstadoCorreoAviso.Descartado);

        var antiguo = Nuevo();
        antiguo.SigueEnElCorreo(Reloj.AhoraUtc + Aviso.VigenciaDelCorreo + TimeSpan.FromMinutes(1)).Should().BeFalse();
        antiguo.CorreoDesde.Should().BeNull();
    }

    private sealed class AjustesFalsos(string avisos = "Importantes") : AlxorCore.Nucleo.Aplicacion.IAjustes
    {
        public Task<string> ObtenerTextoAsync(Guid grupoId, Guid? empresaId, string clave, CancellationToken ct = default) => Task.FromResult(clave == CatalogoAjustes.CorreoAvisos ? avisos : string.Empty);
        public Task<int> ObtenerEnteroAsync(Guid grupoId, Guid? empresaId, string clave, CancellationToken ct = default) => throw new NotSupportedException();
        public Task<decimal> ObtenerDecimalAsync(Guid grupoId, Guid? empresaId, string clave, CancellationToken ct = default) => throw new NotSupportedException();
        public Task<bool> ObtenerBooleanoAsync(Guid grupoId, Guid? empresaId, string clave, CancellationToken ct = default) => throw new NotSupportedException();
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

        public Task<IReadOnlyList<Guid>> EmpresasConCorreoPendienteAsync(DateTimeOffset ahora, CancellationToken ct = default) =>
            Task.FromResult<IReadOnlyList<Guid>>(_datos.Where(a => a.CorreoDesde <= ahora).Select(a => a.EmpresaId).Distinct().ToList());

        public Task<IReadOnlyList<Aviso>> ConCorreoPendienteAsync(Guid empresaId, DateTimeOffset ahora, int limite, CancellationToken ct = default) =>
            Task.FromResult<IReadOnlyList<Aviso>>(_datos.Where(a => a.EmpresaId == empresaId && a.CorreoDesde <= ahora).Take(limite).ToList());
    }

    private sealed class MembresiasFake : IRepositorioMembresias
    {
        private readonly Guid _empresa;
        private readonly Dictionary<Guid, Membresia> _miembros;

        public MembresiasFake(Guid empresa, IReloj reloj, IEnumerable<(Guid Id, string Rol)> miembros)
        {
            _empresa = empresa;
            _miembros = miembros.ToDictionary(m => m.Id, m => Membresia.Crear(m.Id, empresa, m.Rol, reloj));
        }

        public Task<Membresia?> ObtenerAsync(Guid usuarioId, Guid empresaId, CancellationToken ct = default) =>
            Task.FromResult(empresaId == _empresa ? _miembros.GetValueOrDefault(usuarioId) : null);

        public void Agregar(Membresia membresia) => throw new NotSupportedException();

        public Task<IReadOnlyList<Membresia>> ListarPorEmpresaAsync(Guid empresaId, CancellationToken ct = default) =>
            Task.FromResult<IReadOnlyList<Membresia>>(empresaId == _empresa ? _miembros.Values.ToList() : []);
    }

    private sealed class UnidadTrabajoFalsa : IUnidadDeTrabajoOrganizacion
    {
        public Task<int> GuardarCambiosAsync(CancellationToken ct = default) => Task.FromResult(0);
        public Task BloquearAsync(string clave, CancellationToken ct = default) => Task.CompletedTask;
    }
}
