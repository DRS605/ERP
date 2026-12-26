using AlxorCore.Facturacion.Aplicacion;
using AlxorCore.Nucleo.Tiempo;
using AlxorCore.Tesoreria.Aplicacion;
using AlxorCore.Tesoreria.Dominio;
using FluentAssertions;
using Xunit;

namespace AlxorCore.Tesoreria.Tests;

/// <summary>B0-15: la remesa de adeudos por vencimiento y el reparto de lo cobrado entre plazos.</summary>
public class RemesaAdeudosTests
{
    private static readonly IReloj Reloj = new RelojFijo();
    private static readonly Guid Empresa = Guid.NewGuid();
    private static readonly Guid Factura = Guid.NewGuid();
    private static readonly DateOnly Hoy = new(2026, 1, 1);

    private static AdeudoRemesa Adeudo(int plazo, decimal importe = 100m, Guid? documento = null, DateOnly? vence = null, DateOnly? cargo = null, string? id = null) =>
        new(TipoDocumentoTesoreria.Factura, documento ?? Factura, plazo, 3, "F-2026/0001", Guid.NewGuid(), "Cliente", vence ?? Hoy.AddDays(30 * plazo),
            cargo ?? vence ?? Hoy.AddDays(30 * plazo), importe, id ?? $"F-2026/0001-{plazo}");

    private static RemesaAdeudos Remesa(params AdeudoRemesa[] adeudos) =>
        RemesaAdeudos.Crear(Empresa, 7, FormatoRemesa.SepaXml, "core", "rcur", adeudos, Reloj).Valor;

    [Fact]
    public void Crear_guarda_un_adeudo_por_vencimiento_y_normaliza_esquema_y_secuencia()
    {
        var r = Remesa(Adeudo(1), Adeudo(2), Adeudo(3, 100.005m));

        r.Numero.Should().Be(7);
        r.Estado.Should().Be(EstadoRemesa.Generada);
        r.Esquema.Should().Be("CORE");
        r.Secuencia.Should().Be("RCUR");
        r.Lineas.Should().HaveCount(3).And.OnlyContain(l => l.Estado == EstadoLineaRemesa.Incluida && l.RemesaId == r.Id);
        r.Total.Should().Be(300.01m);
        r.Lineas[1].Descripcion.Should().Be("F-2026/0001 · plazo 2/3");
        RemesaAdeudos.NormalizarSecuencia("otra").Should().Be("OOFF");
    }

    [Fact]
    public void Cada_linea_guarda_su_mandato_y_la_remesa_resume_la_secuencia()
    {
        var mandato = Guid.NewGuid();
        var r = RemesaAdeudos.Crear(Empresa, 8, FormatoRemesa.SepaXml, "b2b", "ooff",
        [
            Adeudo(1) with { MandatoId = mandato, MandatoReferencia = "MND-001", Iban = "ES9121000418450200051332", Secuencia = "FRST" },
            Adeudo(2) with { MandatoId = mandato, MandatoReferencia = "MND-001", Iban = "ES9121000418450200051332", Secuencia = "rcur" },
        ], Reloj).Valor;

        r.Esquema.Should().Be("B2B");
        r.Secuencia.Should().Be(RemesaAdeudos.SecuenciaVarias, "cada adeudo lleva la secuencia de su mandato");
        r.Lineas[0].MandatoId.Should().Be(mandato);
        r.Lineas[0].MandatoReferencia.Should().Be("MND-001");
        r.Lineas[0].Iban.Should().Be("ES9121000418450200051332");
        r.Lineas[0].Secuencia.Should().Be("FRST");
        r.Lineas[1].Secuencia.Should().Be("RCUR");

        var todas = RemesaAdeudos.Crear(Empresa, 9, FormatoRemesa.SepaXml, null, null,
            [Adeudo(1) with { Secuencia = "RCUR" }, Adeudo(2) with { Secuencia = "RCUR" }], Reloj).Valor;
        todas.Secuencia.Should().Be("RCUR");
    }

