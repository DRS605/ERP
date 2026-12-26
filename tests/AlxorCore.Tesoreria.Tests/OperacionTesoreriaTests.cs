using AlxorCore.Nucleo.Comun;
using AlxorCore.Nucleo.Resultados;
using AlxorCore.Tesoreria.Dominio;
using FluentAssertions;
using Xunit;

namespace AlxorCore.Tesoreria.Tests;

/// <summary>Un cobro, un pago, un traspaso o un movimiento directo: su importe, lo que se corrige, lo que se le quita y su anulación.</summary>
public sealed class OperacionTesoreriaTests
{
    private static readonly Guid Empresa = Guid.NewGuid();
    private static readonly Guid Banco = Guid.NewGuid();
    private static readonly Guid Otro = Guid.NewGuid();
    private static readonly Guid Cliente = Guid.NewGuid();
    private static readonly Autor Ana = new(Guid.NewGuid(), "Ana");
    private static readonly DateOnly Hoy = new(2026, 5, 4);
    private static readonly DateTimeOffset Ahora = new(2026, 5, 4, 9, 0, 0, TimeSpan.Zero);

    private static PartidaOperacion Partida(decimal importe, int? vencimiento = null, decimal diferencia = 0m, Guid? cliente = null) =>
        new(TipoDocumentoTesoreria.Factura, Guid.NewGuid(), "FA2026/000001", vencimiento, importe, null, null, diferencia, cliente ?? Cliente, cliente is null ? "Bar La Plaza SL" : "Otro");

    private static ConceptoAplicado Comision(decimal importe) => new(ConceptoOperacion.ComisionBancaria, "Comisión bancaria", importe, "626");

    private static OperacionTesoreria Hecha(TipoOperacion tipo, IReadOnlyList<PartidaOperacion> partidas, IReadOnlyList<ConceptoAplicado>? conceptos = null, LugarDelDinero? lugar = null, string? medio = "Transferencia") =>
        OperacionTesoreria.DeDocumentos(Empresa, tipo, Hoy, lugar ?? new LugarDelDinero(Banco), partidas, conceptos ?? [], new DatosOperacion(medio), OrigenOperacion.Manual, null, Ana, Ahora).Valor;

    [Theory]
    [InlineData(TipoOperacion.Cobro, 97, 97)]
    [InlineData(TipoOperacion.Pago, 103, -103)]
    public void Los_gastos_bajan_lo_que_entra_y_suben_lo_que_sale(TipoOperacion tipo, decimal importe, decimal enSuCuenta)
    {
        var operacion = Hecha(tipo, [Partida(60m), Partida(40m)], [Comision(3m)]);

        (operacion.Importe, operacion.EnSuCuenta, operacion.TerceroId, operacion.Tercero).Should().Be((importe, enSuCuenta, Cliente, "Bar La Plaza SL"));
    }

    [Fact]
    public void Con_diferencia_de_cambio_cuenta_lo_que_ha_pasado_por_el_banco() => Hecha(TipoOperacion.Cobro, [Partida(100m, diferencia: -2.5m)]).Importe.Should().Be(97.5m);

    [Fact]
    public void De_varios_clientes_no_es_de_ninguno() => Hecha(TipoOperacion.Cobro, [Partida(10m), Partida(20m, cliente: Guid.NewGuid())]).TerceroId.Should().BeNull();

    [Fact]
    public void Un_traspaso_saca_el_gasto_de_la_cuenta_de_salida()
    {
        var hecho = OperacionTesoreria.DeTraspaso(Empresa, Hoy, new LugarDelDinero(Banco), new LugarDelDinero(Otro), 500m, [Comision(1.5m)], new DatosOperacion(), OrigenOperacion.Manual, null, Ana, Ahora).Valor;

        (hecho.Importe, hecho.EnSuCuenta, hecho.ImporteDestino).Should().Be((501.5m, -501.5m, 500m));
    }

    [Fact]
    public void Un_traspaso_necesita_dos_cuentas_distintas_y_un_importe()
    {
        string Codigo(LugarDelDinero desde, LugarDelDinero hasta, decimal importe) =>
            OperacionTesoreria.DeTraspaso(Empresa, Hoy, desde, hasta, importe, [], new DatosOperacion(), OrigenOperacion.Manual, null, Ana, Ahora).Error.Codigo;

        Codigo(new(Banco), new(), 5m).Should().Be("operacion.sin_cuenta");
        Codigo(new(Banco), new(Banco), 5m).Should().Be("operacion.misma_cuenta");
        Codigo(new(Banco), new(Otro), 0m).Should().Be("operacion.importe_no_valido");
    }

    [Fact]
    public void Un_movimiento_directo_va_por_una_cuenta_y_con_su_concepto()
    {
        Resultado<OperacionTesoreria> Directa(LugarDelDinero lugar, params ConceptoAplicado[] conceptos) =>
            OperacionTesoreria.Directa(Empresa, Hoy, lugar, conceptos, new DatosOperacion(), OrigenOperacion.Manual, null, Ana, Ahora);

        Directa(new LugarDelDinero(Banco), Comision(3m)).Valor.EnSuCuenta.Should().Be(-3m);
        Directa(new LugarDelDinero(Banco)).Error.Codigo.Should().Be("operacion.sin_conceptos");
        Directa(new LugarDelDinero(), Comision(3m)).Error.Codigo.Should().Be("operacion.sin_cuenta");
        Directa(new LugarDelDinero(Banco), Comision(0m)).Error.Codigo.Should().Be("operacion.concepto_no_valido");
        Directa(new LugarDelDinero(Banco), Comision(3m) with { Descripcion = " " }).Error.Codigo.Should().Be("operacion.concepto_no_valido");
    }

