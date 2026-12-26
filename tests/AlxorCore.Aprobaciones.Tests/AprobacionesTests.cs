using AlxorCore.Aprobaciones.Dominio;
using AlxorCore.Nucleo.Aplicacion;
using AlxorCore.Nucleo.Comun;
using AlxorCore.Nucleo.Tiempo;
using FluentAssertions;
using Xunit;

namespace AlxorCore.Aprobaciones.Tests;

internal sealed class RelojFijo : IReloj
{
    public DateTimeOffset AhoraUtc { get; init; } = new(2026, 1, 1, 12, 0, 0, TimeSpan.Zero);
}

public class ReglaAprobacionTests
{
    private static readonly RelojFijo Reloj = new();

    private static ReglaAprobacion Regla(params NivelAprobacion[] niveles) => ReglaAprobacion.Crear(Guid.NewGuid(), "Factura", null, niveles, activa: true, Reloj).Valor;

    [Fact]
    public void Regla_activa_exige_a_partir_del_umbral()
    {
        var r = Regla(NivelAprobacion.Abierto(1000m));
        r.Requiere(999.99m).Should().BeFalse();
        r.Requiere(1000m).Should().BeTrue();   // ≥ umbral
        r.Requiere(5000m).Should().BeTrue();
    }

    [Fact]
    public void Regla_inactiva_no_exige()
    {
        var r = ReglaAprobacion.Crear(Guid.NewGuid(), "Factura", null, [NivelAprobacion.Abierto(0m)], activa: false, Reloj).Valor;
        r.Requiere(1_000_000m).Should().BeFalse();
    }

    [Theory]
    [InlineData("PedidoCompra", "Pedido")]
    [InlineData("pedidocompra", "Pedido")]
    [InlineData(" gasto ", "Gasto")]
    public void El_tipo_se_guarda_como_lo_llama_su_modulo(string escrito, string guardado) =>
        ReglaAprobacion.Crear(Guid.NewGuid(), escrito, null, [NivelAprobacion.Abierto(100m)], true, Reloj).Valor.TipoDocumento.Should().Be(guardado);

    [Fact]
    public void Rechaza_tipos_que_no_pasan_por_aprobacion_y_niveles_sin_sentido()
    {
        string Codigo(string tipo, params NivelAprobacion[] niveles) => ReglaAprobacion.Crear(Guid.NewGuid(), tipo, null, niveles, true, Reloj).Error.Codigo;
        Codigo("  ", NivelAprobacion.Abierto(100m)).Should().Be("aprobacion.tipo_vacio");
        Codigo("Pago", NivelAprobacion.Abierto(100m)).Should().Be("aprobacion.tipo_desconocido");
        Codigo("Factura", NivelAprobacion.Abierto(-1m)).Should().Be("aprobacion.umbral_negativo");
        Codigo("Factura").Should().Be("aprobacion.niveles");
        Codigo("Factura", NivelAprobacion.Abierto(500m), NivelAprobacion.Abierto(100m)).Should().Be("aprobacion.niveles_orden");
    }

    [Fact]
    public void Pide_las_firmas_de_todos_los_niveles_que_alcanza_el_importe()
    {
        var jefe = Guid.NewGuid();
        var r = Regla(new NivelAprobacion(500m, [jefe, jefe, Guid.Empty]) { Nombre = " Compras " }, NivelAprobacion.Abierto(500m), new NivelAprobacion(5000m, []) { Nombre = "Dirección" });
        r.UmbralImporte.Should().Be(500m);
        r.Pasos(499m).Should().BeEmpty();
        r.Pasos(500m).Select(p => (p.Nivel, p.Nombre)).Should().Equal((1, "Compras"), (2, null));
        r.Pasos(5000m).Select(p => p.Nombre).Should().Equal("Compras", null, "Dirección");
        r.Pasos(500m)[0].Aprobadores.Should().Equal(jefe);
    }
}

