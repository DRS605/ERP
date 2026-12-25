using AlxorCore.Contabilidad.Aplicacion;
using AlxorCore.Contabilidad.Dominio;
using AlxorCore.Nucleo.Aplicacion;
using AlxorCore.Nucleo.Tiempo;
using FluentAssertions;
using Xunit;

namespace AlxorCore.Contabilidad.Tests;

/// <summary>El asiento de un documento reparte su base por las cuentas de sus artículos y siempre cuadra.</summary>
public sealed class AsientoDocumentoTests
{
    private static readonly Guid Empresa = Guid.NewGuid();
    private static readonly Guid Vino = Guid.NewGuid();
    private static readonly Guid Caja = Guid.NewGuid();
    private static readonly Guid SinCuenta = Guid.NewGuid();
    private static readonly DateOnly Fecha = new(2026, 9, 1);

    private readonly Cuentas _plan = new();
    private readonly Articulos _articulos = new();
    private readonly List<ReglaContabilizacion> _reglas = [];

    public AsientoDocumentoTests()
    {
        _articulos.Niveles[Vino] =
        [
            Nivel("Vino joven", true, (UsoCuentaArticulo.DevolucionVentas, null, "708")),
            Nivel("Vinos", false, (UsoCuentaArticulo.Ventas, null, "70100001"), (UsoCuentaArticulo.Ventas, "Exportación", "70100009"), (UsoCuentaArticulo.Compras, null, "601")),
            Nivel("Bebidas", false, (UsoCuentaArticulo.Ventas, null, "700")),
        ];
        _articulos.Niveles[Caja] = [Nivel("Caja de cartón", true, (UsoCuentaArticulo.Ventas, null, "704"), (UsoCuentaArticulo.Compras, null, "60200001"))];
        _articulos.Niveles[SinCuenta] = [Nivel("Varios", false)];
    }

    [Fact]
    public async Task Cada_linea_de_la_factura_va_a_la_cuenta_de_su_articulo()
    {
        var asiento = await AsientoAsync(Venta(150m, 31.5m, new(Vino, 100m), new(Caja, 30m), new(SinCuenta, 20m)));

        Haber(asiento).Should().BeEquivalentTo(new Dictionary<string, decimal> { ["70100001"] = 100m, ["704"] = 30m, ["705"] = 20m, ["477"] = 31.5m });
        Debe(asiento).Should().BeEquivalentTo(new Dictionary<string, decimal> { ["430"] = 181.5m });
        _plan.Nombre("70100001").Should().Be("Ventas de productos terminados · Vinos", "una subcuenta nueva lleva el nombre de quien la pone");
        _plan.Nombre("701").Should().Be("Ventas de productos terminados", "también se da de alta su cuenta de tres dígitos");
    }

    [Fact]
    public async Task La_cuenta_del_tipo_de_cliente_va_antes_que_la_general_de_ese_nivel()
        => Haber(await AsientoAsync(Venta(100m, 0m, new LineaContabilizable(Vino, 100m)) with { TipoTercero = "exportación" })).Should().ContainKey("70100009");

    [Fact]
    public async Task Una_devolucion_va_a_la_cuenta_de_devoluciones_si_la_tiene_y_si_no_a_la_de_ventas()
    {
        var asiento = await AsientoAsync(Venta(60m, 0m, new(Vino, 100m), new(Vino, -30m), new(Caja, -10m)));

        Haber(asiento)["70100001"].Should().Be(100m);
        Debe(asiento).Should().BeEquivalentTo(new Dictionary<string, decimal> { ["430"] = 60m, ["708"] = 30m, ["704"] = 10m });
    }

    [Fact]
    public async Task El_descuento_del_documento_rebaja_cada_cuenta_en_proporcion_y_el_centimo_va_a_la_mayor()
    {
        var asiento = await AsientoAsync(Venta(90m, 0m, new(Vino, 66.67m), new(Caja, 33.33m), new(null, -10m, Descuento: true)));

        Haber(asiento).Should().BeEquivalentTo(new Dictionary<string, decimal> { ["70100001"] = 60m, ["704"] = 30m });
    }

