using AlxorCore.Catalogo.Aplicacion;
using AlxorCore.Facturacion.Dominio;
using AlxorCore.Nucleo.Comun;
using AlxorCore.Organizacion.Aplicacion.Puertos;

namespace AlxorCore.Facturacion.Aplicacion;

/// <summary>
/// Los documentos de venta con sus nombres en otro idioma, para imprimirlos: los artículos, los componentes de sus kits, la forma de pago y los cargos que
/// tengan traducción en su ficha. Lo demás sale como está escrito. Lo que se guarda y lo que se ve en pantalla sigue en español.
/// </summary>
public sealed class TraduccionDocumentos
{
    private readonly IConsultaProductos _productos;
    private readonly IConsultaFormasPago _formasPago;
    private readonly IRepositorioCargosDefecto _cargos;

    public TraduccionDocumentos(IConsultaProductos productos, IConsultaFormasPago formasPago, IRepositorioCargosDefecto cargos)
    {
        _productos = productos;
        _formasPago = formasPago;
        _cargos = cargos;
    }

    public async Task<PresupuestoDto> EnAsync(Guid empresaId, PresupuestoDto documento, string? idioma, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(documento);
        var g = await GlosarioAsync(empresaId, idioma, documento.Lineas.Select(l => (l.ProductoId, l.Kit)),
            [documento.Cabecera?.FormaPagoNombre, documento.FormaPagoCliente, .. documento.Lineas.Select(l => l.Descripcion), .. documento.Cargos.Select(c => c.Concepto)], ct).ConfigureAwait(false);
        return g.EstaVacio ? documento : documento with
        {
            Cabecera = documento.Cabecera is { } c ? c with { FormaPagoNombre = g.Texto(c.FormaPagoNombre) } : null,
            FormaPagoCliente = g.Texto(documento.FormaPagoCliente),
            Lineas = documento.Lineas.Select(l => l with { Descripcion = g.Descripcion(l.ProductoId, l.Descripcion), Kit = g.Kit(l.Kit) }).ToList(),
            Cargos = Cargos(documento.Cargos, g),
        };
    }

    public async Task<PedidoVentaDto> EnAsync(Guid empresaId, PedidoVentaDto documento, string? idioma, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(documento);
        var g = await GlosarioAsync(empresaId, idioma, documento.Lineas.Select(l => (l.ProductoId, l.Kit)),
            [documento.FormaPagoNombre, documento.FormaPagoCliente, .. documento.Lineas.Select(l => l.Descripcion), .. documento.Cargos.Select(c => c.Concepto)], ct).ConfigureAwait(false);
        return g.EstaVacio ? documento : documento with
        {
            FormaPagoNombre = g.Texto(documento.FormaPagoNombre),
            FormaPagoCliente = g.Texto(documento.FormaPagoCliente),
            Lineas = documento.Lineas.Select(l => l with { Descripcion = g.Descripcion(l.ProductoId, l.Descripcion), Kit = g.Kit(l.Kit) }).ToList(),
            Cargos = Cargos(documento.Cargos, g),
        };
    }

    public async Task<AlbaranVentaDto> EnAsync(Guid empresaId, AlbaranVentaDto documento, string? idioma, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(documento);
        var g = await GlosarioAsync(empresaId, idioma, documento.Lineas.Select(l => (l.ProductoId, l.Kit)),
            [.. documento.Lineas.Select(l => l.Descripcion), .. documento.Cargos.Select(c => c.Concepto)], ct).ConfigureAwait(false);
        return g.EstaVacio ? documento : documento with
        {
            Lineas = documento.Lineas.Select(l => l with { Descripcion = g.Descripcion(l.ProductoId, l.Descripcion), Kit = g.Kit(l.Kit) }).ToList(),
            Cargos = Cargos(documento.Cargos, g),
        };
    }

