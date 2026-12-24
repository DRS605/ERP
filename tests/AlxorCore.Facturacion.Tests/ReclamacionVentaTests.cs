using AlxorCore.Facturacion.Aplicacion;
using AlxorCore.Facturacion.Dominio;
using AlxorCore.Nucleo.Comun;
using AlxorCore.Nucleo.Resultados;
using FluentAssertions;
using Xunit;

namespace AlxorCore.Facturacion.Tests;

/// <summary>V3e: lo que reclama un cliente, qué se le contesta y cómo se le compensa.</summary>
public class ReclamacionVentaTests
{
    private static readonly DateOnly Fecha = new(2026, 3, 10);
    private static readonly DateTimeOffset Ahora = new(2026, 3, 10, 9, 30, 0, TimeSpan.Zero);
    private static readonly Autor Ana = new(Guid.NewGuid(), "Ana");
    private static readonly Autor Luis = new(Guid.NewGuid(), "Luis");
    private static readonly MotivoIncidencia Roto = MotivoIncidencia.Crear(Guid.NewGuid(), new("ROTURA", "Roto en el transporte", ParaReclamaciones: true)).Valor;
    private static readonly MotivoIncidencia Precio = MotivoIncidencia.Crear(Guid.NewGuid(), new("PRECIO", "No está de acuerdo con el precio", ParaDevoluciones: false, ParaReclamaciones: true)).Valor;

    private static NuevaLineaReclamacion Linea(decimal cantidad, decimal vendida = 10m, decimal? precio = 2m, decimal descuento = 0m, decimal? importe = null, bool mercancia = true, string? lote = null) =>
        new(Guid.NewGuid(), Guid.NewGuid(), "AV2026/00001", new DateOnly(2026, 3, 1), null, null, null, null, Guid.NewGuid(), "Tomate", null, mercancia, cantidad, vendida, precio, descuento, "IVA21", lote, importe);

    private static ReclamacionVenta Nueva(params NuevaLineaReclamacion[] lineas) => Nueva(Guid.NewGuid(), lineas);

    private static ReclamacionVenta Nueva(Guid? cliente, params NuevaLineaReclamacion[] lineas)
    {
        var r = ReclamacionVenta.Crear(Guid.NewGuid(), cliente, "Bar La Plaza", Fecha, "RC", 4, Roto, "  Han llegado rotos.  ", CanalReclamacion.Telefono, Ana, Ahora).Valor;
        r.CambiarLineas(lineas, MonedaDocumento.Euro, null, null).EsCorrecto.Should().BeTrue();
        return r;
    }

    private static ReclamacionVenta Resuelta(CompensacionReclamacion compensacion, decimal cantidad = 0m, decimal importe = 0m, decimal reclama = 4m)
    {
        var r = Nueva(Linea(reclama));
        r.Resolver(true, "Tiene razón.", [new(r.Lineas[0].Id, compensacion, cantidad, importe)], Fecha.AddDays(2), Luis, Ahora).EsCorrecto.Should().BeTrue();
        return r;
    }

    private static Resultado Compensar(ReclamacionVenta r, DocumentoCompensacion documento, Guid id, decimal cantidad = 0m, decimal importe = 0m) =>
        r.Compensar(documento, id, "DOC-1", Fecha, [new(r.Lineas[0].Id, cantidad, importe)], Ana, Ahora);

    private static string Codigo(Resultado r) => r.EsFallo ? r.Error.Codigo : "";

    [Fact]
    public void Nace_abierta_con_su_numero_lo_que_reclama_y_quien_la_apunto()
    {
        var r = Nueva(Linea(4m, descuento: 10m), Linea(1m, importe: 1.50m));

        (r.NumeroCompleto, r.Estado, r.Descripcion, r.SinResolver, r.Reclamado, r.Reconocido, r.PorCompensar).Should().Be(("RC2026/00004", EstadoReclamacionVenta.Abierta, "Han llegado rotos.", true, 8.70m, 0m, 0m));
        r.Lineas.Select(l => (l.Orden, l.ImporteReclamado, l.BaseVendida, l.Compensacion)).Should().Equal((1, 7.20m, 18m, null), (2, 1.50m, 20m, null));
        r.Apuntes.Select(a => (a.Texto, a.Usuario, a.Automatico)).Should().Equal(("La da de alta.", "Ana", true));
    }