    [Fact]
    public async Task Un_cargo_con_su_cuenta_va_a_ella_y_los_descuentos_no_la_tocan()
    {
        var portes = new LineaContabilizable(null, 30m) { Cuenta = "75900001" };
        var asiento = await AsientoAsync(Venta(120m, 0m, new(Vino, 100m), portes, new(null, -10m, Descuento: true)));

        Haber(asiento).Should().BeEquivalentTo(new Dictionary<string, decimal> { ["70100001"] = 90m, ["75900001"] = 30m });
        _plan.Nombre("75900001").Should().NotBeNullOrEmpty("se da de alta si no estaba");

        // Si no hay nada más que rebajar, sale de él: el asiento ha de cuadrar.
        Haber(await AsientoAsync(Venta(20m, 0m, portes, new(null, -10m, Descuento: true)))).Should().BeEquivalentTo(new Dictionary<string, decimal> { ["75900001"] = 20m });
    }

    [Fact]
    public async Task Un_abono_con_su_cuenta_va_a_ella_en_vez_de_rebajar_las_ventas()
    {
        var asiento = await AsientoAsync(Venta(95m, 0m, new(Vino, 100m), new LineaContabilizable(null, -5m) { Cuenta = "709" }));

        Haber(asiento).Should().BeEquivalentTo(new Dictionary<string, decimal> { ["70100001"] = 100m });
        Debe(asiento).Should().BeEquivalentTo(new Dictionary<string, decimal> { ["430"] = 95m, ["709"] = 5m });
    }

    [Fact]
    public async Task La_propuesta_dice_que_la_cuenta_es_la_del_cargo_y_avisa_si_no_esta_en_el_plan()
    {
        var doc = DocumentoPendiente.Crear(Empresa, Venta(130m, 0m, new(Vino, 100m), new LineaContabilizable(null, 30m) { Cuenta = "759" }), DateTimeOffset.UnixEpoch);
        (await Poster().ProponerAsync(doc)).Apuntes.Single(a => a.CuentaCodigo == "759").Motivo.Should().Be("Indicada en el concepto adicional");
    }

    [Fact]
    public async Task Un_suplido_salda_la_cuenta_en_la_que_se_apunto_al_pagarlo_y_no_es_un_ingreso()
    {
        var doc = Venta(100m, 21m, new LineaContabilizable(Vino, 100m)) with { Total = 158.5m, Suplidos = [new("5550001", "Tasas de aduana", 35.5m), new(null, "Timbre", 2m)] };
        var asiento = await AsientoAsync(doc);

        Haber(asiento).Should().BeEquivalentTo(new Dictionary<string, decimal> { ["70100001"] = 100m, ["477"] = 21m, ["5550001"] = 35.5m, ["555"] = 2m });
        Debe(asiento).Should().BeEquivalentTo(new Dictionary<string, decimal> { ["430"] = 158.5m });
        _plan.Nombre("5550001").Should().NotBeNullOrEmpty("se da de alta si no estaba");
        (await Poster().ProponerAsync(DocumentoPendiente.Crear(Empresa, doc, DateTimeOffset.UnixEpoch))).Apuntes.Single(a => a.CuentaCodigo == "555").Motivo.Should().Be("Suplidos pagados por cuenta del cliente");
    }

    [Fact]
    public async Task La_factura_regulariza_lo_de_los_albaranes_y_el_descuento_sale_de_los_ingresos()
    {
        // Se entregó todo con albarán (4309 por 100) y la factura trae un 5 % de pronto pago: la 4309 ha de quedar a cero.
        var asiento = await AsientoAsync(Venta(95m, 0m, new(Vino, 60m, 60m), new(Caja, 40m, 40m), new(null, -5m, Descuento: true)));

        Haber(asiento).Should().BeEquivalentTo(new Dictionary<string, decimal> { ["4309"] = 100m });
        Debe(asiento).Should().BeEquivalentTo(new Dictionary<string, decimal> { ["430"] = 95m, ["70100001"] = 3m, ["704"] = 2m });
    }