public class SolicitudAprobacionTests
{
    private static readonly RelojFijo Reloj = new();
    private static readonly Autor Ana = new(Guid.NewGuid(), "Ana"), Luis = new(Guid.NewGuid(), "Luis"), Marta = new(Guid.NewGuid(), "Marta"), Pide = new(Guid.NewGuid(), "Pedro");
    private static readonly PlantillaAprobadores Todos = new([Ana.Id!.Value, Luis.Id!.Value, Marta.Id!.Value, Pide.Id!.Value], []);

    private static PasoAprobacion Paso(int nivel, params Autor[] quienes) => new(nivel, null, quienes.Select(q => q.Id!.Value).ToList());

    private static SolicitudAprobacion Solicitud(params PasoAprobacion[] pasos) =>
        SolicitudAprobacion.Crear(Guid.NewGuid(), new DocumentoPorAprobar("Factura", 5000m), Guid.NewGuid(), "2026/00042 · ACME", pasos, Pide, Reloj).Valor;

    [Fact]
    public void Un_aprobador_distinto_puede_aprobar()
    {
        var s = Solicitud();
        s.Aprobar(Ana, Todos, " Conforme ", Reloj).EsCorrecto.Should().BeTrue();
        s.Estado.Should().Be(EstadoAprobacion.Aprobada);
        s.AprobadorUsuarioId.Should().Be(Ana.Id);
        s.ResueltaEn.Should().NotBeNull();
        s.Pasos.Should().ContainSingle().Which.Firma.Should().Be(new FirmaAprobacion(Ana.Id!.Value, "Ana", true, Reloj.AhoraUtc) { Comentario = "Conforme" });
        s.EventosDominio.Should().ContainSingle().Which.Should().BeOfType<SolicitudResuelta>();
    }

    [Fact]
    public void Segregacion_de_funciones_el_solicitante_no_puede_aprobar_ni_rechazar()
    {
        var s = Solicitud(Paso(1, Pide, Ana));
        s.Aprobar(Pide, Todos, null, Reloj).Error.Codigo.Should().Be("aprobacion.segregacion");
        s.Rechazar(Pide, Todos, "no", Reloj).Error.Codigo.Should().Be("aprobacion.segregacion");
        s.Estado.Should().Be(EstadoAprobacion.Pendiente);
    }

    [Fact]
    public void Cada_nivel_lo_firma_quien_esta_designado_y_en_su_orden()
    {
        var s = Solicitud(Paso(1, Ana), Paso(2, Luis));
        s.Aprobar(Luis, Todos, null, Reloj).Error.Codigo.Should().Be("aprobacion.no_designado");
        s.Aprobar(Ana, Todos, null, Reloj).EsCorrecto.Should().BeTrue();
        s.Estado.Should().Be(EstadoAprobacion.Pendiente);
        s.PasoActual!.Nivel.Should().Be(2);
        s.Aprobar(Ana, Todos, null, Reloj).Error.Codigo.Should().Be("aprobacion.ya_firmada");
        s.Aprobar(Luis, Todos, null, Reloj).EsCorrecto.Should().BeTrue();
        s.Estado.Should().Be(EstadoAprobacion.Aprobada);
        s.Pasos.Select(p => p.Firma!.Nombre).Should().Equal("Ana", "Luis");
    }

    [Fact]
    public void Quien_esta_designado_en_varios_niveles_firma_una_vez()
    {
        var s = Solicitud(Paso(1, Ana), Paso(2, Ana, Marta), Paso(3, Luis), Paso(4, Ana));
        s.Aprobar(Ana, Todos, "Visto", Reloj).EsCorrecto.Should().BeTrue();
        s.PasoActual!.Nivel.Should().Be(3);
        s.Aprobar(Luis, Todos, null, Reloj).EsCorrecto.Should().BeTrue();
        s.Estado.Should().Be(EstadoAprobacion.Aprobada);
        s.Pasos.Select(p => (p.Firma!.Nombre, p.Firma.Comentario)).Should().Equal(("Ana", "Visto"), ("Ana", null), ("Luis", null), ("Ana", null));
    }

