using AlxorCore.Compras.Dominio;
using AlxorCore.Nucleo.Comun;
using FluentAssertions;
using Xunit;

namespace AlxorCore.Compras.Tests;

/// <summary>La petición de oferta: a quién se le pide, qué contesta cada uno y cuál es la mejor.</summary>
public sealed class PeticionOfertaTests
{
    private static readonly DateOnly Hoy = new(2026, 8, 21);
    private static readonly RelojFijo Reloj = new();
    private static readonly IReadOnlyDictionary<Guid, decimal> SinPedir = new Dictionary<Guid, decimal>();

    [Fact]
    public void Nace_en_borrador_con_sus_lineas_y_los_proveedores_a_los_que_se_dirige()
    {
        var p = Peticion([new(null, "  Film negro  ", 10m, "caja", 25m, 3.5m, Especificaciones: " 200 galgas "), new(null, "Transporte", 1m)], "Plásticos Sur", "Embalajes Norte");

        p.NumeroCompleto.Should().Be("PO2026/00007");
        p.Lineas.Select(l => (l.Orden, l.Descripcion, l.Especificaciones)).Should().Equal((1, "Film negro", "200 galgas"), (2, "Transporte", null));
        p.Ofertas.Select(o => (o.Orden, o.Nombre, o.Estado)).Should().Equal((1, "Plásticos Sur", EstadoOferta.SinEnviar), (2, "Embalajes Norte", EstadoOferta.SinEnviar));
        p.Situacion(SinPedir).Should().Be(SituacionPeticion.Borrador);
    }

    [Fact]
    public void No_admite_lineas_ni_proveedores_mal_escritos()
    {
        static string Lineas(params DatosLineaPeticion[] lineas) => Crear(new(), lineas, []).Error.Codigo;
        static string Proveedores(params DatosInvitado[] proveedores) => Crear(new(), [new(null, "Film", 1m)], proveedores).Error.Codigo;
        static string Cabecera(DatosPeticion datos) => Crear(datos, [new(null, "Film", 1m)], []).Error.Codigo;
        var (suyo, solicitada) = (Guid.NewGuid(), Guid.NewGuid());

        Lineas().Should().Be("peticion_oferta.sin_lineas");
        Lineas(new DatosLineaPeticion(null, " ", 1m)).Should().Be("peticion_oferta.descripcion_vacia");
        Lineas(new DatosLineaPeticion(null, "Film", 0m)).Should().Be("peticion_oferta.cantidad_invalida");
        Lineas(new(null, "Film", 1m, LineaSolicitudId: solicitada), new(null, "Film", 2m, LineaSolicitudId: solicitada)).Should().Be("peticion_oferta.linea_repetida");
        Proveedores(new(suyo, "Sur"), new(suyo, "Sur")).Should().Be("peticion_oferta.proveedor_repetido");
        Proveedores(new DatosInvitado(null, " ")).Should().Be("peticion_oferta.proveedor_invalido");
        Cabecera(new(FechaLimite: Hoy.AddDays(-1))).Should().Be("peticion_oferta.fecha_limite");
        Cabecera(new(FechaNecesaria: Hoy.AddDays(-1))).Should().Be("peticion_oferta.fecha_necesaria");
    }

