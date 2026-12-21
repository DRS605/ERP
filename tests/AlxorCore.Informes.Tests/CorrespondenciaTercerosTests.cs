using AlxorCore.Documentos.Aplicacion;
using AlxorCore.Informes.Aplicacion;
using AlxorCore.Terceros.Aplicacion;
using AlxorCore.Terceros.Dominio;
using FluentAssertions;
using Xunit;

namespace AlxorCore.Informes.Tests;

/// <summary>T7e3b: formatos de etiquetas, etiquetas de correspondencia y destinatarios del mailing con su consentimiento.</summary>
public class CorrespondenciaTercerosTests
{
    private static readonly DateOnly Hoy = new(2026, 12, 21);

    private static LineaListadoTercerosDto L(
        string nombre, string? codigo = null, string? calle = "Calle de Colón 24", string? cp = "46004", string? poblacion = "Valencia",
        string? provincia = "Valencia/València", string? pais = "ES", string? email = null, string? nombreComercial = null, bool potencial = false,
        ComunicacionesComerciales comunicaciones = ComunicacionesComerciales.SinIndicar, Guid? sujeto = null) =>
        new(Guid.NewGuid(), sujeto ?? Guid.NewGuid(), codigo, nombre, nombreComercial, null, calle, cp, poblacion, provincia, pais,
            null, null, email, null, null, null, null, null, null, null, null, true, Hoy, null, potencial, false, null, null, null,
            comunicaciones, comunicaciones == ComunicacionesComerciales.SinIndicar ? null : new DateOnly(2025, 3, 12));

    private static ContactabilidadDto Contacto(Guid sujeto, DireccionSujetoDto[]? direcciones = null, params ContactoSujetoDto[] personas) =>
        new(sujeto, null, null, null, null, [], personas, direcciones ?? [], [], new ConsentimientoComunicaciones(ComunicacionesComerciales.SinIndicar));

    private static ContactoSujetoDto Persona(Guid sujeto, string nombre, bool principal = false, string? cargo = null) =>
        new(Guid.NewGuid(), sujeto, nombre, cargo, null, null, null, principal);

    private static DireccionSujetoDto Envio(Guid sujeto, string calle, bool predeterminada, string? nombre = null, string? contacto = null,
        string cp = "46980", string poblacion = "Paterna", string provincia = "Valencia/València", string pais = "ES") =>
        new(Guid.NewGuid(), sujeto, UsoDireccion.Envio, nombre, calle, cp, poblacion, provincia, pais, predeterminada, contacto);

    private static ListadoTercerosDto Listado(ClaseListadoTerceros clase, params LineaListadoTercerosDto[] lineas) =>
        new(clase, ConsultarListadoTerceros.Titulo(clase), Hoy, AgrupacionListadoTerceros.Ninguna, OrdenListadoTerceros.Nombre, ["Con email"],
            [new GrupoListadoTercerosDto("todos", "Todos", lineas)], ConsultarListadoTerceros.Resumir(lineas));

    // ---- Formatos ----

    [Fact]
    public void Los_formatos_caben_en_un_A4_y_se_buscan_por_codigo()
    {
        FormatosEtiquetas.Todos.Should().OnlyContain(f => f.CabeEnA4);
        FormatosEtiquetas.Todos.Select(f => f.Codigo).Should().OnlyHaveUniqueItems().And.Contain(FormatosEtiquetas.Defecto);
        FormatosEtiquetas.Buscar(" 70X42 ")!.PorHoja.Should().Be(21);
        FormatosEtiquetas.Buscar("70x37")!.PorHoja.Should().Be(24);
        FormatosEtiquetas.Buscar("99x67")!.PorHoja.Should().Be(8);
        FormatosEtiquetas.Buscar("A5").Should().BeNull();
        FormatosEtiquetas.Buscar(null).Should().BeNull();

        // Tres de 75 mm no caben a lo ancho.
        new FormatoEtiquetas("x", "x", 3, 8, 75f, 37f, 0f, 0f).CabeEnA4.Should().BeFalse();
    }

