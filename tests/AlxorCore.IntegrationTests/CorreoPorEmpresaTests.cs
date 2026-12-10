using AlxorCore.Documentos.Aplicacion;
using AlxorCore.Nucleo.Aplicacion;
using AlxorCore.Nucleo.Comun;
using AlxorCore.Organizacion.Aplicacion.Modelos;
using AlxorCore.Organizacion.Aplicacion.Puertos;
using AlxorCore.Organizacion.Dominio;
using FluentAssertions;
using Xunit;

namespace AlxorCore.IntegrationTests;

/// <summary>Pruebas del correo por empresa: helper puro de firma y compositor (identidad + firma vía ajustes).</summary>
public sealed class CorreoPorEmpresaTests
{
    [Fact]
    public void Aplicar_firma_anade_la_firma_al_pie()
    {
        ComposicionCorreo.AplicarFirma("Hola.", "Un saludo,\nVentas").Should().Be("Hola.\n\nUn saludo,\nVentas");
    }

    [Fact]
    public void Aplicar_firma_vacia_no_cambia_el_cuerpo()
    {
        ComposicionCorreo.AplicarFirma("Hola.", "   ").Should().Be("Hola.");
        ComposicionCorreo.AplicarFirma("Hola.", null).Should().Be("Hola.");
    }

    [Fact]
    public void Opcional_o_nulo_normaliza()
    {
        ComposicionCorreo.OpcionalONulo("  ").Should().BeNull();
        ComposicionCorreo.OpcionalONulo(" x ").Should().Be("x");
    }

    [Fact]
    public async Task El_compositor_aplica_firma_remitente_y_responder_a_de_los_ajustes()
    {
        var grupo = Guid.NewGuid();
        var empresa = Guid.NewGuid();
        var capturado = new CorreoCapturado();
        var ajustes = new AjustesFijos(new()
        {
            [CatalogoAjustes.CorreoFirma] = "Equipo Alxor",
            [CatalogoAjustes.CorreoRemitenteNombre] = "Ventas Alxor",
            [CatalogoAjustes.CorreoResponderA] = "ventas@alxor.es",
        });
        var compositor = new CompositorCorreo(capturado, ajustes, new EmpresaFija(EmpresaCon(empresa, grupo)));

        await compositor.EnviarAsync(empresa, "cliente@x.com", "Factura", "Adjuntamos su factura.", new byte[] { 1 }, "f.pdf");

        capturado.Ultimo!.Cuerpo.Should().Be("Adjuntamos su factura.\n\nEquipo Alxor");
        capturado.Ultimo.NombreRemitente.Should().Be("Ventas Alxor");
        capturado.Ultimo.ResponderA.Should().Be("ventas@alxor.es");
    }

    [Fact]
    public async Task Sin_ajustes_el_compositor_envia_sin_overrides()
    {
        var capturado = new CorreoCapturado();
        var ajustes = new AjustesFijos(new());
        var compositor = new CompositorCorreo(capturado, ajustes, new EmpresaFija(EmpresaCon(Guid.NewGuid(), Guid.NewGuid())));

        await compositor.EnviarAsync(Guid.NewGuid(), "c@x.com", "Factura", "Cuerpo.", new byte[] { 1 }, "f.pdf");

        capturado.Ultimo!.Cuerpo.Should().Be("Cuerpo.");
        capturado.Ultimo.NombreRemitente.Should().BeNull();
        capturado.Ultimo.ResponderA.Should().BeNull();
    }

    private static EmpresaDto EmpresaCon(Guid id, Guid grupoId) => new(
        id, "B00000000", "Empresa", RegimenIva.General, "EUR", "ES", null, null,
        MetodoValoracion.Estandar, ControlRiesgo.Aviso, "", "", "", "",
        null, null, null, null, null, null, PlanSuscripcion.Autonomo, false, grupoId);

    private sealed class CorreoCapturado : IServicioCorreo
    {
        public MensajeCorreo? Ultimo { get; private set; }

        public Task EnviarAsync(MensajeCorreo mensaje, CancellationToken ct = default)
        {
            Ultimo = mensaje;
            return Task.CompletedTask;
        }
    }

    private sealed class AjustesFijos : IAjustes
    {
        private readonly Dictionary<string, string> _valores;

        public AjustesFijos(Dictionary<string, string> valores) => _valores = valores;

        public Task<string> ObtenerTextoAsync(Guid grupoId, Guid? empresaId, string clave, CancellationToken ct = default) =>
            Task.FromResult(_valores.TryGetValue(clave, out var v) ? v : string.Empty);

        public async Task<int> ObtenerEnteroAsync(Guid grupoId, Guid? empresaId, string clave, CancellationToken ct = default) =>
            int.Parse(await ObtenerTextoAsync(grupoId, empresaId, clave, ct), System.Globalization.CultureInfo.InvariantCulture);

        public async Task<decimal> ObtenerDecimalAsync(Guid grupoId, Guid? empresaId, string clave, CancellationToken ct = default) =>
            decimal.Parse(await ObtenerTextoAsync(grupoId, empresaId, clave, ct), System.Globalization.CultureInfo.InvariantCulture);

        public async Task<bool> ObtenerBooleanoAsync(Guid grupoId, Guid? empresaId, string clave, CancellationToken ct = default) =>
            bool.Parse(await ObtenerTextoAsync(grupoId, empresaId, clave, ct));
    }

    private sealed class EmpresaFija : IConsultaEmpresas
    {
        private readonly EmpresaDto _empresa;

        public EmpresaFija(EmpresaDto empresa) => _empresa = empresa;

        public Task<EmpresaDto?> ObtenerAsync(Guid empresaId, CancellationToken ct = default) =>
            Task.FromResult<EmpresaDto?>(_empresa);
    }
}
