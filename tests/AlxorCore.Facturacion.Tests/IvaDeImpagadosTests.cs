using AlxorCore.Facturacion.Aplicacion;
using AlxorCore.Facturacion.Dominio;
using AlxorCore.Nucleo.Comun;
using AlxorCore.Nucleo.Resultados;
using AlxorCore.Nucleo.Tiempo;
using AlxorCore.Terceros.Dominio;
using FluentAssertions;
using Xunit;

namespace AlxorCore.Facturacion.Tests;

/// <summary>Cuándo se puede recuperar el IVA de lo que un cliente no paga, y las rectificativas que lo recuperan y lo vuelven a repercutir.</summary>
public class IvaDeImpagadosTests
{
    private static readonly IReloj Reloj = new RelojFijo();
    private static readonly DateOnly Enero = new(2025, 1, 15);
    private static readonly DateOnly Octubre = new(2025, 10, 1);
    private static readonly ClienteFacturado Cliente = new(Guid.NewGuid(), "Cliente SL", "B12345674", "Calle 1", "28001", "Madrid", "Madrid", "ES");
    private static readonly DeudorIva Deudor = new("ES", false, false, false, null);
    private static int _numero;

    private static SeguimientoImpago Reclamada(MedioReclamacion medio = MedioReclamacion.Fehaciente, decimal garantizado = 0m) => new([new ReclamacionCobro(Guid.NewGuid(), new DateOnly(2025, 3, 1), medio)], garantizado);

    private static FacturaImpagada Impagada(DeudorIva? deudor = null, SeguimientoImpago? seguimiento = null, decimal debe = 121m, params (string Vence, decimal Importe)[] plazos) =>
        new(false, Enero, 100m, 21m, 121m, plazos.Length == 0 ? [new PlazoImpagado(new DateOnly(2025, 2, 14), 121m)] : plazos.Select(p => new PlazoImpagado(DateOnly.Parse(p.Vence), p.Importe)).ToList(),
            debe, seguimiento, deudor ?? Deudor);

    private static SituacionIvaImpagado Evaluar(FacturaImpagada factura, string dia, bool gran = false) => ReglasIvaImpagado.Evaluar(factura, gran, DateOnly.Parse(dia));

    [Theory]
    [InlineData("2025-07-15", false, EstadoIvaImpagado.AunNo)]
    [InlineData("2025-07-16", false, EstadoIvaImpagado.SePuede)]
    [InlineData("2026-07-15", false, EstadoIvaImpagado.SePuede)]
    [InlineData("2026-07-16", false, EstadoIvaImpagado.FueraDePlazo)]
    [InlineData("2025-12-31", true, EstadoIvaImpagado.AunNo)]
    [InlineData("2026-01-16", true, EstadoIvaImpagado.SePuede)]
    [InlineData("2026-07-15", true, EstadoIvaImpagado.SePuede)]
    [InlineData("2026-07-16", true, EstadoIvaImpagado.FueraDePlazo)]
    public void Se_puede_entre_los_seis_meses_o_el_ano_y_los_dieciocho_meses(string dia, bool gran, EstadoIvaImpagado estado)
    {
        var hoy = Evaluar(Impagada(seguimiento: Reclamada()), dia, gran);
        hoy.Estado.Should().Be(estado);
        (hoy.PorConcurso, hoy.Desde, hoy.Hasta).Should().Be((false, gran ? new DateOnly(2026, 1, 16) : new DateOnly(2025, 7, 16), new DateOnly(2026, 7, 15)));
        (hoy.Importe, hoy.Base, hoy.Cuota).Should().Be((121m, 100m, 21m));
    }

    [Fact]
    public void Hace_falta_haberlo_reclamado_y_a_un_ente_publico_su_certificado()
    {
        Evaluar(Impagada(), "2025-10-01").Estado.Should().Be(EstadoIvaImpagado.FaltaReclamar);
        Evaluar(Impagada(seguimiento: Reclamada()), "2025-10-01").Estado.Should().Be(EstadoIvaImpagado.SePuede);
        var ente = Deudor with { EsAdministracion = true };
        Evaluar(Impagada(ente, Reclamada()), "2025-10-01").Motivo.Should().Contain("certificado");
        Evaluar(Impagada(ente, Reclamada(MedioReclamacion.Certificado)), "2025-10-01").Estado.Should().Be(EstadoIvaImpagado.SePuede);
        Evaluar(Impagada(seguimiento: Reclamada(MedioReclamacion.Certificado)), "2025-10-01").Estado.Should().Be(EstadoIvaImpagado.FaltaReclamar);

        // Lo reclamado después de ese día aún no cuenta.
        Evaluar(Impagada(seguimiento: new SeguimientoImpago([new ReclamacionCobro(Guid.NewGuid(), new DateOnly(2025, 10, 2), MedioReclamacion.Judicial)])), "2025-10-01").Estado.Should().Be(EstadoIvaImpagado.FaltaReclamar);
    }

