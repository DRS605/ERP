using AlxorCore.Contabilidad.Aplicacion.Plastico;
using AlxorCore.Contabilidad.Dominio.Plastico;
using AlxorCore.Nucleo.Aplicacion;
using AlxorCore.Nucleo.Comun;
using AlxorCore.Nucleo.Tiempo;
using FluentAssertions;
using Xunit;

namespace AlxorCore.Contabilidad.Tests;

public sealed class PeriodoPlasticoTests
{
    [Theory]
    [InlineData("1T", "2026-01-01", "2026-03-31", "2026-04-20", "2026-04-15", "2026-04-30")]
    [InlineData("2T", "2026-04-01", "2026-06-30", "2026-07-20", "2026-07-15", "2026-07-31")]
    [InlineData("4T", "2026-10-01", "2026-12-31", "2027-01-20", "2027-01-15", "2027-02-01")]
    [InlineData("7", "2026-07-01", "2026-07-31", "2026-08-20", "2026-08-17", "2026-09-30")] // El 15 es sábado, y agosto no cuenta para el libro.
    [InlineData("8", "2026-08-01", "2026-08-31", "2026-09-21", "2026-09-15", "2026-09-30")] // El 20 es domingo.
    public void Cada_periodo_tiene_sus_plazos(string codigo, string desde, string hasta, string plazo, string domiciliacion, string libro)
    {
        var periodo = PeriodoPlastico.Leer(2026, codigo)!;

        (periodo.Desde, periodo.Hasta).Should().Be((DateOnly.Parse(desde), DateOnly.Parse(hasta)));
        (periodo.FinPlazo, periodo.FinDomiciliacion, periodo.FinPlazoLibro).Should().Be((DateOnly.Parse(plazo), DateOnly.Parse(domiciliacion), DateOnly.Parse(libro)));
        periodo.Codigo.Should().Be(codigo);
    }

    [Theory]
    [InlineData(2026, "5T")]
    [InlineData(2026, "0")]
    [InlineData(2026, "13")]
    [InlineData(2026, "")]
    [InlineData(2026, "T")]
    [InlineData(2022, "4T")]
    public void Un_periodo_que_no_existe_no_se_lee(int ejercicio, string codigo) => PeriodoPlastico.Leer(ejercicio, codigo).Should().BeNull();

    [Fact]
    public void El_periodo_de_un_dia_depende_de_cada_cuanto_se_declara()
    {
        PeriodoPlastico.De(new DateOnly(2026, 8, 9), mensual: false).ToString().Should().Be("3T de 2026");
        PeriodoPlastico.De(new DateOnly(2026, 8, 9), mensual: true).ToString().Should().Be("8 de 2026");
    }
}

public sealed class CalculoPlasticoTests
{
    private static readonly Guid Film = Guid.NewGuid();
    private static readonly Guid Tarrina = Guid.NewGuid();
    private static readonly PeriodoPlastico Primero = PeriodoPlastico.Leer(2026, "1T")!;
    private static readonly PeriodoPlastico Segundo = PeriodoPlastico.Leer(2026, "2T")!;

    private static DateOnly Dia(int mes, int dia) => new(2026, mes, dia);

    private static OperacionPlastico Compra(DateOnly salida, decimal kg, DateOnly? factura = null, ClavePlastico clave = ClavePlastico.Envase, RegimenPlastico regimen = RegimenPlastico.Sujeto) =>
        new(DocumentoPlastico.AlbaranCompra, Guid.NewGuid(), $"Albarán {salida:ddMM}", salida, Film, "Film", clave, kg, kg, regimen, "Plastiques SARL", "FR12345678901", FechaFactura: factura);

    private static OperacionPlastico Exportacion(DateOnly fecha, decimal kg, Guid? producto = null) =>
        new(DocumentoPlastico.Factura, Guid.NewGuid(), $"F-{fecha:ddMM}", fecha, producto ?? Film, "Film", ClavePlastico.Envase, kg, kg, RegimenPlastico.Sujeto, "Cliente", "PT123456789", FueraDeEspana: true);

