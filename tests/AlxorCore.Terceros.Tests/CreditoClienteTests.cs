using AlxorCore.Nucleo.Comun;
using AlxorCore.Nucleo.Tiempo;
using AlxorCore.Terceros.Dominio;
using FluentAssertions;
using Xunit;

namespace AlxorCore.Terceros.Tests;

/// <summary>
/// T3c: el límite de riesgo del cliente guarda quién lo cambió, cuándo, de cuánto a cuánto y por qué; los
/// avales tienen entidad, importe y vigencia, y se sustituyen todos o ninguno.
/// </summary>
public class CreditoClienteTests
{
    private static readonly IReloj Reloj = new RelojFijo();
    private static readonly DateOnly Hoy = new(2026, 1, 1);

    private static Cliente NuevoCliente() =>
        Cliente.Crear(Guid.NewGuid(), "Cliente SL", "B12345674", null, Direccion.Vacia, 0m, Reloj).Valor;

    [Fact]
    public void Cambiar_el_limite_deja_rastro_en_el_historial()
    {
        var c = NuevoCliente();

        c.CambiarLimiteRiesgo(5000m, "Alta del cliente", "Ana", Reloj).EsCorrecto.Should().BeTrue();
        c.CambiarLimiteRiesgo(8000m, " Amplía por campaña ", "Luis", Reloj).EsCorrecto.Should().BeTrue();

        c.LimiteRiesgo.Should().Be(8000m);
        c.HistorialLimiteRiesgo.Should().HaveCount(2);
        var ultimo = c.HistorialLimiteRiesgo[^1];
        ultimo.Anterior.Should().Be(5000m);
        ultimo.Nuevo.Should().Be(8000m);
        ultimo.Motivo.Should().Be("Amplía por campaña");
        ultimo.Usuario.Should().Be("Luis");
        ultimo.Fecha.Should().Be(Reloj.AhoraUtc);
    }

    [Fact]
    public void Poner_el_mismo_limite_no_anota_nada()
    {
        var c = NuevoCliente();
        c.CambiarLimiteRiesgo(5000m, "Alta", null, Reloj);

        c.CambiarLimiteRiesgo(5000m, "Otra vez", null, Reloj).EsCorrecto.Should().BeTrue();

        c.HistorialLimiteRiesgo.Should().ContainSingle();
    }

    [Theory]
    [InlineData(0)]
    [InlineData(null)]
    public void Cero_o_vacio_es_sin_limite(int? valor)
    {
        var c = NuevoCliente();
        c.CambiarLimiteRiesgo(3000m, "Alta", null, Reloj);

        c.CambiarLimiteRiesgo(valor, "Cliente de confianza", null, Reloj).EsCorrecto.Should().BeTrue();

        c.LimiteRiesgo.Should().BeNull();
        c.HistorialLimiteRiesgo[^1].Nuevo.Should().BeNull();
        c.HistorialLimiteRiesgo[^1].Anterior.Should().Be(3000m);
    }

    [Fact]
    public void Un_cliente_sin_limite_al_que_no_se_le_pone_no_anota_nada()
    {
        var c = NuevoCliente();

        c.CambiarLimiteRiesgo(0m, null, null, Reloj).EsCorrecto.Should().BeTrue();

        c.HistorialLimiteRiesgo.Should().BeEmpty();
    }

    [Fact]
    public void Rechaza_un_limite_negativo_o_desmesurado_y_un_motivo_demasiado_largo()
    {
        var c = NuevoCliente();

        c.CambiarLimiteRiesgo(-1m, null, null, Reloj).Error.Codigo.Should().Be("cliente.limite_riesgo_negativo");
        c.CambiarLimiteRiesgo(Cliente.LimiteRiesgoMaximo + 1m, null, null, Reloj).Error.Codigo.Should().Be("cliente.limite_riesgo_excesivo");
        c.CambiarLimiteRiesgo(100m, new string('x', 201), null, Reloj).Error.Codigo.Should().Be("cliente.motivo_limite_largo");
        c.LimiteRiesgo.Should().BeNull();
        c.HistorialLimiteRiesgo.Should().BeEmpty();
    }

    [Fact]
    public void Los_avales_vigentes_suman_y_los_vencidos_o_futuros_no()
    {
        var c = NuevoCliente();

        var r = c.EstablecerAvales(new[]
        {
            new DatosAval("Banco Uno", 10000m, "AV-1", new DateOnly(2025, 1, 1), new DateOnly(2026, 12, 31)),
            new DatosAval("Caja Dos", 2500m),
            new DatosAval("Banco Tres", 4000m, FechaVencimiento: new DateOnly(2025, 12, 31)),
            new DatosAval("Banco Cuatro", 1000m, FechaInicio: new DateOnly(2026, 2, 1)),
        }, Reloj);

        r.EsCorrecto.Should().BeTrue();
        c.Avales.Should().HaveCount(4);
        c.AvalVigente(Hoy).Should().Be(12500m);
        c.AvalVigente(new DateOnly(2026, 2, 1)).Should().Be(13500m);
        c.Avales[0].VigenteEl(new DateOnly(2026, 12, 31)).Should().BeTrue("el día del vencimiento aún cubre");
    }

    [Fact]
    public void Un_aval_incorrecto_no_cambia_ninguno()
    {
        var c = NuevoCliente();
        c.EstablecerAvales(new[] { new DatosAval("Banco Uno", 1000m) }, Reloj);

        var r = c.EstablecerAvales(new[]
        {
            new DatosAval("Banco Nuevo", 5000m),
            new DatosAval("  ", 100m),
        }, Reloj);

        r.Error.Codigo.Should().Be("cliente.aval_sin_entidad");
        r.Error.Mensaje.Should().StartWith("Aval 2:");
        c.Avales.Should().ContainSingle().Which.Entidad.Should().Be("Banco Uno");
    }

    [Fact]
    public void Valida_importe_fechas_y_numero_de_avales()
    {
        var c = NuevoCliente();

        c.EstablecerAvales(new[] { new DatosAval("Banco", 0m) }, Reloj).Error.Codigo.Should().Be("cliente.aval_importe_invalido");
        c.EstablecerAvales(new[] { new DatosAval("Banco", 10m, FechaInicio: new DateOnly(2026, 5, 1), FechaVencimiento: new DateOnly(2026, 4, 1)) }, Reloj)
            .Error.Codigo.Should().Be("cliente.aval_fechas_invalidas");
        c.EstablecerAvales(new[] { new DatosAval("Banco", 10m, new string('r', 61)) }, Reloj).Error.Codigo.Should().Be("cliente.aval_texto_largo");
        c.EstablecerAvales(Enumerable.Range(1, Cliente.MaximoAvales + 1).Select(i => new DatosAval($"Banco {i}", 10m)).ToList(), Reloj)
            .Error.Codigo.Should().Be("cliente.demasiados_avales");
    }

    [Fact]
    public void Una_lista_vacia_quita_todos_los_avales()
    {
        var c = NuevoCliente();
        c.EstablecerAvales(new[] { new DatosAval("Banco Uno", 1000m) }, Reloj);

        c.EstablecerAvales(Array.Empty<DatosAval>(), Reloj).EsCorrecto.Should().BeTrue();

        c.Avales.Should().BeEmpty();
        c.AvalVigente(Hoy).Should().Be(0m);
    }
}
