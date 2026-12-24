using AlxorCore.Divisas.Aplicacion;
using AlxorCore.Divisas.Dominio;
using AlxorCore.Divisas.Infraestructura;
using AlxorCore.Nucleo.Aplicacion;
using AlxorCore.Nucleo.Comun;
using AlxorCore.Nucleo.Resultados;
using FluentAssertions;
using Xunit;

namespace AlxorCore.Divisas.Tests;

public class TasaDeCambioTests
{
    [Theory]
    [InlineData(1.0850)]
    [InlineData(163.45)]
    [InlineData(1712.3456)]
    [InlineData(18250.75)]
    [InlineData(0.8571)]
    public void Lo_que_se_pone_por_un_euro_se_vuelve_a_leer_igual(double porEuro) =>
        TasaDeCambio.PorEuro(TasaDeCambio.DePorEuro((decimal)porEuro)).Should().Be((decimal)porEuro);

    [Fact]
    public void Sin_tasa_no_hay_cambio_al_reves() => TasaDeCambio.PorEuro(0m).Should().Be(0m);
}

public class TiposBancoCentralTests
{
    /// <summary>Un trozo del fichero de noventa días tal como lo publica.</summary>
    internal const string Fichero = """
        <?xml version="1.0" encoding="UTF-8"?>
        <gesmes:Envelope xmlns:gesmes="http://www.gesmes.org/xml/2002-08-01" xmlns="http://www.ecb.int/vocabulary/2002-08-01/eurofxref">
          <gesmes:subject>Reference rates</gesmes:subject>
          <gesmes:Sender><gesmes:name>European Central Bank</gesmes:name></gesmes:Sender>
          <Cube>
            <Cube time="2026-03-03"><Cube currency="USD" rate="1.0850"/><Cube currency="JPY" rate="163.45"/><Cube currency="XXX" rate="2"/></Cube>
            <Cube time="2026-03-02"><Cube currency="USD" rate="1.0800"/><Cube currency="GBP" rate="N/A"/></Cube>
          </Cube>
        </gesmes:Envelope>
        """;

    private static readonly DateOnly Dos = new(2026, 3, 2);
    private static readonly DateOnly Tres = new(2026, 3, 3);

    [Fact]
    public void Lee_el_fichero_del_banco_y_deja_fuera_lo_que_no_entiende() =>
        TiposBancoCentralEuropeo.Leer(Fichero).Should().Equal(new CambioPublicado(Tres, "USD", 1.0850m), new CambioPublicado(Tres, "JPY", 163.45m), new CambioPublicado(Tres, "XXX", 2m),
            new CambioPublicado(Dos, "USD", 1.0800m));

    [Fact]
    public async Task Trae_los_que_faltan_cambia_los_suyos_y_respeta_los_puestos_a_mano()
    {
        var empresa = Guid.NewGuid();
        var repositorio = new Repositorio();
        repositorio.Agregar(TipoCambio.Crear(empresa, "USD", Tres, 0.90m, new RelojFijo()).Valor);
        repositorio.Agregar(TipoCambio.Crear(empresa, "USD", Dos, 0.80m, new RelojFijo(), OrigenCambio.BancoCentralEuropeo).Valor);
        var caso = new TraerTiposBancoCentral(new Banco(Resultado.Ok(TiposBancoCentralEuropeo.Leer(Fichero))), repositorio, new SinGuardar(), new RelojFijo());

        (await caso.EjecutarAsync(empresa)).Valor.Should().Be(new TiposTraidosDto(Tres, Divisas: 2, Nuevos: 2, APropios: 1));

        repositorio.Todos.Select(t => (t.Fecha, t.Divisa, t.PorEuro, t.Origen)).Should().BeEquivalentTo(new[]
        {
            (Tres, "USD", 1.111111m, OrigenCambio.Manual), (Dos, "USD", 1.08m, OrigenCambio.BancoCentralEuropeo), (Tres, "JPY", 163.45m, OrigenCambio.BancoCentralEuropeo),
        });
        (await caso.EjecutarAsync(empresa)).Valor.Nuevos.Should().Be(0);
    }

