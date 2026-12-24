using AlxorCore.Catalogo.Aplicacion;
using AlxorCore.Catalogo.Dominio;
using AlxorCore.Nucleo.Tiempo;
using FluentAssertions;
using Xunit;

namespace AlxorCore.Catalogo.Tests;

/// <summary>Maestro de unidades de medida y las unidades de un artículo (caja, capa, palé).</summary>
public class UnidadesMedidaTests
{
    private static readonly IReloj Reloj = new RelojFijo();
    private static readonly Guid Grupo = Guid.NewGuid();

    private static List<UnidadMedida> Estandar() => UnidadMedida.ListaEstandar.Select(e => UnidadMedida.CrearEstandar(Grupo, e, Reloj)).ToList();

    private static DatosUnidadArticulo U(string unidad, decimal cantidad, string? en = null, decimal? tara = null) => new(unidad, cantidad, en, tara);

    private static Producto Botella(params DatosUnidadArticulo[] unidades) =>
        Producto.Crear(Grupo, "AGUA", "Agua 1,5 l", TipoProducto.Bien, 0.6m, 0.25m, "IVA10", "botella", Reloj, unidades: unidades).Valor;

    private static string? ErrorDe(params DatosUnidadArticulo[] unidades)
    {
        var r = Producto.Crear(Grupo, "AGUA", "Agua 1,5 l", TipoProducto.Bien, 0.6m, 0.25m, "IVA10", "botella", Reloj, unidades: unidades);
        return r.EsFallo ? r.Error.Codigo : null;
    }

    [Fact]
    public void La_lista_estandar_es_valida_y_no_se_pisa()
    {
        var todas = Estandar();
        todas.Should().HaveCount(43);
        todas.Select(u => UnidadMedida.Clave(u.Codigo)).Should().OnlyHaveUniqueItems();
        todas.Should().OnlyContain(u => !u.CambiadaRespectoDeLaLista);

        // Ninguna forma de escribir una unidad vale también para otra (el código EDI aparte): «l» no puede ser litro y longitud.
        var formas = todas.SelectMany(u => u.Formas().Where(f => f != u.CodigoEdi).Select(UnidadMedida.Clave).Distinct().Select(f => (Forma: f, u.Codigo)));
        formas.GroupBy(f => f.Forma).Where(g => g.Count() > 1).Select(g => $"{g.Key}: {string.Join(", ", g.Select(x => x.Codigo))}").Should().BeEmpty();
        foreach (var u in todas)
        {
            UnidadMedida.Buscar(todas, u.Codigo).Should().BeSameAs(u);
        }
    }

    [Theory]
    [InlineData("Uds.", "ud")]
    [InlineData("UNIDADES", "ud")]
    [InlineData(" Caja ", "caja")]
    [InlineData("cj", "caja")]
    [InlineData("Kilogramos", "kg")]
    [InlineData("KGM", "kg")]
    [InlineData("litros", "l")]
    [InlineData("m²", "m2")]
    [InlineData("Pallet", "palé")]
    [InlineData("pale", "palé")]
    [InlineData("horas", "h")]
    [InlineData("bulto raro", null)]
    [InlineData("", null)]
    public void Reconoce_la_unidad_como_se_escriba(string texto, string? codigo) =>
        UnidadMedida.Buscar(Estandar(), texto)?.Codigo.Should().Be(codigo);

    [Fact]
    public void Convierte_solo_entre_unidades_de_la_misma_magnitud()
    {
        var u = Estandar().ToDictionary(x => x.Codigo);
        u["t"].Convertir(u["kg"]).Should().Be(1000m);
        u["g"].Convertir(u["kg"]).Should().Be(0.001m);
        u["doc"].Convertir(u["ud"]).Should().Be(12m);
        u["kg"].Convertir(u["l"]).Should().BeNull();
        u["caja"].Convertir(u["ud"]).Should().BeNull("lo que lleva una caja depende del artículo");
    }