    [Fact]
    public void No_admite_el_mismo_vencimiento_dos_veces_ni_cargar_antes_de_vencer()
    {
        RemesaAdeudos.Crear(Empresa, 1, FormatoRemesa.SepaXml, null, null, [Adeudo(1), Adeudo(1, id: "otro")], Reloj)
            .Error.Codigo.Should().Be("remesa.vencimiento_repetido");
        RemesaAdeudos.Crear(Empresa, 1, FormatoRemesa.SepaXml, null, null, [Adeudo(1), Adeudo(2, id: "F-2026/0001-1")], Reloj)
            .Error.Codigo.Should().Be("remesa.identificador_repetido");
        RemesaAdeudos.Crear(Empresa, 1, FormatoRemesa.SepaXml, null, null, [Adeudo(1, vence: Hoy.AddDays(10), cargo: Hoy.AddDays(9))], Reloj)
            .Error.Codigo.Should().Be("remesa.cargo_antes_del_vencimiento");
        RemesaAdeudos.Crear(Empresa, 1, FormatoRemesa.SepaXml, null, null, [Adeudo(1, importe: 0m)], Reloj)
            .Error.Codigo.Should().Be("remesa.importe_invalido");
        RemesaAdeudos.Crear(Empresa, 1, FormatoRemesa.SepaXml, null, null, [], Reloj)
            .Error.Codigo.Should().Be("remesa.sin_adeudos");
    }

    [Fact]
    public void Anular_libera_las_lineas_y_solo_vale_para_una_remesa_generada()
    {
        var r = Remesa(Adeudo(1), Adeudo(2));

        r.Anular("Fichero rechazado", Reloj).EsCorrecto.Should().BeTrue();

        r.Estado.Should().Be(EstadoRemesa.Anulada);
        r.MotivoAnulacion.Should().Be("Fichero rechazado");
        r.Lineas.Should().OnlyContain(l => l.Estado == EstadoLineaRemesa.Anulada);
        r.LineasIncluidas.Should().BeEmpty();
        r.Anular(null, Reloj).EsFallo.Should().BeTrue();
        r.DevolverLinea(r.Lineas[0].Id, Devolucion(), Reloj).EsFallo.Should().BeTrue();
    }

    private static DatosDevolucion Devolucion(string? codigo = null, string? motivo = null, decimal gastos = 0m) => new(Hoy, codigo, motivo, gastos);

    [Fact]
    public void Cobrar_asocia_un_cobro_a_cada_linea_viva_y_devolver_lo_conserva()
    {
        var r = Remesa(Adeudo(1), Adeudo(2));
        var cobros = r.Lineas.ToDictionary(l => l.Id, _ => Guid.NewGuid());

        r.MarcarCobrada(Hoy, new Dictionary<Guid, Guid>()).EsFallo.Should().BeTrue("no se ha cobrado ninguna");
        r.MarcarCobrada(Hoy, cobros).EsCorrecto.Should().BeTrue();
        r.Estado.Should().Be(EstadoRemesa.Cobrada);
        r.FechaCobro.Should().Be(Hoy);
        r.Anular(null, Reloj).Error.Mensaje.Should().Contain("devuelve los adeudos");

        var devuelta = r.DevolverLinea(r.Lineas[1].Id, Devolucion("ms02", gastos: 3.635m), Reloj).Valor;
        devuelta.MovimientoId.Should().Be(cobros[r.Lineas[1].Id], "el dinero entró y volvió a salir: su cobro no se borra");
        (devuelta.Estado, devuelta.CodigoDevolucion, devuelta.MotivoDevolucion).Should().Be((EstadoLineaRemesa.Devuelta, "MS02", "Rechazado por el deudor sin indicar el motivo"));
        (devuelta.FechaDevolucion, devuelta.GastosDevolucion).Should().Be((Hoy, 3.64m));
        (r.Total, r.Estado).Should().Be((100m, EstadoRemesa.Cobrada));
        r.DevolverLinea(r.Lineas[1].Id, Devolucion(), Reloj).EsFallo.Should().BeTrue("ya está devuelto");
        r.DevolverLinea(Guid.NewGuid(), Devolucion(), Reloj).EsFallo.Should().BeTrue();
        r.DevolverLinea(r.Lineas[0].Id, Devolucion(gastos: -1m), Reloj).EsFallo.Should().BeTrue();
    }

