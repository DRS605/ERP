using AlxorCore.Facturacion.Dominio;
using AlxorCore.Nucleo.Comun;
using AlxorCore.Nucleo.Tiempo;
using FluentAssertions;
using Xunit;

namespace AlxorCore.Facturacion.Tests;

public class FacturaRecurrenteTests
{
    private static readonly IReloj Reloj = new RelojFijo();
    private static readonly DateTimeOffset Ahora = Reloj.AhoraUtc;
    private static readonly Guid Empresa = Guid.NewGuid();
    private static readonly Guid ClienteId = Guid.NewGuid();
    private static readonly DateOnly Inicio = new(2026, 1, 1);
    private static readonly Autor Marta = new(Guid.NewGuid(), "Marta Ruiz");

    private static readonly DatosPeriodica Mantenimiento = new("Cuota mantenimiento", Periodicidad.Mensual, Inicio, [new LineaPlantilla("Mantenimiento web mensual", 1m, 90m, "IVA21", 21m)]);

    private static FacturaRecurrente Crear(DatosPeriodica? datos = null) => FacturaRecurrente.Crear(Empresa, ClienteId, datos ?? Mantenimiento, Marta, Reloj).Valor;

    private static string? Rechazo(DatosPeriodica datos) => FacturaRecurrente.Crear(Empresa, ClienteId, datos, Marta, Reloj) is { EsFallo: true } no ? no.Error.Codigo : null;

    private static DateOnly Dia(string iso) => DateOnly.Parse(iso, System.Globalization.CultureInfo.InvariantCulture);

    /// <summary>Emite la que toca ese día.</summary>
    private static IReadOnlyList<CuotaPeriodica> Emitir(FacturaRecurrente r, DateOnly hoy) => r.RegistrarEmision(r.LaQueToca(hoy)!, hoy, Guid.NewGuid(), $"FA2026/{r.FacturasGeneradas + 1:000000}", Marta, Ahora);

    // ------------------------------------------------------------------ Alta

    [Fact]
    public void Crear_valida_queda_activa_con_proxima_emision_y_evento()
    {
        var r = FacturaRecurrente.Crear(Empresa, ClienteId, Mantenimiento, Marta, Reloj);

        r.EsCorrecto.Should().BeTrue();
        r.Valor.Activa.Should().BeTrue();
        r.Valor.Estado.Should().Be(EstadoPeriodica.Activa);
        r.Valor.ProximaEmision.Should().Be(Inicio);
        r.Valor.FacturasGeneradas.Should().Be(0);
        r.Valor.EmpresaId.Should().Be(Empresa);
        r.Valor.EventosDominio.Should().ContainSingle(e => e is FacturaRecurrenteCreada);
        r.Valor.Sucesos.Should().ContainSingle(s => s.Tipo == TipoSucesoPeriodica.Creada && s.Quien == "Marta Ruiz");
    }