    [Fact]
    public void Hay_que_decir_que_ha_pasado_y_no_se_reclama_mas_de_lo_que_se_vendio()
    {
        Codigo(ReclamacionVenta.Crear(Guid.NewGuid(), null, "x", Fecha, "RC", 1, Roto, " ", CanalReclamacion.Correo, Ana, Ahora)).Should().Be("reclamacion.sin_descripcion");
        Codigo(ReclamacionVenta.Crear(Guid.NewGuid(), null, "x", Fecha, "RC", 1, Roto, "Algo", (CanalReclamacion)99, Ana, Ahora)).Should().Be("reclamacion.canal");

        var r = Nueva(Linea(1m));
        Codigo(r.CambiarLineas([Linea(0m)], MonedaDocumento.Euro, null, null)).Should().Be("reclamacion.cantidad");
        Codigo(r.CambiarLineas([Linea(10.5m)], MonedaDocumento.Euro, null, null)).Should().Be("reclamacion.cantidad");
        Codigo(r.CambiarLineas([Linea(1m, importe: 20.01m)], MonedaDocumento.Euro, null, null)).Should().Be("reclamacion.importe");
        Codigo(r.CambiarLineas([Linea(1m, precio: null, importe: 1m)], MonedaDocumento.Euro, null, null)).Should().Be("reclamacion.importe");
        Codigo(r.CambiarLineas([Linea(1m, lote: new string('x', 81))], MonedaDocumento.Euro, null, null)).Should().Be("reclamacion.lote");
        r.Lineas.Should().ContainSingle("lo que no vale no cambia nada");

        // Puede reclamar más de lo que valen esas unidades, pero no más de lo que costó la línea.
        r.CambiarLineas([Linea(1m, importe: 20m)], MonedaDocumento.Euro, null, null).EsCorrecto.Should().BeTrue();
        Codigo(r.EstablecerPlazo(Fecha.AddDays(-1))).Should().Be("reclamacion.plazo");
    }

    [Fact]
    public void El_plazo_se_pasa_si_no_se_le_contesta_a_tiempo()
    {
        var r = Nueva(Linea(1m));
        r.Vencida(Fecha.AddYears(1)).Should().BeFalse("no tiene plazo");
        r.EstablecerPlazo(Fecha.AddDays(15)).EsCorrecto.Should().BeTrue();
        (r.Vencida(Fecha.AddDays(15)), r.Vencida(Fecha.AddDays(16))).Should().Be((false, true));
        r.Resolver(false, "No.", [], Fecha.AddDays(3), Ana, Ahora);
        r.Vencida(Fecha.AddDays(16)).Should().BeFalse("ya se le ha contestado");
    }

    [Fact]
    public void El_seguimiento_dice_quien_ha_hecho_cada_cosa()
    {
        var r = Nueva(Linea(1m));
        (r.Asignar(Luis, Ana, Ahora), r.Asignar(Luis, Ana, Ahora)).Should().Be((true, false));
        r.Estudiar(Luis, Ahora).EsCorrecto.Should().BeTrue();
        Codigo(r.Estudiar(Luis, Ahora)).Should().Be("reclamacion.no_abierta");
        r.Anotar(" Hablo con el almacén. ", Luis, Ahora).EsCorrecto.Should().BeTrue();
        Codigo(r.Anotar(" ", Luis, Ahora)).Should().Be("reclamacion.apunte_vacio");
        Codigo(r.Anotar(new string('x', 1001), Luis, Ahora)).Should().Be("reclamacion.apunte_largo");
        r.Asignar(null, Ana, Ahora).Should().BeFalse("no hay a quién avisar");

        // Lo último, lo primero.
        r.Apuntes.Select(a => (a.Texto, a.Usuario, a.Automatico)).Should().Equal(("La deja sin responsable.", "Ana", true), ("Hablo con el almacén.", "Luis", false), ("Empieza a mirarla.", "Luis", true),
            ("Pasa a llevarla Luis.", "Ana", true), ("La da de alta.", "Ana", true));
        (r.ResponsableId, r.ResponsableNombre).Should().Be((null, null));
    }

