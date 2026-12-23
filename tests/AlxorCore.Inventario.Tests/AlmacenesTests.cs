using AlxorCore.Inventario.Aplicacion;
using AlxorCore.Inventario.Dominio;
using AlxorCore.Nucleo.Comun;
using FluentAssertions;
using Xunit;

namespace AlxorCore.Inventario.Tests;

/// <summary>AL1: la ficha de un almacén y de una ubicación, el alta de ubicaciones en serie y lo que sale solo de cada sitio.</summary>
public class AlmacenesTests
{
    private static readonly DateOnly Hoy = new(2027, 3, 10);

    private static Almacen Nuevo(DatosAlmacen datos) => Almacen.Crear(Guid.NewGuid(), Guid.NewGuid(), datos).Valor;

    private static string Fallo(DatosAlmacen datos) => Almacen.Crear(Guid.NewGuid(), Guid.NewGuid(), datos).Error.Codigo;

    private static string[] Codigos(PatronUbicaciones patron) => SerieUbicaciones.Generar(patron).Valor.Select(u => u.Codigo!).ToArray();

    [Fact]
    public void Un_almacen_guarda_solo_lo_que_corresponde_a_su_tipo()
    {
        var (cliente, proveedor) = (Guid.NewGuid(), Guid.NewGuid());
        var datos = new DatosAlmacen(" ALM ", " Central ") { ClienteId = cliente, Matricula = "1234 bbc", Telefono = "950 12 34 56", Email = " almacen@ejemplo.es ", CentroCosteId = Guid.Empty };

        var propio = Nuevo(datos);
        (propio.Codigo, propio.Nombre, propio.ClienteId, propio.Matricula, propio.Email, propio.CentroCosteId).Should().Be(("ALM", "Central", null, null, "almacen@ejemplo.es", null));
        Nuevo(datos with { Tipo = TipoAlmacen.Deposito }).ClienteId.Should().Be(cliente);
        Nuevo(datos with { Tipo = TipoAlmacen.Movil }).Matricula.Should().Be("1234 BBC");
        var transito = Nuevo(datos with { Tipo = TipoAlmacen.Transito, SirveVentas = true });
        (transito.SirveVentas, transito.ParaVentas, transito.PuedeSerPrincipal).Should().Be((false, false, false));

        Fallo(datos with { Tipo = TipoAlmacen.Deposito, ProveedorId = proveedor }).Should().Be("almacen.dos_depositarios");
        Fallo(datos with { Tipo = (TipoAlmacen)9 }).Should().Be("almacen.tipo_invalido");
        Fallo(datos with { Codigo = " " }).Should().Be("almacen.codigo_vacio");
        Fallo(datos with { Nombre = null }).Should().Be("almacen.nombre_vacio");
        Fallo(datos with { Codigo = new string('A', 21) }).Should().Be("almacen.texto_largo");
        Fallo(datos with { Telefono = "hola" }).Should().Be("contacto.telefono_invalido");
        Fallo(datos with { Email = "no-es-un-correo" }).Should().Be("contacto.email_invalido");
    }

    [Fact]
    public void Si_un_dato_no_vale_la_ficha_se_queda_como_estaba()
    {
        var almacen = Nuevo(new DatosAlmacen("ALM", "Central") { Responsable = "Encargado" });

        almacen.Actualizar(new DatosAlmacen("OTRO", "Otro") { Email = "mal" }).EsFallo.Should().BeTrue();

        (almacen.Codigo, almacen.Nombre, almacen.Responsable).Should().Be(("ALM", "Central", "Encargado"));
    }

    [Fact]
    public void Bloquear_pide_el_motivo_y_guarda_desde_cuando()
    {
        var almacen = Nuevo(new DatosAlmacen("ALM", "Central"));

        almacen.Bloquear(" ", Hoy).Error.Codigo.Should().Be("almacen.motivo_vacio");
        almacen.Bloquear("Recuento anual", Hoy).EsCorrecto.Should().BeTrue();
        almacen.Bloquear("Recuento anual, segunda vuelta", Hoy.AddDays(3)).EsCorrecto.Should().BeTrue();
        (almacen.Bloqueado, almacen.MotivoBloqueo, almacen.BloqueadoDesde, almacen.PuedeSerPrincipal).Should().Be((true, "Recuento anual, segunda vuelta", Hoy, false));

        almacen.Desbloquear();
        (almacen.Bloqueado, almacen.MotivoBloqueo, almacen.BloqueadoDesde).Should().Be((false, null, null));
    }

    [Fact]
    public void Una_ubicacion_sin_nombre_se_llama_como_su_codigo_y_su_capacidad_no_es_negativa()
    {
        static Nucleo.Resultados.Resultado<Ubicacion> Crear(DatosUbicacion d) => Ubicacion.Crear(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), d);

        var u = Crear(new DatosUbicacion(" A-01 ") { CargaMaximaKg = 0m, VolumenM3 = 1.23456m }).Valor;
        (u.Codigo, u.Nombre, u.CargaMaximaKg, u.VolumenM3).Should().Be(("A-01", "A-01", null, 1.235m));