    [Fact]
    public void Crear_rechaza_lo_que_no_puede_ser()
    {
        var linea = Mantenimiento.Lineas[0];
        Rechazo(Mantenimiento with { Nombre = " " }).Should().Be("recurrente.sin_nombre");
        Rechazo(Mantenimiento with { Nombre = null }).Should().Be("recurrente.sin_nombre");
        Rechazo(Mantenimiento with { Nombre = new string('x', 201) }).Should().Be("recurrente.nombre_largo");
        Rechazo(Mantenimiento with { Lineas = [] }).Should().Be("recurrente.sin_lineas");
        Rechazo(Mantenimiento with { Periodicidad = (Periodicidad)99 }).Should().Be("recurrente.periodicidad");
        Rechazo(Mantenimiento with { DiaDelMes = 32 }).Should().Be("recurrente.dia_del_mes");
        Rechazo(Mantenimiento with { FechaFin = Inicio.AddDays(-1) }).Should().Be("recurrente.fecha_fin");
        Rechazo(Mantenimiento with { MaximoFacturas = 0 }).Should().Be("recurrente.maximo_facturas");
        Rechazo(Mantenimiento with { PorcentajeIrpf = 61m }).Should().Be("recurrente.irpf_invalido");
        Rechazo(Mantenimiento with { Revision = RevisionPrecios.Avisar }).Should().Be("recurrente.revision_fecha");
        Rechazo(Mantenimiento with { Revision = RevisionPrecios.Porcentaje, ProximaRevision = Inicio }).Should().Be("recurrente.revision_sin_porcentaje");
        Rechazo(Mantenimiento with { Revision = RevisionPrecios.Porcentaje, ProximaRevision = Inicio, RevisionPorcentaje = 101m }).Should().Be("recurrente.revision_porcentaje");
        Rechazo(Mantenimiento with { Lineas = [linea with { Descripcion = " " }] }).Should().Be("recurrente.linea_sin_descripcion");
        Rechazo(Mantenimiento with { Lineas = [linea with { Descripcion = new string('x', 301) }] }).Should().Be("recurrente.linea_larga");
        Rechazo(Mantenimiento with { Lineas = [linea with { Cantidad = 0m }] }).Should().Be("recurrente.linea_cantidad");
        Rechazo(Mantenimiento with { Lineas = [linea with { PrecioUnitario = -1m }] }).Should().Be("recurrente.linea_precio");
        Rechazo(Mantenimiento with { Lineas = [linea with { PorcentajeDescuento = 101m }] }).Should().Be("recurrente.linea_descuento");
        Rechazo(Mantenimiento).Should().BeNull();
    }

    [Fact]
    public void Las_marcas_que_no_se_podrian_poner_se_rechazan()
    {
        var linea = Mantenimiento.Lineas[0];
        string? Con(string texto, PeriodoFacturado periodo = PeriodoFacturado.Ninguno, int? cuantas = null) =>
            Rechazo(Mantenimiento with { Lineas = [linea with { Descripcion = texto }], Periodo = periodo, MaximoFacturas = cuantas });

        Con("Cuota de {mess}").Should().Be("recurrente.marca_desconocida");
        Con("Cuota de {periodo}").Should().Be("recurrente.marca_sin_periodo");
        Con("Cuota {n} de {total}").Should().Be("recurrente.marca_sin_total");
        Con("Cuota de {periodo}", PeriodoFacturado.Corriente).Should().BeNull();
        Con("Cuota {n} de {total}", cuantas: 12).Should().BeNull();
        Con("Cuota de {Mes} de {AÑO}").Should().BeNull();
        Rechazo(Mantenimiento with { Cabecera = new CabeceraPeriodica { Observaciones = "Del {desde} al {hasta}" } }).Should().Be("recurrente.marca_sin_periodo");
        Rechazo(Mantenimiento with { Cabecera = new CabeceraPeriodica { Referencia = "Contrato {x}" } }).Should().Be("recurrente.marca_desconocida");
    }

    // ------------------------------------------------------------------ Calendario

    [Theory]
    [InlineData(Periodicidad.Semanal, "2026-01-08")]
    [InlineData(Periodicidad.Mensual, "2026-02-01")]
    [InlineData(Periodicidad.Bimestral, "2026-03-01")]
    [InlineData(Periodicidad.Trimestral, "2026-04-01")]
    [InlineData(Periodicidad.Cuatrimestral, "2026-05-01")]
    [InlineData(Periodicidad.Semestral, "2026-07-01")]
    [InlineData(Periodicidad.Anual, "2027-01-01")]
    public void RegistrarEmision_avanza_la_proxima_fecha_segun_la_periodicidad(Periodicidad periodicidad, string esperada)
    {
        var r = Crear(Mantenimiento with { Periodicidad = periodicidad });

        Emitir(r, Inicio).Should().BeEmpty();

        r.ProximaEmision.Should().Be(Dia(esperada));
        (r.FacturasGeneradas, r.UltimaCuota, r.UltimaEmision, r.Activa).Should().Be((1, 1, Inicio, true));
    }