    [Fact]
    public void Si_vence_despues_de_los_seis_meses_hay_que_esperar_a_que_venza()
    {
        var hoy = Evaluar(Impagada(seguimiento: Reclamada(), plazos: [("2025-02-14", 60.5m), ("2025-09-30", 60.5m)]), "2025-08-01");
        (hoy.Estado, hoy.Importe, hoy.Base, hoy.Cuota).Should().Be((EstadoIvaImpagado.SePuede, 60.5m, 50m, 10.5m));
        hoy.Tramos.Select(t => (t.Estado, t.Desde)).Should().Equal((EstadoIvaImpagado.SePuede, new DateOnly(2025, 7, 16)), (EstadoIvaImpagado.AunNo, new DateOnly(2025, 10, 1)));
    }

    [Fact]
    public void A_mas_de_un_ano_el_tiempo_cuenta_desde_cada_vencimiento_y_lo_cobrado_salda_los_primeros()
    {
        var hoy = Evaluar(Impagada(seguimiento: Reclamada(), debe: 100m, plazos: [("2025-02-14", 40m), ("2025-08-14", 41m), ("2026-02-14", 40m)]), "2025-09-01");
        hoy.Tramos.Select(t => (t.Importe, t.Estado, t.Desde, t.Hasta)).Should().Equal(
            (19m, EstadoIvaImpagado.SePuede, new DateOnly(2025, 8, 15), new DateOnly(2026, 8, 14)),
            (41m, EstadoIvaImpagado.AunNo, new DateOnly(2026, 2, 15), new DateOnly(2027, 2, 14)),
            (40m, EstadoIvaImpagado.AunNo, new DateOnly(2026, 8, 15), new DateOnly(2027, 8, 14)));
        hoy.Importe.Should().Be(19m);
    }

    [Fact]
    public void Por_un_concurso_no_hay_que_esperar_ni_reclamar_y_se_acaba_a_los_tres_meses()
    {
        var concurso = new ConcursoCliente(new DateOnly(2025, 3, 3), new DateOnly(2025, 3, 10), "Mercantil 1 de Murcia", "12/2025", null, null, null, null);
        var deudor = Deudor with { Concurso = concurso };
        var hoy = Evaluar(Impagada(deudor), "2025-03-11");
        (hoy.Estado, hoy.PorConcurso, hoy.Hasta, hoy.Cuota).Should().Be((EstadoIvaImpagado.SePuede, true, new DateOnly(2025, 6, 10), 21m));
        Evaluar(Impagada(deudor, Reclamada()), "2025-10-01").Estado.Should().Be(EstadoIvaImpagado.FueraDePlazo);

        // Lo que se le vende después de declararlo es un impago como los demás.
        var despues = Impagada(deudor, Reclamada()) with { Devengo = new DateOnly(2025, 3, 20) };
        (Evaluar(despues, "2025-10-01").Estado, Evaluar(despues, "2025-10-01").PorConcurso).Should().Be((EstadoIvaImpagado.SePuede, false));

        // Si se revoca no procede, y con otra conclusión sí.
        Evaluar(Impagada(deudor with { Concurso = concurso with { FechaConclusion = new DateOnly(2025, 5, 1), Conclusion = ConclusionConcurso.Revocado } }), "2025-05-02").Estado.Should().Be(EstadoIvaImpagado.NoProcede);
        Evaluar(Impagada(deudor with { Concurso = concurso with { FechaConclusion = new DateOnly(2025, 5, 1), Conclusion = ConclusionConcurso.Otra } }), "2025-05-02").Estado.Should().Be(EstadoIvaImpagado.SePuede);
    }

