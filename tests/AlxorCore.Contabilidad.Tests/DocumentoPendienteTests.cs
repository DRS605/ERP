using AlxorCore.Contabilidad.Dominio;
using AlxorCore.Nucleo.Aplicacion;
using FluentAssertions;
using Xunit;

namespace AlxorCore.Contabilidad.Tests;

public sealed class DocumentoPendienteTests
{
    private static readonly Guid Empresa = Guid.NewGuid();
    private static readonly DateTimeOffset Ahora = new(2026, 8, 22, 10, 0, 0, TimeSpan.Zero);

    private static DocumentoContabilizable Compra(DateOnly fecha) => new(
        SentidoContable.Compra, "Gasto", Guid.NewGuid(), "Factura P-1", null, "Proveedor SL",
        fecha, 300m, "IVA21", 63m, 0m, 0m, 363m);

    [Fact]
    public void Una_referencia_o_un_tercero_largos_se_recortan_para_no_perder_el_documento()
    {
        // Un gasto con un concepto de 200 caracteres hacía fallar la cola (la columna admite 80) y el
        // gasto nunca llegaba a contabilizarse.
        var referencia = "Fra. FV-1 · " + new string('c', 200);
        var tercero = new string('t', 260);
        var doc = DocumentoPendiente.Crear(Empresa, Compra(new DateOnly(2026, 8, 1)) with { Referencia = referencia, TerceroNombre = tercero }, Ahora);

        doc.Referencia.Should().HaveLength(DocumentoPendiente.LongitudMaximaReferencia).And.StartWith("Fra. FV-1 · ccc");
        doc.TerceroNombre.Should().HaveLength(DocumentoPendiente.LongitudMaximaTercero);
    }

    [Fact]
    public void La_fecha_de_registro_arranca_igual_a_la_del_documento()
    {
        var doc = DocumentoPendiente.Crear(Empresa, Compra(new DateOnly(2026, 8, 1)), Ahora);

        doc.Estado.Should().Be(EstadoContabilizacion.Pendiente);
        doc.FechaDocumento.Should().Be(new DateOnly(2026, 8, 1));
        doc.FechaRegistro.Should().Be(new DateOnly(2026, 8, 1));
    }

    [Fact]
    public void El_contable_puede_cambiar_la_fecha_de_registro_mientras_esta_pendiente()
    {
        var doc = DocumentoPendiente.Crear(Empresa, Compra(new DateOnly(2026, 8, 1)), Ahora);

        var r = doc.CambiarFechaRegistro(new DateOnly(2026, 9, 30));

        r.EsCorrecto.Should().BeTrue();
        doc.FechaRegistro.Should().Be(new DateOnly(2026, 9, 30));
    }

    [Fact]
    public void No_se_puede_recontabilizar_ni_cambiar_la_fecha_tras_contabilizar()
    {
        var doc = DocumentoPendiente.Crear(Empresa, Compra(new DateOnly(2026, 8, 1)), Ahora);
        var asientoId = Guid.NewGuid();

        doc.MarcarContabilizado(asientoId).EsCorrecto.Should().BeTrue();
        doc.Estado.Should().Be(EstadoContabilizacion.Contabilizado);
        doc.AsientoId.Should().Be(asientoId);

        doc.MarcarContabilizado(Guid.NewGuid()).EsFallo.Should().BeTrue();
        doc.CambiarFechaRegistro(new DateOnly(2026, 10, 1)).EsFallo.Should().BeTrue();
        doc.AsientoId.Should().Be(asientoId);
    }

    [Fact]
    public void Conserva_el_recargo_de_equivalencia_del_documento()
    {
        var venta = new DocumentoContabilizable(
            SentidoContable.Venta, "FacturaVenta", Guid.NewGuid(), "A-1", null, "Minorista SL",
            new DateOnly(2026, 8, 1), 1000m, "IVA21", 210m, 0m, 0m, 1262m, CuotaRecargo: 52m);

        DocumentoPendiente.Crear(Empresa, venta, Ahora).CuotaRecargo.Should().Be(52m);
    }

    [Fact]
    public void Un_fallo_al_contabilizar_queda_anotado_y_el_documento_sigue_pendiente()
    {
        var doc = DocumentoPendiente.Crear(Empresa, Compra(new DateOnly(2026, 8, 1)), Ahora);

        doc.RegistrarError("  El periodo está cerrado.  ");

        doc.Estado.Should().Be(EstadoContabilizacion.Pendiente);
        doc.UltimoError.Should().Be("El periodo está cerrado.");
    }

    [Fact]
    public void Contabilizar_limpia_el_ultimo_error()
    {
        var doc = DocumentoPendiente.Crear(Empresa, Compra(new DateOnly(2026, 8, 1)), Ahora);
        doc.RegistrarError("El periodo está cerrado.");

        doc.MarcarContabilizado(Guid.NewGuid()).EsCorrecto.Should().BeTrue();

        doc.UltimoError.Should().BeNull();
    }

    [Fact]
    public void El_motivo_se_recorta_a_la_longitud_de_la_columna()
    {
        var doc = DocumentoPendiente.Crear(Empresa, Compra(new DateOnly(2026, 8, 1)), Ahora);

        doc.RegistrarError(new string('x', DocumentoPendiente.LongitudMaximaError + 50));

        doc.UltimoError.Should().HaveLength(DocumentoPendiente.LongitudMaximaError);
    }

    [Fact]
    public void Un_motivo_vacio_se_anota_como_error_desconocido()
    {
        var doc = DocumentoPendiente.Crear(Empresa, Compra(new DateOnly(2026, 8, 1)), Ahora);

        doc.RegistrarError(" ");

        doc.UltimoError.Should().NotBeNullOrWhiteSpace();
    }
}