    [Fact]
    public void El_impreso_de_etiquetas_valida_formato_posicion_tope_y_etiquetas_vacias()
    {
        var formato = FormatosEtiquetas.Buscar("70x37")!;
        IReadOnlyList<string> una = ["Bar La Plaza", "Calle Mayor 1"];

        GenerarPdfEtiquetas.Validar(new HojasEtiquetasPdf("Etiquetas", formato, [una], 24)).EsCorrecto.Should().BeTrue();
        GenerarPdfEtiquetas.Validar(new HojasEtiquetasPdf("Etiquetas", formato, [una], 25)).Error.Codigo.Should().Be("etiquetas.posicion_invalida");
        GenerarPdfEtiquetas.Validar(new HojasEtiquetasPdf("Etiquetas", formato, [una], 0)).Error.Codigo.Should().Be("etiquetas.posicion_invalida");
        GenerarPdfEtiquetas.Validar(new HojasEtiquetasPdf("Etiquetas", new FormatoEtiquetas("x", "x", 3, 9, 70f, 37f, 0f, 0f), [una]))
            .Error.Codigo.Should().Be("etiquetas.formato_invalido");
        GenerarPdfEtiquetas.Validar(new HojasEtiquetasPdf("Etiquetas", formato, [una, [" "]])).Error.Codigo.Should().Be("etiquetas.vacia");
        GenerarPdfEtiquetas.Validar(new HojasEtiquetasPdf("Etiquetas", formato, Enumerable.Repeat(una, GenerarPdfEtiquetas.MaximoEtiquetas + 1).ToList()))
            .Error.Codigo.Should().Be("etiquetas.demasiadas");
        GenerarPdfEtiquetas.Validar(new HojasEtiquetasPdf(" ", formato, [una])).Error.Codigo.Should().Be("informe.titulo_requerido");

        // 24 por hoja empezando en la 20: 5 + 24 + 1.
        new HojasEtiquetasPdf("Etiquetas", formato, Enumerable.Repeat(una, 30).ToList(), 20).Hojas.Should().Be(3);
        new HojasEtiquetasPdf("Etiquetas", formato, []).Hojas.Should().Be(0);
    }

    [Fact]
    public void Las_opciones_de_etiquetas_dan_el_formato_y_rechazan_posicion_copias_y_formato_desconocido()
    {
        new OpcionesEtiquetasTerceros().Validar().Valor.Codigo.Should().Be(FormatosEtiquetas.Defecto);
        new OpcionesEtiquetasTerceros("99x38", Posicion: 14).Validar().Valor.PorHoja.Should().Be(14);
        new OpcionesEtiquetasTerceros("99x38", Posicion: 15).Validar().Error.Codigo.Should().Be("etiquetas.posicion_invalida");
        new OpcionesEtiquetasTerceros(Copias: 0).Validar().Error.Codigo.Should().Be("etiquetas.copias_invalidas");
        new OpcionesEtiquetasTerceros(Copias: GenerarPdfEtiquetas.MaximoCopias + 1).Validar().Error.Codigo.Should().Be("etiquetas.copias_invalidas");
        new OpcionesEtiquetasTerceros("carta").Validar().Error.Codigo.Should().Be("etiquetas.formato_invalido");
    }

    // ---- Etiquetas ----

    [Fact]
    public void La_etiqueta_fiscal_lleva_nombre_contacto_calle_y_localidad_sin_repetir_la_provincia()
    {
        var s = Guid.NewGuid();
        var l = L("Frutas del Turia SL", sujeto: s, nombreComercial: "Frutas Turia");
        var contacto = Contacto(s, null, Persona(s, "Rosa Pardo", cargo: "Compras"), Persona(s, "Elena Navarro", principal: true, cargo: "Gerente"));

        var etiqueta = ConsultarListadoTerceros.Etiqueta(l, contacto, new OpcionesEtiquetasTerceros())!;

        etiqueta.Lineas.Should().Equal("Frutas del Turia SL", "A/A Elena Navarro", "Calle de Colón 24", "46004 Valencia");
        etiqueta.DeEnvio.Should().BeFalse();

        ConsultarListadoTerceros.Etiqueta(l, contacto, new OpcionesEtiquetasTerceros(ConContacto: false, NombreComercial: true))!
            .Lineas.Should().Equal("Frutas Turia", "Calle de Colón 24", "46004 Valencia");
    }