    [Fact]
    public void Lo_que_la_ley_no_deja_recuperar()
    {
        string? Motivo(FacturaImpagada factura)
        {
            var hoy = Evaluar(factura, "2025-10-01");
            hoy.Estado.Should().Be(EstadoIvaImpagado.NoProcede);
            return hoy.Motivo;
        }

        Motivo(Impagada(seguimiento: Reclamada()) with { EsTicket = true }).Should().Contain("simplificada");
        Motivo(Impagada(seguimiento: Reclamada()) with { Cuota = 0m }).Should().Contain("Sin IVA que recuperar");
        Motivo(Impagada(seguimiento: Reclamada(garantizado: 121m))).Should().Contain("asegurado");
        Motivo(Impagada(Deudor with { EsVinculado = true }, Reclamada())).Should().Contain("vinculada");
        Motivo(Impagada(Deudor with { Pais = "PT" }, Reclamada())).Should().Contain("no está establecido");
        Motivo(Impagada(Deudor with { EsParticular = true }, Reclamada()) with { Base = 50m }).Should().Contain("50");
        Motivo(Impagada(seguimiento: Reclamada()) with { Debe = 0m, EnRemesa = true }).Should().Contain("remesa");
        Motivo(Impagada(seguimiento: Reclamada()) with { VueltaARepercutir = true }).Should().Contain("se volvió a repercutir");
        Evaluar(Impagada(Deudor with { EsParticular = true }, Reclamada()) with { Base = 50.01m }, "2025-10-01").Estado.Should().Be(EstadoIvaImpagado.SePuede);

        // De lo garantizado, solo se quita eso.
        var parte = Evaluar(Impagada(seguimiento: Reclamada(garantizado: 60.5m)), "2025-10-01");
        (parte.Importe, parte.Cuota).Should().Be((60.5m, 10.5m));
    }

    private static NuevaLinea Linea(decimal precio, decimal iva, decimal recargo = 0m) => new("Aceite", 1m, precio, $"IVA{iva:0}", iva, PorcentajeRecargo: recargo);

    private static Factura Original(decimal irpf, params NuevaLinea[] lineas) =>
        Factura.Emitir(Guid.NewGuid(), new NumeroFactura("FA", 2025, Interlocked.Increment(ref _numero)), Enero, Enero, Cliente, lineas, irpf, Reloj).Valor;

    private static Resultado<Factura> Recuperar(bool concurso, params (FacturaVigente Factura, decimal Credito)[] creditos) =>
        Factura.EmitirPorImpago(Guid.NewGuid(), new NumeroFactura("R", 2025, Interlocked.Increment(ref _numero)), Octubre, Cliente, creditos.Select(c => new CreditoImpagado(c.Factura, c.Credito)).ToList(), concurso, null, Reloj);

    private static Resultado<Factura> DeNuevo(Factura recuperacion, decimal? cobrado, params FacturaVigente[] facturas) =>
        Factura.EmitirDeNuevo(Guid.NewGuid(), new NumeroFactura("R", 2025, Interlocked.Increment(ref _numero)), new DateOnly(2025, 12, 1), recuperacion, facturas, cobrado, "Acuerdo", Reloj);

    [Fact]
    public void La_rectificativa_baja_la_base_y_el_iva_de_lo_que_no_se_ha_cobrado()
    {
        // 100 al 21 % y 200 al 10 %: 341 €, de los que se deben 170,50.
        var original = Original(0m, Linea(100m, 21m), Linea(200m, 10m));
        var r = Recuperar(false, (new FacturaVigente(original, []), 170.5m)).Valor;

        r.Lineas.Select(l => (l.Cantidad, l.PrecioUnitario, l.PorcentajeIva, l.Base, l.CuotaIva)).Should().Equal((-1m, 50m, 21m, -50m, -10.5m), (-1m, 100m, 10m, -100m, -10m));
        r.Lineas.Should().OnlyContain(l => l.RectificaFacturaId == original.Id && l.Descripcion.Contains(original.NumeroCompleto));
        (r.CodigoTipo, r.CausaRectificacion, r.MetodoRectificacion, r.EsDeImpago, r.SustituyeA).Should().Be(("R3", CausaRectificacion.Impago, MetodoRectificacion.Diferencias, true, null));
        (r.FechaDevengo, r.FechaOperacion).Should().Be((Octubre, Enero));
        r.Rectificadas.Single().Credito.Should().Be(170.5m);
        Recuperar(true, (new FacturaVigente(original, []), 341m)).Valor.CodigoTipo.Should().Be("R2");

        // La venta no cambia, y no se recupera dos veces lo mismo.
        var hoy = new FacturaVigente(original, [r]);
        (hoy.Importes.Total, hoy.Correcciones.Count, hoy.DeImpago.Count, hoy.BaseRecuperada).Should().Be((341m, 0, 1, 150m));
        Recuperar(false, (hoy, 170.5m)).EsCorrecto.Should().BeTrue();
        Recuperar(false, (hoy, 180m)).Error.Codigo.Should().Be("impago.ya_recuperado");
    }

