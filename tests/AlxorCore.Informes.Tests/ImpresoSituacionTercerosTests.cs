using AlxorCore.Compras.Aplicacion;
using AlxorCore.Documentos.Aplicacion;
using AlxorCore.Facturacion.Aplicacion;
using AlxorCore.Informes.Aplicacion;
using AlxorCore.Terceros.Aplicacion;
using AlxorCore.Terceros.Dominio;
using AlxorCore.Tesoreria.Aplicacion;
using FluentAssertions;
using Xunit;

namespace AlxorCore.Informes.Tests;

/// <summary>T7e2a: el impreso de la ficha de situación de clientes y proveedores y el domicilio en una línea.</summary>
public class ImpresoSituacionTercerosTests
{
    private static readonly DateOnly Hoy = new(2026, 12, 21);

    private static CabeceraSituacionDto Cabecera(bool activo = true, decimal? limite = 1000m) => new(
        Guid.NewGuid(), "43", "Frutas del Guadiana, S.L.", "Frutas Guadiana", "B06123459", "Av. de Elvas 12, 06006 Badajoz",
        "924 000 111", "600 111 222", "compras@guadiana.example", "Recibo a 30 días", "Ana Vega", "Vegas Bajas", "Mayorista",
        activo, limite);

    private static SituacionClienteDto Cliente(EstadoRiesgo estado = EstadoRiesgo.Superado, bool conBloqueo = true)
    {
        var riesgo = new RiesgoClienteDto(
            Guid.NewGuid(), "43", "Frutas del Guadiana, S.L.", Hoy, 1000m, 0m,
            Vencido: 484m, PorVencer: 0m, AbonosPendientes: 0m, CarteraInicial: 0m, ServidoSinFacturar: 363m, PedidoSinServir: 363m,
            IncluyeServidoSinFacturar: true, IncluyePedidosSinServir: false,
            Riesgo: 847m, Disponible: 153m, PorcentajeConsumido: 84.7m, Descubierto: 847m, Estado: estado,
            Facturas: [new FacturaRiesgoDto(Guid.NewGuid(), "F2026/00007", "Ordinaria", new DateOnly(2026, 10, 1), new DateOnly(2026, 11, 1), 484m, 484m, 484m, 50)],
            PartidasCartera: [],
            Pedidos: [new PendienteFacturarPedidoDto(Guid.NewGuid(), "PV2026/00003", new DateOnly(2026, 12, 1), Guid.NewGuid(), "Frutas", "Servido", 363m, 363m)],
            Avales: [], Historial: []);
        return new SituacionClienteDto(Cabecera(), Hoy, riesgo,
            [new AlbaranPendienteFacturarDto(Guid.NewGuid(), "AV2026/00011", new DateOnly(2026, 12, 10), "SEGUNDA", Guid.NewGuid(), "PV2026/00003",
                Guid.NewGuid(), "Frutas", 300m, 363m, "PendienteFacturar")], 363m,
            [new PresupuestoAbiertoDto(Guid.NewGuid(), "P2026/00002", new DateOnly(2026, 11, 1), new DateOnly(2026, 11, 30), 500m, true),
             new PresupuestoAbiertoDto(Guid.NewGuid(), "P2026/00004", new DateOnly(2026, 12, 15), new DateOnly(2027, 1, 14), 121m, false)], 121m,
            new ActividadTerceroDto(LadoActividad.Clientes, Guid.NewGuid(), 2026, Hoy, 3, 1400m, 1694m, 1000m, 1800m, 40m, 484m, 1, Hoy, []),
            conBloqueo ? [new BloqueoSituacionDto(ProcesoBloqueado.FacturasVenta, "facturas de venta", NivelBloqueo.Bloqueo, "Impago", new DateOnly(2027, 1, 31))] : []);
    }