    [Fact]
    public async Task El_IGIC_va_a_sus_cuentas()
    {
        var venta = await AsientoAsync(Venta(100m, 7m, new LineaContabilizable(Vino, 100m)) with { CuotaIgic = 7m });
        Haber(venta).Should().Contain("4777", 7m).And.NotContainKey("477");
        _plan.Nombre("4777").Should().Be("Hacienda Pública, IGIC repercutido");

        var compra = await AsientoAsync(Compra(100m, 7m, new LineaContabilizable(Vino, 100m)) with { CuotaIgic = 7m });
        Debe(compra).Should().Contain("4727", 7m).And.NotContainKey("472");
    }

    [Fact]
    public async Task Una_compra_con_autoliquidacion_parte_no_deducible_y_suplidos_cuadra()
    {
        // 100 intracomunitarios al 21 % (se deduce todo) y 50 de gasoil al 21 % (se deduce la mitad), con 12 de tasas pagadas por el proveedor.
        var doc = Compra(150m, 26.25m, new(Caja, 100m), new LineaContabilizable(null, 50m) { Cuenta = "628", CuotaNoDeducible = 5.25m }) with
        {
            Total = 172.5m, CuotaAutoliquidada = 21m, Suplidos = [new(null, "Tasas", 12m)],
        };
        var asiento = await AsientoAsync(doc);

        Debe(asiento).Should().BeEquivalentTo(new Dictionary<string, decimal> { ["60200001"] = 100m, ["628"] = 55.25m, ["472"] = 26.25m, ["555"] = 12m });
        Haber(asiento).Should().BeEquivalentTo(new Dictionary<string, decimal> { ["400"] = 172.5m, ["477"] = 21m });
        Debe(asiento).Values.Sum().Should().Be(Haber(asiento).Values.Sum());
    }

    [Fact]
    public async Task Una_rectificativa_que_solo_cambia_cuanto_IVA_se_deduce_lo_mueve_de_la_cuenta_del_gasto()
    {
        var asiento = await AsientoAsync(Compra(0m, 5.25m, new LineaContabilizable(null, 0m) { Cuenta = "628", CuotaNoDeducible = -5.25m }) with { Total = 0m });

        Debe(asiento).Should().BeEquivalentTo(new Dictionary<string, decimal> { ["472"] = 5.25m });
        Haber(asiento).Should().BeEquivalentTo(new Dictionary<string, decimal> { ["628"] = 5.25m });
    }

    [Fact]
    public async Task En_una_compra_la_cuenta_del_proveedor_solo_cubre_lo_que_no_la_tiene_en_el_articulo()
    {
        _reglas.Add(ReglaContabilizacion.Crear(Empresa, SentidoContable.Compra, null, "Transporte", "624").Valor);
        var doc = Compra(150m, 0m, new(Caja, 100m), new(null, 50m)) with { TipoTercero = "Transporte", CuentaResultado = "62900077" };

        Debe(await AsientoAsync(doc)).Should().BeEquivalentTo(new Dictionary<string, decimal> { ["60200001"] = 100m, ["62900077"] = 50m });
        Debe(await AsientoAsync(doc with { CuentaResultado = null })).Should().Contain("624", 50m, "sin cuenta del proveedor mandan las reglas");
    }

    [Fact]
    public async Task La_cuenta_que_fija_el_contable_se_lleva_toda_la_base_y_al_quitarla_vuelve_el_reparto()
    {
        var doc = DocumentoPendiente.Crear(Empresa, Compra(150m, 0m, new(Caja, 100m, 40m), new(Vino, 50m)), DateTimeOffset.UnixEpoch);
        doc.CambiarCuentaResultado("629").EsCorrecto.Should().BeTrue();
        Debe(await AsientoAsync(doc)).Should().BeEquivalentTo(new Dictionary<string, decimal> { ["4009"] = 40m, ["629"] = 110m });

        doc.CambiarCuentaResultado(null).EsCorrecto.Should().BeTrue();
        Debe(await AsientoAsync(doc)).Should().BeEquivalentTo(new Dictionary<string, decimal> { ["4009"] = 40m, ["60200001"] = 60m, ["601"] = 50m });
    }

