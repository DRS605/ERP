using AlxorCore.Facturacion.Dominio;
using AlxorCore.Nucleo.Comun;
using AlxorCore.Nucleo.Resultados;
using AlxorCore.Nucleo.Tiempo;
using FluentAssertions;
using Xunit;

namespace AlxorCore.Facturacion.Tests;

/// <summary>V2b1: en qué está un presupuesto, qué se le puede hacer en cada momento y sus versiones.</summary>
public sealed class PresupuestoTests
{
    private static readonly IReloj Reloj = new RelojFijo();
    private static readonly DateOnly Fecha = new(2026, 1, 1);
    private static readonly DateOnly Validez = new(2026, 1, 31);
    private static readonly DateTimeOffset Ahora = new(2026, 1, 5, 9, 0, 0, TimeSpan.Zero);

    private static Presupuesto Nuevo(DateOnly? validez = null, IReadOnlyList<NuevaLinea>? lineas = null, IReadOnlyList<CargoConIva>? cargos = null) => Presupuesto.Crear(Guid.NewGuid(), "P", 12,
        Guid.NewGuid(), "Cliente SL", Fecha, validez ?? Validez, lineas ?? [new NuevaLinea("Naranja", 10m, 2m, "IVA4", 4m, ProductoId: Guid.NewGuid())], Reloj, cargos).Valor;

    private static Presupuesto Enviado()
    {
        var p = Nuevo();
        p.AnotarEnvio(Ahora, "compras@cliente.es");
        return p;
    }

    private static void NoSePuede(Resultado resultado, string codigo, string dice)
    {
        resultado.EsFallo.Should().BeTrue();
        resultado.Error.Codigo.Should().Be(codigo);
        resultado.Error.Mensaje.Should().Contain(dice);
    }

    [Fact]
    public void No_puede_dejar_de_valer_antes_de_su_fecha()
    {
        Presupuesto.Crear(Guid.NewGuid(), "P", 1, Guid.NewGuid(), "Cliente SL", Fecha, Fecha.AddDays(-1), [new NuevaLinea("X", 1m, 1m, "IVA21", 21m)], Reloj).Error.Codigo.Should().Be("presupuesto.validez");
        Nuevo(Fecha).Validez.Should().Be(Fecha, "vale solo ese día");
        var p = Nuevo();
        NoSePuede(p.Actualizar(p.ClienteId, p.ClienteNombre, Fecha, Fecha.AddDays(-1), [new NuevaLinea("X", 1m, 1m, "IVA21", 21m)]), "presupuesto.validez", "antes de su fecha");
        NoSePuede(p.Actualizar(p.ClienteId, p.ClienteNombre, new DateOnly(2025, 12, 31), Validez, [new NuevaLinea("X", 1m, 1m, "IVA21", 21m)]), "presupuesto.otro_anio", "es de 2026");
    }

    [Fact]
    public void Dice_en_que_esta_y_si_ha_caducado()
    {
        var p = Nuevo();
        (p.Situacion(Validez), p.Caducado(Validez)).Should().Be(("Borrador", false), "el último día aún vale");
        p.Situacion(Validez.AddDays(1)).Should().Be("Caducado");

        p.AnotarEnvio(Ahora, "compras@cliente.es");
        (p.Situacion(Validez), p.EnviadoEn, p.EnviadoA, p.Abierto).Should().Be(("Enviado", Ahora, "compras@cliente.es", true));
        p.Situacion(Validez.AddDays(1)).Should().Be("Caducado");

        p.RegistrarPedido([(p.Lineas[0].Id, 4m)]).EsCorrecto.Should().BeTrue("se puede aceptar aunque el cliente conteste tarde");
        (p.Situacion(Validez.AddDays(1)), p.Abierto, p.ConPendiente).Should().Be(("PedidoParcial", false, true));
        p.RegistrarEntrega([(p.Lineas[0].Id, 6m)]).EsCorrecto.Should().BeTrue();
        (p.Situacion(Validez.AddDays(1)), p.ConPendiente).Should().Be(("EnPedido", false), "lo que queda se ha entregado sin pedido");

        var otro = Nuevo();
        otro.MarcarAceptado(Guid.NewGuid());
        otro.Situacion(Fecha).Should().Be("Facturado");

        var entregado = Nuevo();
        entregado.RegistrarEntrega([(entregado.Lineas[0].Id, 4m)]).EsCorrecto.Should().BeTrue();
        entregado.Situacion(Fecha).Should().Be("EntregadoParcial");
        entregado.RegistrarEntrega([(entregado.Lineas[0].Id, 6m)]).EsCorrecto.Should().BeTrue();
        entregado.Situacion(Fecha).Should().Be("Entregado");
    }