    public async Task<DevolucionVentaDto> EnAsync(Guid empresaId, DevolucionVentaDto documento, string? idioma, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(documento);
        var g = await GlosarioAsync(empresaId, idioma, documento.Lineas.Select(l => (l.ProductoId, l.Kit)), documento.Lineas.Select(l => l.Descripcion), ct).ConfigureAwait(false);
        return g.EstaVacio ? documento : documento with
        {
            Lineas = documento.Lineas.Select(l => l with { Descripcion = g.Descripcion(l.ProductoId, l.Descripcion), Kit = g.Kit(l.Kit) }).ToList(),
        };
    }

    public async Task<ReclamacionVentaDto> EnAsync(Guid empresaId, ReclamacionVentaDto documento, string? idioma, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(documento);
        var g = await GlosarioAsync(empresaId, idioma, documento.Lineas.Select(l => (l.ProductoId, (KitDeLinea?)null)), documento.Lineas.Select(l => l.Descripcion), ct).ConfigureAwait(false);
        return g.EstaVacio ? documento : documento with { Lineas = documento.Lineas.Select(l => l with { Descripcion = g.Descripcion(l.ProductoId, l.Descripcion) }).ToList() };
    }

    /// <summary>Para un documento de otro módulo: cómo se llaman en ese idioma sus artículos y sus demás textos, como la forma de pago.</summary>
    /// <param name="conceptos">Los conceptos adicionales de ese módulo, con sus traducciones. Null = los de venta.</param>
    public Task<GlosarioDocumento> GlosarioAsync(Guid empresaId, string? idioma, IEnumerable<Guid?> articulos, IEnumerable<string?> textos, IEnumerable<(string Nombre, IReadOnlyDictionary<string, string> NombreEnIdiomas)>? conceptos,
        CancellationToken ct = default) =>
        GlosarioAsync(empresaId, idioma, articulos.Select(a => (a, (KitDeLinea?)null)), textos, conceptos, ct);

    /// <summary>La factura en un idioma: si es el suyo, con los nombres que llevaba al emitirse; si no, con los que hay ahora en el catálogo.</summary>
    public async Task<FacturaDto> EnAsync(Guid empresaId, FacturaDto documento, string? idioma, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(documento);
        var g = idioma is not null && idioma == documento.Idioma && documento.Glosario is { } suyo ? suyo
            : await GlosarioAsync(empresaId, idioma, documento.Lineas.Select(l => (l.ProductoId, l.Kit)), [documento.FormaPagoNombre, .. documento.Lineas.Select(l => l.Descripcion), .. documento.Suplidos.Select(s => s.Concepto)], ct).ConfigureAwait(false);
        return documento with
        {
            Idioma = idioma,
            FormaPagoNombre = g.Texto(documento.FormaPagoNombre),
            Suplidos = g.EstaVacio ? documento.Suplidos : documento.Suplidos.Select(s => s with { Concepto = g.Texto(s.Concepto)! }).ToList(),
            Lineas = g.EstaVacio ? documento.Lineas : documento.Lineas.Select(l => l with { Descripcion = g.Descripcion(l.ProductoId, l.Descripcion), Kit = g.Kit(l.Kit) }).ToList(),
        };
    }

    /// <summary>Deja en la factura el idioma del cliente y los nombres que va a llevar.</summary>
    public async Task FijarAsync(Factura factura, string? idioma, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(factura);
        if (Idiomas.Posicion(idioma) > 0)
        {
            factura.EstablecerIdioma(idioma!, await GlosarioAsync(factura.EmpresaId, idioma, factura.Lineas.Select(l => (l.ProductoId, l.Kit)),
                [factura.FormaPagoNombre, .. factura.Lineas.Select(l => l.Descripcion), .. factura.Suplidos.Select(s => s.Concepto)], ct).ConfigureAwait(false));
        }
    }

    private static List<CargoVentaDto> Cargos(IReadOnlyList<CargoVentaDto> cargos, GlosarioDocumento g) => cargos.Select(c => c with { Concepto = g.Texto(c.Concepto)! }).ToList();