        Crear(new DatosUbicacion("A") { CargaMaximaKg = -1m }).Error.Codigo.Should().Be("ubicacion.capacidad_invalida");
        Crear(new DatosUbicacion("A") { OrdenPicking = -1 }).Error.Codigo.Should().Be("ubicacion.orden_invalido");
        Crear(new DatosUbicacion("A") { Tipo = 0 }).Error.Codigo.Should().Be("ubicacion.tipo_invalido");
        Crear(new DatosUbicacion(null)).Error.Codigo.Should().Be("ubicacion.codigo_vacio");
    }

    [Fact]
    public void Una_serie_da_de_alta_un_pasillo_entero_en_el_orden_en_que_se_recorre()
    {
        Codigos(new PatronUbicaciones(Pasillos: "A-B", Estanterias: "01-02", Alturas: "1, 3")).Should()
            .Equal("A-01-1", "A-01-3", "A-02-1", "A-02-3", "B-01-1", "B-01-3", "B-02-1", "B-02-3");
        Codigos(new PatronUbicaciones(Zona: "FRIO", Huecos: "9-11", Separador: ".")).Should().Equal("FRIO.9", "FRIO.10", "FRIO.11");
        Codigos(new PatronUbicaciones(Huecos: "009-011")).Should().Equal("009", "010", "011");

        var primera = SerieUbicaciones.Generar(new PatronUbicaciones("Z", "1-4, 7", "2")).Valor[4];
        (primera.Zona, primera.Pasillo, primera.Estanteria, primera.Altura, primera.Hueco).Should().Be(("Z", "7", "2", null, null));
    }

    [Theory]
    [InlineData("B-A", null, "-")]
    [InlineData("5-1", null, "-")]
    [InlineData("A-9", null, "-")]
    [InlineData("1-2-3", null, "-")]
    [InlineData(null, null, "-")]
    [InlineData("1-100", "1-100", "-")]
    [InlineData("1, 11", "1, 11", "")]
    [InlineData("1", "1", "----")]
    public void Una_serie_que_no_se_entiende_o_repite_codigos_no_vale(string? pasillos, string? estanterias, string separador) =>
        SerieUbicaciones.Generar(new PatronUbicaciones(null, pasillos, estanterias, Separador: separador)).Error.Codigo.Should().Be("ubicacion.serie_invalida");

    [Fact]
    public async Task Lo_bloqueado_y_lo_de_cuarentena_no_sale_solo_pero_a_mano_si()
    {
        var almacenes = new AlmacenesEnMemoria();
        var (central, taller, obras) = (almacenes.Nuevo("CENTRAL"), almacenes.Nuevo("TALLER", sirveVentas: false), almacenes.Nuevo("OBRAS"));
        obras.Bloquear("Obras", Hoy);
        var (buena, cuarentena, rota) = (almacenes.Ubicacion(central, "A-01"), almacenes.Ubicacion(central, "C-01", TipoUbicacion.Cuarentena), almacenes.Ubicacion(central, "R-01"));
        rota.Bloquear("Estante roto", Hoy);
        var sitios = new (Guid Almacen, Guid? Ubicacion)[] { (central.Id, buena.Id), (central.Id, null), (central.Id, cuarentena.Id), (central.Id, rota.Id), (taller.Id, null), (obras.Id, null) };

        var lugar = await new LugaresStock(almacenes).DeAsync(sitios);
        var huecos = sitios.Select(s => HuecoStock.En(lugar(s.Almacen, s.Ubicacion), s.Almacen, s.Ubicacion, null, null, 10m)).ToList();

        IEnumerable<Guid?> De(QueLotes que) => ReglaReparto.Repartir(huecos, 100m, new CriterioSalida(Hoy, que)).Select(t => t.Hueco.UbicacionId ?? (Guid?)t.Hueco.AlmacenId);
        De(QueLotes.ParaServir).Should().BeEquivalentTo(new Guid?[] { buena.Id, central.Id });
        De(QueLotes.SinCaducar).Should().BeEquivalentTo(new Guid?[] { buena.Id, central.Id, taller.Id }, "un taller gasta lo suyo en fabricar");
        De(QueLotes.Todos).Should().HaveCount(6);
        var fuera = ReglaReparto.Fuera(huecos, new CriterioSalida(Hoy, QueLotes.ParaServir));
        (fuera.Retenido, fuera.FueraDeVentas).Should().Be((30m, 10m));
        fuera.Nota.Should().Be("; hay 30 en sitios bloqueados o en cuarentena y 10 en almacenes que no sirven ventas, que no se sirven");
        lugar(central.Id, cuarentena.Id).Retenido.Should().Be("la ubicación C-01 es de cuarentena");
        new CriterioSalida(Hoy, QueLotes.ParaServir).ParaLotePedido().Sale(huecos[2]).Should().BeFalse("pedir el lote no lo saca de la cuarentena");
    }

    [Fact]
    public async Task Se_coge_antes_de_las_de_preparacion_y_por_su_orden()
    {
        var almacenes = new AlmacenesEnMemoria();
        var central = almacenes.Nuevo("CENTRAL");
        var ubicaciones = new[]
        {
            almacenes.Ubicacion(central, "Z-01"), almacenes.Ubicacion(central, "A-01"), almacenes.Ubicacion(central, "M-01", orden: 3),
            almacenes.Ubicacion(central, "P-02", TipoUbicacion.Picking, 1), almacenes.Ubicacion(central, "P-01", TipoUbicacion.Picking, 2),
        };

        var lugar = await new LugaresStock(almacenes).DeAsync(ubicaciones.Select(u => (central.Id, (Guid?)u.Id)).Append((central.Id, null)));
        var huecos = ubicaciones.Select(u => (Guid?)u.Id).Append(null).Select(u => HuecoStock.En(lugar(central.Id, u), central.Id, u, null, null, 1m));

        ReglaReparto.Repartir(huecos, 6m, new CriterioSalida(Hoy)).Select(t => t.Hueco.UbicacionCodigo).Should().Equal("P-02", "P-01", "M-01", "A-01", "Z-01", null);
    }

    [Fact]
    public void La_direccion_completa_la_provincia_por_el_codigo_postal() =>
        Nuevo(new DatosAlmacen("ALM", "Central") { Direccion = new Direccion("Calle Mayor 1", "04001", "Almería", null!, null!) }).Direccion.Provincia.Should().Be("Almería");
}