    [Fact]
    public void Cuando_el_cliente_lo_tiene_solo_cambian_los_dias_que_vale_y_las_notas()
    {
        var p = Enviado();
        NoSePuede(p.Actualizar(p.ClienteId, p.ClienteNombre, Fecha, Validez, [new NuevaLinea("X", 1m, 1m, "IVA21", 21m)]), "presupuesto.no_editable", "crea una versión nueva");

        p.EstablecerCabecera(new CabeceraPresupuesto { Referencia = "OF-1" });
        p.Seguir(Validez.AddDays(10), " Llamar el martes ").EsCorrecto.Should().BeTrue();
        (p.Validez, p.Cabecera!.NotasInternas, p.Cabecera.Referencia).Should().Be((Validez.AddDays(10), "Llamar el martes", "OF-1"));
        p.Seguir(Fecha.AddDays(-1), null).Error.Codigo.Should().Be("presupuesto.validez");

        p.VolverABorrador().EsCorrecto.Should().BeTrue();
        (p.Estado, p.EnviadoEn, p.EnviadoA).Should().Be((EstadoPresupuesto.Borrador, null, null));
        NoSePuede(p.VolverABorrador(), "presupuesto.no_enviado", "no está pendiente");

        p.MarcarAceptado(Guid.NewGuid());
        NoSePuede(p.Seguir(Validez, null), "presupuesto.no_abierto", "no está pendiente");
        p.Seguir(p.Validez, "Contento con el precio").EsCorrecto.Should().BeTrue("las notas siempre se pueden apuntar");
    }

    [Fact]
    public void Volver_a_mandarlo_no_abre_uno_que_ya_esta_cerrado()
    {
        var p = Enviado();
        p.Rechazar("Caro", Ahora);
        p.AnotarEnvio(Ahora.AddDays(2), "otro@cliente.es");
        (p.Estado, p.EnviadoA).Should().Be((EstadoPresupuesto.Rechazado, "compras@cliente.es"));
    }

    [Fact]
    public void El_rechazado_dice_por_que_y_puede_volver_a_abrirse_como_estaba()
    {
        var p = Enviado();
        p.Rechazar("  Más barato en otro sitio  ", Ahora).EsCorrecto.Should().BeTrue();
        (p.Estado, p.MotivoRechazo, p.RechazadoEn).Should().Be((EstadoPresupuesto.Rechazado, "Más barato en otro sitio", Ahora));
        NoSePuede(p.Rechazar(null, Ahora), "presupuesto.no_borrador", "no está pendiente");
        NoSePuede(p.MarcarAceptado(Guid.NewGuid()), "presupuesto.no_borrador", "vuelve a abrirlo");

        p.VolverAAbrir().EsCorrecto.Should().BeTrue();
        (p.Estado, p.MotivoRechazo, p.RechazadoEn).Should().Be((EstadoPresupuesto.Enviado, null, null));
        NoSePuede(p.VolverAAbrir(), "presupuesto.no_rechazado", "no está rechazado ni tiene cantidades cerradas");

        var borrador = Nuevo();
        borrador.Rechazar(null, Ahora);
        borrador.VolverAAbrir();
        borrador.Estado.Should().Be(EstadoPresupuesto.Borrador, "nunca se mandó");
    }

    [Fact]
    public void Si_se_deshace_lo_que_salio_de_el_vuelve_a_estar_enviado()
    {
        var p = Enviado();
        var linea = p.Lineas[0].Id;
        p.RegistrarPedido([(linea, 10m)]);
        NoSePuede(p.MarcarAceptado(Guid.NewGuid()), "presupuesto.no_borrador", "se factura desde él");
        NoSePuede(p.PuedePedirse(), "presupuesto.nada_pendiente", "no tiene cantidades pendientes");
        p.DeshacerPedido([(linea, 10m)]);
        p.Estado.Should().Be(EstadoPresupuesto.Enviado);

        p.RegistrarEntrega([(linea, 3m)]);
        NoSePuede(p.MarcarAceptado(Guid.NewGuid()), "presupuesto.no_borrador", "ya tiene albaranes");
        p.DeshacerEntrega([(linea, 3m)]);
        p.Estado.Should().Be(EstadoPresupuesto.Enviado);
    }