    private Task<GlosarioDocumento> GlosarioAsync(Guid empresaId, string? idioma, IEnumerable<(Guid? ProductoId, KitDeLinea? Kit)> lineas, IEnumerable<string?> textos, CancellationToken ct) =>
        GlosarioAsync(empresaId, idioma, lineas, textos, null, ct);

    private async Task<GlosarioDocumento> GlosarioAsync(Guid empresaId, string? idioma, IEnumerable<(Guid? ProductoId, KitDeLinea? Kit)> lineas, IEnumerable<string?> textos, IEnumerable<(string Nombre, IReadOnlyDictionary<string, string> NombreEnIdiomas)>? conceptos,
        CancellationToken ct)
    {
        if (Idiomas.Posicion(idioma) == 0)
        {
            return GlosarioDocumento.Vacio;
        }

        var ids = lineas.SelectMany(l => (l.Kit is { Desglosar: true } kit ? kit.Componentes.Select(c => (Guid?)c.ProductoId) : []).Append(l.ProductoId)).OfType<Guid>().Distinct().ToList();
        IReadOnlyDictionary<Guid, ProductoDto> productos = ids.Count == 0 ? new Dictionary<Guid, ProductoDto>() : await _productos.ObtenerVariosAsync(ids, ct).ConfigureAwait(false);

        // Una variante sin traducir se llama como su plantilla y detrás sus valores: «Camiseta M / Rojo» es «T-shirt M / Rojo».
        var padres = productos.Values.Where(p => !p.NombreEnIdiomas.ContainsKey(idioma!)).Select(p => p.ProductoPadreId).OfType<Guid>().Distinct().ToList();
        var plantillas = padres.Count == 0 ? new Dictionary<Guid, ProductoDto>() : await _productos.ObtenerVariosAsync(padres, ct).ConfigureAwait(false);
        var articulos = productos.Values
            .Select(p => (p.Id, Nombrado: p.NombreEnIdiomas.ContainsKey(idioma!) || p.ProductoPadreId is not { } padre ? p : plantillas.GetValueOrDefault(padre)))
            .Where(p => p.Nombrado?.NombreEnIdiomas.ContainsKey(idioma!) == true)
            .ToDictionary(p => p.Id, p => new NombreTraducido(p.Nombrado!.Nombre, p.Nombrado.NombreEnIdiomas[idioma!]));

        // La forma de pago y los cargos se buscan por su nombre: es lo que guarda el documento.
        var otros = (await _formasPago.ListarAsync(empresaId, incluirInactivas: true, ct).ConfigureAwait(false)).Select(f => (f.Nombre, f.NombreEnIdiomas))
            .Concat(conceptos ?? (await _cargos.ListarAsync(empresaId, ct).ConfigureAwait(false)).Select(c => (Nombre: c.Concepto, NombreEnIdiomas: c.ConceptoEnIdiomas)))
            .Where(o => o.NombreEnIdiomas.ContainsKey(idioma!)).ToLookup(o => o.Nombre, o => o.NombreEnIdiomas[idioma!], StringComparer.OrdinalIgnoreCase);
        return new GlosarioDocumento(articulos, textos.OfType<string>().Distinct(StringComparer.Ordinal).Select(t => (Espanol: t, Traducido: Buscar(otros, t)))
            .Where(t => t.Traducido is not null).ToDictionary(t => t.Espanol, t => t.Traducido!, StringComparer.Ordinal));
    }

    /// <summary>En la factura, un cargo por medida lleva detrás en qué se mide: «Manipulado (por kilo)». Eso lo traduce el impreso, que lo tiene en todos los idiomas.</summary>
    private static string? Buscar(ILookup<string, string> traducidos, string texto)
    {
        if (traducidos.Contains(texto))
        {
            return traducidos[texto].First();
        }

        var medida = texto.LastIndexOf(" (por ", StringComparison.Ordinal);
        return medida > 0 && traducidos.Contains(texto[..medida]) ? traducidos[texto[..medida]].First() + texto[medida..] : null;
    }
}