    [Fact]
    public void Si_se_rechaza_no_hay_nada_que_compensar_y_ya_no_se_cambia()
    {
        var r = Nueva(Linea(4m));
        Codigo(r.Resolver(false, "", [], Fecha, Ana, Ahora)).Should().Be("reclamacion.sin_respuesta");
        r.Resolver(false, "Se comprobó al entregarlo.", [new(Guid.NewGuid(), CompensacionReclamacion.Abono, 0m, 5m)], Fecha.AddDays(1), Ana, Ahora).EsCorrecto.Should().BeTrue();

        (r.Estado, r.Resolucion, r.FechaResolucion, r.ResueltaPor, r.PorCompensar).Should().Be((EstadoReclamacionVenta.Rechazada, ResolucionReclamacion.Rechazada, Fecha.AddDays(1), "Ana", 0m));
        Codigo(r.PuedeCompensarse()).Should().Be("reclamacion.nada_que_compensar");
        Codigo(r.CambiarLineas([Linea(1m)], MonedaDocumento.Euro, null, null)).Should().Be("reclamacion.resuelta");
        Codigo(r.Contar(Precio, "Otra cosa", CanalReclamacion.Correo)).Should().Be("reclamacion.resuelta");
        r.Contar(Roto, r.Descripcion, r.Canal).EsCorrecto.Should().BeTrue("no cambia nada");
        Codigo(r.Resolver(true, "Bueno, sí", [], Fecha, Ana, Ahora)).Should().Be("reclamacion.resuelta");

        // Se vuelve sobre ella y se le contesta otra cosa.
        r.Reabrir(Ana, Ahora).EsCorrecto.Should().BeTrue();
        (r.Estado, r.Resolucion, r.Respuesta, r.Lineas[0].Compensacion).Should().Be((EstadoReclamacionVenta.EnEstudio, null, null, null));
        Codigo(r.Reabrir(Ana, Ahora)).Should().Be("reclamacion.no_cerrada");
    }

    [Fact]
    public void Lo_que_se_le_reconoce_depende_de_lo_que_se_vendio()
    {
        var (sinPrecio, portes) = (Linea(1m, precio: null), Linea(1m, vendida: 1m, precio: 15m, mercancia: false));
        var r = Nueva(Linea(4m), sinPrecio, portes);
        string Intentar(int linea, CompensacionReclamacion como, decimal cantidad = 0m, decimal importe = 0m) => Codigo(r.Resolver(true, "Sí", [new(r.Lineas[linea].Id, como, cantidad, importe)], Fecha, Ana, Ahora));

        Intentar(0, CompensacionReclamacion.Reposicion, 5m).Should().Be("reclamacion.cantidad");
        Intentar(0, CompensacionReclamacion.Devolucion).Should().Be("reclamacion.cantidad");
        Intentar(0, CompensacionReclamacion.Abono, importe: 20.01m).Should().Be("reclamacion.importe");
        Intentar(0, CompensacionReclamacion.Abono).Should().Be("reclamacion.importe");
        Intentar(1, CompensacionReclamacion.Abono, importe: 1m).Should().Be("reclamacion.sin_precio");
        Intentar(2, CompensacionReclamacion.Reposicion, 1m).Should().Be("reclamacion.no_es_mercancia");
        Intentar(0, (CompensacionReclamacion)9).Should().Be("reclamacion.compensacion");
        Codigo(r.Resolver(true, "Sí", [new(Guid.NewGuid(), CompensacionReclamacion.Nada)], Fecha, Ana, Ahora)).Should().Be("reclamacion.linea_desconocida");
        r.Estado.Should().Be(EstadoReclamacionVenta.Abierta, "ninguna de esas respuestas vale");

        Intentar(2, CompensacionReclamacion.Abono, importe: 15m).Should().Be("");
        (r.Resolucion, r.Reconocido, r.PorCompensar, r.Lineas[0].Compensacion).Should().Be((ResolucionReclamacion.EnParte, 15m, 15m, CompensacionReclamacion.Nada));

        var ticket = Nueva((Guid?)null, Linea(1m));
        Codigo(ticket.Resolver(true, "Sí", [new(ticket.Lineas[0].Id, CompensacionReclamacion.Reposicion, 1m)], Fecha, Ana, Ahora)).Should().Be("reclamacion.sin_cliente");
    }

