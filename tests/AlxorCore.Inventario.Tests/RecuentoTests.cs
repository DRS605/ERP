using AlxorCore.Inventario.Dominio;
using AlxorCore.Nucleo.Tiempo;
using FluentAssertions;
using Xunit;

namespace AlxorCore.Inventario.Tests;

public sealed class RecuentoTests
{
    private sealed class RelojDePrueba : IReloj
    {
        public DateTimeOffset AhoraUtc { get; } = new(2026, 12, 12, 10, 0, 0, TimeSpan.Zero);
    }

    private static readonly IReloj Reloj = new RelojDePrueba();
    private static readonly DateOnly Hoy = new(2026, 12, 12);
    private static readonly Guid Empresa = Guid.NewGuid();
    private static readonly Guid Almacen = Guid.NewGuid();
    private static readonly Guid Ana = Guid.NewGuid();
    private static readonly Guid Luis = Guid.NewGuid();
    private static readonly DatosRecuento Datos = new(Almacen, Hoy, "Prueba");

    private static List<Recuento.ExistenciaTeorica> Fotos(params decimal[] teoricos) => teoricos.Select(t => new Recuento.ExistenciaTeorica(Guid.NewGuid(), null, null, t)).ToList();

    private static Recuento Abrir(params decimal[] teoricos) => Abrir(Datos, teoricos);

    private static Recuento Abrir(DatosRecuento datos, params decimal[] teoricos) => Recuento.Abrir(Empresa, datos, 7, Fotos(teoricos), Ana, Reloj).Valor;

    private static void Contar(Recuento r, int linea, decimal? cantidad, decimal? stockAhora = null, Guid? quien = null) =>
        r.Contar([new ConteoRecuento(r.Lineas[linea].Id, cantidad, StockAhora: stockAhora)], quien ?? Ana, Reloj).EsCorrecto.Should().BeTrue();

    [Fact]
    public void Abrir_crea_una_linea_por_existencia_y_le_pone_su_numero()
    {
        var r = Abrir(10m, 5m);
        r.Estado.Should().Be(EstadoRecuento.Abierto);
        (r.NumeroCompleto, r.CreadoPor, r.Alcance).Should().Be(("REC2026/000007", Ana, null));
        r.Lineas.Select(l => (l.Orden, l.StockTeorico, l.Contada)).Should().Equal((1, 10m, false), (2, 5m, false));
    }

    [Fact]
    public void Lo_que_no_se_puede_abrir()
    {
        string Error(DatosRecuento d, int lineas = 1) => Recuento.Abrir(Empresa, d, 1, Fotos(Enumerable.Repeat(1m, lineas).ToArray()), Ana, Reloj).Error.Codigo;
        Error(Datos, 0).Should().Be("recuento.sin_existencias");
        Error(Datos with { AlmacenId = Guid.Empty }).Should().Be("recuento.almacen_vacio");
        Error(Datos with { Fecha = Hoy.AddDays(1) }).Should().Be("recuento.fecha_futura");
        Error(Datos with { Fecha = Hoy.AddDays(-1), AlmacenEnMarcha = true }).Should().Be("recuento.en_marcha_pasado");
        Error(Datos with { Descripcion = new string('x', 201) }).Should().Be("recuento.descripcion_larga");
        Error(Datos, Recuento.MaximoLineas + 1).Should().Be("recuento.demasiadas_lineas");
    }

    [Fact]
    public void Contar_calcula_la_diferencia_y_apunta_quien_lo_hizo()
    {
        var r = Abrir(10m, 5m);
        Contar(r, 0, 8m, quien: Luis);
        var linea = r.Lineas[0];
        (linea.Diferencia, linea.ContadoPor, linea.ContadoEn).Should().Be((-2m, Luis, Reloj.AhoraUtc));
        r.Lineas[1].Diferencia.Should().Be(0m, "sin contar no hay diferencia");

        // Repetir lo mismo no cambia quién lo contó; borrarlo, sí.
        Contar(r, 0, 8m, quien: Ana);
        r.Lineas[0].ContadoPor.Should().Be(Luis);
        Contar(r, 0, null);
        (r.Lineas[0].Contada, r.Lineas[0].ContadoPor).Should().Be((false, null));
    }

    [Fact]
    public void Si_una_linea_no_vale_no_se_anota_ninguna()
    {
        var r = Abrir(10m, 5m);
        r.Contar([new ConteoRecuento(r.Lineas[0].Id, 9m), new ConteoRecuento(r.Lineas[1].Id, -1m)], Ana, Reloj).Error.Codigo.Should().Be("recuento.cantidad_negativa");
        r.Contar([new ConteoRecuento(r.Lineas[0].Id, 9m), new ConteoRecuento(Guid.NewGuid(), 1m)], Ana, Reloj).Error.Codigo.Should().Be("recuento.linea_no_encontrada");
        r.Contar([new ConteoRecuento(r.Lineas[0].Id, 9m, new string('x', 201))], Ana, Reloj).Error.Codigo.Should().Be("recuento.observaciones_largas");
        r.Lineas.Should().OnlyContain(l => !l.Contada);
    }