    [Fact]
    public void Una_remesa_generada_puede_devolver_un_adeudo_antes_de_cobrarse_y_cobrar_solo_los_vivos()
    {
        var r = Remesa(Adeudo(1), Adeudo(2));
        r.DevolverLinea(r.Lineas[0].Id, Devolucion(), Reloj).Valor.Cobrada.Should().BeFalse("aún no tenía cobro");

        r.MarcarCobrada(Hoy, new Dictionary<Guid, Guid> { [r.Lineas[1].Id] = Guid.NewGuid() }).EsCorrecto.Should().BeTrue();
        r.Lineas[0].MovimientoId.Should().BeNull();
    }

    [Fact]
    public void Se_cobra_por_partes_y_queda_cobrada_con_la_ultima()
    {
        var r = Remesa(Adeudo(1), Adeudo(2, vence: Hoy.AddDays(30)));
        var (una, otra) = (r.Lineas[0].Id, r.Lineas[1].Id);

        r.MarcarCobrada(Hoy, new Dictionary<Guid, Guid> { [una] = Guid.NewGuid() }).EsCorrecto.Should().BeTrue();
        (r.Estado, r.PorCobrar.Single().Id, r.FechaCobro).Should().Be((EstadoRemesa.Generada, otra, null));

        // El que falta se devuelve sin llegar a cobrarse: ya no queda nada por cobrar.
        r.DevolverLinea(otra, Devolucion("AM04"), Reloj).EsCorrecto.Should().BeTrue();
        r.Estado.Should().Be(EstadoRemesa.Cobrada);
        r.Restituir(otra).EsCorrecto.Should().BeTrue();
        (r.Estado, r.Lineas[1].Estado, r.Lineas[1].CodigoDevolucion).Should().Be((EstadoRemesa.Generada, EstadoLineaRemesa.Incluida, null));
    }

    [Fact]
    public void Al_descuento_se_anticipa_antes_de_cobrarla_y_el_riesgo_baja_al_cobrar()
    {
        var r = Remesa(Adeudo(1), Adeudo(2));
        r.NoSeAnticipa()!.Codigo.Should().Be("remesa.no_al_descuento");
        r.EnModalidad(ModalidadRemesa.Descuento).EsCorrecto.Should().BeTrue();
        r.NoSeAnticipa().Should().BeNull();

        var anticipo = Guid.NewGuid();
        r.Liquidar(new LiquidacionRemesa(TipoLiquidacion.Anticipo, Hoy, 2, 200m, 1.5m, 2m, 196.5m, anticipo));

        (r.Anticipada, r.RiesgoDescuento, r.FechaPresentacion).Should().Be((true, 200m, Hoy));
        r.NoSeAnticipa()!.Codigo.Should().Be("remesa.anticipada");
        r.EnModalidad(ModalidadRemesa.Cobro).EsFallo.Should().BeTrue("el banco ya la ha liquidado");
        r.Anular(null, Reloj).EsFallo.Should().BeTrue();

        var (cobro, movimiento) = (Guid.NewGuid(), Guid.NewGuid());
        r.MarcarCobrada(Hoy, new Dictionary<Guid, Guid> { [r.Lineas[0].Id] = movimiento });
        r.Liquidar(new LiquidacionRemesa(TipoLiquidacion.Cobro, Hoy, 1, 100m, 0m, 0m, 0m, cobro));
        r.RiesgoDescuento.Should().Be(100m);
        r.NoSeDeshace(anticipo, []).Should().NotBeNull("hay adeudos cobrados");

        r.Deshacer(cobro, [movimiento]).EsCorrecto.Should().BeTrue();
        r.Deshacer(anticipo, []).EsCorrecto.Should().BeTrue();
        (r.Anticipada, r.RiesgoDescuento, r.Liquidaciones.Count, r.Estado).Should().Be((false, 0m, 0, EstadoRemesa.Generada));
    }