    private static ApuntePlastico Apunte(ConceptoPlastico concepto, DateOnly fecha, decimal kg, ActividadPlastico actividad = ActividadPlastico.Adquirente,
        RegimenPlastico regimen = RegimenPlastico.Sujeto, Guid? producto = null, Guid? documento = null, string? motivo = null) =>
        ApuntePlastico.Crear(Guid.NewGuid(), new DatosApuntePlastico(actividad, concepto, fecha, ClavePlastico.Envase, producto ?? Film, "Film", kg, kg, regimen, "ACTA-1", DocumentoId: documento, Motivo: motivo),
            new RelojFijo(new DateOnly(2027, 12, 31))).Valor;

    // ---------------------------------------------------------------- Adquirente

    [Fact]
    public void Lo_comprado_en_la_UE_tributa_el_15_del_mes_siguiente_o_antes_si_llega_la_factura()
    {
        CalculoPlastico.Devengo(Dia(1, 31), null).Should().Be(Dia(2, 15));
        CalculoPlastico.Devengo(Dia(3, 2), Dia(3, 10)).Should().Be(Dia(3, 10));
        CalculoPlastico.Devengo(Dia(3, 2), Dia(5, 10)).Should().Be(Dia(4, 15));

        // Salió en marzo y se factura en mayo: es del segundo trimestre.
        var compras = new[] { Compra(Dia(3, 2), 100m, Dia(5, 10)) };
        CalculoPlastico.DeAdquirente(Primero, compras, [], [], []).Libro.Should().BeEmpty();
        var libro = CalculoPlastico.DeAdquirente(Segundo, compras, [], [], []).Libro;
        libro.Should().ContainSingle().Which.Fecha.Should().Be(Dia(4, 15));
        CasillasPlastico.De(libro).Should().Be(new CasillasPlastico(100m, 100m, 0.45m, 45m, 0m, 0m));
    }

    [Fact]
    public void Hasta_5_kg_de_envases_en_un_mes_no_tributan_y_con_mas_tributa_todo()
    {
        // En febrero llegan 5 kg justos de envases y 3 de cierres, que no cuentan para el límite y sí tributan. En marzo, 5,001 kg.
        var libro = CalculoPlastico.DeAdquirente(Primero,
            [Compra(Dia(2, 1), 2m, Dia(2, 3)), Compra(Dia(2, 5), 3m, Dia(2, 6)), Compra(Dia(2, 7), 3m, Dia(2, 8), ClavePlastico.Cierre), Compra(Dia(3, 1), 5.001m, Dia(3, 3))], [], [], []).Libro;

        libro.Select(a => a.Regimen).Should().Equal(RegimenPlastico.HastaCincoKilos, RegimenPlastico.HastaCincoKilos, RegimenPlastico.Sujeto, RegimenPlastico.Sujeto);
        CasillasPlastico.De(libro).KgNoReciclado.Should().Be(8.001m);
    }

    [Fact]
    public void Lo_que_sale_de_Espana_en_plazo_esta_exento_y_lo_que_sale_despues_deduce()
    {
        var compras = new[] { Compra(Dia(1, 10), 100m, Dia(1, 12)) };
        var ventas = new[] { Exportacion(Dia(4, 20), 30m), Exportacion(Dia(4, 21), 20m) };
        var presentadas = new[] { new PresentacionPlastico(Dia(1, 1), Dia(3, 31), Dia(4, 20)) };

        var primero = CalculoPlastico.DeAdquirente(Primero, compras, ventas, [], presentadas).Libro;
        primero.Select(a => (a.Regimen, a.Kg)).Should().BeEquivalentTo([(RegimenPlastico.Sujeto, 70m), (RegimenPlastico.ReenviadoFuera, 30m)]);
        CasillasPlastico.De(primero).Cuota.Should().Be(31.5m);

        var segundo = CalculoPlastico.DeAdquirente(Segundo, compras, ventas, [], presentadas);
        segundo.Libro.Should().ContainSingle().Which.Should().BeEquivalentTo(new { Concepto = ConceptoPlastico.EnvioFuera, Kg = 20m, Deduce = true, Justificante = "F-2104", Numero = 1 });
        CasillasPlastico.De(segundo.Libro).Resultado.Should().Be(-9m);
        segundo.Avisos.Should().BeEmpty();
    }

