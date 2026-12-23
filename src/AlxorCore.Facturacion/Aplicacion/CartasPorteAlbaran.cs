using System.Globalization;
using AlxorCore.Catalogo.Aplicacion;
using AlxorCore.Facturacion.Dominio;
using AlxorCore.Nucleo.Resultados;
using AlxorCore.Nucleo.Tiempo;
using AlxorCore.Terceros.Aplicacion;

namespace AlxorCore.Facturacion.Aplicacion;

/// <summary>Una carta ya hecha con un albarán.</summary>
public sealed record CartaDeAlbaran(Guid Id, string NumeroCompleto, DateOnly FechaExpedicion);

/// <summary>Un albarán con el que no se ha hecho ninguna carta de porte.</summary>
/// <param name="Lineas">Cuántas líneas lleva.</param>
public sealed record AlbaranSinCarta(Guid Id, string NumeroCompleto, DateOnly Fecha, string? Referencia, string ClienteNombre, string? DireccionEnvio, string? TransportistaNombre, int Lineas);

/// <summary>La carta que sale de un albarán, sin guardar, y las que ya se habían hecho con él.</summary>
public sealed record PropuestaCartaPorte(CartaPorteDto Carta, IReadOnlyList<CartaDeAlbaran> YaEmitidas);

/// <summary>Convierte artículos y cantidades en líneas de la carta de porte: bultos, peso, volumen y mercancía peligrosa.</summary>
public sealed class LineasCartaPorte
{
    private readonly CalculoExpedicion _expedicion;

    public LineasCartaPorte(CalculoExpedicion expedicion) => _expedicion = expedicion;

    /// <summary>Una por artículo y en su orden, sin los servicios ni los artículos que no existen.</summary>
    public async Task<IReadOnlyList<LineaCartaPorteDto>> CalcularAsync(IReadOnlyList<LineaExpedicion> lineas, CancellationToken ct = default)
    {
        var articulos = await _expedicion.CalcularAsync(lineas, ct).ConfigureAwait(false);
        return articulos.Where(a => !a.EsServicio).Select(a => Linea(a, a.Nombre, null)).ToList();
    }

    /// <summary>Lo que lleva un albarán. Las líneas del mismo artículo se juntan: van en los mismos bultos.</summary>
    /// <param name="lotes">De qué lotes salió.</param>
    public async Task<IReadOnlyList<LineaCartaPorteDto>> DeAlbaranAsync(AlbaranVentaDto albaran, IReadOnlyList<LoteVendido> lotes, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(albaran);
        ArgumentNullException.ThrowIfNull(lotes);
        var lineas = await SinMontarAsync(albaran.Lineas, ct).ConfigureAwait(false);
        var articulos = lineas.Where(l => l.ProductoId is not null).GroupBy(l => l.ProductoId!.Value).ToDictionary(g => g.Key, g => g.Sum(l => l.Cantidad));
        var expedidos = (await _expedicion.CalcularAsync(articulos.Select(a => new LineaExpedicion(a.Key, a.Value)).ToList(), ct).ConfigureAwait(false)).ToDictionary(a => a.ProductoId);
        var resultado = new List<LineaCartaPorteDto>();
        var puestos = new HashSet<Guid>();
        foreach (var l in lineas)
        {
            if (l.ProductoId is not { } id || !expedidos.TryGetValue(id, out var articulo))
            {
                resultado.Add(new LineaCartaPorteDto(l.Descripcion, 0, 0m, null, null, null, l.Cantidad, null, null, null));
            }
            else if (!articulo.EsServicio && puestos.Add(id))
            {
                resultado.Add(Linea(articulo, l.Descripcion, l.Kit is null ? Lotes(lotes.Where(x => x.ProductoId == id).ToList()) : Lotes(l.Kit, lotes)));
            }
        }

        return resultado;
    }