    [Fact]
    public void Con_el_almacen_en_marcha_se_compara_con_lo_que_hay_al_anotar()
    {
        var r = Abrir(Datos with { AlmacenEnMarcha = true }, 10m);
        Contar(r, 0, 7m, stockAhora: 7m);
        (r.Lineas[0].StockTeorico, r.Lineas[0].Diferencia).Should().Be((7m, 0m));

        // Sin esa opción manda la foto, diga lo que diga el almacén ahora.
        var foto = Abrir(10m);
        Contar(foto, 0, 7m, stockAhora: 7m);
        foto.Lineas[0].Diferencia.Should().Be(-3m);
    }

    [Fact]
    public void Lo_que_aparece_al_contar_se_anade_y_se_puede_quitar()
    {
        var r = Abrir(10m);
        var nuevo = new Recuento.ExistenciaTeorica(Guid.NewGuid(), null, " L-9 ", 0m);
        r.Anadir(nuevo, 4m, Hoy.AddDays(30), "Detrás del palé", Luis, Reloj).EsCorrecto.Should().BeTrue();
        var linea = r.Lineas[1];
        (linea.Orden, linea.Lote, linea.Anadida, linea.Diferencia, linea.Caducidad, linea.ContadoPor).Should().Be((2, "L-9", true, 4m, Hoy.AddDays(30), Luis));

        r.Anadir(nuevo, 1m, null, null, Luis, Reloj).Error.Codigo.Should().Be("recuento.linea_repetida");
        r.Quitar(r.Lineas[0].Id).Error.Codigo.Should().Be("recuento.linea_de_la_foto");
        r.Quitar(linea.Id).EsCorrecto.Should().BeTrue();
        r.Lineas.Should().ContainSingle();
    }

    [Fact]
    public void Se_da_por_contado_y_se_manda_contar_otra_vez_lo_que_no_convence()
    {
        var r = Abrir(10m, 5m);
        r.DarPorContado().Error.Codigo.Should().Be("recuento.nada_contado");
        Contar(r, 0, 2m);
        Contar(r, 1, 5m);
        r.DarPorContado().EsCorrecto.Should().BeTrue();
        r.Contar([new ConteoRecuento(r.Lineas[0].Id, 9m)], Ana, Reloj).Error.Codigo.Should().Be("recuento.no_abierto");

        r.VolverAContar([Guid.NewGuid()]).Error.Codigo.Should().Be("recuento.linea_no_encontrada");
        r.VolverAContar([r.Lineas[0].Id]).EsCorrecto.Should().BeTrue();
        r.Estado.Should().Be(EstadoRecuento.Abierto);
        (r.Lineas[0].Contada, r.Lineas[0].ConteoAnterior, r.Lineas[1].CantidadContada).Should().Be((false, 2m, 5m));
    }

    [Fact]
    public void A_ciegas_no_se_regulariza_sin_mirar_antes_las_diferencias()
    {
        var r = Abrir(Datos with { Ciego = true }, 10m);
        Contar(r, 0, 9m);
        r.SinVerTeorico.Should().BeTrue();
        r.Correcciones(false).Error.Codigo.Should().Be("recuento.sin_revisar");
        r.DarPorContado();
        r.SinVerTeorico.Should().BeFalse();
        r.Correcciones(false).Valor.Should().ContainSingle(c => c.Diferencia == -1m);
    }

    [Fact]
    public void Lo_que_no_se_ha_contado_no_cambia_salvo_que_se_diga_que_no_esta()
    {
        var r = Abrir(10m, 5m, 3m, 0m);
        Contar(r, 0, 12m);
        Contar(r, 1, 5m);
        r.Correcciones(false).Valor.Select(c => (c.Linea.Orden, c.Diferencia)).Should().Equal((1, 2m));
        r.Correcciones(true).Valor.Select(c => (c.Linea.Orden, c.Diferencia)).Should().Equal((1, 2m), (3, -3m));

        var documento = Guid.NewGuid();
        r.Aplicar(documento, true, new Dictionary<Guid, decimal> { [r.Lineas[2].ProductoId] = 1.23456m }, Luis, Reloj).EsCorrecto.Should().BeTrue();
        (r.Estado, r.AplicadoPor, r.RegularizacionId, r.SinContarACero).Should().Be((EstadoRecuento.Aplicado, Luis, documento, true));
        r.Lineas.Should().OnlyContain(l => l.Contada);
        (r.Lineas[2].Diferencia, r.Lineas[2].CosteUnitario, r.Lineas[0].CosteUnitario).Should().Be((-3m, 1.2346m, null));
    }

    [Fact]
    public void Un_recuento_cerrado_ya_no_se_toca()
    {
        var aplicado = Abrir(10m);
        Contar(aplicado, 0, 9m);
        aplicado.Aplicar(null, false, new Dictionary<Guid, decimal>(), Ana, Reloj);
        aplicado.Contar([new ConteoRecuento(aplicado.Lineas[0].Id, 9m)], Ana, Reloj).Error.Codigo.Should().Be("recuento.no_abierto");
        aplicado.VolverAContar([]).Error.Codigo.Should().Be("recuento.no_abierto");
        aplicado.Correcciones(false).Error.Codigo.Should().Be("recuento.no_abierto");
        aplicado.Anular().Error.Mensaje.Should().Contain("anula su documento");

        var anulado = Abrir(10m);
        anulado.Anular().EsCorrecto.Should().BeTrue();
        anulado.Aplicar(null, false, new Dictionary<Guid, decimal>(), Ana, Reloj).Error.Codigo.Should().Be("recuento.no_abierto");
        anulado.Anular().EsFallo.Should().BeTrue();
    }
}