    [Fact]
    public void La_de_fin_de_mes_sigue_siendo_la_de_fin_de_mes_despues_de_febrero()
    {
        var r = Crear(Mantenimiento with { ProximaEmision = new DateOnly(2026, 1, 31) });

        r.Siguientes(5).Select(c => c.Fecha).Should().Equal(Dia("2026-01-31"), Dia("2026-02-28"), Dia("2026-03-31"), Dia("2026-04-30"), Dia("2026-05-31"));
        r.DiaDelMes.Should().Be(31);

        // También si se cambia algo cuando toca la de febrero, sin tocar la fecha.
        Emitir(r, Dia("2026-01-31"));
        r.Actualizar(Mantenimiento with { ProximaEmision = r.ProximaEmision, Nombre = "Otra" }, Marta, Ahora).EsCorrecto.Should().BeTrue();
        r.Siguientes(2).Select(c => c.Fecha).Should().Equal(Dia("2026-02-28"), Dia("2026-03-31"));
    }

    [Theory]
    [InlineData(PeriodoFacturado.Corriente, "2026-01-01", "2026-01-31")]
    [InlineData(PeriodoFacturado.Anterior, "2025-12-01", "2025-12-31")]
    [InlineData(PeriodoFacturado.DesdeLaFecha, "2026-01-15", "2026-02-14")]
    [InlineData(PeriodoFacturado.HastaLaFecha, "2025-12-15", "2026-01-14")]
    public void Cada_factura_dice_su_periodo(PeriodoFacturado periodo, string desde, string hasta)
    {
        var cuota = Crear(Mantenimiento with { ProximaEmision = new DateOnly(2026, 1, 15), Periodo = periodo }).Siguientes(1)[0];

        (cuota.Desde, cuota.Hasta).Should().Be((Dia(desde), Dia(hasta)));
    }

    [Fact]
    public void El_periodo_vencido_que_toca_su_ultimo_dia_es_ese_y_no_el_de_antes()
    {
        Periodicidad.Mensual.PeriodoDe(PeriodoFacturado.Anterior, Dia("2026-01-31")).Should().Be(new Periodo(Dia("2026-01-01"), Dia("2026-01-31")));
        Periodicidad.Trimestral.PeriodoDe(PeriodoFacturado.Anterior, Dia("2026-04-01")).Should().Be(new Periodo(Dia("2026-01-01"), Dia("2026-03-31")));
        Periodicidad.Trimestral.PeriodoDe(PeriodoFacturado.Corriente, Dia("2026-05-20")).Should().Be(new Periodo(Dia("2026-04-01"), Dia("2026-06-30")));
        Periodicidad.Semanal.PeriodoDe(PeriodoFacturado.Corriente, Dia("2026-01-01")).Should().Be(new Periodo(Dia("2025-12-29"), Dia("2026-01-04")));
        Periodicidad.Mensual.PeriodoDe(PeriodoFacturado.Ninguno, Inicio).Should().BeNull();
    }

    [Theory]
    [InlineData("2026-01-01", "2026-01-31", null, "enero de 2026")]
    [InlineData("2026-01-01", "2026-03-31", null, "enero-marzo de 2026")]
    [InlineData("2026-01-01", "2026-12-31", null, "2026")]
    [InlineData("2025-12-01", "2026-01-31", null, "diciembre de 2025 – enero de 2026")]
    [InlineData("2026-01-15", "2026-02-14", null, "15/01/2026 – 14/02/2026")]
    [InlineData("2026-02-01", "2026-02-28", "en", "February 2026")]
    [InlineData("2026-03-01", "2026-03-31", "pt", "março de 2026")]
    [InlineData("2026-08-01", "2026-08-31", "fr", "août 2026")]
    public void El_periodo_se_escribe_en_el_idioma_de_la_factura(string desde, string hasta, string? idioma, string esperado) =>
        TextoPeriodico.EnPalabras(new Periodo(Dia(desde), Dia(hasta)), idioma).Should().Be(esperado);

