using AlxorCore.Catalogo.Dominio;
using AlxorCore.Nucleo.Multiempresa;

namespace AlxorCore.Catalogo.Aplicacion;

/// <summary>Una cantidad de un artículo, en su unidad base, que se va a transportar.</summary>
/// <param name="AGranel">Va sin bultos: a los datos del ADR se les antepone el número de peligro.</param>
public sealed record LineaExpedicion(Guid ProductoId, decimal Cantidad, bool AGranel = false);

/// <summary>Lo que va de mercancía peligrosa en esa cantidad, como hay que decirlo en la carta de porte.</summary>
/// <param name="Cantidad">Litros o kilos en total. Null = la ficha no dice cuántos lleva.</param>
public sealed record AdrExpedido(string NumeroOnu, string Texto, int? Categoria, decimal? Cantidad, MedidaAdr Medida, RegimenAdr Regimen);

/// <summary>Un artículo listo para la carta de porte.</summary>
/// <param name="Unidad">Como se lee detrás de la cantidad: «1 garrafa», «48 garrafas».</param>
/// <param name="Embalaje">En qué va. Null = no se sabe: se cuenta en kilos o en litros y no tiene ningún envase.</param>
public sealed record ArticuloExpedido(
    Guid ProductoId, string? Codigo, string Nombre, bool EsServicio, decimal Cantidad, string Unidad, int Bultos, string? Embalaje, decimal? PesoKg, decimal? VolumenM3, AdrExpedido? Adr);

/// <summary>Pasa de lo que se vende a lo que se transporta: bultos, peso bruto, volumen y mercancía peligrosa.</summary>
public sealed class CalculoExpedicion
{
    public const string Granel = "Granel";

    private readonly IRepositorioProductos _productos;
    private readonly IRepositorioPeligrosas _peligrosas;
    private readonly MaestroUnidades _unidades;
    private readonly IContextoEmpresa _contexto;

    public CalculoExpedicion(IRepositorioProductos productos, IRepositorioPeligrosas peligrosas, MaestroUnidades unidades, IContextoEmpresa contexto)
    {
        _productos = productos;
        _peligrosas = peligrosas;
        _unidades = unidades;
        _contexto = contexto;
    }

    /// <summary>Una por línea y en su orden. Las de un artículo que no existe no salen.</summary>
    public async Task<IReadOnlyList<ArticuloExpedido>> CalcularAsync(IReadOnlyCollection<LineaExpedicion> lineas, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(lineas);
        if (lineas.Count == 0 || _contexto.GrupoId is not { } grupoId)
        {
            return [];
        }

        var productos = (await _productos.PorVariosIdsAsync(lineas.Select(l => l.ProductoId).Distinct().ToList(), ct).ConfigureAwait(false)).ToDictionary(p => p.Id);
        var peligrosas = productos.Values.Select(p => p.MercanciaPeligrosaId).OfType<Guid>().Distinct().ToList() is { Count: > 0 } ids
            ? (await _peligrosas.PorIdsAsync(ids, ct).ConfigureAwait(false)).ToDictionary(m => m.Id)
            : [];
        var unidades = await _unidades.UnidadesAsync(grupoId, ct).ConfigureAwait(false);
        return lineas.Where(l => productos.ContainsKey(l.ProductoId)).Select(l => Calcular(productos[l.ProductoId], l, peligrosas, unidades)).ToList();
    }

    private static ArticuloExpedido Calcular(Producto p, LineaExpedicion linea, Dictionary<Guid, MercanciaPeligrosa> peligrosas, IReadOnlyList<UnidadMedida> unidades)
    {
        var carga = p.Expedir(linea.Cantidad);
        // Un kilo o un litro no es un bulto: o va a granel o a su ficha le falta el envase.
        var sinEnvase = linea.AGranel || UnidadMedida.Buscar(unidades, carga.Unidad) is { Magnitud: MagnitudUnidad.Peso or MagnitudUnidad.Volumen };
        AdrExpedido? adr = null;
        if (p.Adr is { } suyo && peligrosas.TryGetValue(suyo.MercanciaId, out var m))
        {
            var porUnidad = suyo.Cantidad ?? CantidadAdr.PorUnidadBase(m.Medida, UnidadMedida.Buscar(unidades, p.Unidad), p.PesoNeto);
            adr = new AdrExpedido(m.NumeroOnu, m.EnCartaDePorte(suyo.NombreTecnico, suyo.Contaminante, linea.AGranel), m.CategoriaTransporte,
                porUnidad is { } u ? Math.Round(u * linea.Cantidad, 3, MidpointRounding.AwayFromZero) : null, m.Medida, suyo.Regimen);
        }

        return new ArticuloExpedido(p.Id, p.Referencia, p.Nombre, p.Tipo == TipoProducto.Servicio, linea.Cantidad, UnidadMedida.TrasCantidad(unidades, p.Unidad, linea.Cantidad), sinEnvase ? 0 : carga.Bultos,
            linea.AGranel ? Granel : sinEnvase ? null : carga.Unidad, carga.PesoKg, carga.VolumenDm3 is { } v ? Math.Round(v / 1000m, 3, MidpointRounding.AwayFromZero) : null, adr);
    }
}