    [Fact]
    public void Si_se_presento_antes_de_acabar_el_plazo_cuenta_ese_dia()
    {
        var compras = new[] { Compra(Dia(1, 10), 100m, Dia(1, 12)) };
        var ventas = new[] { Exportacion(Dia(4, 15), 30m) };

        CalculoPlastico.DeAdquirente(Primero, compras, ventas, [], [new(Dia(1, 1), Dia(3, 31), Dia(4, 10))]).Libro.Should().ContainSingle().Which.Kg.Should().Be(100m);
        CasillasPlastico.De(CalculoPlastico.DeAdquirente(Segundo, compras, ventas, [], [new(Dia(1, 1), Dia(3, 31), Dia(4, 10))]).Libro).Deduccion.Should().Be(13.5m);

        // Sin presentar el primero, la deducción avisa de que hay que haberlo pagado.
        CalculoPlastico.DeAdquirente(Segundo, compras, [Exportacion(Dia(5, 2), 30m)], [], []).Avisos.Should().ContainSingle().Which.Should().Contain("1T de 2026").And.Contain("no consta presentada");
    }

    [Fact]
    public void Lo_que_sale_se_reparte_entre_las_compras_empezando_por_la_mas_antigua()
    {
        // 60 de enero y 100 de marzo. Se destruyen 80 en mayo: 60 de la primera y 20 de la segunda.
        var compras = new[] { Compra(Dia(3, 1), 100m, Dia(3, 3)), Compra(Dia(1, 10), 60m, Dia(1, 12), regimen: RegimenPlastico.Sanitario) };
        var libro = CalculoPlastico.DeAdquirente(Segundo, compras, [], [Apunte(ConceptoPlastico.Destruccion, Dia(5, 4), 80m)], []).Libro;

        // La primera no tributó, así que de ella no hay nada que deducir.
        libro.Should().ContainSingle().Which.Kg.Should().Be(20m);
    }

    [Fact]
    public void Lo_que_no_consta_comprado_en_la_UE_no_deduce()
    {
        var resultado = CalculoPlastico.DeAdquirente(Segundo, [Compra(Dia(1, 10), 10m, Dia(1, 12))], [], [Apunte(ConceptoPlastico.Destruccion, Dia(5, 4), 12.5m)], []);

        resultado.Libro.Should().ContainSingle().Which.Kg.Should().Be(10m);
        resultado.Avisos.Should().Contain(a => a.Contains("2,5 kg") && a.Contains("no deducen"));
    }

    [Fact]
    public void Lo_devuelto_en_el_mismo_periodo_se_deduce_en_el_siguiente()
    {
        var compras = new[] { Compra(Dia(1, 10), 100m, Dia(1, 12)) };
        var apuntes = new[] { Apunte(ConceptoPlastico.Devolucion, Dia(2, 20), 40m) };

        CasillasPlastico.De(CalculoPlastico.DeAdquirente(Primero, compras, [], apuntes, []).Libro).Should().Match<CasillasPlastico>(c => c.Cuota == 45m && c.Deduccion == 0m);
        CasillasPlastico.De(CalculoPlastico.DeAdquirente(Segundo, compras, [], apuntes, []).Libro).Deduccion.Should().Be(18m);
    }

    // ---------------------------------------------------------------- Devolución (A22)

    [Fact]
    public void Lo_enviado_fuera_que_se_compro_en_Espana_se_propone_para_pedir_la_devolucion()
    {
        var suelta = Exportacion(Dia(5, 5), 15m);
        var ventas = new[] { suelta, Exportacion(Dia(5, 6), 8m, Tarrina) };
        var resultado = CalculoPlastico.DeDevolucion(Segundo, false, [Compra(Dia(1, 10), 10m, Dia(1, 12))], ventas, [], [], []);

        resultado.Propuestas.Select(p => (p.ProductoId, p.Kg)).Should().BeEquivalentTo([(Film, 5m), (Tarrina, 8m)]);
        resultado.Libro.Should().BeEmpty();

        var pedida = Apunte(ConceptoPlastico.Solicitud, Dia(5, 5), 5m, ActividadPlastico.Devolucion, documento: suelta.DocumentoId, motivo: "D");
        var pedido = CalculoPlastico.DeDevolucion(Segundo, false, [Compra(Dia(1, 10), 10m, Dia(1, 12))], ventas, [], [], [pedida]);
        pedido.Propuestas.Should().ContainSingle().Which.ProductoId.Should().Be(Tarrina);
        pedido.Libro.Should().ContainSingle().Which.Motivo.Should().Be("d");
        CasillasPlastico.De(pedido.Libro).Resultado.Should().Be(-2.25m);
    }

