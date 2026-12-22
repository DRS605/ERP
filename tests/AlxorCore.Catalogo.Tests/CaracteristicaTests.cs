using AlxorCore.Catalogo.Aplicacion;
using AlxorCore.Catalogo.Dominio;
using AlxorCore.Nucleo.Tiempo;
using FluentAssertions;
using Xunit;

namespace AlxorCore.Catalogo.Tests;

public class CaracteristicaTests
{
    private static readonly IReloj Reloj = new RelojFijo();
    private static readonly Guid Grupo = Guid.NewGuid();

    private static Caracteristica Nueva(DefinicionCaracteristica definicion) => Caracteristica.Crear(Grupo, definicion, Reloj).Valor;

    private static Caracteristica Lista(string nombre, params string[] valores) => Nueva(new(nombre, Valores: valores));

    [Fact]
    public void Una_lista_normaliza_sus_valores_sin_duplicados_ni_vacios()
    {
        var c = Lista(" Color ", "Rojo", "  Verde ", "rojo", "", "   ", "Marrón", "marron");

        c.Nombre.Should().Be("Color");
        c.Tipo.Should().Be(TipoCaracteristica.Lista);
        c.Valores.Should().Equal("Rojo", "Verde", "Marrón");
    }

    [Theory]
    [InlineData("   ", TipoCaracteristica.Lista, "caracteristica.nombre_vacio")]
    [InlineData("Calibre", (TipoCaracteristica)99, "caracteristica.tipo_no_valido")]
    public void Rechaza_lo_que_no_vale(string nombre, TipoCaracteristica tipo, string codigo) =>
        Caracteristica.Crear(Grupo, new(nombre, tipo), Reloj).Error.Codigo.Should().Be(codigo);

    [Fact]
    public void Un_numero_no_admite_limites_al_reves_ni_demasiados_decimales()
    {
        Caracteristica.Crear(Grupo, new("Calibre", TipoCaracteristica.Numero, Minimo: 10, Maximo: 5), Reloj).Error.Codigo.Should().Be("caracteristica.limites_no_validos");
        Caracteristica.Crear(Grupo, new("Calibre", TipoCaracteristica.Numero, Decimales: 9), Reloj).Error.Codigo.Should().Be("caracteristica.decimales_no_validos");
    }

    [Fact]
    public void Cada_tipo_solo_guarda_lo_suyo()
    {
        var c = Nueva(new("Notas", TipoCaracteristica.Texto, ["A"], true, "mm", 3, 1, 2));

        c.Valores.Should().BeEmpty();
        c.AdmiteValoresNuevos.Should().BeFalse();
        c.Unidad.Should().BeNull();
        c.Minimo.Should().BeNull();
        c.Decimales.Should().Be(0);
    }

    [Fact]
    public void Si_un_cambio_no_vale_no_cambia_nada()
    {
        var c = Lista("Talla", "S", "M");
        c.Actualizar(new("Talla nueva", TipoCaracteristica.Numero, Minimo: 2, Maximo: 1), Reloj).EsFallo.Should().BeTrue();

        c.Nombre.Should().Be("Talla");
        c.Tipo.Should().Be(TipoCaracteristica.Lista);
        c.Valores.Should().Equal("S", "M");
    }

    [Fact]
    public void Una_lista_da_el_valor_como_esta_escrito_en_ella()
    {
        var c = Lista("Color", "Rojo", "Marrón");

        c.Leer(" MARRON ").Valor.Valor.Should().Be("Marrón");
        var fallo = c.Leer("Azul").Error;
        fallo.Codigo.Should().Be("caracteristica.valor_no_admitido");
        fallo.Mensaje.Should().Be("«Azul» no es un valor de «Color»: Rojo, Marrón.");
    }

    [Fact]
    public void Una_lista_abierta_admite_uno_nuevo_y_lo_aprende()
    {
        var c = Nueva(new("Color", Valores: ["Rojo"], AdmiteValoresNuevos: true));

        c.Leer("Azul").Valor.Valor.Should().Be("Azul");
        c.AnadirValor("Azul", Reloj).Should().BeTrue();
        c.AnadirValor("AZUL", Reloj).Should().BeFalse();
        c.Valores.Should().Equal("Rojo", "Azul");
    }

    [Theory]
    [InlineData("12,5", "12.5", "12,5 °Brix")]
    [InlineData("12.50", "12.5", "12,5 °Brix")]
    [InlineData("8", "8", "8 °Brix")]
    public void Un_numero_se_guarda_de_una_sola_forma_y_se_lee_con_su_unidad(string escrito, string guardado, string texto)
    {
        var c = Nueva(new("Grados", TipoCaracteristica.Numero, Unidad: "°Brix", Decimales: 1, Minimo: 5, Maximo: 20));

        var leido = c.Leer(escrito).Valor;
        leido.Valor.Should().Be(guardado);
        leido.Numero.Should().Be(decimal.Parse(guardado, System.Globalization.CultureInfo.InvariantCulture));
        c.Texto(leido.Valor).Should().Be(texto);
    }