    [Fact]
    public async Task Si_el_banco_no_responde_o_no_trae_nada_lo_dice()
    {
        var caido = new TraerTiposBancoCentral(new Banco(Resultado.Fallo<IReadOnlyList<CambioPublicado>>(Error.Conflicto("divisa.bce_no_responde", "No responde."))), new Repositorio(), new SinGuardar(), new RelojFijo());
        (await caido.EjecutarAsync(Guid.NewGuid())).Error.Codigo.Should().Be("divisa.bce_no_responde");

        var vacio = new TraerTiposBancoCentral(new Banco(Resultado.Ok<IReadOnlyList<CambioPublicado>>([])), new Repositorio(), new SinGuardar(), new RelojFijo());
        (await vacio.EjecutarAsync(Guid.NewGuid())).Error.Codigo.Should().Be("divisa.bce_vacio");
    }

    [Theory]
    [InlineData(1.05, 1.085, false)]
    [InlineData(1.085, 0.9217, true)]
    [InlineData(0.8571, 1.1667, true)]
    [InlineData(0.98, 1.01, false)]
    [InlineData(163.45, 1.6345, true)]
    public async Task Avisa_si_el_cambio_parece_puesto_al_reves(double antes, double porEuro, bool avisa)
    {
        var (empresa, repositorio, avisos) = (Guid.NewGuid(), new Repositorio(), new AvisosPeticion());
        repositorio.Agregar(TipoCambio.Crear(empresa, "USD", Dos, TasaDeCambio.DePorEuro((decimal)antes), new RelojFijo()).Valor);

        (await new RegistrarTipoCambio(repositorio, repositorio, new SinGuardar(), new RelojFijo(), avisos).EjecutarAsync(empresa, "usd", Tres, null, (decimal)porEuro)).Valor.PorEuro.Should().Be((decimal)porEuro);

        avisos.Avisos.Should().HaveCount(avisa ? 1 : 0);
        if (avisa && porEuro == 0.9217)
        {
            avisos.Avisos[0].Should().Be("El 02/03/2026 un euro equivalía a 1,085 USD y ahora a 0,9217: comprueba que el cambio no esté invertido.");
        }
    }

    private sealed class Banco(Resultado<IReadOnlyList<CambioPublicado>> respuesta) : ITiposBancoCentralEuropeo
    {
        public Task<Resultado<IReadOnlyList<CambioPublicado>>> UltimosAsync(CancellationToken ct = default) => Task.FromResult(respuesta);
    }

    private sealed class SinGuardar : IUnidadDeTrabajoDivisas
    {
        public Task<int> GuardarCambiosAsync(CancellationToken ct = default) => Task.FromResult(0);

        public Task BloquearAsync(string clave, CancellationToken ct = default) => Task.CompletedTask;
    }

    private sealed class Repositorio : IRepositorioTiposCambio, IConsultaTiposCambio
    {
        public List<TipoCambio> Todos { get; } = [];

        public Task<TipoCambio?> ObtenerPorIdAsync(Guid id, CancellationToken ct = default) => Task.FromResult(Todos.Find(t => t.Id == id));

        public Task<TipoCambio?> ObtenerPorDivisaFechaAsync(Guid empresaId, string divisa, DateOnly fecha, CancellationToken ct = default) =>
            Task.FromResult(Todos.Find(t => t.Divisa == divisa && t.Fecha == fecha));

        public Task<IReadOnlyList<TipoCambio>> DeFechasAsync(Guid empresaId, DateOnly desde, DateOnly hasta, CancellationToken ct = default) =>
            Task.FromResult<IReadOnlyList<TipoCambio>>(Todos.FindAll(t => t.Fecha >= desde && t.Fecha <= hasta));

        public void Agregar(TipoCambio tipoCambio) => Todos.Add(tipoCambio);

        public void Eliminar(TipoCambio tipoCambio) => Todos.Remove(tipoCambio);

        public Task<IReadOnlyList<TipoCambio>> ListarAsync(Guid empresaId, string? divisa = null, int? limite = null, CancellationToken ct = default) => Task.FromResult<IReadOnlyList<TipoCambio>>(Todos);

        public Task<IReadOnlyDictionary<string, (TipoCambio Ultimo, int Cambios)>> UltimosAsync(Guid empresaId, CancellationToken ct = default) => throw new NotSupportedException();

        public Task<CambioVigente?> VigenteAsync(Guid empresaId, string divisa, DateOnly fecha, CancellationToken ct = default) =>
            Task.FromResult(Todos.Where(t => t.Divisa == divisa && t.Fecha <= fecha).OrderByDescending(t => t.Fecha).Select(t => new CambioVigente(t.TasaEur, t.Fecha)).FirstOrDefault());
    }
}