    [Theory]
    [InlineData(CompensacionReclamacion.Reposicion, 4, 0, ResolucionReclamacion.Aceptada, 8)]
    [InlineData(CompensacionReclamacion.Devolucion, 3, 0, ResolucionReclamacion.EnParte, 6)]
    [InlineData(CompensacionReclamacion.Abono, 0, 8, ResolucionReclamacion.Aceptada, 8)]
    [InlineData(CompensacionReclamacion.Abono, 0, 7.99, ResolucionReclamacion.EnParte, 7.99)]
    [InlineData(CompensacionReclamacion.Nada, 0, 0, ResolucionReclamacion.Aceptada, 0)]
    public void Se_acepta_entera_o_en_parte_segun_lo_que_se_le_reconoce(CompensacionReclamacion como, double cantidad, double importe, ResolucionReclamacion esperada, double reconocido)
    {
        var r = Resuelta(como, (decimal)cantidad, (decimal)importe);
        (r.Resolucion, r.Reconocido, r.Estado).Should().Be((esperada, (decimal)reconocido, como is CompensacionReclamacion.Nada ? EstadoReclamacionVenta.Cerrada : EstadoReclamacionVenta.PorCompensar));
    }

    [Fact]
    public void Se_cierra_cuando_se_le_ha_compensado_todo_con_uno_o_con_varios_documentos()
    {
        var r = Resuelta(CompensacionReclamacion.Abono, importe: 8m);
        Codigo(Compensar(r, DocumentoCompensacion.Reposicion, Guid.NewGuid(), cantidad: 1m)).Should().Be("reclamacion.compensa_de_mas", "se decidió abonarle, no reponerle");
        Codigo(Compensar(r, DocumentoCompensacion.Rectificativa, Guid.NewGuid(), importe: 8.01m)).Should().Be("reclamacion.compensa_de_mas");
        Codigo(r.Compensar(DocumentoCompensacion.Rectificativa, Guid.NewGuid(), "R", Fecha, [], Ana, Ahora)).Should().Be("reclamacion.nada_que_compensar");

        Compensar(r, DocumentoCompensacion.Rectificativa, Guid.NewGuid(), importe: 5m).EsCorrecto.Should().BeTrue();
        (r.Estado, r.PorCompensar).Should().Be((EstadoReclamacionVenta.PorCompensar, 3m));
        Compensar(r, DocumentoCompensacion.AbonoEnAlbaran, Guid.NewGuid(), importe: 3m).EsCorrecto.Should().BeTrue();
        (r.Estado, r.PorCompensar).Should().Be((EstadoReclamacionVenta.Cerrada, 0m));
        Codigo(Compensar(r, DocumentoCompensacion.Rectificativa, Guid.NewGuid(), importe: 1m)).Should().Be("reclamacion.nada_que_compensar");
        Codigo(r.Anular("Error", Ana, Ahora)).Should().Be("reclamacion.compensada");
        Codigo(r.Reabrir(Ana, Ahora)).Should().Be("reclamacion.no_cerrada");
        r.Apuntes.Select(a => a.Texto).Should().Contain(t => t.StartsWith("Le abona 5,00", StringComparison.Ordinal));
    }