    [Theory]
    [InlineData("doce", "caracteristica.valor_no_admitido", "«doce» no es un número para «Grados».")]
    [InlineData("12,55", "caracteristica.demasiados_decimales", "«Grados» admite 1 decimales.")]
    [InlineData("25", "caracteristica.fuera_de_limites", "«Grados» va de 5 °Brix a 20 °Brix.")]
    public void Un_numero_rechaza_lo_que_se_sale(string escrito, string codigo, string mensaje)
    {
        var error = Nueva(new("Grados", TipoCaracteristica.Numero, Unidad: "°Brix", Decimales: 1, Minimo: 5, Maximo: 20)).Leer(escrito).Error;

        error.Codigo.Should().Be(codigo);
        error.Mensaje.Should().Be(mensaje);
    }

    [Fact]
    public void Para_buscar_vale_un_numero_fuera_de_los_limites() =>
        Nueva(new("Grados", TipoCaracteristica.Numero, Decimales: 0, Maximo: 20)).LeerParaBuscar("30,25").Valor.Numero.Should().Be(30.25m);

    [Fact]
    public void Lee_si_o_no_y_fechas()
    {
        var ecologico = Nueva(new("Ecológico", TipoCaracteristica.SiNo));
        ecologico.Leer("si").Valor.Valor.Should().Be("Sí");
        ecologico.Leer("NO").Valor.Valor.Should().Be("No");
        ecologico.Leer("quizá").EsFallo.Should().BeTrue();

        var edicion = Nueva(new("Edición", TipoCaracteristica.Fecha));
        edicion.Leer("5/3/2026").Valor.Valor.Should().Be("2026-03-05");
        edicion.Leer("2026-03-05").Valor.Valor.Should().Be("2026-03-05");
        edicion.Leer("31/02/2026").EsFallo.Should().BeTrue();
        edicion.Texto("2026-03-05").Should().Be("05/03/2026");
    }

    [Fact]
    public void Cambiar_un_valor_conserva_su_sitio_y_unirlo_con_otro_deja_uno()
    {
        var c = Lista("Color", "Rjo", "Verde", "Azul");

        c.CambiarValor("rjo", "Rojo", Reloj).Valor.Should().Be("Rojo");
        c.Valores.Should().Equal("Rojo", "Verde", "Azul");
        c.CambiarValor("Verde", "azul", Reloj).Valor.Should().Be("Azul");
        c.Valores.Should().Equal("Rojo", "Azul");
        c.CambiarValor("Rojo", "ROJO", Reloj).Valor.Should().Be("ROJO");
        c.CambiarValor("Negro", "Gris", Reloj).Error.Codigo.Should().Be("caracteristica.valor_no_encontrado");
    }

    [Fact]
    public void Una_familia_lleva_las_de_arriba_primero_y_puede_cambiar_si_son_obligatorias()
    {
        var (color, calibre, marca) = (Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid());
        var fruta = Familia.Crear(Grupo, "Fruta", null, "FR", Reloj).Valor;
        fruta.EstablecerCaracteristicas([new(calibre, true), new(color)], Reloj);
        var citricos = Familia.Crear(Grupo, "Cítricos", fruta.Id, "CI", Reloj).Valor;
        citricos.EstablecerCaracteristicas([new(marca), new(color, true), new(marca, true)], Reloj);
        citricos.Caracteristicas.Should().HaveCount(2, "una repetida cuenta una vez");

        ArbolFamilias.Caracteristicas(citricos, new[] { fruta, citricos }.ToDictionary(f => f.Id)).Should().Equal(
            new CaracteristicaHeredadaDto(calibre, true, fruta.Id),
            new CaracteristicaHeredadaDto(color, true, fruta.Id),
            new CaracteristicaHeredadaDto(marca, false, citricos.Id));
    }

    [Fact]
    public void Una_variante_se_reconoce_en_cualquier_orden_y_sigue_a_sus_valores()
    {
        var (talla, color) = (Guid.NewGuid(), Guid.NewGuid());
        var v = Producto.Crear(Grupo, "CAM-0001", "Camiseta M / Rjo", TipoProducto.Bien, 10m, 5m, "IVA21", "ud", Reloj).Valor;
        v.AsignarComoVariante(Guid.NewGuid(), [new("Talla", "M", talla), new("Color", "Rjo", color)]);

        v.ResumenVariante.Should().Be("M · Rjo");
        v.EsLaVariante([new("Color", "rjo", color), new("Talla", "M", talla)]).Should().BeTrue();
        v.EsLaVariante([new("Talla", "M", talla)]).Should().BeFalse();

        v.CambiarValorVariante(color, "Rjo", "Rojo", "Camiseta", Reloj);
        v.Nombre.Should().Be("Camiseta M / Rojo");
        v.CambiarValorVariante(color, "Rojo", "Granate", "Otro nombre", Reloj);
        v.Nombre.Should().Be("Camiseta M / Rojo", "un nombre que no es el automático no se toca");
        v.ResumenVariante.Should().Be("M · Granate");
    }
}
