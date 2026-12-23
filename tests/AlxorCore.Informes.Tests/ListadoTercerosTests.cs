using AlxorCore.Documentos.Aplicacion;
using AlxorCore.Informes.Aplicacion;
using AlxorCore.Nucleo.Comun;
using AlxorCore.Terceros.Aplicacion;
using AlxorCore.Terceros.Dominio;
using FluentAssertions;
using Xunit;

namespace AlxorCore.Informes.Tests;

/// <summary>T7e3a: filtros, orden y grupos del listado de terceros, y su impreso, su detalle de datos y su CSV.</summary>
public class ListadoTercerosTests
{
    private static readonly Guid Luis = Guid.NewGuid();
    private static readonly Guid Ana = Guid.NewGuid();
    private static readonly Guid Vegas = Guid.NewGuid();
    private static readonly DateOnly Hoy = new(2026, 12, 21);

    private static LineaListadoTercerosDto L(
        string? codigo, string nombre, string? cp = "06800", string? poblacion = "Mérida", string? provincia = "Badajoz", string? pais = "ES",
        string? email = null, string? telefono = null, string? movil = null, Guid? comercial = null, string? nombreComercial = null,
        Guid? zona = null, string? nombreZona = null, string? tipo = null, bool activo = true, DateOnly? alta = null, bool potencial = false,
        bool acreedor = false, TipoAcreedor? tipoAcreedor = null, NivelBloqueo? bloqueo = null, string? nif = null, string? calle = "Calle Mayor 1") =>
        new(Guid.NewGuid(), Guid.NewGuid(), codigo, nombre, null, nif, calle, cp, poblacion, provincia, pais, telefono, movil, email, null, null,
            comercial, nombreComercial, zona, nombreZona, tipo, "Transferencia a 30 días", activo, alta ?? new DateOnly(2026, 3, 1),
            activo ? null : new DateOnly(2026, 10, 1), potencial, acreedor, tipoAcreedor, bloqueo, bloqueo is null ? null : "Impagos");

    private static readonly LineaListadoTercerosDto Frutas = L("10", "Frutas Guadiana SL", cp: "06800", email: "pedidos@frutas.example", telefono: "924 300 100",
        comercial: Luis, nombreComercial: "Luis Pardo", zona: Vegas, nombreZona: "Vegas Bajas", tipo: "Mayorista", bloqueo: NivelBloqueo.Aviso, nif: "B06111111");
    private static readonly LineaListadoTercerosDto Bar = L("2", "Bar La Plaza", cp: "06300", poblacion: "Zafra", movil: "609 000 111",
        comercial: Ana, nombreComercial: "Ana Vega", tipo: "Hostelería", alta: new DateOnly(2026, 11, 15));
    private static readonly LineaListadoTercerosDto Almacenes = L("3", "almacenes Zafra SA", cp: "06300", poblacion: "Zafra", email: "info@zafra.example",
        comercial: Luis, nombreComercial: "Luis Pardo", zona: Vegas, nombreZona: "Vegas Bajas", tipo: "mayorista");
    private static readonly LineaListadoTercerosDto Lisboa = L("A7", "Hortícola Lisboa Lda", cp: "1100-148", poblacion: "Lisboa", provincia: null, pais: "PT",
        potencial: true, alta: new DateOnly(2026, 12, 1));
    private static readonly LineaListadoTercerosDto Cerrado = L("4", "Cerrado SL", cp: null, poblacion: null, provincia: null, comercial: Ana,
        nombreComercial: "Ana Vega", activo: false, calle: null);

    private static readonly LineaListadoTercerosDto[] Todos = [Almacenes, Lisboa, Cerrado, Bar, Frutas];

    private static ListadoTercerosDto Componer(FiltroListadoTerceros filtro) => ConsultarListadoTerceros.Componer(Todos, filtro, Hoy);

    private static IEnumerable<string> Nombres(FiltroListadoTerceros filtro) => Componer(filtro).Grupos.SelectMany(g => g.Terceros).Select(l => l.Nombre);