    [Fact]
    public void Con_retencion_y_recargo_se_recupera_la_parte_que_toca_y_va_sin_retener()
    {
        var retenida = Original(15m, Linea(1000m, 21m));
        retenida.Total.Should().Be(1060m);
        var r = Recuperar(false, (new FacturaVigente(retenida, []), 1060m)).Valor;
        (r.BaseImponible, r.CuotaIva, r.RetencionIrpf, r.Total).Should().Be((-1000m, -210m, 0m, -1210m));

        var recargo = Recuperar(false, (new FacturaVigente(Original(0m, Linea(100m, 21m, 5.2m)), []), 126.2m)).Valor;
        (recargo.CuotaIva, recargo.RecargoTotal, recargo.Total).Should().Be((-21m, -5.2m, -126.2m));
    }

    [Fact]
    public void Una_sola_corrige_varias_y_se_vuelve_a_repercutir_en_parte_o_entera()
    {
        var (una, otra) = (Original(0m, Linea(100m, 21m)), Original(0m, Linea(300m, 21m)));
        var r = Recuperar(false, (new FacturaVigente(una, []), 121m), (new FacturaVigente(otra, []), 363m)).Valor;
        r.Rectificadas.Select(f => (f.Cambia!.Base, f.Cambia.Iva, f.Credito)).Should().Equal((-100m, -21m, 121m), (-300m, -63m, 363m));

        // Paga 121 € de los 484 que debía.
        var parte = DeNuevo(r, 121m, new FacturaVigente(una, [r]), new FacturaVigente(otra, [r])).Valor;
        parte.Lineas.Select(l => (l.Cantidad, l.PrecioUnitario)).Should().Equal((1m, 25m), (1m, 75m));
        (parte.CodigoTipo, parte.VuelveARepercutirId, parte.CuotaIva, parte.EsDeImpago).Should().Be(("R3", r.Id, 21m, true));

        // El resto, después, y ya no queda nada.
        var resto = DeNuevo(r, null, new FacturaVigente(una, [r, parte]), new FacturaVigente(otra, [r, parte])).Valor;
        (resto.BaseImponible, resto.CuotaIva).Should().Be((300m, 63m));
        var hoy = new FacturaVigente(una, [r, parte, resto]);
        hoy.BaseRecuperada.Should().Be(0m);
        DeNuevo(r, null, hoy, new FacturaVigente(otra, [r, parte, resto])).Error.Codigo.Should().Be("impago.ya_repercutido");
        DeNuevo(parte, null, hoy).Error.Codigo.Should().Be("impago.no_recuperado");
    }

    [Fact]
    public void No_se_recupera_a_mano_desde_una_rectificativa_ni_se_corrige_una_de_impago()
    {
        var original = Original(0m, Linea(100m, 21m));
        var vigente = new FacturaVigente(original, []);
        Factura.EmitirPorDiferencias(Guid.NewGuid(), new NumeroFactura("R", 2025, 90), Octubre, Cliente, vigente.Diferencia(vigente.Lineas[0], 0m), [vigente],
            new DatosRectificacion(null, CausaRectificacion.Impago), Reloj).Error.Codigo.Should().Be("rectificativa.de_impago");
        var r = Recuperar(false, (vigente, 121m)).Valor;
        ReglasRectificacion.SePuedeCorregir(r)!.Codigo.Should().Be("rectificativa.de_impago");
        Recuperar(false).Error.Codigo.Should().Be("impago.sin_importe");
    }