    [Fact]
    public void La_situacion_sigue_a_los_envios_las_respuestas_y_los_pedidos()
    {
        var p = Peticion([new(null, "Film", 10m, "caja", 25m), new(null, "Cinta", 4m)], "Sur", "Norte");
        var (sur, norte, film, cinta) = (p.Ofertas[0].Id, p.Ofertas[1].Id, p.Lineas[0].Id, p.Lineas[1].Id);

        p.MarcarEnviada([sur], ViaEnvioPedido.Email, "ventas@sur.es", Reloj.AhoraUtc).EsCorrecto.Should().BeTrue();
        p.Situacion(SinPedir).Should().Be(SituacionPeticion.Enviada);
        p.RegistrarOferta(sur, Oferta(new DatosPrecioOferta(film, 90m)), false).EsCorrecto.Should().BeTrue();
        p.Situacion(SinPedir).Should().Be(SituacionPeticion.Enviada, "falta la respuesta del otro");
        p.Declinar(norte, "No lo fabrican", false).EsCorrecto.Should().BeTrue();
        p.Situacion(SinPedir).Should().Be(SituacionPeticion.Respondida);

        p.Situacion(new Dictionary<Guid, decimal> { [film] = 100m }).Should().Be(SituacionPeticion.AdjudicadaParcial);
        p.Lineas[0].Pendiente(100m).Should().Be(6m, "de las diez cajas de 25 se han pedido cuatro");
        p.Situacion(new Dictionary<Guid, decimal> { [film] = 250m, [cinta] = 4m }).Should().Be(SituacionPeticion.Adjudicada);

        p.Cerrar("Se queda así").EsCorrecto.Should().BeTrue();
        p.Situacion(new Dictionary<Guid, decimal> { [film] = 100m }).Should().Be(SituacionPeticion.Adjudicada);
        p.Situacion(SinPedir).Should().Be(SituacionPeticion.Cerrada);
        p.RegistrarOferta(sur, Oferta(new DatosPrecioOferta(film, 80m)), false).Error.Codigo.Should().Be("peticion_oferta.estado");
        p.Reabrir().EsCorrecto.Should().BeTrue();
        p.Anular(null, false).Error.Codigo.Should().Be("peticion_oferta.sin_motivo");
        p.Anular("Error", conPedidos: true).Error.Codigo.Should().Be("peticion_oferta.con_pedidos");
        p.Anular("Error", false).EsCorrecto.Should().BeTrue();
        p.Situacion(SinPedir).Should().Be(SituacionPeticion.Anulada);
        p.Reabrir().Error.Codigo.Should().Be("peticion_oferta.estado");
    }

    [Fact]
    public void Compara_los_precios_netos_en_euros_y_no_cuenta_las_ofertas_caducadas()
    {
        var p = Peticion([new(null, "Film", 10m)], "Sur", "US Films", "Barato");
        var film = p.Lineas[0].Id;

        p.RegistrarOferta(p.Ofertas[0].Id, Oferta(new DatosPrecioOferta(film, 100m, 10m, 5m)), false).EsCorrecto.Should().BeTrue();
        p.RegistrarOferta(p.Ofertas[1].Id, Oferta(new DatosPrecioOferta(film, 100m)) with { Moneda = new MonedaDocumento("USD", 0.8m, false) }, false).EsCorrecto.Should().BeTrue();
        p.RegistrarOferta(p.Ofertas[2].Id, Oferta(new DatosPrecioOferta(film, 50m)) with { ValidaHasta = Hoy.AddDays(3) }, false).EsCorrecto.Should().BeTrue();

        p.Ofertas.Select(o => o.NetoEnEuros(film)).Should().Equal(85.5m, 80m, 50m);
        p.MejorPrecio(film, Hoy).Should().Be(50m);
        p.MejorPrecio(film, Hoy.AddDays(4)).Should().Be(80m);
        p.MejorPrecio(Guid.NewGuid(), Hoy).Should().BeNull();
    }

    [Fact]
    public void Un_cambio_en_lo_que_se_pide_deja_atras_lo_que_se_mando()
    {
        var reloj = new RelojFijo();
        var p = Peticion([new(null, "Film", 10m, "caja")], "Sur");
        p.MarcarEnviada([p.Ofertas[0].Id], ViaEnvioPedido.Telefono, null, reloj.AhoraUtc);
        p.Desactualizada(p.Ofertas[0]).Should().BeFalse();

        var despues = new RelojFijo { AhoraUtc = reloj.AhoraUtc.AddHours(1) };
        var linea = new DatosLineaPeticion(null, "Film", 10m, "caja") { LineaId = p.Lineas[0].Id };
        var sur = new DatosInvitado(null, "Sur") { OfertaId = p.Ofertas[0].Id };
        p.Cambiar(new(NotasInternas: "Preguntar por el palé"), [linea], [sur], false, despues).EsCorrecto.Should().BeTrue();
        p.Desactualizada(p.Ofertas[0]).Should().BeFalse("las notas internas no se les mandan");
        p.Cambiar(new(), [linea with { Cantidad = 12m }], [sur], false, despues).EsCorrecto.Should().BeTrue();
        p.Desactualizada(p.Ofertas[0]).Should().BeTrue();
        p.Cambiar(new(), [linea], [sur], conPedidos: true, despues).Error.Codigo.Should().Be("peticion_oferta.con_pedidos");
    }