    [Fact]
    public void Sin_filtros_lista_los_de_alta_por_nombre_en_un_solo_grupo_con_sus_cifras()
    {
        var listado = Componer(new FiltroListadoTerceros());

        listado.Titulo.Should().Be("Listado de clientes");
        listado.Grupos.Should().ContainSingle().Which.Nombre.Should().Be("Todos los clientes");
        Nombres(new FiltroListadoTerceros()).Should().Equal("almacenes Zafra SA", "Bar La Plaza", "Frutas Guadiana SL", "Hortícola Lisboa Lda");
        listado.Resumen.Should().Be(new ResumenListadoTercerosDto(Total: 4, ConEmail: 2, ConTelefono: 2, ConBloqueo: 1, DeBaja: 0, Potenciales: 1));
    }

    [Fact]
    public void Busca_por_nombre_codigo_nif_poblacion_y_email_sin_distinguir_mayusculas()
    {
        Nombres(new FiltroListadoTerceros(Texto: "ZAFRA")).Should().Equal("almacenes Zafra SA", "Bar La Plaza");
        Nombres(new FiltroListadoTerceros(Texto: "b06111")).Should().Equal("Frutas Guadiana SL");
        Nombres(new FiltroListadoTerceros(Texto: "a7")).Should().Equal("Hortícola Lisboa Lda");
        Nombres(new FiltroListadoTerceros(Texto: "@zafra")).Should().Equal("almacenes Zafra SA");
    }

    [Fact]
    public void Filtra_por_comercial_zona_y_tipo_y_por_los_que_no_tienen()
    {
        Nombres(new FiltroListadoTerceros(ComercialId: Luis)).Should().Equal("almacenes Zafra SA", "Frutas Guadiana SL");
        Nombres(new FiltroListadoTerceros(ComercialId: Guid.Empty)).Should().Equal("Hortícola Lisboa Lda");
        Nombres(new FiltroListadoTerceros(ZonaId: Guid.Empty)).Should().Equal("Bar La Plaza", "Hortícola Lisboa Lda");
        Nombres(new FiltroListadoTerceros(Tipo: " MAYORISTA ")).Should().Equal("almacenes Zafra SA", "Frutas Guadiana SL");
        Nombres(new FiltroListadoTerceros(Tipo: "SIN")).Should().Equal("Hortícola Lisboa Lda");
    }

    [Fact]
    public void Filtra_por_provincia_pais_codigos_postales_y_fecha_de_alta()
    {
        Nombres(new FiltroListadoTerceros(Provincia: "badajoz")).Should().Equal("almacenes Zafra SA", "Bar La Plaza", "Frutas Guadiana SL");
        Nombres(new FiltroListadoTerceros(Provincia: "Badajoz/Badajoz")).Should().HaveCount(3);
        ConsultarListadoTerceros.MismaProvincia("Valencia/València", "valencia").Should().BeTrue();
        ConsultarListadoTerceros.MismaProvincia("Alicante", "Alicante/Alacant").Should().BeTrue();
        ConsultarListadoTerceros.MismaProvincia("Araba/Álava", "Álava").Should().BeTrue();
        ConsultarListadoTerceros.MismaProvincia("Valencia", "Valladolid").Should().BeFalse();
        ConsultarListadoTerceros.MismaProvincia(null, "Valencia").Should().BeFalse();
        Nombres(new FiltroListadoTerceros(Pais: "pt")).Should().Equal("Hortícola Lisboa Lda");
        Nombres(new FiltroListadoTerceros(Pais: "ES")).Should().HaveCount(3);
        Nombres(new FiltroListadoTerceros(CodigoPostalDesde: "06300", CodigoPostalHasta: "06399")).Should().Equal("almacenes Zafra SA", "Bar La Plaza");
        Nombres(new FiltroListadoTerceros(CodigoPostalDesde: "06500", Estado: EstadoListadoTerceros.Todos))
            .Should().Equal(new[] { "Frutas Guadiana SL", "Hortícola Lisboa Lda" }, "el que no tiene código postal no entra en un rango");
        Nombres(new FiltroListadoTerceros(AltaDesde: new DateOnly(2026, 11, 1))).Should().Equal("Bar La Plaza", "Hortícola Lisboa Lda");
        Nombres(new FiltroListadoTerceros(AltaHasta: new DateOnly(2026, 11, 30))).Should().Equal("almacenes Zafra SA", "Bar La Plaza", "Frutas Guadiana SL");
    }