    [Fact]
    public void Una_version_nueva_lleva_el_mismo_numero_y_lo_mismo_que_la_anterior()
    {
        var medidas = new MedidasDeLinea(1.5m, 10m, null);
        CargoDeLinea[] enPrecio = [new CargoDeLinea("Transporte", DestinoCargo.EnElPrecio, 0.5m)];
        var p = Nuevo(
            lineas: [new NuevaLinea("Naranja", 10m, 2.5m, "IVA4", 4m, 5m, Guid.NewGuid(), Instantanea: new InstantaneaDeLinea(null, "NAR-1", medidas, enPrecio))],
            cargos: [new CargoConIva(new DatosCargo("Transporte", 5m, "IVA21", Destino: DestinoCargo.EnElPrecio), 21m), new CargoConIva(new DatosCargo("Portes", 30m, "IVA21"), 21m)]);
        p.EstablecerCabecera(new CabeceraPresupuesto { Referencia = "OF-1", PlazoEntrega = "10 días", Portes = PortesFactura.Pagados });
        p.EstablecerImpuestos([new IvaDeTotal("IVA21", 21m, 30m, 6.3m, 5.2m, 1.56m), new IvaDeTotal("IVA4", 4m, 23.75m, 0.95m, 0.5m, 0.12m)]);
        NoSePuede(p.NuevaVersion(2, Fecha, Validez, Reloj), "presupuesto.sin_version", "aún es un borrador");

        p.AnotarEnvio(Ahora, null);
        var v2 = p.NuevaVersion(2, new DateOnly(2026, 1, 10), new DateOnly(2026, 2, 9), Reloj).Valor;
        p.Estado.Should().Be(EstadoPresupuesto.Sustituido);
        (v2.NumeroCompleto, v2.Version, v2.OriginalId, v2.Estado, v2.EnviadoEn, v2.Fecha).Should().Be(("P2026/000012 v2", 2, p.Id, EstadoPresupuesto.Borrador, null, new DateOnly(2026, 1, 10)));
        (v2.Total, v2.CuotaRecargo).Should().Be((p.Total, p.CuotaRecargo));
        v2.Cabecera.Should().Be(p.Cabecera).And.NotBeSameAs(p.Cabecera);
        v2.Cargos.Select(c => c.Datos()).Should().Equal(p.Cargos.Select(c => c.Datos()));
        var (linea, antes) = (v2.Lineas[0], p.Lineas[0]);
        linea.Id.Should().NotBe(antes.Id);
        (linea.PrecioUnitario, linea.PrecioSinCargos, linea.PorcentajeDescuento, linea.ReferenciaCliente, linea.Medidas).Should().Be((2.5m, 2m, 5m, "NAR-1", medidas));
        linea.Medidas.Should().NotBeSameAs(antes.Medidas);
        linea.Cargos.Should().ContainSingle().Which.Heredado.Should().BeFalse("sigue siendo suyo: al cambiar la versión se vuelve a repartir");

        NoSePuede(p.NuevaVersion(3, Fecha, Validez, Reloj), "presupuesto.sin_version", "versión posterior");
        NoSePuede(p.MarcarAceptado(Guid.NewGuid()), "presupuesto.no_borrador", "usa esa");
        NoSePuede(p.RegistrarEntrega([(antes.Id, 1m)]), "presupuesto.no_entregable", "usa esa");
        NoSePuede(p.PuedeCambiarse(), "presupuesto.no_editable", "versión más nueva");
        NoSePuede(p.PuedeBorrarse(), "presupuesto.no_borrable", "no es un borrador");

        v2.Rechazar("Sigue caro", Ahora);
        var v3 = v2.NuevaVersion(3, Fecha, Validez, Reloj).Valor;
        (v3.NumeroCompleto, v3.OriginalId).Should().Be(("P2026/000012 v3", p.Id));
        v2.Restaurar();
        v2.Estado.Should().Be(EstadoPresupuesto.Rechazado, "estaba rechazado");
        p.Restaurar();
        p.Estado.Should().Be(EstadoPresupuesto.Enviado);
    }

    [Fact]
    public void Los_impuestos_con_su_recargo_hacen_el_total()
    {
        var p = Nuevo();
        (p.BaseImponible, p.CuotaIva, p.Total).Should().Be((20m, 0.8m, 20.8m));
        p.EstablecerImpuestos([new IvaDeTotal("IVA4", 4m, 20m, 0.8m, 0.5m, 0.1m)]);
        (p.BaseImponible, p.CuotaIva, p.CuotaRecargo, p.Total).Should().Be((20m, 0.8m, 0.1m, 20.9m));

        p.Actualizar(p.ClienteId, p.ClienteNombre, Fecha, Validez, [new NuevaLinea("X", 1m, 100m, "IVA21", 21m)]);
        (p.CuotaRecargo, p.Total, p.Impuestos.Count).Should().Be((0m, 121m, 0), "lo anterior ya no vale: se vuelve a calcular");
    }

    [Fact]
    public void La_cabecera_se_guarda_limpia()
    {
        var p = Nuevo();
        p.EstablecerCabecera(new CabeceraPresupuesto
        {
            Referencia = new string('x', 100), AtencionDe = "  ", ComercialId = Guid.Empty, ComercialNombre = "Nadie", Incoterm = " fob ", TransportistaId = null, TransportistaNombre = "Sobra",
        });
        var c = p.Cabecera!;
        (c.Referencia!.Length, c.AtencionDe, c.ComercialId, c.ComercialNombre, c.Incoterm, c.TransportistaNombre).Should().Be((PedidoVenta.LongitudMaximaReferencia, null, null, null, "FOB", null));
        p.EstablecerCabecera(new CabeceraPresupuesto { Incoterm = "XXX" });
        p.Cabecera!.Incoterm.Should().BeNull("no existe");
    }

    [Fact]
    public void Una_version_del_anio_siguiente_conserva_el_numero()
    {
        var p = Nuevo();
        p.AnotarEnvio(Reloj.AhoraUtc, null);

        var v2 = p.NuevaVersion(2, new DateOnly(2027, 1, 8), new DateOnly(2027, 2, 7), Reloj).Valor;

        (v2.NumeroCompleto, v2.Serie, v2.Ejercicio, v2.Numero, v2.Fecha.Year).Should().Be(("P2026/000012 v2", "P", 2026, 12, 2027));
    }
}