    // ---------------------------------------------------------------- Fabricante

    [Fact]
    public void El_libro_del_fabricante_empieza_por_las_existencias_y_cuadra_con_el_almacen()
    {
        var almacen = new FabricacionPlastico(
            [new ExistenciaPlastico(Tarrina, "Tarrina", ClavePlastico.Envase, 10m, 7m, RegimenPlastico.Sujeto)],
            [Fabricado(DocumentoPlastico.Almacen, Dia(1, 5), 100m, 70m)],
            [new ExistenciaPlastico(Tarrina, "Tarrina", ClavePlastico.Envase, 28m, 19.6m, RegimenPlastico.Sujeto)], ["Bolsa"]);
        var ventas = new[]
        {
            Fabricado(DocumentoPlastico.AlbaranVenta, Dia(1, 7), 50m, 35m),
            Fabricado(DocumentoPlastico.Factura, Dia(1, 7), 20m, 14m) with { Regimen = RegimenPlastico.EnviadoFuera, FueraDeEspana = true },
            Fabricado(DocumentoPlastico.Factura, Dia(1, 8), 9m, 9m) with { Fabricado = false },
        };

        var resultado = CalculoPlastico.DeFabricante(Primero, almacen, ventas, [], [Apunte(ConceptoPlastico.Baja, Dia(2, 1), 10m, ActividadPlastico.Fabricante, RegimenPlastico.PerdidoAntesDeEntregar, Tarrina)]);

        resultado.Libro.Select(a => (a.Numero, a.Concepto)).Should().Equal((1, ConceptoPlastico.ExistenciaInicial), (2, ConceptoPlastico.Fabricacion), (3, ConceptoPlastico.Entrega),
            (4, ConceptoPlastico.Entrega), (5, ConceptoPlastico.Baja));
        CasillasPlastico.De(resultado.Libro).Should().Be(new CasillasPlastico(50m, 35m, 0.45m, 15.75m, 0m, 0m));
        resultado.Cuadre.Should().ContainSingle().Which.Should().Match<CuadrePlastico>(c => c.Queda == 30m && c.Almacen == 28m && c.Diferencia == -2m);
        resultado.Avisos.Should().ContainSingle().Which.Should().StartWith("Bolsa: sin control de stock");
    }

    [Fact]
    public void Una_rectificativa_se_revisa_y_segun_lo_que_paso_resta_deduce_o_no_cambia_nada()
    {
        var almacen = new FabricacionPlastico([], [], [], []);
        var rectificativa = new RectificacionPlastico(Guid.NewGuid(), "R-1", Dia(2, 3), "F-1", Tarrina, "Tarrina", ClavePlastico.Envase, 10m, 10m, "Bar", "B12345674");
        var ventas = new[] { Fabricado(DocumentoPlastico.Factura, Dia(1, 7), 50m, 50m) };
        CalculoPlastico.DeFabricante(Primero, almacen, ventas, [rectificativa], []).PorRevisar.Should().ContainSingle();

        CasillasPlastico Con(ConceptoPlastico concepto)
        {
            var decidido = CalculoPlastico.DeFabricante(Primero, almacen, ventas, [rectificativa],
                [Apunte(concepto, Dia(2, 3), 10m, ActividadPlastico.Fabricante, producto: Tarrina, documento: rectificativa.DocumentoId)]);
            decidido.PorRevisar.Should().BeEmpty();
            decidido.SinEfecto.Should().HaveCount(concepto == ConceptoPlastico.VueltaAlAlmacen ? 1 : 0);
            return CasillasPlastico.De(decidido.Libro);
        }

        Con(ConceptoPlastico.EntregaNoHecha).Should().Match<CasillasPlastico>(c => c.Kg == 40m && c.Cuota == 18m && c.Deduccion == 0m);
        Con(ConceptoPlastico.Devolucion).Should().Match<CasillasPlastico>(c => c.Kg == 50m && c.Cuota == 22.5m && c.Deduccion == 4.5m);
        Con(ConceptoPlastico.VueltaAlAlmacen).Should().Match<CasillasPlastico>(c => c.Kg == 50m && c.Cuota == 22.5m && c.Deduccion == 0m);
    }

