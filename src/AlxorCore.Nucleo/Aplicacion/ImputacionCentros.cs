using AlxorCore.Nucleo.Comun;
using AlxorCore.Nucleo.Resultados;

namespace AlxorCore.Nucleo.Aplicacion;

/// <summary>Parte de la base de un documento que va a un centro de coste (null = a ninguno).</summary>
public sealed record ImporteCentro(Guid? CentroCosteId, decimal Base);

/// <summary>Parte de un documento con el nombre de su centro, para enseñarla.</summary>
public sealed record ImporteCentroDto(Guid? CentroCosteId, string? CentroCoste, decimal Base);

/// <summary>A qué centros va un documento: uno para todo, o la base repartida según los artículos.</summary>
/// <param name="CentroCosteId">El centro de todo el documento, si se indicó.</param>
/// <param name="Reparto">Sin centro indicado, lo que va a cada uno. Vacío si ningún artículo tiene centro.</param>
public sealed record CentrosDeDocumento(Guid? CentroCosteId, IReadOnlyList<ImporteCentro> Reparto)
{
    public static readonly CentrosDeDocumento Ninguno = new(null, []);
}

/// <summary>Puerto: el centro de coste por defecto de los artículos en una empresa, que guarda Catálogo.</summary>
public interface ICentrosArticulo
{
    /// <summary>
    /// El centro de cada artículo: el suyo, el de la plantilla de la que es variante o el de la familia más cercana. Los
    /// inactivos no cuentan. Los artículos sin centro no salen.
    /// </summary>
    Task<IReadOnlyDictionary<Guid, Guid>> DeArticulosAsync(Guid empresaId, IReadOnlyCollection<Guid> productos, CancellationToken ct = default);
}

/// <summary>Reparte la base de un documento entre los centros de coste de sus artículos.</summary>
public static class RepartoCentros
{
    /// <summary>
    /// Suma lo de cada centro. Un descuento de todo el documento rebaja a cada centro en proporción a lo suyo; lo que no es
    /// de un artículo (un concepto escrito, un porte) queda sin centro. El impuesto de los envases va con la mercancía. Si ningún artículo tiene centro no hay reparto.
    /// </summary>
    public static IReadOnlyList<ImporteCentro> Calcular(IReadOnlyList<LineaContabilizable> lineas, IReadOnlyDictionary<Guid, Guid> centros, decimal baseImponible)
    {
        ArgumentNullException.ThrowIfNull(lineas);
        ArgumentNullException.ThrowIfNull(centros);
        var partes = lineas.Where(l => !l.Descuento && !l.Impuesto && l.Base != 0m)
            .GroupBy(l => l.CentroCosteId ?? (l.ProductoId is { } p && centros.TryGetValue(p, out var c) ? c : (Guid?)null))
            .Select(g => new Parte(g.Key, g.Sum(l => l.Base)))
            .ToList();
        if (partes.All(p => p.Centro is null))
        {
            return [];
        }

        // Lo que falta hasta la base (el descuento, el impuesto y, si acaso, un céntimo de redondeo) se reparte entre lo que rebaja: un
        // descuento no aumenta una devolución. El pico va al mayor.
        var falta = baseImponible - partes.Sum(p => p.Base);
        var rebajables = partes.Where(p => p.Base != 0m && Math.Sign(p.Base) == -Math.Sign(falta)).ToList();
        if (rebajables.Count == 0)
        {
            rebajables = partes;
        }

        var total = rebajables.Sum(p => Math.Abs(p.Base));
        var mayor = rebajables.OrderByDescending(p => Math.Abs(p.Base)).First();
        var resto = falta;
        foreach (var parte in rebajables.Where(p => p != mayor))
        {
            var suyo = total == 0m ? 0m : Redondeo.Dos(falta * Math.Abs(parte.Base) / total);
            parte.Importe += suyo;
            resto -= suyo;
        }

        mayor.Importe += resto;
        return partes.Where(p => p.Importe != 0m).OrderByDescending(p => Math.Abs(p.Importe)).Select(p => new ImporteCentro(p.Centro, p.Importe)).ToList();
    }

    /// <summary>Lo que va a cada centro de un documento, para enseñarlo: todo al suyo, o su reparto. Vacío si no va a ninguno.</summary>
    public static IReadOnlyList<ImporteCentroDto> Partes(Guid? centroId, IReadOnlyList<ImporteCentro> reparto, decimal baseImponible)
    {
        ArgumentNullException.ThrowIfNull(reparto);
        return centroId is { } id ? [new ImporteCentroDto(id, null, baseImponible)] : reparto.Select(p => new ImporteCentroDto(p.CentroCosteId, null, p.Base)).ToList();
    }

