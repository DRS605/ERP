using System.Globalization;
using System.Text.RegularExpressions;
using AlxorCore.Catalogo.Aplicacion;
using AlxorCore.Catalogo.Dominio;
using AlxorCore.Documentos.Aplicacion;
using AlxorCore.Nucleo.Comun;
using AlxorCore.Nucleo.Resultados;
using static AlxorCore.Informes.Aplicacion.FormatoPrecios;

namespace AlxorCore.Informes.Aplicacion;

// ---------------------------------------------------------------------------
// Etiquetas de artículos (A8c): con su nombre, su código de barras y su precio, en hojas adhesivas o en rollo. Las de una caja llevan el
// código de la caja; con lote y caducidad, una etiqueta GS1-128 que se lee de una vez al recibir y al servir.
// ---------------------------------------------------------------------------

/// <summary>El precio de una etiqueta.</summary>
public enum PrecioEnEtiqueta
{
    Ninguno,

    /// <summary>El que paga quien lo coge de la estantería.</summary>
    ConIva,
    SinIva,
}

/// <summary>Etiquetas de un artículo que se quieren.</summary>
/// <param name="Unidad">La que se etiqueta: la caja. Null = la del artículo.</param>
public sealed record LineaEtiquetaArticulo(Guid ProductoId, string? Unidad = null, int Copias = 1, string? Lote = null, DateOnly? Caducidad = null);

/// <summary>Cómo se imprimen y qué llevan.</summary>
/// <param name="Formato">Código de <see cref="FormatosEtiquetas.DeArticulo"/>, o «rollo-60x35» para un rollo de otra medida.</param>
/// <param name="Posicion">En qué etiqueta de la primera hoja se empieza.</param>
/// <param name="CodigoSiFalta">Los que no tienen código de barras llevan su código en barras.</param>
/// <param name="TarifaId">De la que sale el precio. Null = el de venta normal: la tarifa por defecto o la ficha.</param>
/// <param name="PrecioPorKilo">Además, a cuánto sale el kilo, si se sabe su peso neto.</param>
public sealed record OpcionesEtiquetasArticulos(string? Formato = null, int Posicion = 1, bool Nombre = true, bool Codigo = true, bool CodigoBarras = true, bool CodigoSiFalta = true, bool Marca = false,
    PrecioEnEtiqueta Precio = PrecioEnEtiqueta.ConIva, Guid? TarifaId = null, bool PrecioPorKilo = false);

/// <param name="Avisos">Lo que no va a salir como se espera: el artículo que no tiene código, el precio que falta…</param>
public sealed record EtiquetasArticulosPreparadas(HojasEtiquetasPdf Hojas, IReadOnlyList<string> Avisos);

/// <summary>Prepara las etiquetas de unos artículos para imprimirlas.</summary>
public sealed partial class PrepararEtiquetasArticulos(IConsultaProductos productos, PreciosDeVenta precios, MaestroUnidades maestro)
{
    public const string FormatoPorDefecto = "70x37";

    // De los avisos parecidos se nombran unos pocos.
    private const int Nombrados = 5;

    /// <param name="actividades">Las de los artículos que puede ver el usuario. Null = todos.</param>
    public async Task<Resultado<EtiquetasArticulosPreparadas>> EjecutarAsync(Guid empresaId, Guid grupoId, IReadOnlyList<LineaEtiquetaArticulo>? lineas, OpcionesEtiquetasArticulos? opciones,
        IReadOnlyCollection<Guid>? actividades = null, CancellationToken ct = default)
    {
        var o = opciones ?? new OpcionesEtiquetasArticulos();
        var pedidas = (lineas ?? []).Where(l => l is not null && l.Copias > 0).ToList();
        if (pedidas.Count == 0)
        {
            return Fallo("etiquetas.sin_articulos", "Elige al menos un artículo y cuántas etiquetas quieres.");
        }

        if (pedidas.Sum(l => (long)l.Copias) > GenerarPdfEtiquetas.MaximoEtiquetas)
        {
            return Fallo("etiquetas.demasiadas", $"No se pueden imprimir más de {GenerarPdfEtiquetas.MaximoEtiquetas} etiquetas de una vez.");
        }

        if (FormatosEtiquetas.BuscarDeArticulo(o.Formato ?? FormatoPorDefecto) is not { } formato)
        {
            return Fallo("etiquetas.formato_invalido", "Ese formato de etiquetas no existe. Un rollo mide entre 15 y 300 mm de ancho y de alto.");
        }

        if (!o.Nombre && !o.Codigo && !o.CodigoBarras && o.Precio == PrecioEnEtiqueta.Ninguno)
        {
            return Fallo("etiquetas.vacia", "Elige qué lleva la etiqueta: el nombre, el código, el código de barras o el precio.");
        }

        var articulos = (await productos.ListarAsync(grupoId, true, actividades, ct).ConfigureAwait(false)).ToDictionary(a => a.Id);
        if (pedidas.Find(l => !articulos.ContainsKey(l.ProductoId)) is not null)
        {
            return Resultado.Fallo<EtiquetasArticulosPreparadas>(Error.NoEncontrado("producto.no_encontrado", "Uno de los artículos no existe."));
        }

        var suyos = pedidas.Select(l => articulos[l.ProductoId]).DistinctBy(a => a.Id).ToList();
        var libro = o.Precio == PrecioEnEtiqueta.Ninguno ? null : await precios.AbrirAsync(empresaId, o.TarifaId, null, suyos, ct).ConfigureAwait(false);
        var unidades = await maestro.UnidadesAsync(grupoId, ct).ConfigureAwait(false);
        var avisos = new Avisos();
        var etiquetas = new List<EtiquetaArticuloPdf>();
        foreach (var l in pedidas)
        {
            var a = articulos[l.ProductoId];
            if (Unidad(a, l.Unidad) is not { } unidad)
            {
                return Fallo("etiquetas.unidad_desconocida", $"«{a.Nombre}» no se maneja en «{l.Unidad}».");
            }

            etiquetas.AddRange(Enumerable.Repeat(Etiqueta(a, unidad, l, o, formato, libro, unidades, avisos), l.Copias));
        }

        return Resultado.Ok(new EtiquetasArticulosPreparadas(new HojasEtiquetasPdf("Etiquetas de artículos", formato, [], formato.EsRollo ? 1 : o.Posicion, Articulos: etiquetas), avisos.Lista()));
    }

