using AlxorCore.Nucleo.Tiempo;
using AlxorCore.Organizacion.Aplicacion.Puertos;
using AlxorCore.Organizacion.Dominio;
using FluentAssertions;
using Xunit;

namespace AlxorCore.Organizacion.Tests.Dominio;

/// <summary>Pruebas de dominio del <b>bloqueo de periodo</b> por tipo de documento.</summary>
public class BloqueoDocumentoTests
{
    private static readonly IReloj Reloj = new RelojFijo();
    private static readonly Guid Empresa = Guid.NewGuid();

    [Fact]
    public void Solo_son_bloqueables_los_tipos_previstos()
    {
        BloqueoDocumento.EsBloqueable(TipoDocumento.Factura).Should().BeTrue();
        BloqueoDocumento.EsBloqueable(TipoDocumento.AlbaranVenta).Should().BeTrue();
        BloqueoDocumento.EsBloqueable(TipoDocumento.Presupuesto).Should().BeFalse();
        BloqueoDocumento.Crear(Empresa, TipoDocumento.Presupuesto, new DateOnly(2025, 6, 30), "Ana", Reloj).EsFallo.Should().BeTrue();
    }

    [Fact]
    public void Al_abrirlo_queda_dicho_quien_y_no_cierra_nada()
    {
        var b = BloqueoDocumento.Crear(Empresa, TipoDocumento.Factura, new DateOnly(2025, 6, 30), "Ana", Reloj).Valor;
        (b.FechaBloqueo, b.CambiadoPor).Should().Be((new DateOnly(2025, 6, 30), "Ana"));
        b.Cambiar(null, "Luis", Reloj);
        (b.FechaBloqueo, b.CambiadoPor).Should().Be(((DateOnly?)null, "Luis"));
    }

    [Theory]
    [InlineData("2025-06-15", true)]
    [InlineData("2025-06-30", true)]
    [InlineData("2025-07-01", false)]
    public async Task El_ultimo_dia_tambien_esta_cerrado(string dia, bool cerrado)
    {
        var control = new Cerrado(new DateOnly(2025, 6, 30));
        var fecha = DateOnly.Parse(dia, System.Globalization.CultureInfo.InvariantCulture);
        var nuevo = await control.NoAdmiteAsync(Empresa, TipoDocumento.AlbaranVenta, fecha, "albaranventa");
        var hecho = await control.NoDejaTocarAsync(Empresa, TipoDocumento.Factura, fecha, "factura", "La factura FA2025/000001", "haz una rectificativa");
        (nuevo is not null, hecho is not null).Should().Be((cerrado, cerrado));
        if (cerrado)
        {
            (nuevo!.Codigo, nuevo.Mensaje).Should().Be(("albaranventa.periodo_bloqueado", "El periodo está cerrado hasta el 30/06/2025 para albaranes de venta: tiene que llevar una fecha posterior."));
            hecho!.Mensaje.Should().StartWith("La factura FA2025/000001 es del").And.EndWith("cerrado hasta el 30/06/2025: haz una rectificativa.");
        }

        (await new Cerrado(null).NoAdmiteAsync(Empresa, TipoDocumento.Factura, fecha, "factura")).Should().BeNull();
    }

    private sealed class Cerrado(DateOnly? hasta) : IControlBloqueoDocumentos
    {
        public Task<DateOnly?> CerradoHastaAsync(Guid empresaId, TipoDocumento tipo, CancellationToken ct = default) => Task.FromResult(hasta);
    }
}
