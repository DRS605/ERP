using System.Globalization;
using AlxorCore.Nucleo.Comun;
using AlxorCore.Nucleo.Formulas;
using FluentAssertions;
using Xunit;

namespace AlxorCore.Organizacion.Tests;

/// <summary>Las fórmulas de los impresos: se escriben como en una hoja de cálculo en español y se comprueban antes de usarlas.</summary>
public sealed class FormulasTests
{
    private const char Fijo = '\u00a0';

    [Theory]
    [InlineData("1 + 2 * 3", "7")]
    [InlineData("(1 + 2) * 3", "9")]
    [InlineData("-2 + 5", "3")]
    [InlineData("10 / 4", "2,5")]
    [InlineData("1,5 * 2", "3")]
    [InlineData("1.5 * 2", "3")]
    [InlineData("= 2 + 2", "4")]
    [InlineData("10 / 0", "")]
    [InlineData("\"Factura \" & Numero", "Factura F2026/00012")]
    [InlineData("\"Dice \"\"hola\"\"\"", "Dice \"hola\"")]
    public void Calcula_como_una_hoja_de_calculo(string formula, string esperado) => Escribe(formula).Should().Be(esperado);

    [Theory]
    [InlineData("Total", "1.234,50 €")]
    [InlineData("total", "1.234,50 €")]
    [InlineData("Total * 2", "2.469,00 €")]
    [InlineData("Total - 1000", "234,50 €")]
    [InlineData("Fecha", "24/12/2026")]
    [InlineData("Fecha + 30", "23/01/2027")]
    [InlineData("Vencimiento1 - Fecha", "32")]
    [InlineData("Descuento", "5%")]
    [InlineData("Referencia", "")]
    [InlineData("Total * Vacio", "")]
    [InlineData("Total + Vacio", "1.234,50 €")]
    public void Cada_campo_conserva_su_formato(string formula, string esperado) => Escribe(formula).Should().Be(esperado.Replace(Fijo, ' '));

    [Theory]
    [InlineData("SI(Total > 1000; \"Grande\"; \"Pequeña\")", "Grande")]
    [InlineData("SI(Total < 0; \"A su favor\")", "")]
    [InlineData("SI(Total > 0; Total; \"\")", "1.234,50 €")]
    [InlineData("SI(Y(Total > 0; NO(VACIO(Cliente.Nombre))); 1; 0)", "1")]
    [InlineData("SI(O(VACIO(Referencia); Total = 0); \"Sin referencia\"; Referencia)", "Sin referencia")]
    [InlineData("SI(Cliente.Nombre = \"CAMARA AGRARIA, S.L.\"; \"sí\"; \"no\")", "sí")]
    [InlineData("SI(Vencimiento1 > Fecha; \"plazo\"; \"contado\")", "plazo")]
    public void Elige_segun_la_condicion(string formula, string esperado) => Escribe(formula).Should().Be(esperado);

    [Theory]
    [InlineData("REDONDEAR(Total / 7; 1)", "176,40 €")]
    [InlineData("REDONDEAR(2,5; 0)", "3")]
    [InlineData("ENTERO(7,9)", "7")]
    [InlineData("ABS(-3)", "3")]
    [InlineData("MAYOR(1; 5; 3)", "5")]
    [InlineData("MENOR(Total; 100)", "100,00 €")]
    [InlineData("LETRAS(Total)", "mil doscientos treinta y cuatro euros con cincuenta céntimos")]
    [InlineData("LETRAS(21; \"dólares\")", "veintiún dólares")]
    [InlineData("TEXTO(Total; \"#.##0,000\")", "1.234,500")]
    [InlineData("TEXTO(Total; \"0\")", "1235")]
    [InlineData("TEXTO(7; \"000\")", "007")]
    [InlineData("TEXTO(Descuento; \"0,0 %\")", "5,0 %")]
    [InlineData("TEXTO(Total; \"#.##0,00\")", "1.234,50")]
    [InlineData("TEXTO(Fecha; \"d de mmmm de aaaa\")", "24 de diciembre de 2026")]
    [InlineData("TEXTO(Fecha; \"dddd, dd/mm/aa\")", "jueves, 24/12/26")]
    [InlineData("UNIR(\" · \"; Cliente.Nombre; Referencia; Numero)", "Cámara Agraria, S.L. · F2026/00012")]
    [InlineData("MAYUSCULAS(\"año\")", "AÑO")]
    [InlineData("mayúsculas(\"año\")", "AÑO")]
    [InlineData("IZQUIERDA(Numero; 5)", "F2026")]
    [InlineData("DERECHA(Numero; 5)", "00012")]
    [InlineData("DERECHA(Numero; 500)", "F2026/00012")]
    [InlineData("EXTRAE(Numero; 2; 4)", "2026")]
    [InlineData("SUSTITUIR(Numero; \"/\"; \"-\")", "F2026-00012")]
    [InlineData("LARGO(Numero)", "11")]
    [InlineData("AÑO(Fecha) * 100 + MES(Fecha)", "202612")]
    [InlineData("NOMBRE.MES(Fecha)", "diciembre")]
    [InlineData("FIN.MES(SUMAR.MESES(Fecha; 2))", "28/02/2027")]
    [InlineData("HOY()", "25/12/2026")]
    public void Tiene_las_funciones_de_siempre(string formula, string esperado) => Escribe(formula).Should().Be(esperado);