    [Fact]
    public void Filtra_por_estado_potenciales_bloqueos_y_email()
    {
        Nombres(new FiltroListadoTerceros(Estado: EstadoListadoTerceros.Baja)).Should().Equal("Cerrado SL");
        Nombres(new FiltroListadoTerceros(Estado: EstadoListadoTerceros.Todos)).Should().HaveCount(5);
        Nombres(new FiltroListadoTerceros(Potenciales: PotencialesListado.Solo)).Should().Equal("Hortícola Lisboa Lda");
        Nombres(new FiltroListadoTerceros(Potenciales: PotencialesListado.Excluir)).Should().NotContain("Hortícola Lisboa Lda").And.HaveCount(3);
        Nombres(new FiltroListadoTerceros(SoloBloqueados: true)).Should().Equal("Frutas Guadiana SL");
        Nombres(new FiltroListadoTerceros(ConEmail: true)).Should().Equal("almacenes Zafra SA", "Frutas Guadiana SL");
        Nombres(new FiltroListadoTerceros(ConEmail: false)).Should().Equal("Bar La Plaza", "Hortícola Lisboa Lda");
    }

    [Fact]
    public void Filtra_los_acreedores_por_su_tipo()
    {
        LineaListadoTercerosDto[] compras =
        [
            L("1", "Papelería Turia SL"),
            L("2", "Laura Gómez", acreedor: true, tipoAcreedor: TipoAcreedor.Profesional),
            L("3", "Eléctrica del Turia", acreedor: true, tipoAcreedor: TipoAcreedor.Suministros),
        ];
        var filtro = new FiltroListadoTerceros(ClaseListadoTerceros.ProveedoresYAcreedores, TipoAcreedor: TipoAcreedor.Profesional);

        ConsultarListadoTerceros.Componer(compras, filtro, Hoy).Grupos.Single().Terceros.Should().ContainSingle().Which.Nombre.Should().Be("Laura Gómez");
    }

    [Fact]
    public void Ordena_por_codigo_como_numero_por_codigo_postal_y_por_poblacion_con_los_vacios_al_final()
    {
        Nombres(new FiltroListadoTerceros(Orden: OrdenListadoTerceros.Codigo))
            .Should().Equal("Bar La Plaza", "almacenes Zafra SA", "Frutas Guadiana SL", "Hortícola Lisboa Lda");
        Nombres(new FiltroListadoTerceros(Orden: OrdenListadoTerceros.CodigoPostal, Estado: EstadoListadoTerceros.Todos))
            .Should().Equal("almacenes Zafra SA", "Bar La Plaza", "Frutas Guadiana SL", "Hortícola Lisboa Lda", "Cerrado SL");
        Nombres(new FiltroListadoTerceros(Orden: OrdenListadoTerceros.Poblacion, Estado: EstadoListadoTerceros.Todos))
            .Should().Equal("Hortícola Lisboa Lda", "Frutas Guadiana SL", "almacenes Zafra SA", "Bar La Plaza", "Cerrado SL");
    }