    /// <summary>Cómo se llama en la etiqueta, con sus valores si es una variante.</summary>
    public static string Nombre(ProductoDto a) => ConVariante(a);

    /// <summary>La unidad del artículo que se llama así; null si no la tiene.</summary>
    private static string? Unidad(ProductoDto a, string? unidad) =>
        string.IsNullOrWhiteSpace(unidad) || string.Equals(unidad.Trim(), a.Unidad, StringComparison.OrdinalIgnoreCase) ? a.Unidad
            : a.Unidades?.FirstOrDefault(u => string.Equals(u.Unidad, unidad.Trim(), StringComparison.OrdinalIgnoreCase))?.Unidad;

    private static EtiquetaArticuloPdf Etiqueta(ProductoDto a, string unidad, LineaEtiquetaArticulo l, OpcionesEtiquetasArticulos o, FormatoEtiquetas formato, LibroPrecios? libro,
        IReadOnlyList<UnidadMedida> unidades, Avisos avisos)
    {
        var factor = a.FactorDe(unidad);
        var esBase = string.Equals(unidad, a.Unidad, StringComparison.OrdinalIgnoreCase);
        var lote = string.IsNullOrWhiteSpace(l.Lote) ? null : l.Lote.Trim();
        var (precio, detalle) = libro is null ? (null, null) : PrecioDe(a, unidad, factor, o, libro, avisos);
        var barras = o.CodigoBarras ? Barras(a, unidad, esBase, lote, l.Caducidad, o, formato, avisos) : null;
        // Si las barras son del código del artículo, ya se lee debajo de ellas.
        return new EtiquetaArticuloPdf(o.Nombre ? ConVariante(a) : null, o.Codigo && barras?.Texto != a.Referencia ? a.Referencia : null, barras,
            esBase ? null : $"{EtiquetaTexto.Titulo(unidad)} de {Cantidad(factor)} {EtiquetaTexto.EnPlural(a.Unidad, factor, unidades)}", precio, detalle, Lote(lote, l.Caducidad), o.Marca ? a.Marca : null);
    }

    private static string? Lote(string? lote, DateOnly? caducidad) => (lote, caducidad) switch
    {
        (null, null) => null,
        (null, { } dia) => $"Cad. {Fecha(dia)}",
        ({ } l, null) => $"Lote {l}",
        ({ } l, { } dia) => $"Lote {l} · Cad. {Fecha(dia)}",
    };

    private static (string? Precio, string? Detalle) PrecioDe(ProductoDto a, string unidad, decimal factor, OpcionesEtiquetasArticulos o, LibroPrecios libro, Avisos avisos)
    {
        var suyo = libro.Precio(a, factor);
        if (suyo.FaltaCambio is not null || suyo.Precio <= 0m)
        {
            avisos.Anadir("Sin precio de venta, sale sin él", a.Nombre);
            return (null, null);
        }

        var iva = o.Precio == PrecioEnEtiqueta.ConIva ? a.PorcentajeIva : 0m;
        List<string> detalle = o.Precio == PrecioEnEtiqueta.SinIva ? ["sin IVA"] : [];
        if (o.PrecioPorKilo)
        {
            if (a.PesoNeto is > 0m)
            {
                detalle.Insert(0, $"{Euros(suyo.Por(1m / a.PesoNeto.Value, iva).Neto)}/kg");
            }
            else if (!string.Equals(unidad, "kg", StringComparison.OrdinalIgnoreCase))
            {
                avisos.Anadir("Sin peso neto en su ficha, no lleva el precio por kilo", a.Nombre);
            }
        }

        return (Euros(suyo.Por(factor, iva).Neto), detalle.Count == 0 ? null : string.Join(" · ", detalle));
    }

    // Lo que se cobra son céntimos.
    private static string Euros(decimal n) => Redondeo.Formatear(n) + " €";