    [Fact]
    public void La_provincia_va_aparte_si_no_es_la_poblacion_y_el_pais_si_no_es_Espana()
    {
        ConsultarListadoTerceros.Etiqueta(L("Bodegas Requena", poblacion: "Requena", cp: "46340"), null, new OpcionesEtiquetasTerceros())!
            .Lineas.Should().Equal("Bodegas Requena", "Calle de Colón 24", "46340 Requena", "Valencia/València");

        ConsultarListadoTerceros.Etiqueta(L("Hortícola Lisboa Lda", calle: "Rua Augusta 10", cp: "1100-048", poblacion: "Lisboa", provincia: null, pais: "pt"),
                null, new OpcionesEtiquetasTerceros())!
            .Lineas.Should().Equal("Hortícola Lisboa Lda", "Rua Augusta 10", "1100-048 Lisboa", "PORTUGAL");
    }

    [Fact]
    public void La_etiqueta_de_envio_usa_la_predeterminada_con_su_contacto_y_si_no_hay_la_fiscal()
    {
        var s = Guid.NewGuid();
        var contacto = Contacto(s,
            [Envio(s, "Polígono Fuente del Jarro, calle 2", false, "Nave 3"), Envio(s, "Avenida Tres Cruces 8", true, "Almacén Paterna", "Jefe de muelle")],
            Persona(s, "Elena Navarro", principal: true));

        var etiqueta = ConsultarListadoTerceros.Etiqueta(L("Frutas del Turia SL", sujeto: s), contacto, new OpcionesEtiquetasTerceros(Direccion: DireccionEtiqueta.Envio))!;
        etiqueta.Lineas.Should().Equal("Frutas del Turia SL", "Almacén Paterna", "A/A Jefe de muelle", "Avenida Tres Cruces 8", "46980 Paterna", "Valencia/València");
        etiqueta.DeEnvio.Should().BeTrue();

        // Sin dirección de envío, la fiscal; la persona de contacto, la principal.
        var sinEnvio = ConsultarListadoTerceros.Etiqueta(L("Bar La Plaza", sujeto: s), Contacto(s, null, Persona(s, "Luis")),
            new OpcionesEtiquetasTerceros(Direccion: DireccionEtiqueta.Envio))!;
        sinEnvio.Lineas.Should().Equal("Bar La Plaza", "A/A Luis", "Calle de Colón 24", "46004 Valencia");
        sinEnvio.DeEnvio.Should().BeFalse();
    }

    [Fact]
    public void Sin_direccion_no_hay_etiqueta_y_el_conjunto_cuenta_copias_y_hojas()
    {
        var sinDireccion = L("Gestoría sin domicilio", codigo: "7", calle: null, cp: null, poblacion: null, provincia: null);
        ConsultarListadoTerceros.Etiqueta(sinDireccion, null, new OpcionesEtiquetasTerceros()).Should().BeNull();

        var lineas = Enumerable.Range(1, 10).Select(i => L($"Cliente {i:D2}")).Append(sinDireccion).ToArray();
        var etiquetas = ConsultarListadoTerceros.ComponerEtiquetas(Listado(ClaseListadoTerceros.Clientes, lineas), new Dictionary<Guid, ContactabilidadDto>(),
            new OpcionesEtiquetasTerceros("70x37", Posicion: 20, Copias: 2), FormatosEtiquetas.Buscar("70x37")!).Valor;

        etiquetas.Titulo.Should().Be("Etiquetas de clientes");
        etiquetas.Etiquetas.Should().HaveCount(10);
        etiquetas.SinDireccion.Should().Equal("7 · Gestoría sin domicilio");
        etiquetas.TotalEtiquetas.Should().Be(20);
        etiquetas.Hojas.Should().Be(2); // 19 huecos saltados + 20 etiquetas = 39 → 2 hojas de 24
        etiquetas.Filtros.Should().Equal("Con email");

        var hojas = ImpresoCorrespondenciaTerceros.Hojas(etiquetas, Hoy);
        hojas.Etiquetas.Should().HaveCount(20);
        hojas.Etiquetas[0].Should().BeSameAs(hojas.Etiquetas[1]); // las copias, seguidas
        hojas.Etiquetas[1][0].Should().Be("Cliente 01");
        hojas.Etiquetas[2][0].Should().Be("Cliente 02");
        hojas.Posicion.Should().Be(20);
        hojas.NombreArchivo.Should().Be("etiquetas-clientes-20261221.pdf");
    }