    [Theory]
    [InlineData("SUMA(Linea.Cantidad)", "12,5")]
    [InlineData("SUMA(Linea.Cantidad; Linea.Precio > 1)", "2,5")]
    [InlineData("SUMA(Linea.Cantidad * Linea.Precio)", "35,00 €")]
    [InlineData("CONTAR()", "3")]
    [InlineData("CONTAR(Linea.Cantidad > 2)", "2")]
    [InlineData("PROMEDIO(Linea.Precio)", "4,00")]
    [InlineData("MAXIMO(Linea.Precio)", "10,00")]
    [InlineData("MINIMO(Linea.Articulo)", "Limón")]
    [InlineData("LISTA(Linea.Articulo)", "Naranja, Limón")]
    [InlineData("LISTA(Linea.Articulo; \" / \"; Linea.Precio > 1)", "Limón")]
    [InlineData("SUMA(Linea.Cantidad) / CONTAR()", "4,1667")]
    public void Resume_las_filas(string formula, string esperado) => Escribe(formula).Should().Be(esperado);

    [Fact]
    public void Desde_una_fila_se_ven_sus_datos_los_del_documento_y_los_resumenes()
    {
        var datos = new Datos();
        var sesion = new SesionFormulas(new Idioma());
        var peso = Formula.Leer("REDONDEAR(Linea.Cantidad * 100 / SUMA(Linea.Cantidad); 1)", new Campos(), "Linea").Valor;
        datos.Filas("Linea").Select(f => peso.Escribir(f, sesion)).Should().Equal("64", "16", "20");
        Formula.Leer("Numero & \"-\" & Linea.Articulo", new Campos(), "Linea").Valor.Escribir(datos.Filas("Linea")[1], sesion).Should().Be("F2026/00012-Naranja");
        datos.VecesQueSePidenLasFilas = 0;
        foreach (var fila in datos.Filas("Linea"))
        {
            peso.Escribir(fila, sesion);
        }

        datos.VecesQueSePidenLasFilas.Should().Be(1, "el resumen ya está calculado y vale para todas");
    }

    [Theory]
    [InlineData("", "La fórmula está vacía.")]
    [InlineData("Totla", "No existe el campo «Totla» (carácter 1).")]
    [InlineData("1 + SUMAR(2)", "No existe la función «SUMAR» (carácter 5).")]
    [InlineData("SI(Total > 0; 1", "Falta «)» (carácter 16).")]
    [InlineData("SI(Total; 1; 2)", "La primera parte de SI es una condición, como Total > 0 (carácter 1).")]
    [InlineData("REDONDEAR(Total, 2)", "Los datos de una función se separan con punto y coma (carácter 16).")]
    [InlineData("Total + Numero", "Solo se suman números: los textos se unen con & (carácter 8).")]
    [InlineData("Total = Numero", "Solo se comparan valores de la misma clase: dos números, dos textos o dos fechas (carácter 8).")]
    [InlineData("\"sin cerrar", "Faltan las comillas que cierran el texto (carácter 1).")]
    [InlineData("Linea.Cantidad", "El campo «Linea.Cantidad» tiene un valor en cada fila de su tabla: fuera de ella se usa dentro de SUMA, CONTAR, LISTA… (carácter 1).")]
    [InlineData("SUMA(Linea.Cantidad * Plazo.Importe)", "«Plazo.Importe» es de otra tabla que los demás campos de la función (carácter 23).")]
    [InlineData("SUMA(SUMA(Linea.Cantidad))", "SUMA no puede ir dentro de otra función que resume las filas (carácter 6).")]
    [InlineData("SUMA(Total)", "SUMA necesita un campo de una tabla, como Linea.Cantidad (carácter 1).")]
    [InlineData("TEXTO(Total; \"kg\")", "«kg» no es un formato válido (carácter 1).")]
    [InlineData("REDONDEAR()", "REDONDEAR se escribe así: REDONDEAR(número; decimales) (carácter 1).")]
    [InlineData("1.234,50", "«1.234,50» no es un número: se escribe sin puntos de millar (carácter 1).")]
    [InlineData("Total)", "No se esperaba «)» (carácter 6).")]
    [InlineData("Total +", "La fórmula está incompleta (carácter 8).")]
    public void Si_esta_mal_escrita_dice_que_pasa_y_donde(string formula, string mensaje) => Formula.Leer(formula, new Campos()).Error.Mensaje.Should().Be(mensaje);