    // Un kit va como un solo artículo si se sabe lo que pesa. Si no, o si dentro va mercancía peligrosa que hay que declarar, van sus componentes.
    private async Task<IReadOnlyList<LineaAlbaranVentaDto>> SinMontarAsync(IReadOnlyList<LineaAlbaranVentaDto> lineas, CancellationToken ct)
    {
        var ids = lineas.Where(l => l.Kit is not null && l.ProductoId is not null).SelectMany(l => l.Kit!.Componentes.Select(c => c.ProductoId).Prepend(l.ProductoId!.Value)).Distinct().ToList();
        if (ids.Count == 0)
        {
            return lineas;
        }

        var fichas = (await _expedicion.CalcularAsync(ids.ConvertAll(id => new LineaExpedicion(id, 1m)), ct).ConfigureAwait(false)).ToDictionary(a => a.ProductoId);
        bool SeDesmonta(LineaAlbaranVentaDto l) => l.Kit is not null && (!fichas.TryGetValue(l.ProductoId!.Value, out var kit) || kit.PesoKg is null
            || (kit.Adr is null && l.Kit.Componentes.Any(c => fichas.GetValueOrDefault(c.ProductoId)?.Adr is not null)));
        return lineas.SelectMany(l => SeDesmonta(l)
            ? l.Kit!.Componentes.Select(c => new LineaAlbaranVentaDto(l.LineaPedidoId, c.ProductoId, c.Descripcion, c.Para(l.Cantidad)))
            : [l]).ToList();
    }

    // Los de cada componente, con su nombre.
    private static string? Lotes(KitDeLinea kit, IReadOnlyList<LoteVendido> lotes) =>
        string.Join("; ", kit.Componentes.Select(c => (c.Descripcion, Lotes: Lotes(lotes.Where(x => x.ProductoId == c.ProductoId).ToList()))).Where(c => c.Lotes is not null)
            .Select(c => $"{c.Descripcion}: {c.Lotes}")) is { Length: > 0 } texto ? texto : null;

    private static LineaCartaPorteDto Linea(ArticuloExpedido a, string descripcion, string? lote) =>
        new(descripcion, a.Bultos, a.PesoKg ?? 0m, lote, a.Embalaje, a.ProductoId, a.Cantidad, a.Unidad, a.VolumenM3,
            a.Adr is { } adr ? new AdrLineaCarta(adr.Texto, adr.NumeroOnu, adr.Categoria, adr.Cantidad, adr.Medida, adr.Regimen) : null);

