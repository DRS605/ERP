using AlxorCore.Nucleo.Comun;
using AlxorCore.Organizacion.Aplicacion.Modelos;
using AlxorCore.Organizacion.Dominio;
using AlxorCore.Tesoreria.Aplicacion;
using AlxorCore.Tesoreria.Dominio;
using FluentAssertions;
using Xunit;

namespace AlxorCore.Tesoreria.Tests;

/// <summary>El fichero de confirming, posición a posición, en los dos formatos que admiten las entidades.</summary>
public class FicheroConfirmingTests
{
    private const string Caixa = "ES9121000418450200051332";
    private const string Vega = "ES7100302053091234567895";
    private const string Muller = "DE89370400440532013000";
    private static readonly DateOnly Hoy = new(2026, 1, 1);
    private static readonly RelojFijo Reloj = new();
    private static readonly Guid Envases = Guid.NewGuid();
    private static readonly Guid Maquinaria = Guid.NewGuid();

    private static readonly EmpresaDto Empresa = new(Guid.NewGuid(), "B12345674", "Cítricos & Peñíscola S.L.", default, "EUR", "ES", Caixa, null, default, default, "Avenida del Puerto 3", "12598", "Peñíscola", "Castellón", null, null, null, null, null, null);

    private static readonly Dictionary<Guid, ProveedorDeConfirming> Proveedores = new()
    {
        [Envases] = new("Envases del Segura SL", "B73000001", "Polígono Oeste, parcela 4", "30169", "San Ginés", "Murcia", "ES", "pagos@envases.example"),
        [Maquinaria] = new("Müller Fördertechnik GmbH", "DE136695976", "Industriestraße 5", "80331", "München", "Bayern", "DE", null),
    };

    private static PagoDeRemesa Pago(string referencia, decimal importe, string transferencia, Guid proveedor, int plazo = 1, int de = 1, int cargo = 60) =>
        new(TipoDocumentoTesoreria.Gasto, Guid.NewGuid(), plazo, de, referencia, "FC2026/00001", proveedor, Proveedores[proveedor].Nombre, Hoy.AddDays(-30), Hoy.AddDays(cargo), Hoy.AddDays(cargo), importe, transferencia,
            proveedor == Envases ? Vega : Muller, null, null);

    private static RemesaPago Remesa(params PagoDeRemesa[] pagos) =>
        RemesaPago.Crear(Empresa.Id, 12, FormatoRemesaPago.Confirming, pagos, new DatosRemesaPago(null, Caixa, Hoy.AddDays(1), true), new Autor(null, "Ana"), Reloj).Valor;

    private static RemesaPago DeDos() => Remesa(Pago("E-10", 100m, "PAG00012-0001", Envases), Pago("AB-1", -20m, "PAG00012-0001", Envases), Pago("E-11", 50.5m, "PAG00012-0002", Envases, 2, 3, 90), Pago("R-7", 3120m, "PAG00012-0003", Maquinaria));

    private static string[] Lineas(RemesaPago remesa, FormatoConfirming formato, string? contrato = null) =>
        FicheroConfirming.Construir(remesa, Empresa, new CuentaCargoPago(null, Caixa) { Confirming = formato, ContratoConfirming = contrato, Sufijo = "001" }, Proveedores).Split("\r\n", StringSplitOptions.RemoveEmptyEntries);

    /// <summary>Un campo por su posición (desde 1) y su longitud, como lo describen las normas.</summary>
    private static string Campo(string linea, int posicion, int longitud) => linea.Substring(posicion - 1, longitud);

    [Fact]
    public void El_estandar_de_la_AEF_lleva_ordenante_proveedores_facturas_y_totales()
    {
        var l = Lineas(DeDos(), FormatoConfirming.Aef, "CONF-2026/77");
        l.Should().OnlyContain(r => r.Length == 250 && r.All(c => c >= ' ' && c <= '~'));
        string.Concat(l.Select(r => r[0])).Should().Be("12345666" + "3456" + "7", "un bloque por proveedor, con todas sus facturas");

        Campo(l[0], 2, 50).TrimEnd().Should().Be("CITRICOS & PENISCOLA S.L.");
        Campo(l[0], 52, 15).TrimEnd().Should().Be("B12345674");
        Campo(l[0], 67, 8).Should().Be("        ");
        Campo(l[0], 75, 8).Should().Be("20260102");
        Campo(l[0], 83, 20).TrimEnd().Should().Be("CONF-2026/77");
        Campo(l[0], 103, 34).TrimEnd().Should().Be(Caixa);
        Campo(l[0], 137, 4).Should().Be("EUR1");
        Campo(l[0], 141, 32).Should().Be("REMESA 12".PadRight(30) + "FU");
        (Campo(l[1], 2, 65).TrimEnd(), Campo(l[1], 67, 40).TrimEnd(), Campo(l[1], 107, 10).TrimEnd()).Should().Be(("AVENIDA DEL PUERTO 3", "PENISCOLA", "12598"));

        (Campo(l[2], 2, 70).TrimEnd(), Campo(l[2], 72, 20).TrimEnd(), Campo(l[2], 92, 65).TrimEnd()).Should().Be(("ENVASES DEL SEGURA SL", "B73000001", "POLIGONO OESTE, PARCELA 4"));
        (Campo(l[2], 157, 40).TrimEnd(), Campo(l[2], 197, 10).TrimEnd(), Campo(l[2], 207, 2)).Should().Be(("SAN GINES", "30169", "ES"));
        Campo(l[3], 2, 50).TrimEnd().Should().Be("pagos@envases.example");
        (Campo(l[4], 2, 1), Campo(l[4], 3, 34).TrimEnd(), Campo(l[4], 82, 2)).Should().Be(("T", Vega, "  "));

        (Campo(l[5], 2, 20).TrimEnd(), Campo(l[5], 22, 1), Campo(l[5], 23, 15)).Should().Be(("E-10", "+", "000000000010000"));
        (Campo(l[5], 38, 8), Campo(l[5], 46, 8), Campo(l[5], 62, 16).TrimEnd()).Should().Be(("20251202", "20260302", "PAG00012-0001"));
        (Campo(l[6], 2, 20).TrimEnd(), Campo(l[6], 22, 1), Campo(l[6], 23, 15)).Should().Be(("AB-1", "-", "000000000002000"));
        Campo(l[7], 2, 20).TrimEnd().Should().Be("E-11/2", "una factura con varios vencimientos se distingue por el suyo");

        (Campo(l[10], 3, 34).TrimEnd(), Campo(l[10], 82, 2)).Should().Be((Muller, "DE"));
        (Campo(l[12], 2, 12), Campo(l[12], 14, 15)).Should().Be(("000000000002", "000000000325050"));
    }

