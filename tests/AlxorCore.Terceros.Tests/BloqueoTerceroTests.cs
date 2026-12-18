using AlxorCore.Nucleo.Tiempo;
using AlxorCore.Terceros.Dominio;
using FluentAssertions;
using Xunit;

namespace AlxorCore.Terceros.Tests;

/// <summary>
/// Bloqueo de tercero por proceso (Inc TER1): veta operar con un sujeto en ventas/compras durante su
/// vigencia, con motivo obligatorio. Es el <c>AcreedorBloqueos</c> de Hispatec.
/// </summary>
public class BloqueoTerceroTests
{
    private static readonly IReloj Reloj = new RelojFijo();
    private static readonly Guid Empresa = Guid.NewGuid();
    private static readonly Guid Sujeto = Guid.NewGuid();

    private static BloqueoTercero Crear(ProcesoBloqueado proceso, DateOnly? ini = null, DateOnly? fin = null) =>
        BloqueoTercero.Crear(Empresa, Sujeto, proceso, "Impago reiterado", ini, fin, Reloj).Valor;

    [Fact]
    public void Sin_motivo_falla()
    {
        BloqueoTercero.Crear(Empresa, Sujeto, ProcesoBloqueado.Ventas, "  ", null, null, Reloj)
            .EsFallo.Should().BeTrue();
    }

    [Fact]
    public void Fin_anterior_a_inicio_falla()
    {
        BloqueoTercero.Crear(Empresa, Sujeto, ProcesoBloqueado.Ventas, "x", new DateOnly(2026, 3, 10), new DateOnly(2026, 3, 1), Reloj)
            .EsFallo.Should().BeTrue();
    }

    [Fact]
    public void Bloqueo_de_ventas_aplica_a_ventas_pero_no_a_compras()
    {
        var b = Crear(ProcesoBloqueado.Ventas);
        b.AplicaA(ProcesoBloqueado.Ventas, new DateOnly(2026, 3, 1)).Should().BeTrue();
        b.AplicaA(ProcesoBloqueado.Compras, new DateOnly(2026, 3, 1)).Should().BeFalse();
    }

    [Fact]
    public void Bloqueo_total_aplica_a_ambos()
    {
        var b = Crear(ProcesoBloqueado.Todo);
        b.AplicaA(ProcesoBloqueado.Ventas, new DateOnly(2026, 3, 1)).Should().BeTrue();
        b.AplicaA(ProcesoBloqueado.Compras, new DateOnly(2026, 3, 1)).Should().BeTrue();
    }

    [Fact]
    public void Fuera_de_vigencia_no_aplica()
    {
        var b = Crear(ProcesoBloqueado.Ventas, new DateOnly(2026, 3, 1), new DateOnly(2026, 3, 31));
        b.AplicaA(ProcesoBloqueado.Ventas, new DateOnly(2026, 2, 28)).Should().BeFalse();
        b.AplicaA(ProcesoBloqueado.Ventas, new DateOnly(2026, 3, 15)).Should().BeTrue();
        b.AplicaA(ProcesoBloqueado.Ventas, new DateOnly(2026, 4, 1)).Should().BeFalse();
    }

    [Fact]
    public void Levantado_no_aplica()
    {
        var b = Crear(ProcesoBloqueado.Ventas);
        b.Levantar(Reloj).EsCorrecto.Should().BeTrue();
        b.Activo.Should().BeFalse();
        b.AplicaA(ProcesoBloqueado.Ventas, new DateOnly(2026, 3, 1)).Should().BeFalse();
        b.Levantar(Reloj).EsFallo.Should().BeTrue(); // ya levantado
    }
}
