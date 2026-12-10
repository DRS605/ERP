using AlxorCore.Nucleo.Tiempo;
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
        BloqueoDocumento.Crear(Empresa, TipoDocumento.Presupuesto, new DateOnly(2025, 6, 30), Reloj).EsFallo.Should().BeTrue();
    }

    [Fact]
    public void Permite_fechas_posteriores_al_bloqueo_y_rechaza_la_fecha_y_anteriores()
    {
        var b = BloqueoDocumento.Crear(Empresa, TipoDocumento.Factura, new DateOnly(2025, 6, 30), Reloj).Valor;

        b.PermiteFecha(new DateOnly(2025, 6, 30)).Should().BeFalse(); // inclusive
        b.PermiteFecha(new DateOnly(2025, 6, 15)).Should().BeFalse();
        b.PermiteFecha(new DateOnly(2025, 7, 1)).Should().BeTrue();
    }

    [Fact]
    public void Establecer_fecha_cambia_el_limite()
    {
        var b = BloqueoDocumento.Crear(Empresa, TipoDocumento.Factura, new DateOnly(2025, 6, 30), Reloj).Valor;
        b.EstablecerFecha(new DateOnly(2025, 12, 31), Reloj);
        b.PermiteFecha(new DateOnly(2025, 7, 1)).Should().BeFalse();
        b.PermiteFecha(new DateOnly(2026, 1, 1)).Should().BeTrue();
    }
}