    [Fact]
    public async Task Una_rectificativa_que_no_cambia_el_total_pero_si_el_articulo_mueve_el_importe_de_cuenta()
    {
        var asiento = await AsientoAsync(Venta(0m, 0m, new(Vino, -50m), new(Caja, 50m)));

        Debe(asiento).Should().BeEquivalentTo(new Dictionary<string, decimal> { ["708"] = 50m });
        Haber(asiento).Should().BeEquivalentTo(new Dictionary<string, decimal> { ["704"] = 50m });
    }

    [Fact]
    public async Task Un_documento_sin_lineas_ni_articulo_va_entero_a_la_cuenta_generica()
        => Haber(await AsientoAsync(Venta(100m, 21m))).Should().BeEquivalentTo(new Dictionary<string, decimal> { ["705"] = 100m, ["477"] = 21m });

    [Fact]
    public async Task La_propuesta_dice_de_donde_sale_cada_cuenta_y_que_impide_contabilizar()
    {
        var doc = DocumentoPendiente.Crear(Empresa, Venta(130m, 0m, new(Vino, 100m), new(Caja, 30m)), DateTimeOffset.UnixEpoch);
        var propuesta = await Poster().ProponerAsync(doc);

        propuesta.Impedimento.Should().BeNull();
        propuesta.TotalDebe.Should().Be(130m).And.Be(propuesta.TotalHaber);
        propuesta.Apuntes.Single(a => a.CuentaCodigo == "70100001").Should().BeEquivalentTo(new { Motivo = "Familia «Vinos»", CuentaNueva = true, Haber = 100m });
        propuesta.Apuntes.Single(a => a.CuentaCodigo == "430").Motivo.Should().BeNull();

        _articulos.Niveles[Caja] = [Nivel("Caja de cartón", true, (UsoCuentaArticulo.Ventas, null, "7999"))];
        (await Poster().ProponerAsync(doc)).Impedimento.Should().Contain("7999").And.Contain("Artículo «Caja de cartón»");
    }

    [Theory]
    [InlineData(33.33, 33.33, 33.34, -7.77)]
    [InlineData(0.01, 0.02, 1000, -999.99)]
    [InlineData(-20, 50, 10, 3.33)]
    [InlineData(-20, -50, -10, -3.33)]
    public async Task El_asiento_cuadra_con_cualquier_reparto(decimal a, decimal b, decimal c, decimal descuento)
    {
        var total = a + b + c + descuento;
        foreach (var doc in new[] { Venta(total, 1.23m, new(Vino, a, a), new(Caja, b), new(SinCuenta, c), new(null, descuento, Descuento: true)), Compra(total, 1.23m, new(Vino, a, a), new(Caja, b), new(SinCuenta, c), new(null, descuento, Descuento: true)) })
        {
            var asiento = await AsientoAsync(doc);
            asiento.Apuntes.Sum(x => x.Debe).Should().Be(asiento.Apuntes.Sum(x => x.Haber));
            asiento.Apuntes.Should().OnlyContain(x => x.Debe >= 0m && x.Haber >= 0m);
        }
    }

    [Fact]
    public async Task El_impuesto_de_los_envases_de_plastico_se_debe_a_Hacienda_y_ningun_descuento_lo_rebaja()
    {
        var doc = Venta(94.5m, 0m, new(Vino, 60m), new(Caja, 40m), new(null, -10m, Descuento: true), new(null, 4.5m, Impuesto: true));
        var asiento = await AsientoAsync(doc);

        Haber(asiento).Should().BeEquivalentTo(new Dictionary<string, decimal> { ["70100001"] = 54m, ["704"] = 36m, ["4755"] = 4.5m });
        _plan.Nombre("4755").Should().Contain("envases de plástico");

        // Fijar la cuenta de ingresos a mano no se lleva el impuesto.
        var aMano = DocumentoPendiente.Crear(Empresa, doc, DateTimeOffset.UnixEpoch);
        aMano.CambiarCuentaResultado("759").EsCorrecto.Should().BeTrue();
        Haber(await AsientoAsync(aMano)).Should().BeEquivalentTo(new Dictionary<string, decimal> { ["759"] = 90m, ["4755"] = 4.5m });
    }