    private sealed class Parte(Guid? centro, decimal importe)
    {
        public Guid? Centro { get; } = centro;

        public decimal Base { get; } = importe;

        public decimal Importe { get; set; } = importe;
    }
}

/// <summary>
/// Decide los centros de coste de un documento: el que se indica, que vale para todo, o el de cada artículo. Lo usan
/// Facturación, Gastos, Compras e Inventario.
/// </summary>
public sealed class ImputacionCentros
{
    private readonly IConsultaCentrosCoste _centros;
    private readonly ICentrosArticulo _articulos;

    public ImputacionCentros(IConsultaCentrosCoste centros, ICentrosArticulo articulos)
    {
        _centros = centros;
        _articulos = articulos;
    }

    /// <summary>
    /// Comprueba el centro que se indica a mano: ha de ser de la empresa y estar activo. El que ya traía el documento del
    /// que viene (<paramref name="heredado"/>) se respeta aunque después se haya desactivado.
    /// </summary>
    public async Task<Error?> ComprobarAsync(Guid empresaId, Guid? centroId, Guid? heredado = null, CancellationToken ct = default)
    {
        if (centroId is not { } id || id == Guid.Empty || id == heredado)
        {
            return null;
        }

        return await _centros.ObtenerAsync(empresaId, id, ct).ConfigureAwait(false) switch
        {
            null => Error.Validacion("centro_coste.no_valido", "El centro de coste no existe."),
            { Activo: false } centro => Error.Validacion("centro_coste.no_valido", $"El centro de coste «{centro.Texto}» está inactivo: selecciona otro o actívalo."),
            _ => null,
        };
    }

    /// <summary>Los centros de un documento: el indicado (ya comprobado) o los de sus artículos.</summary>
    public async Task<CentrosDeDocumento> ResolverAsync(Guid empresaId, Guid? indicado, IReadOnlyList<LineaContabilizable> lineas, decimal baseImponible, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(lineas);
        if (indicado is { } id && id != Guid.Empty)
        {
            // Las líneas con su propio centro van al suyo; las demás, al del documento.
            return lineas.All(l => l.CentroCosteId is null || l.CentroCosteId == id) ? new CentrosDeDocumento(id, [])
                : new CentrosDeDocumento(null, RepartoCentros.Calcular(lineas.Select(l => l with { CentroCosteId = l.CentroCosteId ?? id }).ToList(), new Dictionary<Guid, Guid>(), baseImponible));
        }

        var articulos = lineas.Where(l => l.ProductoId is not null).Select(l => l.ProductoId!.Value).Distinct().ToList();
        var conSuCentro = lineas.Any(l => l.CentroCosteId is not null);
        if (articulos.Count == 0 && !conSuCentro)
        {
            return CentrosDeDocumento.Ninguno;
        }

        var centros = articulos.Count == 0 ? new Dictionary<Guid, Guid>() : await _articulos.DeArticulosAsync(empresaId, articulos, ct).ConfigureAwait(false);
        return centros.Count == 0 && !conSuCentro ? CentrosDeDocumento.Ninguno : new CentrosDeDocumento(null, RepartoCentros.Calcular(lineas, centros, baseImponible));
    }

    /// <summary>El centro por defecto de un artículo, o null.</summary>
    public async Task<Guid?> DeArticuloAsync(Guid empresaId, Guid productoId, CancellationToken ct = default) =>
        (await _articulos.DeArticulosAsync(empresaId, [productoId], ct).ConfigureAwait(false)).TryGetValue(productoId, out var centro) ? centro : null;

    /// <summary>Pone nombre a los centros de un documento, también a los inactivos.</summary>
    public async Task<IReadOnlyList<ImporteCentroDto>> ConNombresAsync(Guid empresaId, IReadOnlyList<ImporteCentroDto>? partes, CancellationToken ct = default)
    {
        if (partes is not { Count: > 0 })
        {
            return [];
        }

        var nombres = (await _centros.ListarAsync(empresaId, ct).ConfigureAwait(false)).ToDictionary(c => c.Id, c => c.Texto);
        return partes.Select(p => p with { CentroCoste = p.CentroCosteId is { } c ? nombres.GetValueOrDefault(c) : null }).ToList();
    }
}