    [Fact]
    public void Una_unidad_estandar_se_corrige_y_se_restablece()
    {
        var caja = Estandar().First(u => u.Codigo == "caja");
        caja.Actualizar(new DatosUnidadMedida("cj", "Caja de cartón", "Cajas", "ctn", "XCT", MagnitudUnidad.Envase, null, 0), Reloj).EsCorrecto.Should().BeTrue();
        caja.Estandar.Should().BeTrue();
        caja.SeEscribe("ctn").Should().BeTrue();
        caja.CambiadaRespectoDeLaLista.Should().BeTrue();

        caja.Restablecer(Reloj).EsCorrecto.Should().BeTrue();
        caja.Codigo.Should().Be("caja");
        caja.CodigoEdi.Should().Be("XBX");

        var propia = UnidadMedida.Crear(Grupo, new DatosUnidadMedida("barqueta", "Barqueta", null, null, null, MagnitudUnidad.Envase), Reloj).Valor;
        propia.Restablecer(Reloj).Error.Codigo.Should().Be("unidad.no_estandar");
    }

    [Theory]
    [InlineData("", "Nombre", null, 0, "unidad.codigo_vacio")]
    [InlineData("una unidad con el código larguísimo", "Nombre", null, 0, "unidad.codigo_largo")]
    [InlineData("x", "", null, 0, "unidad.nombre_vacio")]
    [InlineData("x", "Nombre", "K", 0, "unidad.edi_invalido")]
    [InlineData("x", "Nombre", "KILO", 0, "unidad.edi_invalido")]
    [InlineData("x", "Nombre", null, 4, "unidad.decimales_invalidos")]
    public void Rechaza_datos_de_unidad_invalidos(string codigo, string nombre, string? edi, int decimales, string error) =>
        UnidadMedida.Crear(Grupo, new DatosUnidadMedida(codigo, nombre, null, null, edi, MagnitudUnidad.Otra, null, decimales), Reloj).Error.Codigo.Should().Be(error);

    [Theory]
    [InlineData("caja", 2.0834, 3)]
    [InlineData("caja", 2, 2)]
    [InlineData("caja", 3.0000003, 3)]      // 10 / 3,333333: son 3, no 4
    [InlineData("kg", 2.0834, 2.084)]
    [InlineData("desconocida", 1.2341, 1.235)]
    public void Redondea_al_alza_a_lo_que_se_puede_pedir(string unidad, double cantidad, double esperado) =>
        UnidadMedida.AlAlza(Estandar(), unidad, (decimal)cantidad).Should().Be((decimal)esperado);

    [Fact]
    public void La_cadena_de_envases_calcula_factores_y_pesos()
    {
        var p = Botella(U("caja", 6m, null, 0.3m), U("capa", 21m, "caja"), U("palé", 4m, "capa", 25m));
        p.EstablecerFichaLogistica(1.5m, 1.55m, null, null, null, null, null);

        p.FactorDe("caja").Should().Be(6m);
        p.FactorDe("CAPA").Should().Be(126m);
        p.FactorDe("palé").Should().Be(504m);
        p.FactorDe("saco").Should().BeNull();
        p.PesoBrutoDe("caja").Should().Be(9.6m);              // 6 × 1,55 + 0,3
        p.PesoBrutoDe("palé").Should().Be(831.4m);            // 4 × 21 × 9,6 + 25
    }

    [Fact]
    public void Rechaza_las_cadenas_que_no_se_pueden_calcular()
    {
        ErrorDe(U("caja", 0m)).Should().Be("producto.unidad_cantidad");
        ErrorDe(U("botella", 1m)).Should().Be("producto.unidad_base_repetida");
        ErrorDe(U("caja", 6m), U("Caja", 12m)).Should().Be("producto.unidad_repetida");
        ErrorDe(U("palé", 80m, "caja")).Should().Be("producto.unidad_desconocida");
        ErrorDe(U("caja", 2m, "palé"), U("palé", 2m, "caja")).Should().Be("producto.unidad_circular");
        ErrorDe(U("caja", 2m, "caja")).Should().Be("producto.unidad_circular");
        ErrorDe(U("", 2m)).Should().Be("producto.unidad_vacia");
        ErrorDe(U("caja", 1_000_000m), U("palé", 1_000_000m, "caja")).Should().Be("producto.unidad_cantidad");
        ErrorDe(Enumerable.Range(1, 21).Select(i => U($"envase {i}", i + 1)).ToArray()).Should().Be("producto.demasiadas_unidades");
        ErrorDe(U("caja", 6m, "botella")).Should().BeNull("contarla en la base es lo mismo que no decir en qué");
    }

