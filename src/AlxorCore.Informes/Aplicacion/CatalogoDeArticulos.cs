using AlxorCore.Catalogo.Aplicacion;
using AlxorCore.Catalogo.Dominio;
using AlxorCore.Documentos.Aplicacion;
using AlxorCore.Nucleo.Comun;
using AlxorCore.Nucleo.Resultados;
using static AlxorCore.Informes.Aplicacion.FormatoPrecios;

namespace AlxorCore.Informes.Aplicacion;

// ---------------------------------------------------------------------------
// Catálogo con fotos (A8c): la lista de precios de venta —de una tarifa, de un cliente o de un tipo de cliente— con la foto y los datos de
// cada artículo, para darla a los clientes. También sin precios.
// ---------------------------------------------------------------------------

/// <summary>Qué se enseña en el catálogo.</summary>
/// <param name="Titulo">Null = «Catálogo».</param>
/// <param name="CodigoBarras">Con las barras, para pedir leyéndolas.</param>
/// <param name="Unidades">En qué cajas o palés se sirve y lo que pesa.</param>
/// <param name="SoloConFoto">Los que no tienen foto no salen.</param>
public sealed record OpcionesCatalogo(FormatoCatalogo Formato = FormatoCatalogo.DosColumnas, string? Titulo = null, bool Precios = true, bool Codigo = true, bool CodigoBarras = false, bool Marca = true,
    bool Descripcion = true, bool Unidades = true, bool Caracteristicas = true, bool Portada = false, bool PaginaPorFamilia = false, bool SoloConFoto = false);

/// <summary>Convierte una lista de precios en un catálogo con las fotos y los datos de los artículos.</summary>
public sealed class PrepararCatalogo(IConsultaProductos productos, IFotosArticulos fotos, CaracteristicasDeArticulo caracteristicas, MaestroUnidades maestro)
{
    // Con más, el PDF no se podría mandar por correo ni casi abrir.
    private const long MaximoFotos = 150L * 1024 * 1024;

    // Una ficha más alta que la página no se podría imprimir.
    private const int MaximoDatos = 24;

    // Una barra impresa que se lea bien necesita este ancho; el hueco de una ficha de tres por fila da para él.
    private const float AnchoBarras = 50f;

    public async Task<Resultado<CatalogoPdf>> EjecutarAsync(Guid grupoId, PreciosVentaDto precios, OpcionesCatalogo? opciones = null, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(precios);
        var o = opciones ?? new OpcionesCatalogo();
        var articulos = (await productos.ListarAsync(grupoId, false, null, ct).ConfigureAwait(false)).ToDictionary(a => a.Id);
        var variantes = articulos.Values.Where(a => a.ProductoPadreId is not null).OrderBy(a => a.Referencia, StringComparer.OrdinalIgnoreCase).ToLookup(a => a.ProductoPadreId!.Value);
        var salen = precios.Grupos.SelectMany(g => g.Precios).Select(p => articulos.GetValueOrDefault(p.ProductoId)).OfType<ProductoDto>().ToList();
        // Una variante sin foto enseña la de su artículo, y un artículo sin foto, la de su primera variante que la tenga.
        var candidatas = salen.SelectMany(a => QuienDaLaFoto(a, variantes)).Distinct().ToList();
        if (await fotos.ObtenerAsync(candidatas, MaximoFotos, ct).ConfigureAwait(false) is not { } imagenes)
        {
            return Resultado.Fallo<CatalogoPdf>(Error.Validacion("catalogo.fotos_demasiado_grandes", $"Las fotos ocupan más de {MaximoFotos / 1024 / 1024} MB: crea un catálogo por familia."));
        }

        var todas = o.Caracteristicas ? await caracteristicas.DeMuchosAsync(grupoId, articulos.Values, ct).ConfigureAwait(false) : null;
        var unidades = await maestro.UnidadesAsync(grupoId, ct).ConfigureAwait(false);
        var grupos = precios.Grupos.Select(g => new GrupoCatalogoPdf(precios.Agrupacion == AgrupacionPreciosVenta.Ninguna ? "" : g.Nombre,
                g.Precios.Where(p => articulos.ContainsKey(p.ProductoId)).Select(p => (Precio: p, Articulo: articulos[p.ProductoId]))
                    .Select(x => (x.Precio, x.Articulo, Foto: QuienDaLaFoto(x.Articulo, variantes).Select(id => imagenes.GetValueOrDefault(id)).FirstOrDefault(f => f is not null)))
                    .Where(x => !o.SoloConFoto || x.Foto is not null)
                    .Select(x => Articulo(x.Precio, x.Articulo, x.Foto, precios, o, todas, variantes[x.Articulo.Id].ToList(), unidades)).ToList()))
            .Where(g => g.Articulos.Count > 0).ToList();
        return Resultado.Ok(new CatalogoPdf(string.IsNullOrWhiteSpace(o.Titulo) ? "Catálogo" : o.Titulo.Trim(), Subtitulo(precios, o), o.Formato, grupos, o.Portada, o.PaginaPorFamilia));
    }

    private static IEnumerable<Guid> QuienDaLaFoto(ProductoDto a, ILookup<Guid, ProductoDto> variantes)
    {
        if (a.TieneImagen)
        {
            yield return a.Id;
        }
        else if (a.ProductoPadreId is { } padre)
        {
            yield return padre;
        }
        else if (variantes[a.Id].FirstOrDefault(v => v.TieneImagen) is { } variante)
        {
            yield return variante.Id;
        }
    }