    private static OperacionPlastico Fabricado(DocumentoPlastico origen, DateOnly fecha, decimal kg, decimal noReciclado) =>
        new(origen, Guid.NewGuid(), $"D-{fecha:ddMM}", fecha, Tarrina, "Tarrina", ClavePlastico.Envase, kg, noReciclado, RegimenPlastico.Sujeto, Fabricado: true);

    // ---------------------------------------------------------------- Anexos

    [Theory]
    [InlineData(ActividadPlastico.Fabricante, RegimenPlastico.PerdidoAntesDeEntregar, ClavePlastico.Envase, "b")]
    [InlineData(ActividadPlastico.Fabricante, RegimenPlastico.EnviadoFuera, ClavePlastico.Envase, "c")]
    [InlineData(ActividadPlastico.Fabricante, RegimenPlastico.PinturasYAdhesivos, ClavePlastico.Envase, "d")]
    [InlineData(ActividadPlastico.Fabricante, RegimenPlastico.NoSeEntregaConMercancia, ClavePlastico.Envase, "e")]
    [InlineData(ActividadPlastico.Fabricante, RegimenPlastico.Sanitario, ClavePlastico.Semielaborado, "g")]
    [InlineData(ActividadPlastico.Fabricante, RegimenPlastico.Ensilado, ClavePlastico.Envase, "i")]
    [InlineData(ActividadPlastico.Fabricante, RegimenPlastico.OtroDestino, ClavePlastico.Cierre, "k")]
    [InlineData(ActividadPlastico.Fabricante, RegimenPlastico.HastaCincoKilos, ClavePlastico.Envase, null)]
    [InlineData(ActividadPlastico.Adquirente, RegimenPlastico.PinturasYAdhesivos, ClavePlastico.Envase, "b")]
    [InlineData(ActividadPlastico.Adquirente, RegimenPlastico.Sanitario, ClavePlastico.Cierre, "f")]
    [InlineData(ActividadPlastico.Adquirente, RegimenPlastico.TraidoConSanitarios, ClavePlastico.Envase, "g")]
    [InlineData(ActividadPlastico.Adquirente, RegimenPlastico.ReenviadoFuera, ClavePlastico.Envase, "i")]
    [InlineData(ActividadPlastico.Adquirente, RegimenPlastico.DestruidoEnPlazo, ClavePlastico.Envase, "j")]
    [InlineData(ActividadPlastico.Adquirente, RegimenPlastico.HastaCincoKilos, ClavePlastico.Envase, "k")]
    [InlineData(ActividadPlastico.Adquirente, RegimenPlastico.OtroDestino, ClavePlastico.Semielaborado, "l")]
    [InlineData(ActividadPlastico.Adquirente, RegimenPlastico.EnviadoFuera, ClavePlastico.Envase, null)]
    public void Cada_regimen_tiene_su_letra_en_el_anexo_de_su_declaracion(ActividadPlastico actividad, RegimenPlastico regimen, ClavePlastico clave, string? letra) =>
        ReglasLibroPlastico.Letra(actividad, regimen, clave).Should().Be(letra);

    [Fact]
    public void El_CSV_lleva_las_columnas_del_anexo_V()
    {
        var libro = CalculoPlastico.DeAdquirente(Primero, [Compra(Dia(1, 10), 100.1234m, Dia(1, 12)) with { Tercero = "=Mal; SARL" }], [], [], []).Libro;

        LibroPlasticoCsv.Generar(ActividadPlastico.Adquirente, libro).Split("\r\n").Should().Equal(
            "Nº asiento;Concepto;Clave producto;Fecha;Justificante;Kilogramos;Kilogramos no reciclados;Régimen fiscal;Destinatario o proveedor;NIF",
            "1;1;a;12/01/2026;Albarán 1001;100,123;100,123;a;\"'=Mal; SARL\";FR12345678901", string.Empty);
        LibroPlasticoCsv.Generar(ActividadPlastico.Fabricante, []).Should().StartWith("Nº asiento;Concepto;Clave producto;Descripción producto;Fecha;");
    }

    // ---------------------------------------------------------------- Apuntes, datos y presentación