    [Fact]
    public void Compra_y_venta_usan_las_unidades_de_la_lista_o_la_anaden()
    {
        var p = Producto.Crear(Grupo, "AGUA", "Agua", TipoProducto.Bien, 0.6m, 0.25m, "IVA10", "botella", Reloj,
            unidadCompra: "palé", unidadVenta: "pack", factorVenta: 6m, unidades: [U("caja", 12m), U("palé", 40m, "caja")]).Valor;

        p.FactorCompra.Should().Be(480m);
        p.FactorVenta.Should().Be(6m);
        p.Unidades.Select(u => u.Unidad).Should().BeEquivalentTo("caja", "palé", "pack");

        var sinUnidad = Producto.Crear(Grupo, "A", "Agua", TipoProducto.Bien, 0.6m, 0.25m, "IVA10", "botella", Reloj, factorCompra: 12m);
        sinUnidad.Error.Codigo.Should().Be("producto.factor_sin_unidad");
        var dos = Producto.Crear(Grupo, "A", "Agua", TipoProducto.Bien, 0.6m, 0.25m, "IVA10", "botella", Reloj, unidadCompra: "caja", factorCompra: 12m, unidadVenta: "caja", factorVenta: 6m);
        dos.Error.Codigo.Should().Be("producto.unidad_dos_factores");
    }

    [Fact]
    public void Cambiar_el_factor_suelto_o_la_lista_da_lo_mismo()
    {
        Producto Nuevo() => Producto.Crear(Grupo, "A", "Agua", TipoProducto.Bien, 0.6m, 0.25m, "IVA10", "botella", Reloj, unidadCompra: "caja", factorCompra: 6m).Valor;
        void Guardar(Producto p, decimal factor, params DatosUnidadArticulo[] unidades) =>
            p.Actualizar("A", "Agua", TipoProducto.Bien, 0.6m, 0.25m, "IVA10", "botella", Reloj, unidadCompra: "caja", factorCompra: factor, unidades: unidades).EsCorrecto.Should().BeTrue();

        // Quien solo cambia el factor manda la lista como estaba (la ficha se envía entera).
        var suelto = Nuevo();
        Guardar(suelto, 12m, U("caja", 6m));
        suelto.FactorCompra.Should().Be(12m);
        suelto.FactorDe("caja").Should().Be(12m);

        // Quien solo cambia la lista manda el factor como estaba.
        var lista = Nuevo();
        Guardar(lista, 6m, U("caja", 8m));
        lista.FactorCompra.Should().Be(8m);
    }

    [Fact]
    public void Sustituir_una_unidad_cambia_todo_el_articulo_o_nada()
    {
        var p = Producto.Crear(Grupo, "A", "Agua", TipoProducto.Bien, 0.6m, 0.25m, "IVA10", "botella", Reloj, unidadCompra: "bto", factorCompra: 6m,
            unidades: [U("bto", 6m), U("palé", 80m, "bto")]).Valor;
        p.EstablecerCodigosBarras(null, [new DatosCodigoBarras("18412345678902", "bto", true)], Reloj).EsCorrecto.Should().BeTrue();

        p.SustituirUnidad("bto", "palé", Reloj).Should().BeFalse();
        p.UnidadCompra.Should().Be("bto");

        p.SustituirUnidad("bto", "caja", Reloj).Should().BeTrue();
        p.UnidadCompra.Should().Be("caja");
        p.Unidades.Single(u => u.Unidad == "palé").EnUnidad.Should().Be("caja");
        p.CodigosBarras.Single().Unidad.Should().Be("caja");
        p.FactorDe("palé").Should().Be(480m);
    }

