using AlxorCore.Facturacion.Dominio;
using AlxorCore.Nucleo.Comun;
using AlxorCore.Nucleo.Tiempo;
using FluentAssertions;
using Xunit;

namespace AlxorCore.Facturacion.Tests;

/// <summary>V3d: lo que devuelve un cliente, y cómo queda su albarán.</summary>
public class DevolucionVentaTests
{
    private static readonly RelojFijo Reloj = new();
    private static readonly DateOnly Fecha = new(2026, 3, 10);
    private static readonly MotivoIncidencia NoLoQuiere = MotivoIncidencia.Crear(Guid.NewGuid(), new("NOQUIERE", "Desistimiento del cliente")).Valor;

    private static AlbaranVenta Albaran(params (decimal Cantidad, decimal? Precio)[] lineas) => AlbaranVenta.Crear(Guid.NewGuid(), Guid.NewGuid(), "Cliente SL", 7, new DateOnly(2026, 3, 1), null,
        lineas.Select((l, i) => new NuevaLineaAlbaran(Guid.NewGuid(), $"Artículo {i}", l.Cantidad, l.Precio, 0m, "IVA21")).ToList(), Reloj, "AV").Valor;

    private static NuevaLineaDevolucion De(AlbaranVenta a, int linea, decimal cantidad) => new(a.Id, a.Lineas[linea].Id, a.NumeroCompleto, a.Fecha, null, null, null, null, a.Lineas[linea].ProductoId,
        a.Lineas[linea].Descripcion, cantidad, DestinoDevolucion.Almacen, null, a.Lineas[linea].PrecioUnitario, 0m, "IVA21");

    private static DevolucionVenta Devolucion(params NuevaLineaDevolucion[] lineas)
    {
        var d = DevolucionVenta.Crear(Guid.NewGuid(), Guid.NewGuid(), "Cliente SL", Fecha, null, 3, MonedaDocumento.Euro, lineas, Reloj).Valor;
        d.EstablecerMotivo(NoLoQuiere, null).EsCorrecto.Should().BeTrue();
        return d;
    }

    /// <summary>La recibe, y su albarán lo sabe.</summary>
    private static DevolucionVenta Recibida(AlbaranVenta a, params (int Linea, decimal Cantidad)[] lineas)
    {
        var d = Devolucion(lineas.Select(l => De(a, l.Linea, l.Cantidad)).ToArray());
        d.Recibir(Fecha).EsCorrecto.Should().BeTrue();
        a.Devolver(d.Id, d.Lineas.Select(l => (l.Id, l.LineaAlbaranId!.Value, l.Cantidad)).ToList()).EsCorrecto.Should().BeTrue();
        d.PonerAlDia(a.LoDevuelto());
        return d;
    }

    private static Guid Facturar(AlbaranVenta a, params (int Linea, decimal Cantidad)[] lineas)
    {
        var factura = Guid.NewGuid();
        a.Facturar(factura, lineas.Select(l => (a.Lineas[l.Linea].Id, l.Cantidad)).ToList()).EsCorrecto.Should().BeTrue();
        return factura;
    }

    private static string Codigo(AlxorCore.Nucleo.Resultados.Resultado r) => r.Error.Codigo;

    [Fact]
    public void Nace_por_recibir_con_su_numero_y_lo_que_valia()
    {
        var a = Albaran((10m, 2m), (5m, null));
        var d = Devolucion(De(a, 0, 4m), De(a, 1, 1m));

        (d.NumeroCompleto, d.Estado, d.Base, d.BasePorAbonar, d.Recibida, d.FechaRecepcion).Should().Be(("DV2026/00003", EstadoDevolucionVenta.PorRecibir, 8m, 0m, false, null));
        d.AlbaranIds.Should().Equal(a.Id);
        Codigo(d.PuedeAbonarse()).Should().Be("devolucion.sin_recibir");
    }

    [Fact]
    public void No_se_hace_sin_lineas_sin_saber_de_donde_sale_ni_con_cantidades_que_no_valen()
    {
        var a = Albaran((10m, 2m));
        string Al(params NuevaLineaDevolucion[] lineas) => DevolucionVenta.Crear(Guid.NewGuid(), null, "Contado", Fecha, "DV", 1, MonedaDocumento.Euro, lineas, Reloj).Error.Codigo;

        Al().Should().Be("devolucion.sin_lineas");
        Al(De(a, 0, 0m)).Should().Be("devolucion.cantidad");
        Al(De(a, 0, 1m) with { LineaAlbaranId = null }).Should().Be("devolucion.sin_origen");
        Al(De(a, 0, 1m) with { Destino = 0 }).Should().Be("devolucion.destino");
        Al(De(a, 0, 1m) with { Lote = new string('L', LineaAlbaranVenta.LongitudMaximaLote + 1) }).Should().Be("devolucion.lote");
    }