    [Fact]
    public void Demasiadas_etiquetas_con_las_copias_es_un_error()
    {
        var lineas = Enumerable.Range(1, 501).Select(i => L($"Cliente {i}")).ToArray();
        var r = ConsultarListadoTerceros.ComponerEtiquetas(Listado(ClaseListadoTerceros.Clientes, lineas), new Dictionary<Guid, ContactabilidadDto>(),
            new OpcionesEtiquetasTerceros(Copias: 10), FormatosEtiquetas.Buscar("70x37")!);

        r.EsFallo.Should().BeTrue();
        r.Error.Codigo.Should().Be("etiquetas.demasiadas");
    }

    // ---- Mailing ----

    private static readonly LineaListadoTercerosDto Acepta1 = L("Alfa SL", "1", email: "hola@alfa.es", comunicaciones: ComunicacionesComerciales.Acepta);
    private static readonly LineaListadoTercerosDto Rechaza = L("Beta SL", "2", email: "beta@beta.es", comunicaciones: ComunicacionesComerciales.Rechaza);
    private static readonly LineaListadoTercerosDto SinIndicar = L("Gamma SL", "3", email: "gamma@gamma.es");
    private static readonly LineaListadoTercerosDto PotencialSinIndicar = L("Delta SL", "4", email: "delta@delta.es", potencial: true);
    private static readonly LineaListadoTercerosDto AceptaSinEmail = L("Épsilon SL", "5", comunicaciones: ComunicacionesComerciales.Acepta);
    private static readonly LineaListadoTercerosDto AceptaRepetido = L("Alfa Norte SL", "6", email: "HOLA@alfa.es", comunicaciones: ComunicacionesComerciales.Acepta);
    private static readonly LineaListadoTercerosDto Acepta2 = L("Zeta; SL", "7", email: "zeta@zeta.es", comunicaciones: ComunicacionesComerciales.Acepta);

    private static readonly LineaListadoTercerosDto[] Mezcla = [Acepta1, Rechaza, SinIndicar, PotencialSinIndicar, AceptaSinEmail, AceptaRepetido, Acepta2];

    [Fact]
    public void El_mailing_solo_lleva_a_los_que_aceptan_con_email_y_sin_repetir()
    {
        var personas = new Dictionary<Guid, ContactabilidadDto>
        {
            [Acepta1.SujetoId!.Value] = Contacto(Acepta1.SujetoId!.Value, null, Persona(Acepta1.SujetoId!.Value, "Elena Navarro", true, "Gerente")),
        };
        var mailing = ConsultarListadoTerceros.ComponerMailing(Listado(ClaseListadoTerceros.Clientes, Mezcla), personas, new OpcionesMailingTerceros());

        mailing.Titulo.Should().Be("Mailing a clientes");
        mailing.Total.Should().Be(7);
        mailing.IncluyeSinIndicar.Should().BeFalse();
        mailing.Destinatarios.Select(d => d.Nombre).Should().Equal("Alfa SL", "Zeta; SL");
        mailing.Destinatarios[0].Contacto.Should().Be("Elena Navarro");
        mailing.Destinatarios[0].FechaComunicaciones.Should().Be(new DateOnly(2025, 3, 12));
        mailing.Excluidos.Should().Be(new ExcluidosMailingDto(Rechazan: 1, SinConsentimiento: 2, SinEmail: 1, Repetidos: 1));
        mailing.Excluidos.Total.Should().Be(5);
    }