    // Un lote solo, sin más; varios, con lo que va de cada uno.
    private static string? Lotes(List<LoteVendido> lotes) => lotes.Count switch
    {
        0 => null,
        1 => lotes[0].Lote,
        _ => string.Join(", ", lotes.OrderBy(l => l.Lote, StringComparer.Ordinal).Select(l => $"{l.Lote} ({l.Cantidad.ToString("0.####", CultureInfo.InvariantCulture).Replace('.', ',')})")),
    };
}

/// <summary>
/// Completa una carta de porte con lo que sabe el albarán: el cliente, el destino, los portes, el transportista con su vehículo y
/// su conductor, las fechas y la mercancía con sus lotes. Lo que ya se haya indicado no se toca.
/// </summary>
public sealed class CartaDesdeAlbaran
{
    private readonly IConsultaAlbaranesVenta _albaranes;
    private readonly IRepositorioTransportistas _transportistas;
    private readonly LineasCartaPorte _lineas;
    private readonly IStockVentas _stock;
    private readonly IReloj _reloj;

    public CartaDesdeAlbaran(IConsultaAlbaranesVenta albaranes, IRepositorioTransportistas transportistas, LineasCartaPorte lineas, IStockVentas stock, IReloj reloj)
    {
        _albaranes = albaranes;
        _transportistas = transportistas;
        _lineas = lineas;
        _stock = stock;
        _reloj = reloj;
    }

    internal static Error NoExiste() => Error.Validacion("cartaporte.albaran_no_existe", "El albarán indicado no existe.");

    public async Task<Resultado<CrearCartaPorteComando>> CompletarAsync(Guid empresaId, CrearCartaPorteComando c, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(c);
        if (c.AlbaranId is not { } albaranId || albaranId == Guid.Empty)
        {
            return Resultado.Ok(c);
        }

        if (await _albaranes.ObtenerAsync(empresaId, albaranId, ct).ConfigureAwait(false) is not { } albaran)
        {
            return Resultado.Fallo<CrearCartaPorteComando>(NoExiste());
        }

        if (albaran.Estado == nameof(EstadoAlbaranVenta.Anulado))
        {
            return Resultado.Fallo<CrearCartaPorteComando>(Error.Validacion("cartaporte.albaran_anulado", $"El albarán {albaran.NumeroCompleto} está anulado."));
        }

        if (c.Lineas is not { Count: > 0 })
        {
            var productos = albaran.Lineas.SelectMany(l => MercanciaDeLinea.De(l.ProductoId, l.Kit, l.Cantidad)).Select(m => m.ProductoId).Distinct().ToList();
            var lotes = await _stock.LotesVendidosAsync(empresaId, new EntregaAnterior(albaran.NumeroCompleto, _reloj.Zona.Dia(albaran.CreadoEn), albaran.Id), productos, ct).ConfigureAwait(false);
            var lineas = await _lineas.DeAlbaranAsync(albaran, lotes, ct).ConfigureAwait(false);
            if (lineas.Count == 0)
            {
                return Resultado.Fallo<CrearCartaPorteComando>(Error.Validacion("cartaporte.albaran_sin_mercancia", $"El albarán {albaran.NumeroCompleto} solo lleva servicios: no hay nada que transportar."));
            }

            c = c with { Lineas = lineas.Select(l => new LineaCartaPorteComando(l.Descripcion, l.Bultos, l.PesoKg, l.Lote, l.Embalaje, l.ProductoId, l.Cantidad, l.Unidad, l.VolumenM3, l.Adr)).ToList() };
        }

        // A otro destinatario no le vale el destino del albarán.
        var suCliente = c.DestinatarioClienteId is { } cliente && cliente != Guid.Empty ? cliente == albaran.ClienteId : string.IsNullOrWhiteSpace(c.DestinatarioNombre);
        if (suCliente)
        {
            c = c with { DestinatarioClienteId = albaran.ClienteId, LugarDestino = string.IsNullOrWhiteSpace(c.LugarDestino) ? EnUnaLinea(albaran.DireccionEnvio) : c.LugarDestino };
        }

        var carga = c.FechaCarga ?? albaran.FechaSalida ?? (albaran.Fecha > _reloj.Hoy ? albaran.Fecha : _reloj.Hoy);
        c = c with
        {
            FechaCarga = carga,
            FechaEntrega = c.FechaEntrega ?? (albaran.FechaLlegada >= carga ? albaran.FechaLlegada : null),
            Portes = c.Portes ?? (albaran.Portes == PortesFactura.NoAplica ? null : albaran.Portes),
        };

        // El vehículo y el conductor del albarán son los de su transportista.
        var indicado = c.TransportistaId is { } id && id != Guid.Empty ? id : (Guid?)null;
        var suTransportista = indicado is not null ? indicado == albaran.TransportistaId : string.IsNullOrWhiteSpace(c.TransportistaNombre);
        if (!suTransportista)
        {
            return Resultado.Ok(c);
        }

        if (indicado is null && albaran.TransportistaId is { } suyo)
        {
            // Si está de baja desde entonces, la carta queda sin transportista y se elige otro.
            if (await _transportistas.ObtenerPorIdAsync(suyo, ct).ConfigureAwait(false) is not { Activo: true })
            {
                return Resultado.Ok(c);
            }

            c = c with { TransportistaId = suyo };
        }
        else if (indicado is null)
        {
            c = c with { TransportistaNombre = albaran.TransportistaNombre };
        }

        return Resultado.Ok(c with
        {
            Matricula = c.VehiculoId is null && string.IsNullOrWhiteSpace(c.Matricula) ? albaran.Matricula : c.Matricula,
            ConductorNombre = c.ConductorId is null && string.IsNullOrWhiteSpace(c.ConductorNombre) ? albaran.Conductor : c.ConductorNombre,
        });
    }

    private static readonly char[] SaltosDeLinea = ['\r', '\n'];

    private static string? EnUnaLinea(string? direccion) => string.IsNullOrWhiteSpace(direccion) ? null
        : string.Join(", ", direccion.Split(SaltosDeLinea, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Select(l => l.TrimEnd(',', ' ')));
}

/// <summary>Caso de uso: la carta de porte que sale de un albarán, para revisarla antes de guardarla.</summary>
public sealed class ProponerCartaPorte
{
    private readonly CrearCartaPorte _crear;
    private readonly IConsultaCartasPorte _cartas;

    public ProponerCartaPorte(CrearCartaPorte crear, IConsultaCartasPorte cartas)
    {
        _crear = crear;
        _cartas = cartas;
    }

    public async Task<Resultado<PropuestaCartaPorte>> EjecutarAsync(Guid empresaId, Guid albaranId, CancellationToken ct = default)
    {
        if (albaranId == Guid.Empty)
        {
            return Resultado.Fallo<PropuestaCartaPorte>(CartaDesdeAlbaran.NoExiste());
        }

        var carta = await _crear.ProponerAsync(empresaId, new CrearCartaPorteComando([], AlbaranId: albaranId), ct).ConfigureAwait(false);
        return carta.EsFallo
            ? Resultado.Fallo<PropuestaCartaPorte>(carta.Error)
            : Resultado.Ok(new PropuestaCartaPorte(carta.Valor, await _cartas.DeAlbaranAsync(empresaId, albaranId, ct).ConfigureAwait(false)));
    }
}