    [Fact]
    public void Las_marcas_se_cambian_por_lo_que_toca_en_cada_factura()
    {
        var r = Crear(Mantenimiento with
        {
            Periodo = PeriodoFacturado.Corriente,
            MaximoFacturas = 12,
            Lineas = [new LineaPlantilla("Alquiler de {periodo} (del {desde} al {hasta}), cuota {n} de {total}", 1m, 500m, "IVA21", 21m)],
            Cabecera = new CabeceraPeriodica { Referencia = "Contrato 7 · {mes}", Observaciones = "Corresponde a {año}" },
        });
        var segunda = r.Siguientes(2)[1];

        r.LineasPara(segunda, null)[0].Descripcion.Should().Be("Alquiler de febrero de 2026 (del 01/02/2026 al 28/02/2026), cuota 2 de 12");
        r.LineasPara(segunda, "en")[0].Descripcion.Should().StartWith("Alquiler de February 2026");
        r.ReferenciaPara(segunda, null).Should().Be("Contrato 7 · febrero");
        r.ObservacionesPara(segunda, null).Should().Be("Corresponde a 2026");
        r.Lineas[0].Descripcion.Should().Contain("{periodo}", "la plantilla no cambia");
    }

    // ------------------------------------------------------------------ Las que tocan

    [Fact]
    public void EstaVencida_es_true_solo_si_activa_y_con_fecha_vencida()
    {
        var r = Crear();

        r.EstaVencida(Inicio).Should().BeTrue();
        r.EstaVencida(Inicio.AddDays(-1)).Should().BeFalse();

        r.Pausar(Marta, Ahora);
        r.EstaVencida(Inicio).Should().BeFalse();
    }

    [Fact]
    public void Se_termina_al_llegar_a_su_ultima_fecha_o_a_su_ultima_factura()
    {
        var porFecha = Crear(Mantenimiento with { FechaFin = new DateOnly(2026, 1, 20) });
        Emitir(porFecha, Inicio);
        (porFecha.Activa, porFecha.Estado).Should().Be((false, EstadoPeriodica.Terminada));

        var porCuantas = Crear(Mantenimiento with { MaximoFacturas = 2 });
        Emitir(porCuantas, Inicio);
        porCuantas.Estado.Should().Be(EstadoPeriodica.Activa);
        porCuantas.Siguientes(10).Should().ContainSingle();
        Emitir(porCuantas, Dia("2026-02-01"));
        porCuantas.Estado.Should().Be(EstadoPeriodica.Terminada);
        porCuantas.LaQueToca(Dia("2027-01-01")).Should().BeNull();
        porCuantas.Sucesos[0].Tipo.Should().Be(TipoSucesoPeriodica.Terminada);
        porCuantas.Reanudar(Dia("2026-03-01"), Marta, Ahora).Error.Codigo.Should().Be("recurrente.terminada");

        // Alargarla la pone otra vez en marcha.
        porCuantas.Actualizar(Mantenimiento with { ProximaEmision = porCuantas.ProximaEmision, MaximoFacturas = 3 }, Marta, Ahora).EsCorrecto.Should().BeTrue();
        porCuantas.Estado.Should().Be(EstadoPeriodica.Activa);
    }