    [Fact]
    public async Task El_impuesto_que_ya_se_reconocio_con_el_albaran_no_se_debe_dos_veces()
    {
        // El precio lleva el impuesto dentro: el albarán reconoció la venta y el impuesto, y la factura solo salda la 4309.
        Haber(await AsientoAsync(Venta(100m, 0m, new(Vino, 95.5m, 95.5m), new(null, 4.5m, 4.5m, Impuesto: true)))).Should().BeEquivalentTo(new Dictionary<string, decimal> { ["4309"] = 100m });
        Haber(await AsientoAsync(Venta(100m, 0m, new(Vino, 95.5m, 19.1m), new(null, 4.5m, 0.9m, Impuesto: true))))
            .Should().BeEquivalentTo(new Dictionary<string, decimal> { ["4309"] = 20m, ["70100001"] = 76.4m, ["4755"] = 3.6m });
    }

    [Fact]
    public async Task Un_consumo_interno_lleva_su_coste_a_la_cuenta_de_consumo_contra_la_variacion_de_existencias()
    {
        _articulos.Niveles[Caja] =
        [
            Nivel("Caja de cartón", true) with { ExistenciasPorClase = "326" },
            Nivel("Embalajes", false, (UsoCuentaArticulo.Consumo, null, "62900003")),
        ];
        var consumo = Consumo(12.5m, Caja);

        (await Poster().TieneCuentaConsumoAsync(Empresa, consumo)).Should().BeTrue();
        var asiento = await AsientoAsync(consumo);

        Debe(asiento).Should().BeEquivalentTo(new Dictionary<string, decimal> { ["62900003"] = 12.5m });
        Haber(asiento).Should().BeEquivalentTo(new Dictionary<string, decimal> { ["612"] = 12.5m }, "la 326 es del grupo 32, que varía por la 612");
        asiento.Origen.Should().Be("Consumo");
    }

    [Fact]
    public async Task Sin_cuenta_de_consumo_no_hay_asiento_salvo_que_se_fije_en_el_documento()
    {
        var consumo = Consumo(12.5m, Vino);
        var doc = DocumentoPendiente.Crear(Empresa, consumo, DateTimeOffset.UnixEpoch);

        (await Poster().TieneCuentaConsumoAsync(Empresa, consumo)).Should().BeFalse();
        (await Poster().ConstruirAsync(doc)).Error.Codigo.Should().Be("contabilizacion.sin_cuenta_consumo");

        doc.CambiarCuentaResultado("629").EsCorrecto.Should().BeTrue();
        Debe(await AsientoAsync(doc)).Should().BeEquivalentTo(new Dictionary<string, decimal> { ["629"] = 12.5m });
    }

    // ---------------------------------------------------------------------------------- Apoyo

    private static DocumentoContabilizable Consumo(decimal importe, Guid articulo) => new(
        SentidoContable.Interno, OrigenesContabilizacion.Consumo, Guid.NewGuid(), "Consumo interno", null, "Caja de cartón", Fecha,
        importe, "", 0m, 0m, 0m, importe, Lineas: [new LineaContabilizable(articulo, importe)]);

    private static NivelCuentasArticulo Nivel(string nombre, bool esArticulo, params (UsoCuentaArticulo Uso, string? Tipo, string Cuenta)[] cuentas) =>
        new(nombre, esArticulo, cuentas.Select(c => new CuentaDeNivel(c.Uso, c.Tipo, c.Cuenta)).ToList());