    [Fact]
    public void Agrupa_por_comercial_provincia_y_pais_con_los_sin_asignar_al_final()
    {
        var porComercial = Componer(new FiltroListadoTerceros(Agrupar: AgrupacionListadoTerceros.Comercial));
        porComercial.Grupos.Select(g => (g.Nombre, g.Terceros.Count)).Should().Equal(("Ana Vega", 1), ("Luis Pardo", 2), ("Sin comercial", 1));

        var porProvincia = Componer(new FiltroListadoTerceros(Agrupar: AgrupacionListadoTerceros.Provincia));
        porProvincia.Grupos.Select(g => g.Nombre).Should().Equal("Badajoz", "Sin provincia");

        var valencianos = ConsultarListadoTerceros.Componer(
            [L("1", "Uno SL", cp: "46004", poblacion: "Valencia", provincia: "Valencia", calle: null),
             L("2", "Dos SL", cp: "46100", poblacion: "Burjassot", provincia: "Valencia/València", calle: null),
             L("3", "Tres SL", cp: "46600", poblacion: "Alzira", provincia: "valència", calle: null)],
            new FiltroListadoTerceros(Agrupar: AgrupacionListadoTerceros.Provincia), new DateOnly(2026, 12, 21));
        valencianos.Grupos.Should().ContainSingle().Which.Nombre.Should().Be("Valencia/València", "es la misma provincia en sus dos lenguas");
        valencianos.Grupos[0].Terceros.Single(l => l.Nombre == "Uno SL").Domicilio.Should().Be("46004 Valencia", "la provincia no se repite si es la población");
        valencianos.Grupos[0].Terceros.Single(l => l.Nombre == "Dos SL").Domicilio.Should().Be("46100 Burjassot (Valencia/València)");
        CodigosPostales.NombreOficial(" alicante ").Should().Be("Alicante/Alacant");
        CodigosPostales.NombreOficial("Bretaña").Should().Be("Bretaña");
        CodigosPostales.NombreOficial(" ").Should().BeNull();

        var porPais = Componer(new FiltroListadoTerceros(Agrupar: AgrupacionListadoTerceros.Pais));
        porPais.Grupos.Select(g => (g.Clave, g.Nombre)).Should().Equal(("ES", "España"), ("PT", "Portugal"));
    }

    [Fact]
    public void Valida_que_los_filtros_casen_con_la_clase_y_los_rangos_esten_en_orden()
    {
        new FiltroListadoTerceros(ClaseListadoTerceros.Proveedores, ComercialId: Luis).Validar().Error.Codigo.Should().Be("informe.filtro_solo_clientes");
        new FiltroListadoTerceros(ClaseListadoTerceros.Acreedores, Agrupar: AgrupacionListadoTerceros.Zona).Validar().Error.Codigo
            .Should().Be("informe.filtro_solo_clientes");
        new FiltroListadoTerceros(ClaseListadoTerceros.Proveedores, Potenciales: PotencialesListado.Solo).Validar().Error.Codigo
            .Should().Be("informe.filtro_solo_clientes");
        new FiltroListadoTerceros(ClaseListadoTerceros.Proveedores, TipoAcreedor: TipoAcreedor.Profesional).Validar().Error.Codigo
            .Should().Be("informe.filtro_solo_acreedores");
        new FiltroListadoTerceros(CodigoPostalDesde: "46000", CodigoPostalHasta: "44000").Validar().Error.Codigo.Should().Be("informe.rango_invalido");
        new FiltroListadoTerceros(AltaDesde: Hoy, AltaHasta: Hoy.AddDays(-1)).Validar().Error.Codigo.Should().Be("informe.rango_invalido");
        new FiltroListadoTerceros(ClaseListadoTerceros.Acreedores, TipoAcreedor: TipoAcreedor.Arrendador, Agrupar: AgrupacionListadoTerceros.Tipo)
            .Validar().EsCorrecto.Should().BeTrue();
    }

