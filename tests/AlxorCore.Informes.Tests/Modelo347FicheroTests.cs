using System.Text;
using AlxorCore.Informes.Aplicacion;
using FluentAssertions;
using Xunit;

namespace AlxorCore.Informes.Tests;

/// <summary>
/// Diseño de registro del modelo 347 (AEAT). Las posiciones se escriben 1-indexadas e inclusivas,
/// como en el diseño oficial, con <see cref="Campo"/>.
/// </summary>
public class Modelo347FicheroTests
{
    private static Modelo347LineaDto Linea(string nombre, string nif, string sentido, string clave, decimal anual,
        decimal t1 = 0m, decimal t2 = 0m, decimal t3 = 0m, decimal t4 = 0m, string provincia = "03") =>
        new("k:" + nif, nombre, nif, sentido, clave, anual, t1, t2, t3, t4, provincia);

    private static string Campo(string registro, int desde, int hasta) => registro.Substring(desde - 1, hasta - desde + 1);

    private static string[] Generar(IReadOnlyList<Modelo347LineaDto> lineas, PresentacionAeat? presentacion = null,
        string? telefono = "+34 965 123 456")
    {
        var declarante = new DeclaranteAeat("ESB12345674", "Mi Empresa SL", telefono);
        return Encoding.Latin1.GetString(FicheroModelo347.Generar(declarante, 2026, lineas, presentacion)).Split("\r\n");
    }

    private static readonly Modelo347LineaDto[] DosDeclarados =
    [
        Linea("Cliente Uno SL", "A11111111", "Cliente", "B", 5000m, t1: 5000m, provincia: "46"),
        Linea("Proveedor Dos SL", "B22222222", "Proveedor", "A", 4000m, t2: 1000m, t4: 3000m),
    ];

    [Fact]
    public void El_registro_de_declarante_sigue_el_diseno_con_justificante_contacto_y_totales()
    {
        var registros = Generar(DosDeclarados);

        registros.Should().HaveCount(3);
        registros.Should().OnlyContain(l => l.Length == 500);

        var cab = registros[0];
        Campo(cab, 1, 8).Should().Be("13472026");
        Campo(cab, 9, 17).Should().Be("B12345674");               // sin el prefijo ES
        Campo(cab, 18, 57).TrimEnd().Should().Be("MI EMPRESA SL");
        Campo(cab, 58, 58).Should().Be("T");
        Campo(cab, 59, 67).Should().Be("965123456");               // teléfono sin el 34
        Campo(cab, 68, 107).TrimEnd().Should().Be("MI EMPRESA SL"); // contacto por defecto
        Campo(cab, 108, 120).Should().Be("3472026000001");         // nº de justificante por defecto
        Campo(cab, 121, 122).Should().Be("  ");                    // ni complementaria ni sustitutiva
        Campo(cab, 123, 135).Should().Be("0000000000000");
        Campo(cab, 136, 144).Should().Be("000000002");
        Campo(cab, 145, 160).Should().Be(" 000000000900000");      // 9.000,00
        Campo(cab, 161, 169).Should().Be("000000000");             // inmuebles
        Campo(cab, 170, 185).Should().Be(" 000000000000000");      // arrendamiento de locales
        Campo(cab, 186, 500).Trim().Should().BeEmpty();
    }

    [Fact]
    public void El_registro_de_declarado_lleva_provincia_clave_importe_y_trimestres_en_su_sitio()
    {
        var registros = Generar(DosDeclarados);

        var cliente = registros[1];
        Campo(cliente, 1, 17).Should().Be("23472026B12345674");
        Campo(cliente, 18, 26).Should().Be("A11111111");
        Campo(cliente, 27, 35).Trim().Should().BeEmpty();          // NIF del representante
        Campo(cliente, 36, 75).TrimEnd().Should().Be("CLIENTE UNO SL");
        Campo(cliente, 76, 76).Should().Be("D");                    // tipo de hoja
        Campo(cliente, 77, 78).Should().Be("46");                   // provincia
        Campo(cliente, 79, 81).Trim().Should().BeEmpty();          // país (solo no residentes) y blanco
        Campo(cliente, 82, 82).Should().Be("B");
        Campo(cliente, 83, 98).Should().Be(" 000000000500000");
        Campo(cliente, 99, 100).Trim().Should().BeEmpty();         // seguro y arrendamiento
        Campo(cliente, 101, 115).Should().Be("000000000000000");    // metálico
        Campo(cliente, 116, 131).Should().Be(" 000000000000000");   // inmuebles
        Campo(cliente, 132, 135).Should().Be("0000");               // ejercicio del metálico
        Campo(cliente, 136, 151).Should().Be(" 000000000500000");   // 1T
        Campo(cliente, 152, 167).Should().Be(" 000000000000000");   // 1T inmuebles
        Campo(cliente, 168, 183).Should().Be(" 000000000000000");   // 2T
        Campo(cliente, 264, 283).Trim().Should().BeEmpty();        // NIF operador comunitario y marcas
        Campo(cliente, 284, 299).Should().Be(" 000000000000000");   // criterio de caja
        Campo(cliente, 300, 305).Should().Be("000000");             // BDNS
        Campo(cliente, 306, 500).Trim().Should().BeEmpty();

        var proveedor = registros[2];
        Campo(proveedor, 77, 78).Should().Be("03");
        Campo(proveedor, 82, 82).Should().Be("A");
        Campo(proveedor, 168, 183).Should().Be(" 000000000100000");  // 2T
        Campo(proveedor, 200, 215).Should().Be(" 000000000000000");  // 3T
        Campo(proveedor, 232, 247).Should().Be(" 000000000300000");  // 4T
        Campo(proveedor, 248, 263).Should().Be(" 000000000000000");  // 4T inmuebles
    }

    [Fact]
    public void Los_importes_negativos_llevan_la_N_en_su_signo()
    {
        var registros = Generar([Linea("Abonos SL", "A33333333", "Cliente", "B", -3500m, t3: -3500m)]);

        Campo(registros[0], 145, 160).Should().Be("N000000000350000");
        Campo(registros[1], 83, 98).Should().Be("N000000000350000");
        Campo(registros[1], 200, 215).Should().Be("N000000000350000"); // 3T
    }

    [Fact]
    public void La_sustitutiva_marca_la_S_y_el_numero_de_la_declaracion_sustituida()
    {
        var presentacion = PresentacionAeat.Crear("347", 2026, 0, null, "3472026000001", "Ana Pérez").Valor;

        var cab = Generar(DosDeclarados, presentacion)[0];

        Campo(cab, 68, 107).TrimEnd().Should().Be("ANA PEREZ");
        Campo(cab, 108, 120).Should().Be("3472026000002");
        Campo(cab, 121, 121).Should().Be(" ");
        Campo(cab, 122, 122).Should().Be("S");
        Campo(cab, 123, 135).Should().Be("3472026000001");
    }

    [Fact]
    public void Sin_telefono_valido_el_campo_numerico_va_a_ceros()
    {
        Campo(Generar(DosDeclarados, telefono: null)[0], 59, 67).Should().Be("000000000");
        Campo(Generar(DosDeclarados, telefono: "12 34")[0], 59, 67).Should().Be("000000000");
    }
}