    [Fact]
    public void Solo_se_vuelve_a_contabilizar_si_cambia_la_cuenta()
    {
        var operacion = Hecha(TipoOperacion.Cobro, [Partida(100m)]);
        var asiento = operacion.ContableId;

        operacion.Corregir(new LugarDelDinero(Banco), new DatosOperacion("Tarjeta", " Ref. 7 ", "Nota")).Valor.Should().BeFalse();
        (operacion.ContableId, operacion.Medio, operacion.Referencia, operacion.Notas).Should().Be((asiento, "Tarjeta", "Ref. 7", "Nota"));
        operacion.Corregir(new LugarDelDinero(Otro), new DatosOperacion("Tarjeta")).Valor.Should().BeTrue();
        (operacion.CuentaBancariaId, operacion.Referencia, operacion.ContableId == asiento).Should().Be((Otro, null, false));
        operacion.Corregir(new LugarDelDinero(Otro), new DatosOperacion(Notas: new string('n', OperacionTesoreria.LongitudMaximaNotas + 1))).Error.Codigo.Should().Be("operacion.texto_largo");
    }

    [Fact]
    public void Sin_cuenta_pasar_a_efectivo_tambien_cambia_su_asiento()
    {
        var operacion = Hecha(TipoOperacion.Cobro, [Partida(100m)], lugar: new LugarDelDinero());

        operacion.Corregir(new LugarDelDinero(), new DatosOperacion("Efectivo")).Valor.Should().BeTrue();
        operacion.Corregir(new LugarDelDinero(), new DatosOperacion("Efectivo", "R-1")).Valor.Should().BeFalse();
    }

    [Fact]
    public void Lo_de_una_caja_no_se_pasa_a_un_banco() => Hecha(TipoOperacion.Cobro, [Partida(100m)], lugar: new LugarDelDinero(null, Guid.NewGuid(), Guid.NewGuid()), medio: "Efectivo")
        .Corregir(new LugarDelDinero(Banco), new DatosOperacion("Efectivo")).Error.Codigo.Should().Be("operacion.de_caja");

    [Fact]
    public void Se_anula_una_vez_y_con_motivo()
    {
        var operacion = Hecha(TipoOperacion.Pago, [Partida(100m)]);

        operacion.Anular("  ", Ana, Ahora).Error.Codigo.Should().Be("operacion.sin_motivo");
        operacion.Anular(" Duplicado ", Ana, Ahora).EsCorrecto.Should().BeTrue();
        (operacion.Viva, operacion.MotivoAnulacion, operacion.AnuladaPor, operacion.Importe).Should().Be((false, "Duplicado", "Ana", 100m));
        operacion.Anular("Otra vez", Ana, Ahora).Error.Codigo.Should().Be("operacion.anulada");
        operacion.Corregir(new LugarDelDinero(Otro), new DatosOperacion()).Error.Codigo.Should().Be("operacion.anulada");
    }

    [Fact]
    public void Al_quitarle_un_documento_baja_su_importe_y_sin_ninguno_se_anula()
    {
        var (una, otra) = (Partida(60m, 1), Partida(40m, 2));
        var operacion = Hecha(TipoOperacion.Cobro, [una, otra]);
        var asiento = operacion.ContableId;

        operacion.Quitar(una.DocumentoId, 1, 60m, "Adeudo devuelto", Ana, Ahora);
        (operacion.Importe, operacion.Partidas.Count, operacion.Viva, operacion.ContableId == asiento).Should().Be((40m, 1, true, false));

        operacion.Quitar(Guid.NewGuid(), 1, 40m, "No es suyo", Ana, Ahora);
        operacion.Viva.Should().BeTrue();

        operacion.Quitar(otra.DocumentoId, 2, 40m, "Adeudo devuelto", Ana, Ahora);
        (operacion.Viva, operacion.MotivoAnulacion, operacion.Partidas.Count, operacion.Importe).Should().Be((false, "Adeudo devuelto", 1, 40m), "se conserva lo que se ha anulado");
    }

    [Fact]
    public void El_cobro_de_una_factura_sustituida_pasa_a_la_nueva()
    {
        var suya = Partida(100m, 2);
        var operacion = Hecha(TipoOperacion.Cobro, [suya, Partida(5m)]);
        var nueva = Guid.NewGuid();

        operacion.Reasignar(suya.DocumentoId, nueva, "R2026/000004");

        (operacion.Partidas[0].DocumentoId, operacion.Partidas[0].Numero, operacion.Partidas[0].Vencimiento).Should().Be((nueva, "R2026/000004", null));
        operacion.Partidas[1].Numero.Should().Be("FA2026/000001");
    }

    [Fact]
    public void Cada_concepto_tiene_su_cuenta_y_solo_uno_la_pide()
    {
        ConceptosDeOperacion.Todos.Select(c => c.Concepto).Should().BeEquivalentTo(Enum.GetValues<ConceptoOperacion>());
        ConceptosDeOperacion.Todos.Where(c => c.Cuenta is null).Select(c => c.Concepto).Should().Equal(ConceptoOperacion.Otro);
    }
}