    [Fact]
    public void Sin_contrato_el_estandar_lleva_el_sufijo_y_sin_cuenta_se_paga_por_cheque()
    {
        var sinCuenta = Pago("E-10", 100m, "PAG00012-0001", Envases) with { Iban = null };
        var l = Lineas(Remesa(sinCuenta), FormatoConfirming.Aef);
        Campo(l[0], 83, 20).TrimEnd().Should().Be("001");
        (Campo(l[4], 2, 1), Campo(l[4], 3, 45).Trim()).Should().Be(("C", string.Empty));
    }

    [Fact]
    public void El_Cuaderno_68_lleva_un_bloque_por_pago_con_su_numero_y_su_detalle()
    {
        var l = Lineas(DeDos(), FormatoConfirming.Cuaderno68);
        l.Should().OnlyContain(r => r.Length == 100 && r.Substring(2, 14) == "59B12345674001");
        l.Select(r => r[..2] + Campo(r, 29, 3)).Should().Equal(
            "03001", "06010", "06011", "06012", "06013", "06014", "06015", "06016", "06044", "06045", "06010", "06011", "06012", "06013", "06014", "06015", "06044", "06045", "06010", "06011", "06012", "06013", "06014", "06015", "06044", "08   ");

        (Campo(l[0], 32, 6), Campo(l[0], 47, 24)).Should().Be(("020126", Caixa));
        (Campo(l[1], 17, 12).TrimEnd(), Campo(l[1], 32, 40).TrimEnd()).Should().Be(("B73000001", "ENVASES DEL SEGURA SL"));
        (Campo(l[3], 32, 5), Campo(l[3], 37, 40).TrimEnd()).Should().Be(("30169", "SAN GINES"));
        (Campo(l[4], 32, 9), Campo(l[4], 41, 30).TrimEnd(), Campo(l[4], 71, 20).TrimEnd()).Should().Be(("         ", "MURCIA", "ESPANA"));

        var pago = Campo(l[5], 32, 8);
        pago.Should().Be("0012001" + ((90000012001L % 7) + string.Empty));
        (Campo(l[5], 40, 8), Campo(l[5], 48, 12), Campo(l[5], 60, 1)).Should().Be(("02032026", "000000008000", "0"));
        (Campo(l[6], 32, 8), Campo(l[6], 40, 12).TrimEnd(), Campo(l[6], 52, 8), Campo(l[6], 60, 12), Campo(l[6], 72, 1)).Should().Be((pago, "E-10", "02122025", "000000010000", "H"));
        Campo(l[6], 73, 26).TrimEnd().Should().Be("FACTURA E-10");
        (Campo(l[7], 60, 12), Campo(l[7], 72, 1), Campo(l[7], 73, 26).TrimEnd()).Should().Be(("000000002000", "D", "ABONO AB-1"));
        (Campo(l[8], 32, 34).TrimEnd(), Campo(l[9], 32, 69).TrimEnd()).Should().Be((Vega, "pagos@envases.example"));

        // El proveedor de fuera: su código postal va con la provincia y el país.
        (Campo(l[20], 32, 5), Campo(l[20], 37, 40).TrimEnd()).Should().Be(("     ", "MUNCHEN"));
        (Campo(l[21], 32, 9).TrimEnd(), Campo(l[21], 41, 30).TrimEnd(), Campo(l[21], 71, 20).TrimEnd()).Should().Be(("80331", "BAYERN", "ALEMANIA"));
        Campo(l[22], 32, 8).Should().Be("0012003" + ((91000012003L % 7) + string.Empty), "el código de identificación de un no residente es 9100");
        (Campo(l[25], 32, 12), Campo(l[25], 44, 10)).Should().Be(("000000325050", "0000000026"));
    }

    [Fact]
    public void El_digito_de_control_del_numero_de_pago_es_el_del_ejemplo_de_la_norma() =>
        FicheroConfirming.NumeroDePago(2434, 157, residente: true).Should().Be("24341576");

    [Fact]
    public void Un_pago_con_mas_de_29_facturas_se_reparte_en_varios()
    {
        var remesa = Remesa(Enumerable.Range(1, 30).Select(i => Pago($"E-{i}", 10m, "PAG00012-0001", Envases)).ToArray());
        FicheroConfirming.PagosCuaderno68(remesa).Should().Be(2);
        var cabeceras = Lineas(remesa, FormatoConfirming.Cuaderno68).Where(r => Campo(r, 29, 3) == "014").ToList();
        cabeceras.Select(r => Campo(r, 32, 7)).Should().Equal("0012001", "0012002");
        cabeceras.Select(r => Campo(r, 48, 12)).Should().Equal("000000029000", "000000001000");
    }
}