    private static DocumentoContabilizable Venta(decimal baseImponible, decimal cuota, params LineaContabilizable[] lineas) => new(
        SentidoContable.Venta, OrigenesContabilizacion.FacturaVenta, Guid.NewGuid(), "FA-1", null, "Cliente SL", Fecha,
        baseImponible, "IVA21", cuota, 0m, 0m, baseImponible + cuota, Lineas: lineas);

    private static DocumentoContabilizable Compra(decimal baseImponible, decimal cuota, params LineaContabilizable[] lineas) => new(
        SentidoContable.Compra, OrigenesContabilizacion.Gasto, Guid.NewGuid(), "P-1", null, "Proveedor SL", Fecha,
        baseImponible, "IVA21", cuota, 0m, 0m, baseImponible + cuota, Lineas: lineas);

    private PosterDocumento Poster() => new(new Asientos(), _plan, new ResolverCuentasReglas(new Reglas(_reglas)), new SinConfiguracion(), new SinGuardar(), new Reloj(), _articulos);

    private Task<Asiento> AsientoAsync(DocumentoContabilizable doc) => AsientoAsync(DocumentoPendiente.Crear(Empresa, doc, DateTimeOffset.UnixEpoch));

    private async Task<Asiento> AsientoAsync(DocumentoPendiente doc)
    {
        var asiento = await Poster().ConstruirAsync(doc);
        asiento.EsCorrecto.Should().BeTrue(asiento.EsFallo ? asiento.Error.Mensaje : "");
        return asiento.Valor;
    }

    private static Dictionary<string, decimal> Debe(Asiento a) => a.Apuntes.Where(x => x.Debe != 0m).ToDictionary(x => x.CuentaCodigo, x => x.Debe);

    private static Dictionary<string, decimal> Haber(Asiento a) => a.Apuntes.Where(x => x.Haber != 0m).ToDictionary(x => x.CuentaCodigo, x => x.Haber);

    private sealed class Articulos : ICuentasArticulo
    {
        public Dictionary<Guid, IReadOnlyList<NivelCuentasArticulo>> Niveles { get; } = [];

        public Task<IReadOnlyDictionary<Guid, IReadOnlyList<NivelCuentasArticulo>>> NivelesAsync(Guid empresaId, IReadOnlyCollection<Guid> productos, CancellationToken ct = default) =>
            Task.FromResult<IReadOnlyDictionary<Guid, IReadOnlyList<NivelCuentasArticulo>>>(Niveles.Where(n => productos.Contains(n.Key)).ToDictionary(n => n.Key, n => n.Value));

        public Task<IReadOnlyList<NivelCuentasArticulo>> NivelesDeFamiliaAsync(Guid empresaId, string familia, CancellationToken ct = default) =>
            Task.FromResult<IReadOnlyList<NivelCuentasArticulo>>([]);

        public Task<IReadOnlyList<NivelCuentasArticulo>> NivelesDeFamiliaAsync(Guid empresaId, Guid familiaId, CancellationToken ct = default) =>
            Task.FromResult<IReadOnlyList<NivelCuentasArticulo>>([]);
    }

    private sealed class Cuentas : IRepositorioCuentas
    {
        private readonly Dictionary<string, Cuenta> _cuentas = [];

        public string? Nombre(string codigo) => _cuentas.GetValueOrDefault(codigo)?.Nombre;

        public Task BloquearAsync(Guid empresaId, CancellationToken ct = default) => Task.CompletedTask;

        public Task<IReadOnlyList<CuentaDto>> ListarAsync(Guid empresaId, CancellationToken ct = default) =>
            Task.FromResult<IReadOnlyList<CuentaDto>>(_cuentas.Values.Select(c => new CuentaDto(c.Id, c.Codigo, c.Nombre, c.Grupo)).ToList());

        public void Agregar(Cuenta cuenta) => _cuentas.Add(cuenta.Codigo, cuenta);

        public Task<IReadOnlySet<string>> CodigosExistentesAsync(Guid empresaId, CancellationToken ct = default) =>
            Task.FromResult<IReadOnlySet<string>>(_cuentas.Keys.ToHashSet());