    [Fact]
    public void El_email_principal_es_el_general_luego_el_de_la_ficha_otro_uso_y_el_de_la_persona_principal()
    {
        var s = Guid.NewGuid();
        EmailSujetoDto Email(string e, UsoCorreo uso) => new(Guid.NewGuid(), s, e, uso, null);
        ContactoSujetoDto Persona(string nombre, string? email, bool principal, string? cargo = null) => new(Guid.NewGuid(), s, nombre, cargo, null, null, email, principal);
        ContactabilidadDto Contacto(EmailSujetoDto[] emails, ContactoSujetoDto[] personas) => new(s, null, null, null, null, emails, personas, [], [], new(ComunicacionesComerciales.SinIndicar));

        var completo = Contacto([Email("facturas@x.es", UsoCorreo.Facturas), Email("hola@x.es", UsoCorreo.General)], [Persona("Ana", "ana@x.es", true)]);
        ConsultarListadoTerceros.EmailPrincipal("ficha@x.es", completo).Should().Be("hola@x.es");
        ConsultarListadoTerceros.EmailPrincipal("ficha@x.es", Contacto([Email("facturas@x.es", UsoCorreo.Facturas)], [])).Should().Be("ficha@x.es");
        ConsultarListadoTerceros.EmailPrincipal(" ", Contacto([Email("facturas@x.es", UsoCorreo.Facturas)], [])).Should().Be("facturas@x.es");
        ConsultarListadoTerceros.EmailPrincipal(null, Contacto([], [Persona("Ana", "ana@x.es", true)])).Should().Be("ana@x.es");
        ConsultarListadoTerceros.EmailPrincipal(null, null).Should().BeNull();

        ConsultarListadoTerceros.ContactoPrincipal(Contacto([], [Persona("Beatriz", null, false), Persona("Ana", null, true, "Gerente")]))
            .Should().Be("Ana (Gerente)");
        ConsultarListadoTerceros.ContactoPrincipal(Contacto([], [Persona("Beatriz", null, false)])).Should().Be("Beatriz");
    }

    [Fact]
    public void El_impreso_quita_las_columnas_del_grupo_y_cabecea_cada_grupo_con_su_numero()
    {
        var sinAgrupar = ImpresoListadoTerceros.Pdf(Componer(new FiltroListadoTerceros()));
        sinAgrupar.Titulo.Should().Be("Listado de clientes");
        sinAgrupar.Columnas.Select(c => c.Titulo).Should().Equal(
            "Código", "Cliente", "NIF", "Domicilio", "Teléfonos", "Email", "Contacto", "Comercial", "Zona", "Tipo", "Situación");
        sinAgrupar.Filas.Should().HaveCount(4);
        sinAgrupar.Filas[0][3].Should().Be("Calle Mayor 1\n06300 Zafra (Badajoz)");
        sinAgrupar.Filas[3][3].Should().Be("Calle Mayor 1\n1100-148 Lisboa · Portugal");
        sinAgrupar.Filas[2][10].Should().Be("Aviso");
        sinAgrupar.Totales![1].Should().Be("Total · 4 clientes");
        sinAgrupar.Subtitulo.Should().Be("A 21/12/2026 · Por nombre");

        var porZona = ImpresoListadoTerceros.Pdf(Componer(new FiltroListadoTerceros(Agrupar: AgrupacionListadoTerceros.Zona, Orden: OrdenListadoTerceros.Codigo)));
        porZona.Columnas.Select(c => c.Titulo).Should().NotContain("Zona").And.Contain("Comercial");
        porZona.Filas[0][0].Should().Be("Vegas Bajas · 2 clientes");
        porZona.Estilos![0].Should().Be(EstiloFilaInforme.Grupo);
        porZona.Subtitulo.Should().EndWith("Por código");

        var compras = ConsultarListadoTerceros.Componer([L("1", "Papelería Turia SL"), L("2", "Laura Gómez", acreedor: true, tipoAcreedor: TipoAcreedor.Profesional)],
            new FiltroListadoTerceros(ClaseListadoTerceros.ProveedoresYAcreedores), Hoy);
        var impreso = ImpresoListadoTerceros.Pdf(compras);
        impreso.Columnas.Select(c => c.Titulo).Should().NotContain(["Comercial", "Zona"]);
        impreso.Filas[0][7].Should().Be("Acreedor · Profesional independiente");
        impreso.Totales![1].Should().Be("Total · 2 terceros");
    }