    [Theory]
    [InlineData(ConceptoPlastico.EnvioFuera, RegimenPlastico.Sujeto, "ACTA", 1, 1, "plastico.concepto")] // Es del adquirente.
    [InlineData(ConceptoPlastico.VueltaAlAlmacen, RegimenPlastico.Sujeto, "ACTA", 1, 1, "plastico.concepto")] // Solo sobre una rectificativa.
    [InlineData(ConceptoPlastico.Baja, RegimenPlastico.Sujeto, "ACTA", 1, 1, "plastico.regimen")]
    [InlineData(ConceptoPlastico.Entrega, RegimenPlastico.Sujeto, " ", 1, 1, "plastico.justificante")]
    [InlineData(ConceptoPlastico.Entrega, RegimenPlastico.Sujeto, "ACTA", 0, 0, "plastico.kg")]
    [InlineData(ConceptoPlastico.Entrega, RegimenPlastico.Sujeto, "ACTA", 1, 2, "plastico.kg_no_reciclado")]
    public void Un_apunte_del_fabricante_ha_de_tener_sentido(ConceptoPlastico concepto, RegimenPlastico regimen, string justificante, int kg, int noReciclado, string codigo) =>
        ApuntePlastico.Crear(Guid.NewGuid(), new DatosApuntePlastico(ActividadPlastico.Fabricante, concepto, Dia(2, 1), ClavePlastico.Envase, null, "Tarrina", kg, noReciclado, regimen, justificante),
            new RelojFijo(Dia(3, 1))).Error.Codigo.Should().Be(codigo);

    [Theory]
    [InlineData("es00028fp001a", null, null)]
    [InlineData("ES00028AP001A", null, "plastico.cip_no_valido")] // El de adquirente, en el de fabricante.
    [InlineData(null, "ES0028AP001A", "plastico.cip_no_valido")] // Le falta una cifra.
    public void El_CIP_tiene_la_forma_de_la_Orden_y_es_de_su_actividad(string? fabricante, string? adquirente, string? codigo)
    {
        var resultado = ConfiguracionPlastico.Nueva(Guid.NewGuid()).Actualizar(new DatosConfiguracionPlastico(fabricante, adquirente, false, null, null, null));

        (resultado.EsFallo ? resultado.Error.Codigo : null).Should().Be(codigo);
    }

    [Fact]
    public void Lo_que_sale_a_favor_solo_se_puede_pedir_en_la_ultima_del_anio()
    {
        var cuarto = PeriodoPlastico.Leer(2026, "4T")!;
        LiquidacionPlastico.DestinosPosibles(ActividadPlastico.Adquirente, Segundo, -9m).Should().Equal(DestinoPlastico.Compensar);
        LiquidacionPlastico.DestinosPosibles(ActividadPlastico.Adquirente, cuarto, -9m).Should().Equal(DestinoPlastico.Compensar, DestinoPlastico.Devolver);
        LiquidacionPlastico.DestinosPosibles(ActividadPlastico.Adquirente, cuarto, 0m).Should().Equal(DestinoPlastico.SinCuota);
        LiquidacionPlastico.DestinosPosibles(ActividadPlastico.Devolucion, Segundo, -9m).Should().Equal(DestinoPlastico.Devolver);

        var casillas = new CasillasPlastico(0m, 0m, 0.45m, 0m, 9m, 0m);
        var datos = new DatosPresentacionPlastico(Dia(7, 5), DestinoPlastico.Devolver, null, null, null);
        LiquidacionPlastico.Presentar(Guid.NewGuid(), ActividadPlastico.Adquirente, Segundo, "ES00028AP001A", casillas, [], [], datos, new RelojFijo(Dia(7, 6))).Error.Codigo.Should().Be("plastico.destino");
        LiquidacionPlastico.Presentar(Guid.NewGuid(), ActividadPlastico.Adquirente, Segundo, "ES00028AP001A", casillas, [], [], datos with { Destino = DestinoPlastico.Compensar },
            new RelojFijo(Dia(6, 30))).Error.Codigo.Should().Be("plastico.periodo_abierto");
    }

    private sealed class RelojFijo(DateOnly hoy) : IReloj
    {
        public DateTimeOffset AhoraUtc { get; } = new(hoy.ToDateTime(new TimeOnly(10, 0)), TimeSpan.Zero);
    }
}