    [Fact]
    public void De_lo_que_vuelve_primero_se_descuenta_lo_que_faltaba_por_facturar()
    {
        var a = Albaran((10m, 2m));
        Facturar(a, (0, 7m));
        var d = Recibida(a, (0, 5m));

        var linea = d.Lineas.Single();
        (linea.CantidadDescontada, linea.PorAbonar, d.Estado, d.BasePorAbonar).Should().Be((3m, 2m, EstadoDevolucionVenta.PorAbonar, 4m));
        (a.Estado, a.BasePendiente, a.Lineas[0].CantidadDevuelta).Should().Be((EstadoAlbaranVenta.Facturado, 0m, 5m));
    }

    [Fact]
    public void Si_no_se_habia_facturado_no_hay_nada_que_abonar_y_si_vuelve_todo_el_albaran_queda_devuelto()
    {
        var a = Albaran((10m, 2m), (1m, 5m));
        var d = Recibida(a, (0, 10m));
        (d.Estado, a.Estado, a.BasePendiente).Should().Be((EstadoDevolucionVenta.Descontada, EstadoAlbaranVenta.PendienteFacturar, 5m));
        Codigo(d.PuedeAbonarse()).Should().Be("devolucion.nada_que_abonar");

        Recibida(a, (1, 1m));
        a.Estado.Should().Be(EstadoAlbaranVenta.Devuelto);
        a.QuitarDevolucion(d.Id);
        (a.Estado, a.BasePendiente, a.DevolucionIds.Count).Should().Be((EstadoAlbaranVenta.PendienteFacturar, 20m, 1));
    }

    [Fact]
    public void De_un_albaran_no_vuelve_mas_de_lo_que_se_entrego_ni_se_deja_en_menos_de_lo_que_ha_vuelto()
    {
        var a = Albaran((10m, 2m));
        Recibida(a, (0, 6m));
        Codigo(a.Devolver(Guid.NewGuid(), [(Guid.NewGuid(), a.Lineas[0].Id, 4.5m)])).Should().Be("devolucion.excede");
        Codigo(a.Devolver(Guid.NewGuid(), [(Guid.NewGuid(), Guid.NewGuid(), 1m)])).Should().Be("devolucion.linea_desconocida");
        a.Lineas[0].CantidadDevuelta.Should().Be(6m, "lo que no cabe no se queda a medias");
        Codigo(a.Anular("Error", Reloj.AhoraUtc)).Should().Be("albaranventa.con_devolucion");
    }

    [Fact]
    public void Se_abona_por_partes_y_no_mas_de_lo_que_falta()
    {
        var a = Albaran((10m, 2m));
        Facturar(a, (0, 10m));
        var d = Recibida(a, (0, 4m));
        var linea = d.Lineas[0].Id;

        Codigo(d.Abonar(Guid.NewGuid(), "R1", [(linea, 5m)])).Should().Be("devolucion.abono_de_mas");
        d.Abonar(Guid.NewGuid(), "R1", [(linea, 3m)]).EsCorrecto.Should().BeTrue();
        (d.Estado, d.BasePorAbonar).Should().Be((EstadoDevolucionVenta.PorAbonar, 2m));
        Codigo(d.Anular("Error", Reloj.AhoraUtc)).Should().Be("devolucion.con_abono");
        d.Abonar(Guid.NewGuid(), "R2", [(linea, 1m)]).EsCorrecto.Should().BeTrue();
        (d.Estado, d.BasePorAbonar, d.Abonos.Count).Should().Be((EstadoDevolucionVenta.Abonada, 0m, 2));
        Codigo(d.PuedeAbonarse()).Should().Be("devolucion.abonada");
    }

    [Fact]
    public void Si_su_factura_se_anula_lo_abonado_antes_no_se_descuenta_otra_vez()
    {
        var a = Albaran((10m, 2m));
        var factura = Facturar(a, (0, 10m));
        var d = Recibida(a, (0, 4m));
        a.LiberarFactura(factura);
        d.PonerAlDia(a.LoDevuelto());

        (d.Estado, d.Lineas[0].CantidadDescontada, a.BasePendiente).Should().Be((EstadoDevolucionVenta.Descontada, 4m, 12m));
    }