    [Fact]
    public void El_impreso_del_cliente_lleva_cabecera_avisos_cifras_y_secciones()
    {
        var ficha = ImpresoSituacionTerceros.Cliente(Cliente());

        ficha.Titulo.Should().Be("Situación de cliente");
        ficha.Subtitulo.Should().Be("43 · Frutas del Guadiana, S.L. · a 21/12/2026");
        ficha.NombreArchivo.Should().Be("situacion-cliente-43-frutas-del-guadiana-s-l-20261221.pdf");
        ficha.Datos.Should().Contain(new FichaPdfDato("Teléfono", "924 000 111 · 600 111 222"));
        ficha.Datos.Should().Contain(new FichaPdfDato("Forma de cobro", "Recibo a 30 días"));
        ficha.Datos.Should().Contain(new FichaPdfDato("Comercial", "Ana Vega"));
        ficha.Datos.Should().Contain(new FichaPdfDato("Límite de riesgo", "1.000,00 €"));

        ficha.Avisos!.Select(a => a.Tono).Should().Equal(TonoFichaPdf.Alerta, TonoFichaPdf.Alerta);
        ficha.Avisos![0].Texto.Should().Be("Riesgo superado: 847,00 € sobre un límite de 1.000,00 €.");
        ficha.Avisos![1].Texto.Should().Be("Bloqueado en facturas de venta (hasta el 31/01/2027): Impago");

        var riesgo = ficha.Cifras.Single(c => c.Etiqueta == "Riesgo");
        riesgo.Valor.Should().Be("847,00 €");
        riesgo.Nota.Should().Be("84,7 % de 1.000,00 €");
        riesgo.Tono.Should().Be(TonoFichaPdf.Alerta);
        ficha.Cifras.Single(c => c.Etiqueta == "Vencido").Tono.Should().Be(TonoFichaPdf.Alerta);
        ficha.Cifras.Single(c => c.Etiqueta == "Pedido sin servir").Nota.Should().Be("No suma al riesgo");
        ficha.Cifras.Single(c => c.Etiqueta == "Ventas 2026").Nota.Should().Be("+40,0 % frente a 2025 a la misma fecha");
        ficha.Cifras.Single(c => c.Etiqueta == "Presupuestos vigentes").Nota.Should().Be("1 vigente · 1 caducado");

        ficha.Secciones.Select(s => s.Titulo).Should().Equal(
            "Facturas pendientes de cobro", "Pedidos abiertos", "Albaranes pendientes de facturar", "Presupuestos abiertos", "Últimas facturas emitidas");
        var pedidos = ficha.Secciones.Single(s => s.Titulo == "Pedidos abiertos");
        pedidos.Filas.Single()[2].Should().Be("En curso");
        pedidos.Totales.Should().Equal("Total", "", "", "363,00", "363,00", "726,00");
        ficha.Secciones.Single(s => s.Titulo == "Albaranes pendientes de facturar").Filas.Single()
            .Should().Equal("AV2026/00011", "10/12/2026", "PV2026/00003", "SEGUNDA", "Sin facturar", "300,00", "363,00");
        ficha.Secciones.Single(s => s.Titulo == "Presupuestos abiertos").Filas.Select(f => f[3]).Should().Equal("Caducado", "Vigente");
        ficha.Secciones.Single(s => s.Titulo == "Últimas facturas emitidas").SinDatos.Should().Be("Sin facturas.");
    }

    [Fact]
    public void Un_cliente_holgado_sin_bloqueos_no_lleva_avisos_y_su_cifra_es_verde()
    {
        var ficha = ImpresoSituacionTerceros.Cliente(Cliente(EstadoRiesgo.Holgado, conBloqueo: false));

        ficha.Avisos.Should().BeEmpty();
        ficha.Cifras.Single(c => c.Etiqueta == "Riesgo").Tono.Should().Be(TonoFichaPdf.Bien);
    }