    [Fact]
    public void El_csv_lleva_una_fila_por_tercero_con_el_grupo_y_las_columnas_de_su_clase()
    {
        var csv = ImpresoListadoTerceros.Csv(Componer(new FiltroListadoTerceros(Agrupar: AgrupacionListadoTerceros.Comercial)));
        var lineas = csv.Split('\n', StringSplitOptions.RemoveEmptyEntries);

        lineas.Should().HaveCount(5);
        lineas[0].Should().StartWith("Grupo;Código;Nombre;Nombre comercial;NIF;Domicilio;Código postal;Población;Provincia;País;Teléfono;Móvil;Email;Web;Contacto;Tipo;Comercial;Zona;")
            .And.EndWith("Forma de pago;Situación;Alta;Baja;Comunicaciones comerciales;Fecha comunicaciones");
        lineas[1].Should().EndWith(";Sin indicar;");
        lineas[1].Should().StartWith("Ana Vega;2;Bar La Plaza;");
        lineas[4].Should().Contain(";Portugal;").And.Contain("Potencial");

        var acreedores = ImpresoListadoTerceros.Csv(ConsultarListadoTerceros.Componer(
            [L("2", "Laura; asesora", acreedor: true, tipoAcreedor: TipoAcreedor.Profesional)], new FiltroListadoTerceros(ClaseListadoTerceros.Acreedores), Hoy));
        acreedores.Should().Contain("Tipo;Tipo de acreedor;Forma de pago").And.NotContain(";Acreedor;");
        acreedores.Should().Contain("\"Laura; asesora\"").And.Contain("Profesional independiente");
    }

    [Fact]
    public void El_detalle_imprime_la_ficha_completa_de_cada_cliente_con_sus_avisos_y_su_contacto()
    {
        var s = Guid.NewGuid();
        var cliente = new ClienteDto(Frutas.Id, Frutas.Nombre, Frutas.Codigo, Frutas.Nif, "pedidos@frutas.example", "Calle Mayor 1", "06800", "Mérida", "Badajoz", "ES",
            1m, true, true, "ES9121000418450200051332", "MND-7", new DateOnly(2026, 2, 1), null, "Mayorista", null, 9000m,
            EsAdministracionPublica: false, Observaciones: "Pide siempre albarán valorado.", DescuentoProntoPago: 2m, Portes: CondicionPortes.Pagados, Incoterm: "DAP");
        var contacto = new ContactabilidadDto(s, "924 300 100", null, "924 300 109", "https://frutas.example",
            [new EmailSujetoDto(Guid.NewGuid(), s, "facturas@frutas.example", UsoCorreo.Facturas, "Administración")],
            [new ContactoSujetoDto(Guid.NewGuid(), s, "Rosa Pardo", "Gerente", "924 300 101", null, "rosa@frutas.example", true, "Dirección")],
            [new DireccionSujetoDto(Guid.NewGuid(), s, UsoDireccion.Envio, "Almacén", "Polígono 4", "06810", "Calamonte", "Badajoz", "ES", true, "Jefe de almacén",
                "924 300 120", ZonaRepartoId: Vegas)],
            [],
            new ConsentimientoComunicaciones(ComunicacionesComerciales.Acepta, new DateOnly(2025, 3, 12), "Formulario web"));
        var bloqueo = new BloqueoTerceroDto(Guid.NewGuid(), s, ProcesoBloqueado.Ventas, "Revisar el riesgo", null, new DateOnly(2027, 1, 31), true, NivelBloqueo.Aviso);
        var detalle = new DetalleTerceroDto(Frutas, cliente, null, contacto, "Mayoristas 2026", "Ebro Express", cliente.Iban, [5, 20], [bloqueo],
            new Dictionary<Guid, string> { [Vegas] = "Vegas Bajas" });
        var listado = ConsultarListadoTerceros.Componer(Todos, new FiltroListadoTerceros(Texto: "Frutas"), Hoy, ["Con «Frutas»"]);

        var libro = ImpresoListadoTerceros.Detalle(listado, [detalle], unaPorPagina: true);

        libro.Titulo.Should().Be("Detalle de clientes");
        libro.UnaPorPagina.Should().BeTrue();
        libro.NombreArchivo.Should().Be("detalle-clientes-20261221.pdf");
        libro.Subtitulo.Should().Contain("Con «Frutas»");
        var ficha = libro.Fichas.Should().ContainSingle().Subject;
        ficha.Titulo.Should().Be("10 · Frutas Guadiana SL");
        ficha.Subtitulo.Should().Be("Cliente");
        var datos = ficha.Datos.ToDictionary(d => d.Etiqueta, d => d.Valor);
        datos["Domicilio"].Should().Be("Calle Mayor 1, 06800 Mérida (Badajoz)");
        datos["Fax"].Should().Be("924 300 109");
        datos["Comercial"].Should().Be("Luis Pardo");
        datos["Zona de reparto"].Should().Be("Vegas Bajas");
        datos["Días de pago"].Should().Be("5, 20");
        datos["Tarifa"].Should().Be("Mayoristas 2026");
        datos["Transportista"].Should().Be("Ebro Express");
        datos["Portes"].Should().Be("Pagados");
        datos["Dto. pronto pago"].Should().Be("2 %");
        datos["Se le factura"].Should().Be("Cada mes");
        datos["Albaranes"].Should().Be("Sin precios");
        datos["Límite de riesgo"].Should().Be("9.000,00 €");
        datos["Recargo equiv."].Should().Be("Sí");
        datos["Retención IRPF"].Should().Be("1 %");
        datos["IBAN de cobro"].Should().Be("ES9121000418450200051332");
        datos["Mandato SEPA"].Should().Be("MND-7 · firmado el 01/02/2026");
        datos["Alta"].Should().Be("01/03/2026");
        datos.Should().NotContainKey("Baja").And.NotContainKey("DIR3");
        ficha.Avisos.Should().ContainSingle().Which.Texto.Should().Be("Aviso en ventas (hasta el 31/01/2027): Revisar el riesgo");
        ficha.Secciones.Select(x => x.Titulo).Should().Equal("Personas de contacto", "Emails", "Direcciones", "Observaciones");
        ficha.Secciones[0].Filas.Single().Should().Equal("Rosa Pardo (principal)", "Gerente · Dirección", "924 300 101", "", "rosa@frutas.example");
        ficha.Secciones[1].Filas.Single().Should().Equal("facturas@frutas.example", "Facturas", "Administración");
        ficha.Secciones[2].Filas.Single()[2].Should().Be("Polígono 4, 06810 Calamonte (Badajoz)\nRuta: Vegas Bajas");
        ficha.Secciones[3].Filas.Single().Should().Equal("Internas", "Pide siempre albarán valorado.");
    }