    private static CodigoDeBarrasPdf? Barras(ProductoDto a, string unidad, bool esBase, string? lote, DateOnly? caducidad, OpcionesEtiquetasArticulos o, FormatoEtiquetas formato, Avisos avisos)
    {
        var suyo = a.CodigosBarras?.FirstOrDefault(c => c.Unidad is null ? esBase : string.Equals(c.Unidad, unidad, StringComparison.OrdinalIgnoreCase));
        var nombre = esBase ? a.Nombre : $"{a.Nombre} ({unidad})";
        if (suyo is null)
        {
            // Un código que dice solo el artículo se leería en una caja como una unidad.
            if (!esBase || !o.CodigoSiFalta || string.IsNullOrWhiteSpace(a.Referencia))
            {
                avisos.Anadir("Sin código de barras, sale sin él", nombre);
                return null;
            }

            avisos.Anadir("Sin código de barras, lleva su código de artículo en barras", nombre);
            return QueQuepa(CodigoDeBarrasPdf.Code128(a.Referencia), nombre, formato, avisos);
        }

        if (lote is not null || caducidad is not null)
        {
            var gs1 = suyo.Tipo == TipoCodigoBarras.Interno ? null : Gs1(suyo.Codigo, lote, caducidad);
            if (gs1 is not null && formato.Admite(gs1))
            {
                return gs1;
            }

            avisos.Anadir(suyo.Tipo == TipoCodigoBarras.Interno ? "Su código es propio: el lote y la caducidad van escritos, pero no en las barras"
                : gs1 is null ? "El lote lleva signos o es más largo de lo que admite un código de barras: va escrito, pero no en las barras"
                : $"El lote y la caducidad van escritos, pero no caben en las barras: hacen falta etiquetas de {Cantidad((decimal)Math.Ceiling(gs1.AnchoMinimo + (2 * formato.MargenLados)))} mm de ancho", nombre);
        }

        var codigo = suyo.Tipo switch
        {
            TipoCodigoBarras.Ean13 or TipoCodigoBarras.UpcA => CodigoDeBarrasPdf.Ean13(suyo.Codigo),
            TipoCodigoBarras.Ean8 => CodigoDeBarrasPdf.Ean8(suyo.Codigo),
            TipoCodigoBarras.Dun14 => CodigoDeBarrasPdf.Itf14(suyo.Codigo),
            _ => CodigoDeBarrasPdf.Code128(suyo.Codigo),
        };
        return QueQuepa(codigo, nombre, formato, avisos);
    }

    private static CodigoDeBarrasPdf? QueQuepa(CodigoDeBarrasPdf? codigo, string nombre, FormatoEtiquetas formato, Avisos avisos)
    {
        if (codigo is null)
        {
            avisos.Anadir("Su código lleva signos que no se pueden poner en barras", nombre);
            return null;
        }

        if (formato.Admite(codigo))
        {
            return codigo;
        }

        avisos.Anadir("Su código de barras no cabe en esta etiqueta de manera que se lea, sale sin él", nombre);
        return null;
    }

    /// <summary>(01) artículo, (17) caducidad y (10) lote. Null si el lote no se puede poner: más de 20 caracteres o con signos raros.</summary>
    private static CodigoDeBarrasPdf? Gs1(string gtin, string? lote, DateOnly? caducidad)
    {
        if (lote is not null && !LoteGs1().IsMatch(lote))
        {
            return null;
        }

        var articulo = gtin.PadLeft(14, '0');
        var dia = caducidad?.ToString("yyMMdd", CultureInfo.InvariantCulture);
        // El lote, que no tiene longitud fija, va el último para no necesitar separador.
        return CodigoDeBarrasPdf.Code128($"{CodigoDeBarrasPdf.Fnc1}01{articulo}{(dia is null ? "" : "17" + dia)}{(lote is null ? "" : "10" + lote)}",
            $"(01){articulo}{(dia is null ? "" : $"(17){dia}")}{(lote is null ? "" : $"(10){lote}")}");
    }

    [GeneratedRegex("^[A-Za-z0-9!\"%&'()*+,\\-./:;<=>?_]{1,20}$")]
    private static partial Regex LoteGs1();

    private static Resultado<EtiquetasArticulosPreparadas> Fallo(string codigo, string mensaje) => Resultado.Fallo<EtiquetasArticulosPreparadas>(Error.Validacion(codigo, mensaje));

    // Los avisos iguales de varios artículos van en uno solo.
    private sealed class Avisos
    {
        private readonly List<(string Que, List<string> Quien)> _avisos = [];

        public void Anadir(string que, string quien)
        {
            var aviso = _avisos.Find(x => x.Que == que);
            if (aviso.Quien is null)
            {
                _avisos.Add(aviso = (que, []));
            }

            if (!aviso.Quien.Contains(quien, StringComparer.Ordinal))
            {
                aviso.Quien.Add(quien);
            }
        }

        public List<string> Lista() => _avisos.ConvertAll(x => $"{x.Que}: {string.Join(", ", x.Quien.Take(Nombrados))}{(x.Quien.Count > Nombrados ? $" y {x.Quien.Count - Nombrados} más" : "")}.");
    }
}