    [Fact]
    public void El_impreso_del_acreedor_lleva_sus_vencimientos_y_las_secciones_vacias_lo_dicen()
    {
        var s = new SituacionProveedorDto(Cabecera(activo: false, limite: null), Hoy, EsAcreedor: true,
            Limite: null, PendientePago: 726m, Vencido: 242m, PorVencer: 484m, Disponible: null, PorcentajeConsumido: null, Estado: EstadoRiesgo.SinLimite,
            Vencimientos:
            [
                new LineaCarteraPagoDto(Guid.NewGuid(), "Asesoría diciembre", "A-77", Guid.NewGuid(), "Asesoría", new DateOnly(2026, 11, 1), 1, 3,
                    new DateOnly(2026, 12, 1), 242m, 242m, 20, "1-30"),
                new LineaCarteraPagoDto(Guid.NewGuid(), "Asesoría diciembre", null, Guid.NewGuid(), "Asesoría", new DateOnly(2026, 11, 1), 2, 3,
                    new DateOnly(2027, 1, 1), 484m, 484m, 0, "Por vencer"),
            ],
            Compras: new PendienteComprasDto(0m, 0m, 0m, [], []), Actividad: null, Bloqueos: []);

        var ficha = ImpresoSituacionTerceros.Proveedor(s);

        ficha.Titulo.Should().Be("Situación de acreedor");
        ficha.NombreArchivo.Should().StartWith("situacion-acreedor-43-frutas-del-guadiana-s-l-");
        ficha.Datos.Should().Contain(new FichaPdfDato("Forma de pago", "Recibo a 30 días"));
        ficha.Datos.Should().NotContain(d => d.Etiqueta == "Comercial");
        ficha.Datos.Should().Contain(new FichaPdfDato("Límite de riesgo", "Sin límite"));
        ficha.Avisos!.Single().Texto.Should().StartWith("Acreedor dado de baja");
        ficha.Cifras.Single(c => c.Etiqueta == "Pendiente de pago").Nota.Should().Be("2 plazos");
        ficha.Cifras.Single(c => c.Etiqueta == "Disponible").Valor.Should().Be("Sin límite");
        ficha.Cifras.Single(c => c.Etiqueta == "Vencido").Nota.Should().Be("1 plazo vencido");
        ficha.Cifras.Single(c => c.Etiqueta == "Compras").Valor.Should().Be("—");

        var vencimientos = ficha.Secciones.Single(x => x.Titulo == "Vencimientos pendientes de pago");
        vencimientos.Filas.Select(f => f[0]).Should().Equal("A-77", "Asesoría diciembre");
        vencimientos.Filas.Select(f => f[2]).Should().Equal("1/3", "2/3");
        vencimientos.Filas.Select(f => f[6]).Should().Equal("20", "");
        vencimientos.Totales.Should().Equal("Total", "", "", "", "726,00", "726,00", "");
        var pedidos = ficha.Secciones.Single(x => x.Titulo == "Pedidos de compra abiertos");
        pedidos.Filas.Should().BeEmpty();
        pedidos.Totales.Should().BeNull();
        pedidos.SinDatos.Should().Be("Sin pedidos de compra abiertos.");
    }

    [Theory]
    [InlineData("Av. de Elvas 12", "06006", "Badajoz", "Badajoz", "ES", "Av. de Elvas 12, 06006 Badajoz")]
    [InlineData("C/ Mayor 3", "06200", "Almendralejo", "Badajoz", "ES", "C/ Mayor 3, 06200 Almendralejo (Badajoz)")]
    [InlineData("Rua Augusta 10", "1100-053", "Lisboa", null, "PT", "Rua Augusta 10, 1100-053 Lisboa, Portugal")]
    [InlineData("", "", "", "", "ES", null)]
    public void El_domicilio_se_escribe_en_una_linea(string? calle, string? cp, string? poblacion, string? provincia, string? pais, string? esperado)
    {
        ConsultarSituacionTerceros.Domicilio(calle, cp, poblacion, provincia, pais).Should().Be(esperado);
    }

    [Fact]
    public void El_nombre_de_archivo_no_lleva_acentos_ni_signos()
    {
        GenerarPdfFicha.Slug("Situación · Frutas del Guadiana, S.L.").Should().Be("situacion-frutas-del-guadiana-s-l");
        GenerarPdfFicha.Slug("  ").Should().Be("ficha");
    }
}