    [Fact]
    public void El_detalle_de_un_acreedor_dado_de_baja_lleva_sus_condiciones_de_compra_y_fiscales()
    {
        var linea = L("5", "Laura Gómez Asesora Fiscal", activo: false, acreedor: true, tipoAcreedor: TipoAcreedor.Profesional, tipo: "Profesional");
        var proveedor = new ProveedorDto(linea.Id, linea.Nombre, "5", "22222222J", null, "Gran Vía 49", "46005", "Valencia", "Valencia", "ES",
            15m, false, FormaPago.Transferencia, null, "Profesional", null, null, null, EsAcreedor: true, ClaveRetencion: "G01",
            PlazoEntregaDias: 3, CodigoIvaDefecto: "IVA21", TipoAcreedor: TipoAcreedor.Profesional);
        var listado = ConsultarListadoTerceros.Componer([linea], new FiltroListadoTerceros(ClaseListadoTerceros.Acreedores, Estado: EstadoListadoTerceros.Todos), Hoy);

        var ficha = ImpresoListadoTerceros.Detalle(listado, [new DetalleTerceroDto(linea, null, proveedor, null, null, null, null, [], [],
            new Dictionary<Guid, string>())]).Fichas.Single();

        ficha.Subtitulo.Should().Be("Acreedor");
        var datos = ficha.Datos.ToDictionary(d => d.Etiqueta, d => d.Valor);
        datos["Tipo"].Should().Be("Acreedor · Profesional independiente · Profesional");
        datos["Retención IRPF"].Should().Be("15 % · clave G01");
        datos["Plazo de entrega"].Should().Be("3 días");
        datos["IVA por defecto"].Should().Be("IVA21");
        datos["Límite pendiente"].Should().Be("Sin límite");
        datos["Baja"].Should().Be("01/10/2026");
        datos.Should().NotContainKey("Comercial").And.NotContainKey("Tarifa");
        ficha.Avisos.Should().ContainSingle().Which.Texto.Should().Be("Dado de baja el 01/10/2026.");
        ficha.Secciones.Should().HaveCount(3, "sin observaciones no hay sección de observaciones");
        ficha.Secciones.Should().OnlyContain(x => x.Filas.Count == 0 && x.SinDatos != null);
    }

