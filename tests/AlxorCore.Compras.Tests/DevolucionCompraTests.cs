using AlxorCore.Compras.Dominio;
using AlxorCore.Nucleo.Comun;
using AlxorCore.Nucleo.Resultados;
using AlxorCore.Nucleo.Tiempo;
using FluentAssertions;
using Xunit;

namespace AlxorCore.Compras.Tests;

/// <summary>Los estados de una devolución a proveedor: lo que sale, lo que abona o repone el proveedor y lo que se deshace.</summary>
public sealed class DevolucionCompraTests
{
    private static readonly IReloj Reloj = new RelojFijo();
    private static readonly DateOnly Dia = new(2026, 8, 3);
    private static readonly DateTimeOffset Ahora = new(2026, 8, 21, 10, 0, 0, TimeSpan.Zero);
    private static readonly OrigenDeDevolucion Origen = new(Guid.NewGuid(), Guid.NewGuid(), "AC2026/00007", Dia, "ALB-9");

    private static DatosLineaDevolucion Linea(string nombre = "Film", decimal cantidad = 10m, decimal precio = 5m, params LoteDevuelto[] lotes) =>
        new(new DatosLineaCompra(Guid.NewGuid(), nombre, cantidad, precio), Origen) { Lotes = lotes };

    private static Resultado<DevolucionCompra> Crear(CompensacionDevolucion como, params DatosLineaDevolucion[] lineas) =>
        DevolucionCompra.Crear(Guid.NewGuid(), new ProveedorDelAlbaran(Guid.NewGuid(), "Plásticos del Sur"), Dia, null, 3, MonedaDocumento.Euro, como, lineas, Reloj);

    private static DevolucionCompra Enviada(CompensacionDevolucion como = CompensacionDevolucion.Abono, params DatosLineaDevolucion[] lineas)
    {
        var d = Crear(como, lineas.Length == 0 ? [Linea()] : lineas).Valor;
        d.Enviar(Dia).EsCorrecto.Should().BeTrue();
        return d;
    }

    private static CabeceraDevolucionCompra Cabecera(CausaDevolucionCompra causa = CausaDevolucionCompra.Calidad, string? explicacion = null, Guid? almacen = null, int? bultos = null) =>
        new(causa, explicacion, "RMA-1", null, almacen, almacen is null ? null : "Nave 2", null, null, PortesCompra.NoAplica, null, bultos, null, null, null);

    private static void Falla(Resultado r, string codigo) => (r.EsFallo, r.Error.Codigo).Should().Be((true, codigo));

    /// <summary>Lo que se descuenta de lo pendiente de facturar.</summary>
    private static void Descontar(DevolucionCompra d, decimal cantidad) =>
        d.PonerAlDia([new LineaDevueltaAlDia(d.Lineas[0].Id, cantidad, DevolucionCompra.DatosDe(d.Lineas[0]), false)]);

    [Fact]
    public void Una_nueva_se_queda_preparada_con_su_numero_y_su_total()
    {
        var d = Crear(CompensacionDevolucion.Abono, Linea(), Linea("Caja", 3m, 1.5m)).Valor;
        (d.NumeroCompleto, d.Estado, d.Total, d.PorCompensar, d.HaSalido, d.Pendiente).Should().Be(("DP2026/00003", EstadoDevolucionCompra.Preparada, 54.5m, 0m, false, false));
        d.AlbaranIds.Should().Equal(Origen.AlbaranId);
        d.NoSeFactura(d.Lineas[0]).Should().Be(0m, "sigue en el almacén");
        Falla(d.PuedeCompensarse(CompensacionDevolucion.Abono), "devolucion_compra.sin_salir");
    }

    [Fact]
    public void No_vale_sin_lineas_ni_con_lotes_repetidos()
    {
        Crear(CompensacionDevolucion.Abono).Error.Codigo.Should().Be("devolucion_compra.sin_lineas");
        Crear((CompensacionDevolucion)9, Linea()).Error.Codigo.Should().Be("devolucion_compra.compensacion");
        Crear(CompensacionDevolucion.Abono, Linea("Film", 10m, 5m, new LoteDevuelto("L1", 4m), new LoteDevuelto("L1", 6m))).Error.Codigo.Should().Be("devolucion_compra.lotes");
        Crear(CompensacionDevolucion.Abono, Linea("Film", 10m, 5m, new LoteDevuelto(" ", 10m))).Error.Codigo.Should().Be("devolucion_compra.lotes");
    }

