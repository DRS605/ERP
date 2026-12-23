using AlxorCore.Nucleo.Aplicacion;
using AlxorCore.Nucleo.Comun;
using AlxorCore.Nucleo.Consultas;
using AlxorCore.Nucleo.Resultados;
using AlxorCore.Terceros.Aplicacion;
using AlxorCore.Terceros.Dominio;
using FluentAssertions;
using Xunit;

namespace AlxorCore.Terceros.Tests;

/// <summary>
/// T6b: control de bloqueos que aplican los documentos. Un bloqueo que cubre la operación la veta con su
/// motivo (409); un aviso la deja pasar y queda anotado para la respuesta; sin sujeto no hay bloqueos.
/// </summary>
public class ControlBloqueosTerceroTests
{
    private static readonly RelojFijo Reloj = new();
    private static readonly DateOnly Hoy = DateOnly.FromDateTime(Reloj.AhoraUtc.UtcDateTime);
    private static readonly Guid SujetoCliente = Guid.NewGuid();
    private static readonly Guid SujetoProveedor = Guid.NewGuid();

    private static ClienteDto Cliente(Guid? sujeto = null) => new(Guid.NewGuid(), "Talleres Ebro SA", "1", null, null, "", "", "", "", "ES",
        0m, true, false, null, null, null, null, null, null, null, SujetoId: sujeto ?? SujetoCliente);

    private static ProveedorDto Proveedor(bool acreedor = false) => new(Guid.NewGuid(), "Gestoría López", "7", null, null, "", "", "", "", "ES",
        0m, true, FormaPago.Transferencia, null, null, null, null, null, EsAcreedor: acreedor, SujetoId: SujetoProveedor);

    private static BloqueoTerceroDto Bloqueo(Guid sujeto, ProcesoBloqueado proceso, string motivo, NivelBloqueo nivel = NivelBloqueo.Bloqueo) =>
        new(Guid.NewGuid(), sujeto, proceso, motivo, null, null, true, nivel, true);

    private static (ControlBloqueosTercero Control, AvisosPeticion Avisos, BloqueosFalsos Bloqueos) Control(params BloqueoTerceroDto[] vigentes)
    {
        var avisos = new AvisosPeticion();
        var bloqueos = new BloqueosFalsos(vigentes);
        return (new ControlBloqueosTercero(bloqueos, new ClientesFalsos(), new ProveedoresFalsos(), Reloj, avisos), avisos, bloqueos);
    }

    [Fact]
    public async Task Un_bloqueo_de_ventas_veta_la_factura_con_su_motivo()
    {
        var (control, avisos, _) = Control(Bloqueo(SujetoCliente, ProcesoBloqueado.Ventas, "Impago reiterado"));

        var error = await control.ClienteAsync(Cliente(), ProcesoBloqueado.FacturasVenta, null);

        error.Should().NotBeNull();
        error!.Codigo.Should().Be("cliente.bloqueado");
        error.Tipo.Should().Be(TipoError.Conflicto);
        error.Mensaje.Should().Be("El cliente Talleres Ebro SA está bloqueado para ventas: Impago reiterado.");
        avisos.Avisos.Should().BeEmpty();
    }

    [Fact]
    public async Task Un_bloqueo_de_otra_operacion_no_veta()
    {
        var (control, _, _) = Control(Bloqueo(SujetoCliente, ProcesoBloqueado.Cobros, "En concurso"));

        (await control.ClienteAsync(Cliente(), ProcesoBloqueado.FacturasVenta, null)).Should().BeNull();
        (await control.ClienteAsync(Cliente(), ProcesoBloqueado.Cobros, null)).Should().NotBeNull();
    }

    [Fact]
    public async Task Un_aviso_deja_pasar_y_queda_anotado()
    {
        var (control, avisos, _) = Control(Bloqueo(SujetoCliente, ProcesoBloqueado.PedidosVenta, "Confirmar precios con Dirección", NivelBloqueo.Aviso));

        (await control.ClienteAsync(Cliente(), ProcesoBloqueado.PedidosVenta, null)).Should().BeNull();

        avisos.Avisos.Should().ContainSingle()
            .Which.Should().Be("El cliente Talleres Ebro SA tiene un aviso en pedidos de venta: Confirmar precios con Dirección.");
    }

    [Fact]
    public async Task Con_aviso_y_bloqueo_manda_el_bloqueo()
    {
        var (control, avisos, _) = Control(
            Bloqueo(SujetoCliente, ProcesoBloqueado.Ventas, "Revisar", NivelBloqueo.Aviso),
            Bloqueo(SujetoCliente, ProcesoBloqueado.Todo, "Concurso de acreedores."));

        var error = await control.ClienteAsync(Cliente(), ProcesoBloqueado.Presupuestos, null);

        error!.Mensaje.Should().Be("El cliente Talleres Ebro SA está bloqueado para cualquier operación: Concurso de acreedores.");
        avisos.Avisos.Should().BeEmpty();
    }