    [Fact]
    public void El_detalle_sin_terceros_avisa_de_que_nadie_cumple_los_filtros()
    {
        var listado = ConsultarListadoTerceros.Componer([], new FiltroListadoTerceros(ClaseListadoTerceros.Proveedores), Hoy);

        var libro = ImpresoListadoTerceros.Detalle(listado, []);

        libro.Fichas.Should().BeEmpty();
        libro.SinDatos.Should().Be("Ningún proveedor cumple los filtros.");
        ImpresoListadoTerceros.NombreArchivo(listado, "csv").Should().Be("listado-proveedores-20261221.csv");
    }

    [Fact]
    public void El_libro_de_fichas_exige_titulo_columnas_y_no_pasar_de_los_topes()
    {
        FichaPdf Ficha(string titulo = "1 · Uno", int filas = 1) => new(titulo, null, [], [],
            [new FichaPdfSeccion("Personas", [new InformePdfColumna("Nombre", false)], Enumerable.Range(0, filas).Select(_ => (IReadOnlyList<string>)["x"]).ToList())]);

        GenerarPdfFicha.Validar(new LibroFichasPdf("DETALLE", null, [Ficha()])).EsCorrecto.Should().BeTrue();
        GenerarPdfFicha.Validar(new LibroFichasPdf("DETALLE", null, [])).EsCorrecto.Should().BeTrue("sin fichas imprime el aviso de que no hay nada");
        GenerarPdfFicha.Validar(new LibroFichasPdf(" ", null, [Ficha()])).Error.Codigo.Should().Be("informe.titulo_requerido");
        GenerarPdfFicha.Validar(new LibroFichasPdf("DETALLE", null, [Ficha(" ")])).Error.Codigo.Should().Be("informe.sin_columnas");
        GenerarPdfFicha.Validar(new LibroFichasPdf("DETALLE", null, [new FichaPdf("1", null, [], [], [new FichaPdfSeccion("S", [], [])])]))
            .Error.Codigo.Should().Be("informe.sin_columnas");
        GenerarPdfFicha.Validar(new LibroFichasPdf("DETALLE", null, Enumerable.Range(0, GenerarPdfFicha.MaximoFichas + 1).Select(_ => Ficha(filas: 0)).ToList()))
            .Error.Codigo.Should().Be("informe.demasiadas_fichas");
        GenerarPdfFicha.Validar(new LibroFichasPdf("DETALLE", null, [Ficha(filas: GenerarPdfInforme.MaximoFilas), Ficha()]))
            .Error.Codigo.Should().Be("informe.demasiadas_filas");
    }

    [Fact]
    public void La_situacion_y_el_tipo_se_leen_en_una_linea()
    {
        ImpresoListadoTerceros.Situacion(L("1", "Uno", activo: false, bloqueo: NivelBloqueo.Bloqueo, potencial: true)).Should().Be("Baja · Bloqueado · Potencial");
        ImpresoListadoTerceros.Situacion(L("1", "Uno")).Should().BeEmpty();
        ImpresoListadoTerceros.TipoTexto(L("1", "Uno", tipo: "Mayorista")).Should().Be("Mayorista");
        ImpresoListadoTerceros.TipoTexto(L("1", "Uno", acreedor: true)).Should().Be("Acreedor");
        ImpresoListadoTerceros.TipoTexto(L("1", "Uno", acreedor: true, tipoAcreedor: TipoAcreedor.Suministros, tipo: "Suministros"))
            .Should().Be("Acreedor · Suministros · Suministros");
    }
}