    [Fact]
    public void Si_se_juntan_varias_sale_la_ultima_y_las_demas_quedan_sin_facturar()
    {
        var r = Crear(Mantenimiento with { Periodo = PeriodoFacturado.Corriente });

        var quedan = Emitir(r, Dia("2026-04-10"));

        quedan.Select(q => (q.Numero, q.Fecha)).Should().Equal((1, Inicio), (2, Dia("2026-02-01")), (3, Dia("2026-03-01")));
        r.SinFacturar.Should().Equal(quedan);
        (r.ProximaEmision, r.UltimaCuota, r.FechaUltimaCuota).Should().Be((Dia("2026-05-01"), 4, Dia("2026-04-01")));
        r.LaQueToca(Dia("2026-04-10")).Should().BeNull("ya está al día");

        // Una de ellas se factura después: ni cambia la próxima ni vuelve a quedar nada atrás.
        r.RegistrarEmision(quedan[1], Dia("2026-04-10"), Guid.NewGuid(), "FA2026/000002", Marta, Ahora).Should().BeEmpty();
        r.SinFacturar.Select(q => q.Numero).Should().Equal(1, 3);
        (r.FacturasGeneradas, r.UltimaCuota, r.ProximaEmision).Should().Be((2, 4, Dia("2026-05-01")));

        // Y las otras se dejan.
        r.Descartar([1], Marta, Ahora).EsCorrecto.Should().BeTrue();
        r.Descartar([1], Marta, Ahora).Error.Codigo.Should().Be("recurrente.sin_pendientes");
        r.Descartar(null, Marta, Ahora).EsCorrecto.Should().BeTrue();
        r.SinFacturar.Should().BeEmpty();
    }

    [Fact]
    public void Saltar_pasa_a_la_siguiente_sin_gastar_su_numero()
    {
        var r = Crear(Mantenimiento with { MaximoFacturas = 3 });

        var saltada = r.Saltar(Marta, Ahora);

        saltada.Valor.Fecha.Should().Be(Inicio);
        r.Siguientes(10).Select(c => (c.Numero, c.Fecha)).Should().Equal((1, Dia("2026-02-01")), (2, Dia("2026-03-01")), (3, Dia("2026-04-01")));
        r.SinFacturar.Should().BeEmpty();
    }

    [Fact]
    public void Pausada_no_acumula_nada_y_al_reanudar_sigue_desde_la_proxima_fecha()
    {
        var r = Crear();
        r.Pausar(Marta, Ahora);
        r.Estado.Should().Be(EstadoPeriodica.Pausada);

        r.Reanudar(Dia("2026-03-15"), Marta, Ahora).EsCorrecto.Should().BeTrue();

        (r.Estado, r.ProximaEmision).Should().Be((EstadoPeriodica.Activa, Dia("2026-04-01")));
        r.SinFacturar.Should().BeEmpty();
        r.Sucesos[0].Texto.Should().Be("Se reanuda: la próxima, el 01/04/2026. 3 periodos de la pausa quedan sin facturar.");

        // La que toca el mismo día en que se reanuda sí se factura.
        r.Pausar(Marta, Ahora);
        r.Reanudar(Dia("2026-04-01"), Marta, Ahora);
        r.LaQueToca(Dia("2026-04-01"))!.Fecha.Should().Be(Dia("2026-04-01"));
    }

    // ------------------------------------------------------------------ Precios

    [Fact]
    public void Los_precios_suben_solos_desde_su_fecha()
    {
        var r = Crear(Mantenimiento with { Revision = RevisionPrecios.Porcentaje, RevisionPorcentaje = 3.5m, ProximaRevision = Dia("2026-02-01") });

        r.LineasPara(r.Siguientes(1)[0], null)[0].PrecioUnitario.Should().Be(90m);
        r.LineasPara(r.Siguientes(2)[1], null)[0].PrecioUnitario.Should().Be(93.15m);
        r.LineasPara(r.Siguientes(14)[13], null)[0].PrecioUnitario.Should().Be(96.41m, "dentro de un año sube otra vez sobre lo ya subido");

        Emitir(r, Inicio);
        (r.Lineas[0].PrecioUnitario, r.ProximaRevision).Should().Be((90m, Dia("2026-02-01")));
        Emitir(r, Dia("2026-02-01"));
        (r.Lineas[0].PrecioUnitario, r.ProximaRevision).Should().Be((93.15m, Dia("2027-02-01")));
        r.Sucesos[0].Texto.Should().Be("Desde esa factura los precios cambian un 3,5 %.");
        r.LineasPara(r.Siguientes(1)[0], null)[0].PrecioUnitario.Should().Be(93.15m, "no sube dos veces");
    }