    [Fact]
    public void Una_formula_descomunal_se_rechaza_en_lugar_de_tumbar_el_programa()
    {
        Formula.Leer(new string('(', 900) + "1", new Campos()).Error.Mensaje.Should().StartWith("La fórmula tiene demasiados niveles de paréntesis");
        Formula.Leer(new string('1', 1001), new Campos()).EsFallo.Should().BeTrue();
        Escribe("99999999999999999999 * 99999999999999999999").Should().BeEmpty("no cabe en ningún número");
        Escribe("Fecha + 99999999999").Should().BeEmpty();
    }

    [Theory]
    [InlineData("Factura {Numero} de {Fecha}", "Factura F2026/00012 de 24/12/2026")]
    [InlineData("Total: {Total}\nRef.: {Referencia}\nGracias", "Total: 1.234,50 €\nGracias")]
    [InlineData("{Referencia}{Numero}", "F2026/00012")]
    [InlineData("{{sin campo}}", "{sin campo}")]
    [InlineData("{SI(Total > 0; \"a } pagar\"; \"\")}", "a } pagar")]
    [InlineData("Sin campos", "Sin campos")]
    [InlineData("", "")]
    public void Un_texto_lleva_campos_entre_llaves(string texto, string esperado) =>
        Plantilla.Leer(texto, new Campos()).Valor.Escribir(new Datos(), new SesionFormulas(new Idioma())).Should().Be(esperado);

    [Theory]
    [InlineData("Hola {Numero", "Falta la llave de cierre de «{Numero».")]
    [InlineData("Hola }", "Hay una llave de cierre sin su apertura (carácter 6).")]
    [InlineData("Hola {Nada}", "En «{Nada}»: No existe el campo «Nada» (carácter 1).")]
    public void Un_texto_mal_escrito_dice_donde(string texto, string mensaje) => Plantilla.Leer(texto, new Campos()).Error.Mensaje.Should().Be(mensaje);

    [Fact]
    public void Un_texto_con_campos_se_busca_en_las_tablas_con_un_hueco_por_campo()
    {
        var (frase, huecos) = Plantilla.ConHuecos("Válido hasta el {Fecha}, {SI(Total > 0; \"}\"; Numero)}")!.Value;
        frase.Should().Be("Válido hasta el {0}, {1}");
        huecos.Should().Equal("{Fecha}", "{SI(Total > 0; \"}\"; Numero)}");
        Plantilla.ConHuecos("Válido hasta el {Fecha").Should().BeNull();
        Plantilla.ConHuecos("Válido }").Should().BeNull();
    }

    [Fact]
    public void Los_ejemplos_de_la_ayuda_no_repiten_nombre()
    {
        Funciones.Fichas.Select(f => f.Nombre).Should().OnlyHaveUniqueItems();
        Funciones.Fichas.Should().OnlyContain(f => f.Sintaxis.StartsWith(f.Nombre + "(") && f.Descripcion.EndsWith('.') || f.Descripcion.Contains(':'));
    }

    [Theory]
    [InlineData(0, "cero euros")]
    [InlineData(1, "un euro")]
    [InlineData(1.01, "un euro con un céntimo")]
    [InlineData(21.21, "veintiún euros con veintiún céntimos")]
    [InlineData(31, "treinta y un euros")]
    [InlineData(100, "cien euros")]
    [InlineData(101, "ciento un euros")]
    [InlineData(1000, "mil euros")]
    [InlineData(1515.15, "mil quinientos quince euros con quince céntimos")]
    [InlineData(21000, "veintiún mil euros")]
    [InlineData(1000000, "un millón de euros")]
    [InlineData(2000001, "dos millones un euros")]
    [InlineData(101000000, "ciento un millones de euros")]
    [InlineData(-5.5, "menos cinco euros con cincuenta céntimos")]
    public void Un_importe_se_escribe_con_palabras(double importe, string esperado) => NumeroEnLetras.Importe((decimal)importe).Should().Be(esperado);