    [Fact]
    public void Si_se_anula_el_documento_vuelve_a_faltar()
    {
        var (r, albaran) = (Resuelta(CompensacionReclamacion.Reposicion, 4m), Guid.NewGuid());
        Compensar(r, DocumentoCompensacion.Reposicion, albaran, cantidad: 4m).EsCorrecto.Should().BeTrue();
        r.Estado.Should().Be(EstadoReclamacionVenta.Cerrada);

        var apuntes = r.Apuntes.Count;
        r.QuitarCompensacion(Guid.NewGuid(), Ana, Ahora);
        r.Apuntes.Should().HaveCount(apuntes, "ese documento no compensaba nada");
        r.QuitarCompensacion(albaran, Ana, Ahora);
        (r.Estado, r.PorCompensar, r.Lineas[0].CantidadPendiente, r.Compensaciones.Count).Should().Be((EstadoReclamacionVenta.PorCompensar, 8m, 4m, 0));
    }

    [Fact]
    public void Una_devolucion_que_cambia_compensa_lo_que_lleva_ahora()
    {
        var (r, dv) = (Resuelta(CompensacionReclamacion.Devolucion, 4m), Guid.NewGuid());
        Resultado Cambiar(decimal cantidad) => r.CambiarCompensacion(DocumentoCompensacion.Devolucion, dv, "DV-1", Fecha, cantidad == 0m ? [] : [new(r.Lineas[0].Id, cantidad, cantidad * 2m)], Ana, Ahora);
        Compensar(r, DocumentoCompensacion.Devolucion, dv, cantidad: 4m, importe: 8m).EsCorrecto.Should().BeTrue();
        var apuntes = r.Apuntes.Count;

        Cambiar(4m).EsCorrecto.Should().BeTrue();
        r.Apuntes.Should().HaveCount(apuntes, "es lo mismo");
        Codigo(Cambiar(5m)).Should().Be("reclamacion.compensa_de_mas");
        (r.Estado, r.Lineas[0].CantidadCompensada).Should().Be((EstadoReclamacionVenta.Cerrada, 4m));
        Cambiar(1m).EsCorrecto.Should().BeTrue();
        (r.Estado, r.Lineas[0].CantidadPendiente).Should().Be((EstadoReclamacionVenta.PorCompensar, 3m));
        Cambiar(0m).EsCorrecto.Should().BeTrue();
        (r.Lineas[0].CantidadPendiente, r.Compensaciones.Count).Should().Be((4m, 0));
    }

    [Fact]
    public void Se_puede_cerrar_sin_compensar_lo_que_falta_y_volver_a_abrirla()
    {
        var r = Resuelta(CompensacionReclamacion.Abono, importe: 8m);
        Codigo(r.CerrarSinCompensar(null, Ana, Ahora)).Should().Be("reclamacion.sin_motivo");
        var factura = Guid.NewGuid();
        Compensar(r, DocumentoCompensacion.Rectificativa, factura, importe: 5m);
        r.CerrarSinCompensar("Se conforma con eso.", Ana, Ahora).EsCorrecto.Should().BeTrue();
        (r.Estado, r.MotivoCierre).Should().Be((EstadoReclamacionVenta.Cerrada, "Se conforma con eso."));

        // Lo decidido sigue: se reabre para compensar lo que se dejó.
        r.Reabrir(Ana, Ahora).EsCorrecto.Should().BeTrue();
        (r.Estado, r.PorCompensar, r.Resolucion, r.MotivoCierre).Should().Be((EstadoReclamacionVenta.PorCompensar, 3m, ResolucionReclamacion.Aceptada, null));
        r.QuitarCompensacion(factura, Ana, Ahora);
        r.PorCompensar.Should().Be(8m);
    }