    [Fact]
    public void La_que_quedo_sin_facturar_no_mueve_los_precios()
    {
        var r = Crear(Mantenimiento with { Revision = RevisionPrecios.Porcentaje, RevisionPorcentaje = 10m, ProximaRevision = Dia("2026-02-01") });

        var quedan = Emitir(r, Dia("2026-03-01"));

        r.Lineas[0].PrecioUnitario.Should().Be(99m);
        r.RegistrarEmision(quedan[0], Dia("2026-03-01"), Guid.NewGuid(), "FA2026/000002", Marta, Ahora);
        (r.Lineas[0].PrecioUnitario, r.ProximaRevision).Should().Be((99m, Dia("2027-02-01")));
    }

    [Fact]
    public void Revisar_a_mano_cambia_los_precios_fijos_y_pasa_la_revision_al_ano_siguiente()
    {
        var r = Crear(Mantenimiento with
        {
            Lineas = [new LineaPlantilla("Fijo", 1m, 45m, "IVA21", 21m), new LineaPlantilla("Con decimales", 1000m, 0.0325m, "IVA21", 21m), new LineaPlantilla("Tarifa", 1m, 10m, "IVA21", 21m, 0m, Guid.NewGuid(), true)],
            Revision = RevisionPrecios.Avisar,
            ProximaRevision = Dia("2026-01-10"),
        });
        (r.TocaRevisar(Inicio), r.RevisionPorAvisar(Inicio), r.TocaRevisar(Dia("2025-12-01"))).Should().Be((true, true, false));
        r.AvisadaLaRevision();
        (r.TocaRevisar(Inicio), r.RevisionPorAvisar(Inicio)).Should().Be((true, false));

        r.Revisar(3m, null, Inicio, Marta, Ahora).EsCorrecto.Should().BeTrue();

        r.Lineas.Select(l => l.PrecioUnitario).Should().Equal(46.35m, 0.0335m, 10m);
        r.ProximaRevision.Should().Be(Dia("2027-01-10"));
        r.TocaRevisar(Inicio).Should().BeFalse();
        r.Revisar(-150m, null, Inicio, Marta, Ahora).Error.Codigo.Should().Be("recurrente.revision_porcentaje");
    }

    [Fact]
    public void Revisar_y_dejarlos_como_estan_tambien_vale_y_si_todo_va_segun_tarifa_se_dice()
    {
        var r = Crear(Mantenimiento with { Revision = RevisionPrecios.Avisar, ProximaRevision = Inicio });
        r.Revisar(0m, Dia("2026-07-01"), Inicio, Marta, Ahora).EsCorrecto.Should().BeTrue();
        (r.Lineas[0].PrecioUnitario, r.ProximaRevision).Should().Be((90m, Dia("2026-07-01")));

        var segunTarifa = Crear(Mantenimiento with { Lineas = [new LineaPlantilla("Tarifa", 1m, 10m, "IVA21", 21m, 0m, Guid.NewGuid(), true)] });
        segunTarifa.Revisar(3m, null, Inicio, Marta, Ahora).Error.Codigo.Should().Be("recurrente.sin_precios_fijos");
    }

    [Fact]
    public void Las_lineas_segun_tarifa_se_quedan_con_el_precio_que_han_llevado()
    {
        var r = Crear(Mantenimiento with { Lineas = [new LineaPlantilla("Fijo", 1m, 12m, "IVA21", 21m), new LineaPlantilla("Tarifa", 2m, 10m, "IVA21", 21m, 0m, Guid.NewGuid(), true)] });

        r.PonerPrecios([(99m, 5m), (15m, 5m)]);

        r.Lineas.Select(l => (l.PrecioUnitario, l.PorcentajeDescuento, l.Base)).Should().Equal((12m, 0m, 12m), (15m, 5m, 28.5m));
    }

