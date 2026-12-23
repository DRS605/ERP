using AlxorCore.Inventario.Aplicacion;
using AlxorCore.Inventario.Dominio;
using AlxorCore.Nucleo.Tiempo;
using FluentAssertions;
using Xunit;

namespace AlxorCore.Inventario.Tests;

/// <summary>AL2: la cuarentena, el bloqueo y la retirada de un lote.</summary>
public class BloqueoLoteTests
{
    private sealed class RelojQueAnda : IReloj
    {
        public DateTimeOffset AhoraUtc { get; set; } = new(2027, 3, 10, 9, 0, 0, TimeSpan.Zero);
    }

    private static readonly DateOnly Hoy = new(2027, 3, 10);
    private static readonly Guid Calidad = Guid.NewGuid();

    private readonly RelojQueAnda _reloj = new();
    private readonly Lote _lote;

    public BloqueoLoteTests() => _lote = Lote.Nuevo(Guid.NewGuid(), Guid.NewGuid(), "ZN-0412", new FichaLote(Hoy.AddDays(200)), Hoy, _reloj);

    [Fact]
    public void Una_cuarentena_con_fecha_acaba_sola_al_dia_siguiente()
    {
        _lote.Retenido(Hoy).Should().BeNull();
        _lote.Bloquear(TipoBloqueoLote.Cuarentena, " Pendiente de análisis ", Hoy.AddDays(5), Calidad, _reloj).EsCorrecto.Should().BeTrue();

        _lote.Retenido(Hoy).Should().Be("el lote ZN-0412 está en cuarentena hasta el 15/03/2027 (Pendiente de análisis)");
        _lote.Retenido(Hoy.AddDays(5)).Should().NotBeNull("el último día sigue en cuarentena");
        _lote.Retenido(Hoy.AddDays(6)).Should().BeNull();
        var b = _lote.Bloqueos.Single();
        (b.Motivo, b.UsuarioId, b.LevantadoEn).Should().Be(("Pendiente de análisis", Calidad, null));
    }

    [Fact]
    public void Se_levanta_con_su_resultado_y_queda_en_el_historial()
    {
        _lote.Desbloquear(null, Calidad, _reloj).Error.Codigo.Should().Be("lote.no_bloqueado");
        _lote.Bloquear(TipoBloqueoLote.Bloqueado, "Envases abiertos", null, null, _reloj);
        _reloj.AhoraUtc = _reloj.AhoraUtc.AddDays(2);

        _lote.Desbloquear(new string('x', 201), Calidad, _reloj).Error.Codigo.Should().Be("lote.bloqueo_motivo");
        _lote.Desbloquear(" Apto, análisis 4312 ", Calidad, _reloj).EsCorrecto.Should().BeTrue();

        _lote.BloqueoVigente(Hoy.AddDays(2)).Should().BeNull();
        var b = _lote.Bloqueos.Single();
        (b.Resultado, b.LevantadoPor, b.LevantadoEn).Should().Be(("Apto, análisis 4312", Calidad, _reloj.AhoraUtc));
    }

    [Fact]
    public void Un_bloqueo_nuevo_sustituye_al_que_habia_y_se_guardan_los_dos()
    {
        _lote.Bloquear(TipoBloqueoLote.Cuarentena, "Pendiente de análisis", null, null, _reloj);
        _lote.Bloquear(TipoBloqueoLote.Retirada, "Salmonela", null, Calidad, _reloj);

        _lote.BloqueoVigente(Hoy)!.Tipo.Should().Be(TipoBloqueoLote.Retirada);
        _lote.Retenido(Hoy).Should().Be("el lote ZN-0412 está retirado del mercado (Salmonela)");
        _lote.Bloqueos.Should().HaveCount(2);
        _lote.Bloqueos.Single(b => b.Tipo == TipoBloqueoLote.Cuarentena).Resultado.Should().Be("Sustituido por otro bloqueo");
    }

    [Fact]
    public void Hace_falta_decir_por_que_y_no_puede_acabar_antes_de_hoy()
    {
        string Fallo(TipoBloqueoLote tipo, string? motivo, DateOnly? hasta = null) => _lote.Bloquear(tipo, motivo, hasta, null, _reloj).Error.Codigo;

        Fallo((TipoBloqueoLote)9, "x").Should().Be("lote.bloqueo_tipo");
        Fallo(TipoBloqueoLote.Bloqueado, " ").Should().Be("lote.bloqueo_motivo");
        Fallo(TipoBloqueoLote.Bloqueado, new string('x', 201)).Should().Be("lote.bloqueo_motivo");
        Fallo(TipoBloqueoLote.Cuarentena, "x", Hoy.AddDays(-1)).Should().Be("lote.bloqueo_hasta");
        _lote.Bloqueos.Should().BeEmpty();
    }

    [Fact]
    public void Lo_bloqueado_no_sale_ni_en_una_venta_ni_al_fabricar_pero_a_mano_si()
    {
        var bloqueado = new HuecoStock(Guid.NewGuid(), null, null, "ZN-0412", Hoy.AddDays(20), 30m, Hoy) { Retenido = "el lote ZN-0412 está bloqueado (roto)" };
        var libre = bloqueado with { Lote = "ZN-0533", Caducidad = Hoy.AddDays(90), Retenido = null };
        var reglas = new LotesArticulo();

        foreach (var cuales in new[] { QueLotes.ParaServir, QueLotes.SinCaducar })
        {
            var criterio = CriterioSalida.De(reglas, cuales, Hoy);
            (criterio.Sale(bloqueado), criterio.Sale(libre)).Should().Be((false, true));
            criterio.ParaLotePedido().Sale(bloqueado).Should().BeFalse("tampoco pidiéndolo por su nombre");
        }

        CriterioSalida.De(reglas, QueLotes.Todos, Hoy).Sale(bloqueado).Should().BeTrue();
    }
}