    [Fact]
    public void Se_cierra_sin_abono_con_su_motivo_y_se_puede_reabrir()
    {
        var a = Albaran((10m, 2m));
        Facturar(a, (0, 10m));
        var d = Recibida(a, (0, 4m));

        Codigo(d.CerrarSinAbono(" ", Reloj.AhoraUtc)).Should().Be("devolucion.sin_motivo");
        d.CerrarSinAbono("Rota por su culpa", Reloj.AhoraUtc).EsCorrecto.Should().BeTrue();
        (d.Estado, d.BasePorAbonar, d.Recibida, d.MotivoCierre).Should().Be((EstadoDevolucionVenta.SinAbono, 0m, true, "Rota por su culpa"));
        Codigo(d.PuedeAbonarse()).Should().Be("devolucion.sin_abono");
        d.Reabrir().EsCorrecto.Should().BeTrue();
        (d.Estado, d.MotivoCierre).Should().Be((EstadoDevolucionVenta.PorAbonar, null));
        Codigo(d.Reabrir()).Should().Be("devolucion.no_cerrada");
    }

    [Fact]
    public void Una_vez_dentro_no_cambia_lo_que_lleva_ni_donde_ha_entrado()
    {
        var a = Albaran((10m, 2m));
        var (d, almacen) = (Devolucion(De(a, 0, 4m)), Guid.NewGuid());
        d.EstablecerAlmacen(almacen, "Central");
        Codigo(d.Recibir(Fecha.AddDays(-1))).Should().Be("devolucion.fecha_recepcion");
        d.Recibir(Fecha.AddDays(2)).EsCorrecto.Should().BeTrue();

        Codigo(d.CambiarLineas([De(a, 0, 1m)])).Should().Be("devolucion.ya_recibida");
        Codigo(d.Recibir(Fecha)).Should().Be("devolucion.ya_recibida");
        d.EstablecerAlmacen(Guid.NewGuid(), "Otro");
        (d.AlmacenId, d.AlmacenNombre, d.FechaRecepcion).Should().Be((almacen, "Central", Fecha.AddDays(2)));
        d.EstablecerTextos("RMA-1", " ", null);
        (d.Referencia, d.Observaciones).Should().Be(("RMA-1", null));
    }

    [Fact]
    public void El_motivo_dice_si_hay_que_explicarse_y_si_son_envases()
    {
        var d = Devolucion(De(Albaran((10m, 2m)), 0, 1m));
        var otro = MotivoIncidencia.Crear(Guid.NewGuid(), new("OTRO", "Otro motivo", PideExplicacion: true)).Valor;
        Codigo(d.EstablecerMotivo(otro, " ")).Should().Be("devolucion.sin_explicacion");
        d.MotivoNombre.Should().Be("Desistimiento del cliente");
        d.EstablecerMotivo(otro, "Se confundió").EsCorrecto.Should().BeTrue();
        d.EstablecerMotivo(MotivoIncidencia.Crear(Guid.NewGuid(), new("ENVASES", "Devolución de envases", EsDeEnvases: true)).Valor, null).EsCorrecto.Should().BeTrue();
        (d.EsDeEnvases, d.Explicacion).Should().Be((true, null));
    }

    [Fact]
    public void Los_motivos_tienen_codigo_nombre_y_sirven_para_algo()
    {
        string Al(DatosMotivoIncidencia datos) => MotivoIncidencia.Crear(Guid.NewGuid(), datos).Error.Codigo;
        Al(new(" ", "Nombre")).Should().Be("motivo_incidencia.codigo_no_valido");
        Al(new("A", " ")).Should().Be("motivo_incidencia.nombre_no_valido");
        Al(new("A", "Nombre", Destino: 0)).Should().Be("motivo_incidencia.destino_no_valido");
        Al(new("A", "Nombre", ParaDevoluciones: false)).Should().Be("motivo_incidencia.sin_uso");
        MotivoIncidencia.Habituales.Select(m => m.Codigo).Should().OnlyHaveUniqueItems();
        MotivoIncidencia.Habituales.Should().OnlyContain(m => MotivoIncidencia.Crear(Guid.NewGuid(), m).EsCorrecto);
    }
}