    [Fact]
    public async Task Proveedor_y_acreedor_se_nombran_como_tales()
    {
        var (control, _, _) = Control(Bloqueo(SujetoProveedor, ProcesoBloqueado.Pagos, "Embargo de la AEAT"));

        var acreedor = await control.ProveedorAsync(Proveedor(acreedor: true), ProcesoBloqueado.Pagos, null);
        acreedor!.Codigo.Should().Be("proveedor.bloqueado");
        acreedor.Mensaje.Should().StartWith("El acreedor Gestoría López está bloqueado para pagos");

        (await control.ProveedorAsync(Proveedor(), ProcesoBloqueado.Pagos, null))!.Mensaje.Should().StartWith("El proveedor Gestoría López");
    }

    [Fact]
    public async Task Sin_sujeto_no_hay_bloqueos_ni_consulta()
    {
        var (control, _, bloqueos) = Control(Bloqueo(SujetoCliente, ProcesoBloqueado.Todo, "x"));

        var sinSujeto = new TerceroControlado(RolBloqueo.Cliente, null, "Contado");
        (await control.ComprobarAsync(sinSujeto, ProcesoBloqueado.FacturasVenta, null)).Should().BeNull();
        bloqueos.Consultas.Should().Be(0);
    }

    [Fact]
    public async Task Sin_fecha_comprueba_hoy_y_con_fecha_la_del_documento()
    {
        var (control, _, bloqueos) = Control();

        await control.ClienteAsync(Cliente(), ProcesoBloqueado.FacturasVenta, null);
        bloqueos.UltimaFecha.Should().Be(Hoy);

        await control.ClienteAsync(Cliente(), ProcesoBloqueado.FacturasVenta, new DateOnly(2026, 6, 30));
        bloqueos.UltimaFecha.Should().Be(new DateOnly(2026, 6, 30));
    }

    [Fact]
    public async Task Vetados_devuelve_solo_los_bloqueados_y_anota_los_avisos_del_resto()
    {
        var otro = Guid.NewGuid();
        var (control, avisos, bloqueos) = Control(
            Bloqueo(SujetoCliente, ProcesoBloqueado.Cobros, "Devuelve todos los recibos"),
            Bloqueo(otro, ProcesoBloqueado.Cobros, "Avisar antes de girar", NivelBloqueo.Aviso));

        var vetados = await control.VetadosAsync(
            [TerceroControlado.De(Cliente()), TerceroControlado.De(Cliente(otro)), TerceroControlado.De(Cliente())], ProcesoBloqueado.Cobros, null);

        vetados.Should().ContainSingle().Which.Key.Should().Be(SujetoCliente);
        vetados[SujetoCliente].Should().Contain("bloqueado para cobros por remesa");
        avisos.Avisos.Should().ContainSingle().Which.Should().Contain("Avisar antes de girar");
        bloqueos.Consultas.Should().Be(1, "una sola consulta para todos los terceros");
    }

    private sealed class BloqueosFalsos(IReadOnlyList<BloqueoTerceroDto> vigentes) : IBloqueosTercero
    {
        public int Consultas { get; private set; }

        public DateOnly? UltimaFecha { get; private set; }

        public Task<IReadOnlyList<BloqueoTerceroDto>> VigentesAsync(IReadOnlyCollection<Guid>? sujetos, DateOnly fecha, CancellationToken ct = default)
        {
            Consultas++;
            UltimaFecha = fecha;
            return Task.FromResult<IReadOnlyList<BloqueoTerceroDto>>(vigentes.Where(b => sujetos is null || sujetos.Contains(b.SujetoId)).ToList());
        }
    }

    private sealed class ClientesFalsos : IConsultaClientes
    {
        public Task<ClienteDto?> ObtenerAsync(Guid clienteId, CancellationToken ct = default) => Task.FromResult<ClienteDto?>(null);

        public Task<IReadOnlyList<ClienteDto>> ListarAsync(Guid grupoId, bool incluirInactivos = false, IReadOnlyCollection<Guid>? actividadesPermitidas = null,
            CancellationToken ct = default) => throw new NotSupportedException();

        public Task<PaginaResultado<ClienteDto>> BuscarAsync(Guid grupoId, FiltroTerceros filtro, Paginacion paginacion, CancellationToken ct = default) =>
            throw new NotSupportedException();

        public Task<IReadOnlyList<ClienteFacturadoAOtro>> FacturadosAAsync(Guid clienteId, CancellationToken ct = default) => throw new NotSupportedException();
    }

    private sealed class ProveedoresFalsos : IConsultaProveedores
    {
        public Task<ProveedorDto?> ObtenerAsync(Guid proveedorId, CancellationToken ct = default) => Task.FromResult<ProveedorDto?>(null);

        public Task<IReadOnlyList<ProveedorDto>> ListarAsync(Guid grupoId, bool incluirInactivos = false, IReadOnlyCollection<Guid>? actividadesPermitidas = null,
            CancellationToken ct = default) => throw new NotSupportedException();

        public Task<PaginaResultado<ProveedorDto>> BuscarAsync(Guid grupoId, FiltroTerceros filtro, Paginacion paginacion, CancellationToken ct = default) =>
            throw new NotSupportedException();
    }
}