    [Fact]
    public void Lo_que_no_se_habia_facturado_se_descuenta_y_el_resto_queda_por_abonar()
    {
        var d = Enviada();
        (d.Estado, d.PorCompensar, d.NoSeFactura(d.Lineas[0])).Should().Be((EstadoDevolucionCompra.PorAbonar, 50m, 10m));
        Descontar(d, 4m);
        (d.Estado, d.PorCompensar, d.Lineas[0].PorCompensar).Should().Be((EstadoDevolucionCompra.PorAbonar, 30m, 6m));
        Descontar(d, 10m);
        (d.Estado, d.PorCompensar).Should().Be((EstadoDevolucionCompra.Descontada, 0m));
        Falla(d.PuedeCompensarse(CompensacionDevolucion.Abono), "devolucion_compra.nada_que_abonar");
        // El proveedor la factura entera.
        Descontar(d, 0m);
        d.Estado.Should().Be(EstadoDevolucionCompra.PorAbonar);
    }

    [Fact]
    public void Se_abona_en_partes_y_se_deshace_con_su_factura()
    {
        var d = Enviada();
        var (linea, una, otra) = (d.Lineas[0].Id, Guid.NewGuid(), Guid.NewGuid());
        Falla(d.Abonar(una, "R-1", [(linea, 11m, null)]), "devolucion_compra.de_mas");
        Falla(d.Abonar(una, "R-1", [(linea, 6m, null), (linea, 5m, null)]), "devolucion_compra.de_mas");
        d.Abonar(una, "R-1", [(linea, 4m, null)]).EsCorrecto.Should().BeTrue();
        d.PorCompensar.Should().Be(30m);
        Falla(d.CambiarCompensacion(CompensacionDevolucion.Reposicion), "devolucion_compra.con_abono");
        Falla(d.Anular("Error", Ahora), "devolucion_compra.con_abono");
        d.Abonar(otra, "R-2", [(linea, 6m, null)]).EsCorrecto.Should().BeTrue();
        d.Estado.Should().Be(EstadoDevolucionCompra.Abonada);
        Falla(d.Abonar(otra, "R-2", [(linea, 1m, null)]), "devolucion_compra.abonada");

        d.DeshacerAbono(Guid.NewGuid()).Should().BeEmpty();
        d.DeshacerAbono(otra).Should().ContainSingle().Which.Cantidad.Should().Be(6m);
        (d.Estado, d.PorCompensar, d.Abonos.Count).Should().Be((EstadoDevolucionCompra.PorAbonar, 30m, 1));
    }

    [Fact]
    public void Si_se_repone_no_se_abona_y_puede_cambiar_mientras_no_se_haya_abonado()
    {
        var d = Enviada(CompensacionDevolucion.Reposicion);
        var (linea, albaran) = (d.Lineas[0].Id, Guid.NewGuid());
        (d.Estado, d.NoSeFactura(d.Lineas[0])).Should().Be((EstadoDevolucionCompra.PorReponer, 0m), "se factura lo que se recibió");
        Falla(d.Abonar(Guid.NewGuid(), "R-1", [(linea, 1m, null)]), "devolucion_compra.se_repone");
        d.Reponer(albaran, "AC2026/00009", [(linea, 7m)]).EsCorrecto.Should().BeTrue();
        Falla(d.Anular("Error", Ahora), "devolucion_compra.con_reposicion");

        // El resto lo abona.
        d.CambiarCompensacion(CompensacionDevolucion.Abono).EsCorrecto.Should().BeTrue();
        (d.Estado, d.PorCompensar, d.NoSeFactura(d.Lineas[0])).Should().Be((EstadoDevolucionCompra.PorAbonar, 15m, 3m));
        Falla(d.Reponer(albaran, "AC2026/00009", [(linea, 1m)]), "devolucion_compra.se_abona");
        d.CambiarCompensacion(CompensacionDevolucion.Reposicion).EsCorrecto.Should().BeTrue();
        d.Reponer(Guid.NewGuid(), "AC2026/00010", [(linea, 3m)]).EsCorrecto.Should().BeTrue();
        d.Estado.Should().Be(EstadoDevolucionCompra.Repuesta);
        d.DeshacerReposicion(albaran);
        (d.Estado, d.PorCompensar).Should().Be((EstadoDevolucionCompra.PorReponer, 35m));
    }