    [Fact]
    public void Dos_niveles_abiertos_piden_dos_personas_distintas_si_las_hay()
    {
        var s = Solicitud(Paso(1), Paso(2));
        s.Aprobar(Ana, Todos, null, Reloj).EsCorrecto.Should().BeTrue();
        s.Aprobar(Ana, Todos, null, Reloj).Error.Codigo.Should().Be("aprobacion.ya_firmada");
        s.Aprobar(Luis, Todos, null, Reloj).EsCorrecto.Should().BeTrue();

        var solos = new PlantillaAprobadores([Ana.Id!.Value, Pide.Id!.Value], []);
        var otra = Solicitud(Paso(1), Paso(2));
        otra.Aprobar(Ana, solos, null, Reloj).EsCorrecto.Should().BeTrue();
        otra.Estado.Should().Be(EstadoAprobacion.Pendiente);
        otra.Aprobar(Ana, solos, null, Reloj).EsCorrecto.Should().BeTrue();
        otra.Estado.Should().Be(EstadoAprobacion.Aprobada);
    }

    [Fact]
    public void Si_los_designados_no_pueden_firmar_lo_hace_otro_con_permiso()
    {
        // Luis ya no tiene permiso, y Pedro es quien la pide.
        var sinLuis = new PlantillaAprobadores([Ana.Id!.Value, Marta.Id!.Value, Pide.Id!.Value], []);
        var s = Solicitud(Paso(1, Luis, Pide));
        sinLuis.Para(s, s.PasoActual!).Should().BeEquivalentTo(new[] { (Ana.Id!.Value, (Guid?)null), (Marta.Id!.Value, null) });
        s.Aprobar(Marta, sinLuis, null, Reloj).EsCorrecto.Should().BeTrue();
    }

    [Fact]
    public void El_sustituto_firma_en_nombre_del_aprobador()
    {
        var plantilla = Todos with { Sustituciones = [(Ana.Id!.Value, Marta.Id!.Value), (Luis.Id!.Value, Pide.Id!.Value)] };
        var s = Solicitud(Paso(1, Ana), Paso(2, Luis), Paso(3, Ana));
        s.Aprobar(Marta, plantilla, null, Reloj).EsCorrecto.Should().BeTrue();
        s.Pasos[0].Firma!.EnNombreDe.Should().Be(Ana.Id);
        // El sustituto de Luis es quien la pide: no puede firmarla.
        plantilla.Para(s, s.PasoActual!).Should().Equal((Luis.Id!.Value, null));
        s.Aprobar(Luis, plantilla, null, Reloj).EsCorrecto.Should().BeTrue();
        s.Estado.Should().Be(EstadoAprobacion.Aprobada);
        s.Pasos[2].Firma!.EnNombreDe.Should().Be(Ana.Id);
    }

    [Fact]
    public void No_se_puede_resolver_dos_veces()
    {
        var s = Solicitud();
        s.Aprobar(Ana, Todos, null, Reloj).EsCorrecto.Should().BeTrue();
        s.Aprobar(Luis, Todos, null, Reloj).Error.Codigo.Should().Be("aprobacion.ya_resuelta");
        s.Rechazar(Luis, Todos, "tarde", Reloj).Error.Codigo.Should().Be("aprobacion.ya_resuelta");
    }

    [Fact]
    public void Rechazar_pide_el_motivo_y_lo_guarda()
    {
        var s = Solicitud(Paso(1), Paso(2));
        s.Rechazar(Ana, Todos, " ", Reloj).Error.Codigo.Should().Be("aprobacion.sin_motivo");
        s.Rechazar(Ana, Todos, "Fuera de presupuesto", Reloj).EsCorrecto.Should().BeTrue();
        s.Estado.Should().Be(EstadoAprobacion.Rechazada);
        s.Motivo.Should().Be("Fuera de presupuesto");
        s.Pasos[0].Firma!.Aprobado.Should().BeFalse();
        s.PasoActual.Should().BeNull();
    }