        public Task<Cuenta?> ObtenerPorTerceroAsync(Guid empresaId, Guid terceroId, CancellationToken ct = default) => Task.FromResult<Cuenta?>(null);

        public Task<Cuenta?> ObtenerPorCodigoAsync(Guid empresaId, string codigo, CancellationToken ct = default) => Task.FromResult(_cuentas.GetValueOrDefault(codigo));

        public Task<IReadOnlyDictionary<Guid, string>> SubcuentasPorTipoAsync(Guid empresaId, string tipoTercero, CancellationToken ct = default) =>
            Task.FromResult<IReadOnlyDictionary<Guid, string>>(new Dictionary<Guid, string>());
    }

    private sealed class Reglas(List<ReglaContabilizacion> reglas) : IRepositorioReglasContabilizacion
    {
        public void Agregar(ReglaContabilizacion regla) => reglas.Add(regla);

        public Task<ReglaContabilizacion?> ObtenerAsync(Guid id, CancellationToken ct = default) => Task.FromResult(reglas.Find(r => r.Id == id));

        public Task<IReadOnlyList<ReglaContabilizacion>> ListarAsync(Guid empresaId, CancellationToken ct = default) => Task.FromResult<IReadOnlyList<ReglaContabilizacion>>(reglas);

        public void Eliminar(ReglaContabilizacion regla) => reglas.Remove(regla);
    }

    private sealed class SinConfiguracion : IRepositorioConfigContabilidad
    {
        public Task<ConfiguracionContabilidad?> ObtenerAsync(Guid empresaId, CancellationToken ct = default) => Task.FromResult<ConfiguracionContabilidad?>(null);

        public void Agregar(ConfiguracionContabilidad config)
        {
        }
    }

    private sealed class SinGuardar : IUnidadDeTrabajoContabilidad
    {
        public Task<int> GuardarCambiosAsync(CancellationToken ct = default) => Task.FromResult(0);
        public Task BloquearAsync(string clave, CancellationToken ct = default) => Task.CompletedTask;
    }

    private sealed class Reloj : IReloj
    {
        public DateTimeOffset AhoraUtc => new(2026, 9, 1, 8, 0, 0, TimeSpan.Zero);
    }

    private sealed class Asientos : IRepositorioAsientos
    {
        public void Agregar(Asiento asiento)
        {
        }

        public Task<Asiento?> ObtenerAsync(Guid id, CancellationToken ct = default) => Task.FromResult<Asiento?>(null);

        public Task<int> SiguienteNumeroAsync(Guid empresaId, int ejercicio, CancellationToken ct = default) => Task.FromResult(1);

        public Task<IReadOnlyList<AsientoDto>> DiarioAsync(Guid empresaId, int ejercicio, CancellationToken ct = default) => throw new NotSupportedException();

        public Task<IReadOnlyList<AsientoDto>> AsientosDeCuentaAsync(Guid empresaId, int ejercicio, string cuentaCodigo, CancellationToken ct = default) => throw new NotSupportedException();

        public Task<IReadOnlyList<AsientoDto>> TodosAsync(Guid empresaId, int ejercicio, CancellationToken ct = default) => throw new NotSupportedException();

        public Task<IReadOnlyList<SaldoCuentaAgregado>> SaldosAgregadosAsync(Guid empresaId, int ejercicio, CancellationToken ct = default) => throw new NotSupportedException();
        public Task<IReadOnlyList<SaldoCuentaAgregado>> SaldosAFechaAsync(Guid empresaId, DateOnly fecha, string prefijo, CancellationToken ct = default) => throw new NotSupportedException();

        public Task<bool> TieneCierreAsync(Guid empresaId, int ejercicio, CancellationToken ct = default) => throw new NotSupportedException();

        public Task<IReadOnlyList<Asiento>> ConApuntesAsync(Guid empresaId, IReadOnlyCollection<Guid> apunteIds, CancellationToken ct = default) => throw new NotSupportedException();

        public Task<IReadOnlyList<int>> NumerosAsync(Guid empresaId, int ejercicio, CancellationToken ct = default) => throw new NotSupportedException();
    }
}