    [Fact]
    public void Cerrada_sin_compensar_necesita_motivo_y_se_puede_reabrir()
    {
        var d = Enviada();
        Falla(d.Cerrar(" ", Ahora), "devolucion_compra.sin_motivo");
        Falla(d.Reabrir(), "devolucion_compra.no_cerrada");
        d.Cerrar("El proveedor no la acepta", Ahora).EsCorrecto.Should().BeTrue();
        (d.Estado, d.MotivoCierre, d.CerradaEn, d.PorCompensar).Should().Be((EstadoDevolucionCompra.Cerrada, "El proveedor no la acepta", Ahora, 0m));
        Falla(d.Abonar(Guid.NewGuid(), "R-1", [(d.Lineas[0].Id, 1m, null)]), "devolucion_compra.cerrada");
        d.Reabrir().EsCorrecto.Should().BeTrue();
        (d.Estado, d.MotivoCierre, d.PorCompensar).Should().Be((EstadoDevolucionCompra.PorAbonar, null, 50m));
    }

    [Fact]
    public void Anulada_no_admite_nada_mas()
    {
        var d = Enviada();
        Descontar(d, 10m);
        d.Anular("No se devuelve", Ahora).EsCorrecto.Should().BeTrue();
        (d.Estado, d.HaSalido, d.Lineas[0].CantidadDescontada).Should().Be((EstadoDevolucionCompra.Anulada, false, 0m));
        Falla(d.Anular("Otra vez", Ahora), "devolucion_compra.anulada");
        Falla(d.EstablecerCabecera(Cabecera()), "devolucion_compra.anulada");
        Falla(d.Enviar(Dia), "devolucion_compra.anulada");
    }

    [Fact]
    public void Con_la_mercancia_fuera_solo_cambian_los_datos_de_gestion()
    {
        var d = Crear(CompensacionDevolucion.Abono, Linea()).Valor;
        Falla(d.CambiarFecha(new DateOnly(2027, 1, 2)), "devolucion_compra.otro_anio");
        d.EstablecerCabecera(Cabecera(almacen: Guid.NewGuid(), bultos: 2)).EsCorrecto.Should().BeTrue();
        Falla(d.EstablecerCabecera(Cabecera(CausaDevolucionCompra.Otra)), "devolucion_compra.sin_explicacion");
        Falla(d.EstablecerCabecera(Cabecera(bultos: -1)), "devolucion_compra.bultos");
        Falla(d.EstablecerCabecera(Cabecera(explicacion: new string('x', 501))), "devolucion_compra.texto_largo");
        Falla(d.Enviar(Dia.AddDays(-1)), "devolucion_compra.fecha_salida");
        d.Enviar(Dia.AddDays(2)).EsCorrecto.Should().BeTrue();

        Falla(d.Enviar(Dia.AddDays(2)), "devolucion_compra.ya_salio");
        Falla(d.CambiarLineas([Linea()]), "devolucion_compra.ya_salio");
        Falla(d.CambiarFecha(Dia.AddDays(1)), "devolucion_compra.ya_salio");
        Falla(d.EstablecerCabecera(Cabecera(almacen: Guid.NewGuid())), "devolucion_compra.ya_salio");
        d.EstablecerCabecera(Cabecera(CausaDevolucionCompra.Otra, "Envase roto", d.AlmacenId, 3)).EsCorrecto.Should().BeTrue();
        (d.Causa, d.Explicacion, d.Bultos, d.Autorizacion).Should().Be((CausaDevolucionCompra.Otra, "Envase roto", 3, "RMA-1"));
    }

    [Fact]
    public void El_albaran_devuelto_entero_sin_facturar_deja_de_estar_pendiente()
    {
        var a = AlbaranCompra.Crear(Guid.NewGuid(), new ProveedorDelAlbaran(Guid.NewGuid(), "Plásticos del Sur"), Dia, 7, MonedaDocumento.Euro,
            [new DatosLineaAlbaran(new DatosLineaCompra(Guid.NewGuid(), "Film", 10m, 5m))], Reloj, "AC").Valor;
        var linea = a.Lineas[0].Id;
        a.AnotarDevuelto(new Dictionary<Guid, decimal> { [linea] = 4m });
        (a.Estado, a.Lineas[0].PendienteFacturar, a.Lineas[0].SinFacturar).Should().Be((EstadoAlbaranCompra.PendienteFacturar, 6m, 10m));
        a.AnotarDevuelto(new Dictionary<Guid, decimal> { [linea] = 10m });
        (a.Estado, a.Lineas[0].PendienteFacturar, a.Lineas[0].SinFacturar).Should().Be((EstadoAlbaranCompra.Devuelto, 0m, 10m));
        a.AnotarDevuelto(new Dictionary<Guid, decimal>());
        a.Estado.Should().Be(EstadoAlbaranCompra.PendienteFacturar);
    }
}