    [Fact]
    public void Reconstruir_los_datos_de_una_ficha_no_pierde_ningun_campo()
    {
        // DatosProducto.Desde es lo que usan los procesos que cambian un solo campo (importar precios): si se añade un
        // campo a la ficha y no se copia, se borraría en silencio. Se comprueban todos por reflexión.
        var p = Producto.Crear(Grupo, "AGUA", "Agua", TipoProducto.Bien, 0.6m, 0.25m, "IVA10", "botella", Reloj, proveedorHabitualId: Guid.NewGuid(), controlarStock: true,
            unidadCompra: "caja", factorCompra: 6m, unidadVenta: "pack", factorVenta: 3m, seguimiento: SeguimientoArticulo.Lote).Valor;
        p.EstablecerCodigosBarras("8412345678905", null, Reloj);
        var dto = ProductoDto.Desde(p, CatalogoIva.Estandar) with
        {
            FamiliaId = Guid.NewGuid(), Familia = "Bebidas", ActividadNegocioId = Guid.NewGuid(), PesoNeto = 1.5m, PesoBruto = 1.6m, Alto = 30m, Ancho = 8m, Fondo = 8.5m, PaisOrigen = "ES",
            CodigoIntrastat = "22011011", Marca = "Marca", Fabricante = "Fabricante", Clase = ClaseArticulo.ProductoTerminado, DescripcionCorta = "Agua", Descripcion = "Agua mineral",
            Alias = "water", Observaciones = "Nota", SeVende = false, SeCompra = false,
            CodigoIvaCompra = "IVA4", SinRecargo = true, VidaUtilDias = 90, DiasMinimosVida = 30, SalidaLotes = OrdenSalidaLote.Antiguedad, MarcaId = Guid.NewGuid(), FabricanteId = Guid.NewGuid(), FactorSuplementario = 0.75m,
            Volumen = 1.9m, UnidadBulto = "caja", MercanciaPeligrosaId = Guid.NewGuid(), AdrNombreTecnico = "etanol", AdrRegimen = RegimenAdr.CantidadLimitada, AdrCantidad = 1.5m, AdrContaminante = true,
            ComisionVenta = 2.5m, Plastico = new DatosPlastico(Nucleo.Comun.ClavePlastico.Envase, 0.03m), NombreEnIdiomas = new Dictionary<string, string> { ["en"] = "Water" },
        };

        var datos = DatosProducto.Desde(dto);
        foreach (var campo in typeof(DatosProducto).GetProperties().Where(c => c.Name is not (nameof(DatosProducto.StockInicial) or nameof(DatosProducto.LoteInicial)
            or nameof(DatosProducto.CaducidadInicial) or nameof(DatosProducto.HeredarDeFamilia))))
        {
            var origen = typeof(ProductoDto).GetProperty(campo.Name);
            origen.Should().NotBeNull($"«{campo.Name}» tiene que llamarse igual en ProductoDto");
            var valor = campo.GetValue(datos);
            valor.Should().NotBeNull($"«{campo.Name}» no se copia");
            if (campo.Name is not (nameof(DatosProducto.Unidades) or nameof(DatosProducto.CodigosBarras) or nameof(DatosProducto.NombreEnIdiomas)))
            {
                valor.Should().Be(origen!.GetValue(dto), $"«{campo.Name}» tiene que salir de la ficha");
            }
        }

        datos.Unidades.Should().BeEquivalentTo([new DatosUnidadArticulo("caja", 6m), new DatosUnidadArticulo("pack", 3m)]);
        datos.CodigosBarras.Should().ContainSingle(c => c.Codigo == "8412345678905" && c.Principal);
        datos.NombreEnIdiomas.Should().BeEquivalentTo(new Dictionary<string, string> { ["en"] = "Water" });
    }

    [Theory]
    [InlineData("garrafa", 1, "garrafa")]
    [InlineData("garrafa", 48, "garrafas")]
    [InlineData("bote", 10, "botes")]
    [InlineData("Bidón", 2.5, "bidones")]
    [InlineData("ud", 2, "ud")]
    [InlineData("l", 40, "l")]
    [InlineData("jaula", 3, "jaula")]
    public void La_unidad_se_lee_en_plural_detras_de_su_cantidad(string unidad, decimal cantidad, string esperada) =>
        UnidadMedida.TrasCantidad(Estandar(), unidad, cantidad).Should().Be(esperada);
}