    private static string Escribe(string formula)
    {
        var leida = Formula.Leer(formula, new Campos());
        leida.EsFallo.Should().BeFalse(leida.EsFallo ? leida.Error.Mensaje : string.Empty);
        return leida.Valor.Escribir(new Datos(), new SesionFormulas(new Idioma()));
    }

    private sealed class Campos : IDiccionarioFormula
    {
        private static readonly List<CampoFormula> Todos =
        [
            new("Numero", "Número", FormatoValor.Texto), new("Fecha", "Fecha", FormatoValor.Fecha), new("Vencimiento1", "Vencimiento", FormatoValor.Fecha), new("Total", "Total", FormatoValor.Importe),
            new("Descuento", "Descuento", FormatoValor.Porcentaje), new("Referencia", "Referencia", FormatoValor.Texto), new("Vacio", "Vacío", FormatoValor.Numero),
            new("Cliente.Nombre", "Nombre", FormatoValor.Texto), new("Linea.Articulo", "Artículo", FormatoValor.Texto, "Linea"), new("Linea.Cantidad", "Cantidad", FormatoValor.Cantidad, "Linea"),
            new("Linea.Precio", "Precio", FormatoValor.Precio, "Linea"), new("Plazo.Importe", "Importe", FormatoValor.Importe, "Plazo"),
        ];

        public CampoFormula? Buscar(string clave) => Todos.Find(c => string.Equals(c.Clave, clave, StringComparison.OrdinalIgnoreCase));
    }

    private sealed class Datos : IDatosFormula
    {
        private static readonly Dictionary<string, object?> Valores = new()
        {
            ["Numero"] = "F2026/00012", ["Fecha"] = new DateOnly(2026, 12, 24), ["Vencimiento1"] = new DateOnly(2027, 1, 25), ["Total"] = 1234.5m, ["Descuento"] = 5m,
            ["Cliente.Nombre"] = "Cámara Agraria, S.L.",
        };

        private readonly List<IDatosFormula> _filas;

        public Datos()
        {
            _filas = [new Fila(this, "Naranja", 8m, 1m), new Fila(this, "Naranja", 2m, 1m), new Fila(this, "Limón", 2.5m, 10m)];
        }

        public int VecesQueSePidenLasFilas { get; set; }

        public object? Leer(CampoFormula campo) => Valores.GetValueOrDefault(campo.Clave);

        public IReadOnlyList<IDatosFormula> Filas(string tabla)
        {
            VecesQueSePidenLasFilas++;
            return _filas;
        }

        private sealed record Fila(Datos De, string Articulo, decimal Cantidad, decimal Precio) : IDatosFormula
        {
            public object? Leer(CampoFormula campo) => campo.Clave switch
            {
                "Linea.Articulo" => Articulo,
                "Linea.Cantidad" => Cantidad,
                "Linea.Precio" => Precio,
                _ => De.Leer(campo),
            };

            public IReadOnlyList<IDatosFormula> Filas(string tabla) => De.Filas(tabla);
        }
    }

    private sealed class Idioma : IIdiomaFormula
    {
        private static readonly string[] Meses = ["enero", "febrero", "marzo", "abril", "mayo", "junio", "julio", "agosto", "septiembre", "octubre", "noviembre", "diciembre"];
        private static readonly string[] Dias = ["domingo", "lunes", "martes", "miércoles", "jueves", "viernes", "sábado"];

        public NumberFormatInfo Numeros { get; } = new() { NumberDecimalSeparator = ",", NumberGroupSeparator = "." };

        public DateOnly Hoy => new(2026, 12, 25);

        public string Escribir(object? valor, FormatoValor formato) => valor switch
        {
            null => string.Empty,
            decimal n => formato switch
            {
                FormatoValor.Importe => n.ToString("#,##0.00", Numeros) + " €",
                FormatoValor.Precio => n.ToString("#,##0.00####", Numeros),
                FormatoValor.Porcentaje => n.ToString("0.##", Numeros) + "%",
                FormatoValor.Entero => n.ToString("0", Numeros),
                _ => n.ToString("#,##0.####", Numeros).Replace(".", formato == FormatoValor.Numero ? string.Empty : ".", StringComparison.Ordinal),
            },
            DateOnly d => d.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture),
            bool b => b ? "Sí" : "No",
            _ => valor.ToString()!,
        };

        public string Mes(int mes) => Meses[mes - 1];

        public string Dia(DayOfWeek dia) => Dias[(int)dia];
    }
}
