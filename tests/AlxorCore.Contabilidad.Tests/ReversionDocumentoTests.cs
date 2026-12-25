using AlxorCore.Contabilidad.Aplicacion;
using AlxorCore.Contabilidad.Dominio;
using AlxorCore.Nucleo.Aplicacion;
using AlxorCore.Nucleo.Tiempo;
using FluentAssertions;
using Xunit;

namespace AlxorCore.Contabilidad.Tests;

public sealed class ReversionDocumentoTests
{
    private static readonly Guid Empresa = Guid.NewGuid();
    private static readonly IReloj Reloj = new RelojFijo();

    [Fact]
    public async Task Revertir_un_documento_contabilizado_genera_un_contrasiento_con_debe_y_haber_invertidos()
    {
        var gastoId = Guid.NewGuid();
        var doc = DocumentoPendiente.Crear(Empresa, DocCompra(gastoId), Reloj.AhoraUtc);
        // Asiento original de compra: Debe gasto 100 / Haber proveedores 100.
        var original = Asiento.Crear(Empresa, 2026, 1, new DateOnly(2026, 6, 1), "Gasto X", "Compra",
            new[] { new LineaAsiento("600", 100m, 0m, "gasto"), new LineaAsiento("400", 0m, 100m, "proveedor") }, Reloj).Valor;
        doc.MarcarContabilizado(original.Id);

        var pend = new FakePendientes(doc);
        var asi = new FakeAsientos(original);
        var sut = new ReversionDocumento(pend, asi, new FakeUoW(), Reloj);

        await sut.RevertirAsync(Empresa, "Gasto", gastoId);

        doc.Estado.Should().Be(EstadoContabilizacion.Anulado);
        asi.Agregados.Should().HaveCount(1);
        var contra = asi.Agregados[0];
        contra.Origen.Should().Be("Anulacion");
        contra.TotalDebe.Should().Be(100m);
        contra.TotalHaber.Should().Be(100m);
        // Cada apunte queda con el debe y el haber intercambiados respecto del original.
        contra.Apuntes.Single(a => a.CuentaCodigo == "600").Haber.Should().Be(100m);
        contra.Apuntes.Single(a => a.CuentaCodigo == "600").Debe.Should().Be(0m);
        contra.Apuntes.Single(a => a.CuentaCodigo == "400").Debe.Should().Be(100m);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Al_corregirlo_el_contrasiento_va_en_su_fecha_salvo_que_su_ejercicio_este_cerrado(bool cerrado)
    {
        var doc = DocumentoPendiente.Crear(Empresa, DocCompra(Guid.NewGuid()), Reloj.AhoraUtc);
        var dia = Reloj.Hoy.AddYears(-1);
        var original = Asiento.Crear(Empresa, dia.Year, 1, dia, "Gasto X", "Compra", new[] { new LineaAsiento("600", 100m, 0m), new LineaAsiento("400", 0m, 100m) }, Reloj).Valor;
        doc.MarcarContabilizado(original.Id);
        var asientos = new FakeAsientos(original) { Cerrado = cerrado };

        await new ReversionDocumento(new FakePendientes(doc), asientos, new FakeUoW(), Reloj).RevertirEnSuFechaAsync(Empresa, "Gasto", doc.OrigenId);

        var contra = asientos.Agregados.Single();
        contra.Fecha.Should().Be(cerrado ? Reloj.Hoy : dia);
        contra.Ejercicio.Should().Be(contra.Fecha.Year);
    }

    [Fact]
    public async Task Revertir_un_documento_solo_pendiente_lo_anula_sin_contrasiento()
    {
        var gastoId = Guid.NewGuid();
        var doc = DocumentoPendiente.Crear(Empresa, DocCompra(gastoId), Reloj.AhoraUtc); // Pendiente, sin asiento
        var asi = new FakeAsientos(null);
        var sut = new ReversionDocumento(new FakePendientes(doc), asi, new FakeUoW(), Reloj);

        await sut.RevertirAsync(Empresa, "Gasto", gastoId);

        doc.Estado.Should().Be(EstadoContabilizacion.Anulado);
        asi.Agregados.Should().BeEmpty();
    }

    [Fact]
    public async Task Revertir_sin_pendiente_no_hace_nada()
    {
        var asi = new FakeAsientos(null);
        var sut = new ReversionDocumento(new FakePendientes(null), asi, new FakeUoW(), Reloj);
        await sut.RevertirAsync(Empresa, "Gasto", Guid.NewGuid());
        asi.Agregados.Should().BeEmpty();
    }

    private static DocumentoContabilizable DocCompra(Guid gastoId) => new(
        SentidoContable.Compra, "Gasto", gastoId, "Gasto X", null, "Prov SL", new DateOnly(2026, 6, 1),
        100m, "IVA21", 0m, 0m, 0m, 100m);

    private sealed class FakePendientes : IRepositorioDocumentosPendientes
    {
        private readonly DocumentoPendiente? _doc;
        public FakePendientes(DocumentoPendiente? doc) => _doc = doc;
        public void Agregar(DocumentoPendiente documento) { }
        public Task<DocumentoPendiente?> ObtenerAsync(Guid id, CancellationToken ct = default) => Task.FromResult(_doc);
        public Task<bool> ExistePorOrigenAsync(Guid empresaId, string origenTipo, Guid origenId, CancellationToken ct = default) => Task.FromResult(_doc is not null);
        public Task<DocumentoPendiente?> ObtenerPorOrigenAsync(Guid empresaId, string origenTipo, Guid origenId, CancellationToken ct = default) => Task.FromResult(_doc);
        public Task<IReadOnlyList<DocumentoPendiente>> ListarPendientesAsync(Guid empresaId, CancellationToken ct = default) => Task.FromResult<IReadOnlyList<DocumentoPendiente>>(Array.Empty<DocumentoPendiente>());
        public Task<IReadOnlyList<DocumentoPendiente>> ListarAsync(Guid empresaId, CancellationToken ct = default) => Task.FromResult<IReadOnlyList<DocumentoPendiente>>(Array.Empty<DocumentoPendiente>());
    }

    private sealed class FakeAsientos : IRepositorioAsientos
    {
        private readonly Asiento? _original;
        public List<Asiento> Agregados { get; } = new();
        public FakeAsientos(Asiento? original) => _original = original;
        public void Agregar(Asiento asiento) => Agregados.Add(asiento);
        public Task<Asiento?> ObtenerAsync(Guid id, CancellationToken ct = default) => Task.FromResult(_original);
        public Task<int> SiguienteNumeroAsync(Guid empresaId, int ejercicio, CancellationToken ct = default) => Task.FromResult(2);
        public Task<IReadOnlyList<AsientoDto>> DiarioAsync(Guid empresaId, int ejercicio, CancellationToken ct = default) => throw new NotImplementedException();
        public Task<IReadOnlyList<AsientoDto>> AsientosDeCuentaAsync(Guid empresaId, int ejercicio, string cuentaCodigo, CancellationToken ct = default) => throw new NotImplementedException();
        public Task<IReadOnlyList<AsientoDto>> TodosAsync(Guid empresaId, int ejercicio, CancellationToken ct = default) => throw new NotImplementedException();
        public Task<IReadOnlyList<SaldoCuentaAgregado>> SaldosAgregadosAsync(Guid empresaId, int ejercicio, CancellationToken ct = default) => throw new NotImplementedException();
        public Task<IReadOnlyList<SaldoCuentaAgregado>> SaldosAFechaAsync(Guid empresaId, DateOnly fecha, string prefijo, CancellationToken ct = default) => throw new NotImplementedException();
        public bool Cerrado { get; init; }
        public Task<bool> TieneCierreAsync(Guid empresaId, int ejercicio, CancellationToken ct = default) => Task.FromResult(Cerrado);
        public Task<IReadOnlyList<Asiento>> ConApuntesAsync(Guid empresaId, IReadOnlyCollection<Guid> apunteIds, CancellationToken ct = default) => throw new NotImplementedException();
        public Task<IReadOnlyList<int>> NumerosAsync(Guid empresaId, int ejercicio, CancellationToken ct = default) => throw new NotImplementedException();
    }

    private sealed class FakeUoW : IUnidadDeTrabajoContabilidad
    {
        public Task<int> GuardarCambiosAsync(CancellationToken ct = default) => Task.FromResult(0);
        public Task BloquearAsync(string clave, CancellationToken ct = default) => Task.CompletedTask;
    }
}
