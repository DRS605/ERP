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
    public void Levantado_no_aplica_y_guarda_quien_y_cuando()
    {
        var b = Crear(ProcesoBloqueado.Ventas);
        b.Levantar(Reloj, "Ana Pérez").EsCorrecto.Should().BeTrue();
        b.Activo.Should().BeFalse();
        b.LevantadoPor.Should().Be("Ana Pérez");
        b.LevantadoEn.Should().Be(Reloj.AhoraUtc);
        b.AplicaA(ProcesoBloqueado.Ventas, new DateOnly(2026, 3, 1)).Should().BeFalse();
        b.Levantar(Reloj).EsFallo.Should().BeTrue(); // ya levantado
    }

    [Theory]
    [InlineData(ProcesoBloqueado.Presupuestos)]
    [InlineData(ProcesoBloqueado.PedidosVenta)]
    [InlineData(ProcesoBloqueado.AlbaranesVenta)]
    [InlineData(ProcesoBloqueado.FacturasVenta)]
    public void El_grupo_ventas_cubre_cada_documento_de_venta_pero_no_los_cobros(ProcesoBloqueado operacion)
    {
        ProcesosBloqueo.Cubre(ProcesoBloqueado.Ventas, operacion).Should().BeTrue();
        ProcesosBloqueo.Cubre(ProcesoBloqueado.Ventas, ProcesoBloqueado.Cobros).Should().BeFalse();
        ProcesosBloqueo.Cubre(ProcesoBloqueado.Compras, operacion).Should().BeFalse();
    }

    [Theory]
    [InlineData(ProcesoBloqueado.PedidosCompra)]
    [InlineData(ProcesoBloqueado.RecepcionesCompra)]
    [InlineData(ProcesoBloqueado.FacturasCompra)]
    public void El_grupo_compras_cubre_cada_documento_de_compra_pero_no_los_pagos(ProcesoBloqueado operacion)
    {
        ProcesosBloqueo.Cubre(ProcesoBloqueado.Compras, operacion).Should().BeTrue();
        ProcesosBloqueo.Cubre(ProcesoBloqueado.Compras, ProcesoBloqueado.Pagos).Should().BeFalse();
        ProcesosBloqueo.Cubre(ProcesoBloqueado.Ventas, operacion).Should().BeFalse();
    }

    [Fact]
    public void Todo_cubre_tambien_cobros_y_pagos()
    {
        foreach (var operacion in Enum.GetValues<ProcesoBloqueado>())
        {
            ProcesosBloqueo.Cubre(ProcesoBloqueado.Todo, operacion).Should().BeTrue();
        }
    }

    [Fact]
    public void Un_bloqueo_de_una_operacion_solo_afecta_a_esa()
    {
        var b = Crear(ProcesoBloqueado.FacturasVenta);
        b.AplicaA(ProcesoBloqueado.FacturasVenta, new DateOnly(2026, 3, 1)).Should().BeTrue();
        b.AplicaA(ProcesoBloqueado.PedidosVenta, new DateOnly(2026, 3, 1)).Should().BeFalse();
        b.AplicaA(ProcesoBloqueado.AlbaranesVenta, new DateOnly(2026, 3, 1)).Should().BeFalse();
    }

    [Fact]
    public void Ambito_y_nombre_de_cada_proceso()
    {
        ProcesosBloqueo.Ambito(ProcesoBloqueado.Cobros).Should().Be(AmbitoBloqueo.Venta);
        ProcesosBloqueo.Ambito(ProcesoBloqueado.Pagos).Should().Be(AmbitoBloqueo.Compra);
        ProcesosBloqueo.Ambito(ProcesoBloqueado.RecepcionesCompra).Should().Be(AmbitoBloqueo.Compra);
        ProcesosBloqueo.Ambito(ProcesoBloqueado.Todo).Should().Be(AmbitoBloqueo.Todo);
        ProcesosBloqueo.Nombre(ProcesoBloqueado.Cobros).Should().Be("cobros por remesa");
        ProcesosBloqueo.Nombre(ProcesoBloqueado.Todo).Should().Be("cualquier operación");
        foreach (var p in Enum.GetValues<ProcesoBloqueado>())
        {
            ProcesosBloqueo.Nombre(p).Should().NotBe(p.ToString(), "cada proceso tiene su nombre legible");
        }
    }

    [Fact]
    public void Por_defecto_bloquea_y_puede_ser_solo_aviso_con_autor()
    {
        Crear(ProcesoBloqueado.Ventas).Nivel.Should().Be(NivelBloqueo.Bloqueo);
        var aviso = BloqueoTercero.Crear(Empresa, Sujeto, ProcesoBloqueado.Ventas, "Revisar precios", null, null, Reloj, NivelBloqueo.Aviso, "  Luis  ").Valor;
        aviso.Nivel.Should().Be(NivelBloqueo.Aviso);
        aviso.CreadoPor.Should().Be("Luis");
        aviso.CreadoEn.Should().Be(Reloj.AhoraUtc);
    }

    [Fact]
    public void Proceso_o_nivel_desconocidos_fallan()
    {
        BloqueoTercero.Crear(Empresa, Sujeto, (ProcesoBloqueado)99, "x", null, null, Reloj).Error.Codigo.Should().Be("bloqueo.proceso_invalido");
        BloqueoTercero.Crear(Empresa, Sujeto, ProcesoBloqueado.Ventas, "x", null, null, Reloj, (NivelBloqueo)7).Error.Codigo.Should().Be("bloqueo.nivel_invalido");
    }

    [Fact]
    public void Motivo_largo_se_recorta()
    {
        var b = BloqueoTercero.Crear(Empresa, Sujeto, ProcesoBloqueado.Ventas, new string('m', 500), null, null, Reloj).Valor;
        b.Motivo.Length.Should().Be(BloqueoTercero.LongitudMaximaMotivo);
    }

    [Fact]
    public void Modificar_cambia_un_bloqueo_activo_y_no_uno_levantado()
    {
        var b = Crear(ProcesoBloqueado.Ventas);
        b.Modificar(ProcesoBloqueado.Cobros, NivelBloqueo.Aviso, " Concurso de acreedores ", new DateOnly(2026, 2, 1), null, Reloj).EsCorrecto.Should().BeTrue();
        b.Proceso.Should().Be(ProcesoBloqueado.Cobros);
        b.Nivel.Should().Be(NivelBloqueo.Aviso);
        b.Motivo.Should().Be("Concurso de acreedores");
        b.FechaInicio.Should().Be(new DateOnly(2026, 2, 1));

        b.Modificar(ProcesoBloqueado.Cobros, NivelBloqueo.Aviso, "", null, null, Reloj).Error.Codigo.Should().Be("bloqueo.motivo_requerido");
        b.Modificar(ProcesoBloqueado.Cobros, NivelBloqueo.Aviso, "x", new DateOnly(2026, 5, 1), new DateOnly(2026, 4, 1), Reloj).Error.Codigo.Should().Be("bloqueo.fechas");

        b.Levantar(Reloj);
        b.Modificar(ProcesoBloqueado.Ventas, NivelBloqueo.Bloqueo, "x", null, null, Reloj).Error.Codigo.Should().Be("bloqueo.levantado");
    }

    [Fact]
    public void Es_vigente_solo_activo_y_dentro_de_fechas()
    {
        var b = Crear(ProcesoBloqueado.Pagos, new DateOnly(2026, 3, 1), new DateOnly(2026, 3, 31));
        b.EsVigente(new DateOnly(2026, 3, 31)).Should().BeTrue();
        b.EsVigente(new DateOnly(2026, 4, 1)).Should().BeFalse();
        b.Levantar(Reloj);
        b.EsVigente(new DateOnly(2026, 3, 15)).Should().BeFalse();
    }
}