    [Fact]
    public void Las_reclamaciones_lo_garantizado_y_la_comunicacion_a_hacienda_se_anotan_y_se_quitan()
    {
        var original = Original(0m, Linea(100m, 21m));
        original.AnotarReclamacion(Octubre, MedioReclamacion.Judicial, null, null, Reloj).EsCorrecto.Should().BeTrue();
        var burofax = original.AnotarReclamacion(new DateOnly(2025, 5, 2), MedioReclamacion.Fehaciente, " NB123 ", " ", Reloj).Valor;
        (burofax.Referencia, burofax.Notas).Should().Be(("NB123", null));
        original.Impago!.Reclamaciones.Select(r => r.Medio).Should().Equal(MedioReclamacion.Fehaciente, MedioReclamacion.Judicial);
        original.EstablecerGarantizado(50m).EsCorrecto.Should().BeTrue();
        original.QuitarReclamacion(burofax.Id).EsCorrecto.Should().BeTrue();
        (original.Impago!.Reclamaciones.Count, original.Impago.Garantizado).Should().Be((1, 50m));

        original.QuitarReclamacion(burofax.Id).Error.Tipo.Should().Be(TipoError.NoEncontrado);
        original.EstablecerGarantizado(121.01m).Error.Codigo.Should().Be("impago.garantizado");
        original.AnotarReclamacion(new DateOnly(2025, 1, 14), MedioReclamacion.Notarial, null, null, Reloj).Error.Codigo.Should().Be("impago.fecha_reclamacion");
        original.AnotarReclamacion(Reloj.Hoy.AddDays(1), MedioReclamacion.Notarial, null, null, Reloj).Error.Codigo.Should().Be("impago.fecha_reclamacion");
        original.AnotarReclamacion(Octubre, (MedioReclamacion)9, null, null, Reloj).Error.Codigo.Should().Be("impago.medio");
        original.AnotarComunicacion(Octubre, null, Reloj).Error.Codigo.Should().Be("impago.no_recuperado");

        var r = Recuperar(false, (new FacturaVigente(original, []), 121m)).Valor;
        r.AnotarComunicacion(Octubre.AddDays(-1), null, Reloj).Error.Codigo.Should().Be("impago.fecha_comunicacion");
        r.AnotarComunicacion(Octubre.AddDays(9), " 2025-RG-1 ", Reloj).EsCorrecto.Should().BeTrue();
        r.ComunicacionAeat.Should().Be(new ComunicacionAeat(Octubre.AddDays(9), "2025-RG-1"));
        r.AnotarComunicacion(null, null, Reloj).EsCorrecto.Should().BeTrue();
        r.ComunicacionAeat.Should().BeNull();
        r.AnotarReclamacion(Octubre, MedioReclamacion.Judicial, null, null, Reloj).Error.Codigo.Should().Be("impago.no_reclamable");
    }

    [Theory]
    [InlineData(21, 0)]        // Solo está el IVA recuperado: no ha pagado nada.
    [InlineData(71, 60.5)]     // Ha pagado 50 € de base: la mitad de la factura.
    [InlineData(121, 121)]
    public void Para_la_comision_al_cobrar_no_cuenta_el_iva_recuperado(decimal saldado, decimal vale) =>
        CalculoComisiones.CobradoConIva(saldado, 121m, 121m, 21m).Should().Be(vale);

    [Fact]
    public void Lo_que_ya_se_habia_cobrado_antes_de_recuperarlo_cuenta_entero()
    {
        // Pagó 60,50 € y se recuperaron 10,50 € de los otros 60,50.
        CalculoComisiones.CobradoConIva(71m, 121m, 60.5m, 10.5m).Should().Be(60.5m);
        CalculoComisiones.CobradoConIva(96m, 121m, 60.5m, 10.5m).Should().Be(90.75m);
        CalculoComisiones.CobradoConIva(121m, 121m, 60.5m, 10.5m).Should().Be(121m);
    }

    [Fact]
    public void El_efecto_en_las_ventas_no_las_cuenta_y_en_los_impuestos_si()
    {
        var resumen = new FacturaResumen(Guid.NewGuid(), "R-1", Octubre, Octubre, "Cliente SL", null, -100m, -21m, 0m, -121m, "Emitida", "Rectificativa", null) { CodigoTipo = "R3" };
        EfectoDeFacturas.DeVentas([resumen]).Should().BeEmpty();
        EfectoDeFacturas.Calcular([resumen]).Should().ContainSingle();
        (resumen with { CodigoTipo = "R1" }).EsDeImpago.Should().BeFalse();
    }
}