    private static string? Subtitulo(PreciosVentaDto precios, OpcionesCatalogo o)
    {
        if (!o.Precios)
        {
            return null;
        }

        List<string> partes = [$"Precios del {Fecha(precios.Dia)}", precios.ConIva ? "IVA incluido" : "IVA no incluido"];
        if (precios.ValeHasta is not null)
        {
            partes.Add($"Hasta el {Fecha(precios.ValeHasta)}");
        }

        return string.Join(" · ", partes);
    }

    private static ArticuloCatalogoPdf Articulo(PrecioVentaListaDto p, ProductoDto a, byte[]? foto, PreciosVentaDto lista, OpcionesCatalogo o, CaracteristicasDeMuchos? todas, IReadOnlyList<ProductoDto> variantes,
        IReadOnlyList<UnidadMedida> unidades)
    {
        var datos = new List<string>();
        if (p.Variantes > 0)
        {
            datos.AddRange(variantes.SelectMany(v => v.Atributos ?? []).GroupBy(x => x.Nombre, StringComparer.OrdinalIgnoreCase).Select(g => $"{g.Key}: {string.Join(", ", g.Select(x => x.Valor).Distinct(StringComparer.OrdinalIgnoreCase))}"));
        }

        if (todas is not null)
        {
            datos.AddRange(todas.DeHoy(a).Where(v => todas.PorId.ContainsKey(v.Key)).Select(v => (Caracteristica: todas.PorId[v.Key], v.Value)).OrderBy(v => Plano(v.Caracteristica.Nombre), StringComparer.Ordinal)
                .Select(v => $"{v.Caracteristica.Nombre}: {v.Caracteristica.Texto(v.Value)}"));
        }

        if (o.Unidades)
        {
            datos.AddRange((a.Unidades ?? []).Where(u => u.Factor > 1m).Select(u => $"{EtiquetaTexto.Titulo(u.Unidad)} de {Cantidad(u.Factor)} {EtiquetaTexto.EnPlural(a.Unidad, u.Factor, unidades)}"));
            if (a.PesoNeto is > 0m and var peso)
            {
                datos.Add($"Peso neto: {Cantidad(peso)} kg");
            }
        }

        // La descripción larga es la comercial; la corta solo si no hay otra. La que repite el nombre no dice nada.
        var nombre = p.DelCliente?.Nombre ?? p.Articulo;
        var descripcion = new[] { a.Descripcion, a.DescripcionCorta }.FirstOrDefault(t => !string.IsNullOrWhiteSpace(t) && Plano(t) != Plano(nombre))?.Trim();
        return new ArticuloCatalogoPdf(nombre, o.Codigo ? Codigo(p) : null, o.Marca ? a.Marca : null, o.Descripcion ? descripcion : null, foto, datos.Take(MaximoDatos).ToList(), o.Precios ? Precios(p, lista) : [],
            o.Precios && p.Hasta is { } fin ? $"Oferta hasta el {Fecha(fin)}" : null, o.CodigoBarras ? Barras(p) : null);
    }

    private static string? Codigo(PrecioVentaListaDto p) => p.DelCliente?.Codigo is { Length: > 0 } suyo ? $"{p.Referencia} · Su ref. {suyo}" : p.Referencia;

    private static List<PrecioCatalogoPdf> Precios(PrecioVentaListaDto p, PreciosVentaDto lista)
    {
        if (p.Tramos.Count == 0)
        {
            return [new(null, "Consultar", null)];
        }

        var moneda = lista.Divisa == "EUR" ? "€" : lista.Divisa;
        var por = p.PrecioPor == 1m ? $"/ {p.Unidad}" : $"/ {Cantidad(p.PrecioPor)} {p.Unidad}";
        return p.Tramos.Select(t => new PrecioCatalogoPdf(t.CantidadDesde > 0m ? $"{Cantidad(t.CantidadDesde)} o más" : null, $"{EnElCatalogo(t.Neto, lista.ConIva)} {moneda}", por)).ToList();
    }

    // Con IVA es lo que se paga: en céntimos, salvo lo que vale menos de un euro.
    private static string EnElCatalogo(decimal precio, bool conIva) => conIva && precio >= 1m ? Redondeo.Formatear(precio) : Redondeo.FormatearPrecio(precio);

    private static CodigoDeBarrasPdf? Barras(PrecioVentaListaDto p)
    {
        if (p.CodigoBarras is not { Length: > 0 } codigo)
        {
            return null;
        }

        var barras = CodigosBarras.EsGtin(codigo)
            ? codigo.Length switch { 8 => CodigoDeBarrasPdf.Ean8(codigo), 14 => CodigoDeBarrasPdf.Itf14(codigo), _ => CodigoDeBarrasPdf.Ean13(codigo) }
            : CodigoDeBarrasPdf.Code128(codigo);
        return barras is not null && barras.AnchoMinimo <= AnchoBarras ? barras : null;
    }

    /// <summary>«catalogo-mayorista-20261222.pdf».</summary>
    public static string NombreArchivo(PreciosVentaDto precios) => ImpresoPreciosVenta.NombreArchivo(precios, "pdf").Replace("tarifa-", "catalogo-", StringComparison.Ordinal);
}

/// <summary>Cómo se dicen las unidades en los impresos.</summary>
internal static class EtiquetaTexto
{
    /// <summary>«Caja», «Palé».</summary>
    public static string Titulo(string texto) => texto.Length == 0 ? texto : char.ToUpperInvariant(texto[0]) + texto[1..].ToLowerInvariant();

    /// <summary>«botellas», si se sabe el plural de la unidad; si no, la unidad.</summary>
    public static string EnPlural(string unidad, decimal cuantas, IReadOnlyList<UnidadMedida> unidades) =>
        cuantas != 1m && UnidadMedida.Buscar(unidades, unidad)?.Plural is { Length: > 0 } plural ? plural.ToLowerInvariant() : unidad;
}