    [Fact]
    public void Anulada_porque_el_documento_ha_cambiado_ya_no_se_resuelve()
    {
        var s = Solicitud();
        s.Anular(Reloj);
        s.Estado.Should().Be(EstadoAprobacion.Anulada);
        s.Aprobar(Ana, Todos, null, Reloj).Error.Mensaje.Should().StartWith("La solicitud está anulada");

        var resuelta = Solicitud();
        resuelta.Aprobar(Ana, Todos, null, Reloj);
        resuelta.Anular(Reloj);
        resuelta.Estado.Should().Be(EstadoAprobacion.Aprobada, "una ya resuelta no se anula");
    }

    [Fact]
    public void Una_aprobada_que_no_ha_podido_seguir_adelante_se_puede_descartar()
    {
        var s = Solicitud();
        s.Aprobar(Ana, Todos, null, Reloj);
        s.Descartar(Reloj);
        s.Estado.Should().Be(EstadoAprobacion.Aprobada, "no tiene ninguna incidencia");
        s.AnotarIncidencia("El cliente supera su límite de riesgo.");
        s.Descartar(Reloj);
        s.Estado.Should().Be(EstadoAprobacion.Anulada);
    }

    [Fact]
    public void Sin_referencia_lleva_el_nombre_del_documento_y_sin_solicitante_no_se_abre()
    {
        SolicitudAprobacion.Crear(Guid.NewGuid(), new DocumentoPorAprobar("Gasto", 1m), Guid.Empty, " ", [], Pide, Reloj).Valor.Referencia.Should().Be("Factura de compra");
        SolicitudAprobacion.Crear(Guid.NewGuid(), new DocumentoPorAprobar("Factura", 1m), Guid.Empty, "ref", [], new Autor(null, "Programa"), Reloj).EsFallo.Should().BeTrue();
    }
}

public class SustitucionAprobadorTests
{
    private static readonly RelojFijo Reloj = new();
    private static readonly DateOnly Dia = new(2026, 8, 1);

    [Fact]
    public void Vale_del_primer_dia_al_ultimo_incluidos()
    {
        var s = SustitucionAprobador.Crear(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Dia, Dia.AddDays(14), Reloj).Valor;
        s.Vigente(Dia.AddDays(-1)).Should().BeFalse();
        s.Vigente(Dia).Should().BeTrue();
        s.Vigente(Dia.AddDays(14)).Should().BeTrue();
        s.Vigente(Dia.AddDays(15)).Should().BeFalse();
        s.Coincide(Dia.AddDays(14), Dia.AddDays(20)).Should().BeTrue();
        s.Coincide(Dia.AddDays(15), Dia.AddDays(20)).Should().BeFalse();
    }

    [Fact]
    public void No_admite_al_mismo_usuario_ni_fechas_sin_sentido()
    {
        var yo = Guid.NewGuid();
        string Codigo(Guid usuario, Guid sustituto, DateOnly desde, DateOnly hasta) => SustitucionAprobador.Crear(Guid.NewGuid(), usuario, sustituto, desde, hasta, Reloj).Error.Codigo;
        Codigo(yo, yo, Dia, Dia).Should().Be("aprobacion.sustituto_mismo");
        Codigo(yo, Guid.Empty, Dia, Dia).Should().Be("aprobacion.sustitucion_incompleta");
        Codigo(yo, Guid.NewGuid(), Dia, Dia.AddDays(-1)).Should().Be("aprobacion.sustitucion_fechas");
        Codigo(yo, Guid.NewGuid(), new(2025, 1, 1), new(2025, 1, 10)).Should().Be("aprobacion.sustitucion_fechas");
    }
}