    [Fact]
    public void Anularla_pide_un_motivo_y_ya_no_se_toca()
    {
        var r = Nueva(Linea(1m));
        Codigo(r.Anular(" ", Ana, Ahora)).Should().Be("reclamacion.sin_motivo");
        r.Anular("Era de otro cliente", Ana, Ahora).EsCorrecto.Should().BeTrue();
        (r.Estado, r.MotivoCierre, r.CerradaEn).Should().Be((EstadoReclamacionVenta.Anulada, "Era de otro cliente", Ahora));
        foreach (var no in new[] { r.Anular("x", Ana, Ahora), r.Reabrir(Ana, Ahora), r.PuedeCompensarse(), r.Resolver(true, "x", [], Fecha, Ana, Ahora) })
        {
            Codigo(no).Should().Be("reclamacion.anulada");
        }
    }

    [Fact]
    public void Un_fichero_se_reconoce_por_lo_que_lleva_y_no_por_su_nombre()
    {
        AdjuntoReclamacion.TipoDe([0xFF, 0xD8, 0xFF, 0xE0]).Should().Be("image/jpeg");
        AdjuntoReclamacion.TipoDe([0x89, 0x50, 0x4E, 0x47, 0x0D]).Should().Be("image/png");
        AdjuntoReclamacion.TipoDe("RIFF0000WEBPVP8 "u8).Should().Be("image/webp");
        AdjuntoReclamacion.TipoDe("%PDF-1.7"u8).Should().Be("application/pdf");
        AdjuntoReclamacion.TipoDe("<html>"u8).Should().BeNull();
        AdjuntoReclamacion.TipoDe("RIFF"u8).Should().BeNull();
        AdjuntoReclamacion.TipoDe([]).Should().BeNull();

        var r = Nueva(Linea(1m));
        (Codigo(r.EstablecerAdjuntos(10)), Codigo(r.EstablecerAdjuntos(11)), r.NumeroAdjuntos).Should().Be(("", "reclamacion.adjuntos", 10));
    }

    [Theory]
    [InlineData(null, "reclamacion.adjunto_vacio")]
    [InlineData("no es base64", "reclamacion.adjunto_invalido")]
    [InlineData("PGh0bWw+", "reclamacion.adjunto_formato")]
    [InlineData("data:image/png;base64,iVBORw0KGgo=", "")]
    [InlineData("JVBERi0xLjc=", "")]
    public void Un_fichero_llega_en_base64_con_o_sin_su_tipo(string? contenido, string codigo) => Codigo(GestionReclamaciones.Decodificar(contenido)).Should().Be(codigo);

    [Fact]
    public void Un_fichero_de_mas_de_cinco_megas_no_entra() =>
        Codigo(GestionReclamaciones.Decodificar(new string('A', (AdjuntoReclamacion.TamanoMaximo / 3 * 4) + 100))).Should().Be("reclamacion.adjunto_grande");

    [Fact]
    public void Los_motivos_dicen_como_se_suele_compensar_a_quien_reclama_por_ellos()
    {
        var falta = MotivoIncidencia.Habituales.Single(m => m.Codigo == "FALTA");
        (falta.EsFalta, falta.Compensacion, falta.ParaDevoluciones).Should().Be((true, CompensacionReclamacion.Reposicion, false));
        var soloDevolver = MotivoIncidencia.Crear(Guid.NewGuid(), new("X", "X", EsFalta: true, Compensacion: CompensacionReclamacion.Abono)).Valor;
        (soloDevolver.EsFalta, soloDevolver.Compensacion).Should().Be((false, null), "no es para reclamaciones");
        MotivoIncidencia.Crear(Guid.NewGuid(), new("X", "X", ParaReclamaciones: true, Compensacion: (CompensacionReclamacion)9)).Error.Codigo.Should().Be("motivo_incidencia.compensacion_no_valida");
    }
}