    [Fact]
    public void Al_quitar_una_linea_se_quitan_sus_precios_y_lo_ya_pedido_no_se_vuelve_a_ofertar()
    {
        var p = Peticion([new(null, "Film", 10m), new(null, "Cinta", 4m)], "Sur");
        var (sur, film, cinta) = (p.Ofertas[0].Id, p.Lineas[0].Id, p.Lineas[1].Id);
        p.RegistrarOferta(sur, Oferta(new DatosPrecioOferta(film, 9m), new DatosPrecioOferta(cinta, 2m)), false).EsCorrecto.Should().BeTrue();

        p.Cambiar(new(), [new(null, "Film", 10m) { LineaId = film }], [new(null, "Sur") { OfertaId = sur }], false, Reloj).EsCorrecto.Should().BeTrue();
        p.Ofertas[0].De(cinta).Should().BeNull();
        p.Ofertas[0].De(film).Should().NotBeNull();

        p.RegistrarOferta(sur, Oferta(new DatosPrecioOferta(film, 8m)), yaPedido: true).Error.Codigo.Should().Be("peticion_oferta.con_pedidos");
        p.QuitarRespuesta(sur, yaPedido: false).EsCorrecto.Should().BeTrue();
        p.Ofertas[0].Estado.Should().Be(EstadoOferta.SinEnviar, "no se le había mandado");
        p.NoSeAdjudica(film, sur)!.Codigo.Should().Be("peticion_oferta.sin_precio");
        p.NoSeAdjudica(film, Guid.NewGuid())!.Codigo.Should().Be("peticion_oferta.proveedor_desconocido");
        p.NoSeAdjudica(cinta, sur)!.Codigo.Should().Be("peticion_oferta.linea_desconocida");
    }

    [Fact]
    public void Una_oferta_necesita_al_menos_un_precio_valido()
    {
        var p = Peticion([new(null, "Film", 10m)], "Sur");
        var (sur, film) = (p.Ofertas[0].Id, p.Lineas[0].Id);
        string Error(DatosOferta datos) => p.RegistrarOferta(sur, datos, false).Error.Codigo;

        Error(Oferta()).Should().Be("peticion_oferta.sin_precios");
        Error(Oferta(new DatosPrecioOferta(film, -1m))).Should().Be("peticion_oferta.precio_invalido");
        Error(Oferta(new DatosPrecioOferta(film, 1m, 101m))).Should().Be("peticion_oferta.precio_invalido");
        Error(Oferta(new DatosPrecioOferta(Guid.NewGuid(), 1m))).Should().Be("peticion_oferta.linea_desconocida");
        Error(Oferta(new DatosPrecioOferta(film, 1m)) with { ValidaHasta = Hoy.AddDays(-1) }).Should().Be("peticion_oferta.validez");
    }

    private static DatosOferta Oferta(params DatosPrecioOferta[] precios) => new(Hoy, MonedaDocumento.Euro, precios);

    private static PeticionOferta Peticion(IReadOnlyList<DatosLineaPeticion> lineas, params string[] proveedores) => Crear(new(), lineas, proveedores.Select(n => new DatosInvitado(null, n)).ToList()).Valor;

    private static Nucleo.Resultados.Resultado<PeticionOferta> Crear(DatosPeticion datos, IReadOnlyList<DatosLineaPeticion> lineas, IReadOnlyList<DatosInvitado> proveedores) =>
        PeticionOferta.Crear(Guid.NewGuid(), Hoy, null, 7, datos, lineas, proveedores, Reloj);
}