    [Fact]
    public void Con_sin_indicar_entran_los_clientes_con_relacion_previa_pero_no_los_potenciales_ni_los_que_rechazan()
    {
        var mailing = ConsultarListadoTerceros.ComponerMailing(Listado(ClaseListadoTerceros.Clientes, Mezcla), new Dictionary<Guid, ContactabilidadDto>(),
            new OpcionesMailingTerceros(IncluirSinIndicar: true));

        mailing.IncluyeSinIndicar.Should().BeTrue();
        mailing.Destinatarios.Select(d => d.Nombre).Should().Equal("Alfa SL", "Gamma SL", "Zeta; SL");
        mailing.Excluidos.Should().Be(new ExcluidosMailingDto(Rechazan: 1, SinConsentimiento: 1, SinEmail: 1, Repetidos: 1));
    }

    [Fact]
    public void A_proveedores_sin_indicar_nunca_se_les_escribe()
    {
        var mailing = ConsultarListadoTerceros.ComponerMailing(Listado(ClaseListadoTerceros.Proveedores, Mezcla), new Dictionary<Guid, ContactabilidadDto>(),
            new OpcionesMailingTerceros(IncluirSinIndicar: true));

        mailing.IncluyeSinIndicar.Should().BeFalse();
        mailing.Titulo.Should().Be("Mailing a proveedores");
        mailing.Destinatarios.Select(d => d.Nombre).Should().Equal("Alfa SL", "Zeta; SL");
    }

    [Fact]
    public void El_csv_del_mailing_lleva_el_email_delante_y_escapa_el_separador()
    {
        var mailing = ConsultarListadoTerceros.ComponerMailing(Listado(ClaseListadoTerceros.Clientes, Mezcla), new Dictionary<Guid, ContactabilidadDto>(),
            new OpcionesMailingTerceros());
        var filas = ImpresoCorrespondenciaTerceros.Csv(mailing).TrimEnd('\n').Split('\n');

        filas[0].Should().Be("Email;Nombre;Contacto;Código;Población;Provincia;Comunicaciones comerciales;Fecha comunicaciones");
        filas[1].Should().Be("hola@alfa.es;Alfa SL;;1;Valencia;Valencia/València;Acepta;12/03/2025");
        filas[2].Should().Be("zeta@zeta.es;\"Zeta; SL\";;7;Valencia;Valencia/València;Acepta;12/03/2025");
        ImpresoCorrespondenciaTerceros.NombreArchivo(ClaseListadoTerceros.ProveedoresYAcreedores, Hoy, "mailing", "csv")
            .Should().Be("mailing-proveedores-y-acreedores-20261221.csv");
    }

    // ---- Filtro del listado ----

    [Fact]
    public void El_listado_filtra_por_el_consentimiento_y_lo_describe()
    {
        static IEnumerable<string> Nombres(ComunicacionesListado filtro) =>
            ConsultarListadoTerceros.Componer(Mezcla, new FiltroListadoTerceros(Comunicaciones: filtro), Hoy).Grupos.SelectMany(g => g.Terceros).Select(l => l.Nombre);

        Nombres(ComunicacionesListado.Acepta).Should().BeEquivalentTo("Alfa SL", "Épsilon SL", "Alfa Norte SL", "Zeta; SL");
        Nombres(ComunicacionesListado.Rechaza).Should().Equal("Beta SL");
        Nombres(ComunicacionesListado.SinIndicar).Should().BeEquivalentTo("Gamma SL", "Delta SL");
        Nombres(ComunicacionesListado.NoRechaza).Should().HaveCount(6).And.NotContain("Beta SL");

        ConsultarListadoTerceros.DescribirComunicaciones(ComunicacionesListado.Acepta).Should().Be("Aceptan comunicaciones comerciales");
        ConsultarListadoTerceros.NombreComunicaciones(ComunicacionesComerciales.Rechaza).Should().Be("No acepta");
    }
}