    // ------------------------------------------------------------------ Avisos y cambios

    [Fact]
    public void De_un_fallo_se_avisa_una_vez()
    {
        var r = Crear();

        r.AnotarFallo("El cliente está bloqueado.", Ahora).Should().BeTrue();
        r.AnotarFallo("El cliente está bloqueado.", Ahora).Should().BeFalse();
        r.AnotarFallo("Falta el NIF.", Ahora).Should().BeTrue("es otra cosa");
        (r.UltimoFallo, r.Sucesos.Count(s => s.Tipo == TipoSucesoPeriodica.NoEmitida)).Should().Be(("Falta el NIF.", 2));

        Emitir(r, Inicio);
        r.UltimoFallo.Should().BeNull();
        r.AnotarFallo("Falta el NIF.", Ahora).Should().BeTrue("es de otra factura");
    }

    [Fact]
    public void De_la_que_se_emite_a_mano_se_avisa_una_vez_por_factura()
    {
        var r = Crear(Mantenimiento with { EmisionAutomatica = false });

        r.PorAvisar(Inicio)!.Numero.Should().Be(1);
        r.AvisadaLaEmision(Inicio);
        r.PorAvisar(Inicio).Should().BeNull();
        r.PorAvisar(Dia("2026-02-01"))!.Numero.Should().Be(2);
        Crear().PorAvisar(Inicio).Should().BeNull("sale sola");
    }

    [Fact]
    public void Actualizar_cambia_datos_y_lineas_y_lo_cuenta()
    {
        var r = Crear();

        var res = r.Actualizar(new DatosPeriodica("Nueva cuota", Periodicidad.Trimestral, new DateOnly(2026, 3, 1), [new LineaPlantilla("Consultoría", 2m, 200m, "IVA21", 21m)]) { PorcentajeIrpf = 15m }, Marta, Ahora);

        res.EsCorrecto.Should().BeTrue();
        (r.Nombre, r.Periodicidad, r.PorcentajeIrpf).Should().Be(("Nueva cuota", Periodicidad.Trimestral, 15m));
        r.Lineas.Should().ContainSingle(l => l.Descripcion == "Consultoría");
        r.Sucesos[0].Texto.Should().Contain("Próxima: 01/01/2026 → 01/03/2026").And.Contain("90,00 € → 400,00 €");
    }

    [Fact]
    public void No_se_vuelve_a_una_fecha_que_ya_se_ha_facturado_ni_se_cambia_de_cliente()
    {
        var r = Crear();
        r.CambiarCliente(Guid.NewGuid()).EsCorrecto.Should().BeTrue();
        Emitir(r, Inicio);

        r.Actualizar(Mantenimiento, Marta, Ahora).Error.Codigo.Should().Be("recurrente.fecha_pasada");
        r.Actualizar(Mantenimiento with { ProximaEmision = Inicio.AddDays(1), MaximoFacturas = 1 }, Marta, Ahora).EsCorrecto.Should().BeTrue("la última ya ha salido");
        r.Estado.Should().Be(EstadoPeriodica.Terminada);
        r.CambiarCliente(Guid.NewGuid()).Error.Codigo.Should().Be("recurrente.otro_cliente");
    }

    [Theory]
    [InlineData(Periodicidad.Semanal, 520)]
    [InlineData(Periodicidad.Mensual, 120)]
    [InlineData(Periodicidad.Trimestral, 40)]
    [InlineData(Periodicidad.Anual, 10)]
    public void Se_sabe_lo_que_supone_al_mes(Periodicidad periodicidad, decimal esperado) => periodicidad.AlMes(120m).Should().Be(esperado);
}