    [Fact]
    public void Al_anular_la_devolucion_el_adeudo_vuelve_a_su_remesa_y_su_cobro_no_se_anula_antes()
    {
        var r = Remesa(Adeudo(1), Adeudo(2));
        var cobros = r.Lineas.ToDictionary(l => l.Id, _ => Guid.NewGuid());
        r.MarcarCobrada(Hoy, cobros);
        var linea = r.DevolverLinea(r.Lineas[0].Id, Devolucion("AM04", gastos: 4m), Reloj).Valor;
        var devolucion = Guid.NewGuid();
        linea.AnotarDevolucion(devolucion, Guid.NewGuid(), null);

        r.NoSeDeshace(Guid.NewGuid(), [.. cobros.Values])!.Codigo.Should().Be("remesa.linea_devuelta");
        r.Restituir(linea.Id).EsFallo.Should().BeTrue("ha pasado por la cuenta: se anula su movimiento");

        r.Deshacer(devolucion, []).Valor.Should().Equal(linea);
        (linea.Estado, linea.GastosDevolucion, linea.OperacionDevolucionId, linea.Cobrada).Should().Be((EstadoLineaRemesa.Incluida, 0m, null, true));
    }

    [Fact]
    public void Se_quitan_adeudos_mientras_no_se_ha_presentado_y_nunca_todos()
    {
        var r = Remesa(Adeudo(1), Adeudo(2), Adeudo(3));
        r.Quitar([r.Lineas[0].Id, r.Lineas[1].Id, r.Lineas[2].Id]).Error.Codigo.Should().Be("remesa.sin_adeudos");
        r.Quitar([Guid.NewGuid()]).EsFallo.Should().BeTrue();
        r.Quitar([r.Lineas[1].Id]).Valor.Single().NumeroVencimiento.Should().Be(2);
        r.Lineas.Select(l => l.NumeroVencimiento).Should().Equal(1, 3);

        r.Presentar(Hoy).EsCorrecto.Should().BeTrue();
        r.Quitar([r.Lineas[0].Id]).Error.Codigo.Should().Be("remesa.presentada");
    }

    [Fact]
    public void El_reparto_imputa_lo_remesado_a_su_plazo_y_el_resto_de_cobros_FIFO()
    {
        var plazos = new[]
        {
            new VencimientoFacturaDto(1, Hoy.AddDays(30), 100m),
            new VencimientoFacturaDto(2, Hoy.AddDays(60), 100m),
            new VencimientoFacturaDto(3, Hoy.AddDays(90), 100m),
        };

        RepartoVencimientos.Calcular(plazos, 150m).Select(p => p.Pendiente).Should().Equal(0m, 50m, 100m);

        // Se remesó y cobró el plazo 2: esos 100 son suyos, no del plazo 1.
        RepartoVencimientos.Calcular(plazos, 100m, new Dictionary<int, decimal> { [2] = 100m }).Select(p => p.Pendiente).Should().Equal(100m, 0m, 100m);

        // Plazo 2 cobrado por remesa y 30 a mano: el cobro manual va al plazo 1.
        RepartoVencimientos.Calcular(plazos, 130m, new Dictionary<int, decimal> { [2] = 100m }).Select(p => p.Pendiente).Should().Equal(70m, 0m, 100m);
        // Lo que se ha cobrado de más queda a favor del cliente.
        RepartoVencimientos.Calcular(plazos, 320m).Select(p => p.Pendiente).Should().Equal(0m, 0m, -20m);
        // Un abono, del que ya se han devuelto 30.
        RepartoVencimientos.Calcular([new VencimientoFacturaDto(1, Hoy, -100m)], -30m).Single().Pendiente.Should().Be(-70m);
    }
}
