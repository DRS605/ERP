using System.Globalization;
using AlxorCore.Catalogo.Aplicacion;
using AlxorCore.Facturacion.Dominio;
using AlxorCore.Nucleo.Aplicacion;
using AlxorCore.Nucleo.Resultados;
using AlxorCore.Nucleo.Tiempo;
using AlxorCore.Terceros.Aplicacion;

namespace AlxorCore.Facturacion.Aplicacion;

/// <summary>Una carta ya hecha con un albarán o una factura.</summary>
/// <param name="Documento">El número del albarán o de la factura.</param>
/// <param name="Envios">Cuántos lleva la carta.</param>
public sealed record CartaDeEntrega(Guid Id, string NumeroCompleto, DateOnly FechaExpedicion, string Documento, int Envios)
{
    /// <summary>Cómo se saca de ella un documento que hay que cambiar o anular.</summary>
    internal string ComoSeQuita => Envios > 1 ? "retira antes el albarán de la carta o anúlala" : "anúlala antes";
}

/// <summary>Un albarán con el que no se ha hecho ninguna carta de porte, o una factura que ha entregado mercancía sin albarán.</summary>
/// <param name="Tipo">Albaran o Factura.</param>
/// <param name="Lineas">Cuántas líneas lleva.</param>
public sealed record EntregaSinCarta(Guid Id, DocumentoVenta Tipo, string NumeroCompleto, DateOnly Fecha, string? Referencia, string ClienteNombre, string? DireccionEnvio, string? TransportistaNombre, int Lineas);

/// <summary>La carta que sale de unos documentos, sin guardar, y las que ya se habían hecho con ellos.</summary>
/// <param name="Avisos">Lo que hay que elegir a mano porque los documentos no dicen lo mismo.</param>
public sealed record PropuestaCartaPorte(CartaPorteDto Carta, IReadOnlyList<CartaDeEntrega> YaEmitidas, IReadOnlyList<string> Avisos);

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

    /// <summary>Lo que se entrega con un albarán o una factura. Las líneas del mismo artículo se juntan: van en los mismos bultos.</summary>
    /// <param name="lotes">De qué lotes salió.</param>
    public async Task<IReadOnlyList<LineaCartaPorteDto>> DeEntregaAsync(IReadOnlyList<LineaAlbaranVentaDto> entregado, IReadOnlyList<LoteVendido> lotes, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(entregado);
        ArgumentNullException.ThrowIfNull(lotes);
        var lineas = await SinMontarAsync(entregado, ct).ConfigureAwait(false);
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
/// Completa una carta de porte con lo que saben los albaranes o las facturas que se entregan con ella: de cada envío, el cliente, el destino, el almacén del que
/// sale, la entrega, los portes, su número de pedido y la mercancía con sus lotes; de todos, la carga y el transportista con su vehículo y su conductor. Lo que ya
/// se haya indicado no se toca.
/// </summary>
public sealed class CartaDesdeDocumentos
{
    private readonly IConsultaAlbaranesVenta _albaranes;
    private readonly IConsultaFacturas _facturas;
    private readonly IRepositorioTransportistas _transportistas;
    private readonly LineasCartaPorte _lineas;
    private readonly IStockVentas _stock;
    private readonly IConsultaAlmacenes _almacenes;
    private readonly IReloj _reloj;

    public CartaDesdeDocumentos(IConsultaAlbaranesVenta albaranes, IConsultaFacturas facturas, IRepositorioTransportistas transportistas, LineasCartaPorte lineas, IStockVentas stock,
        IConsultaAlmacenes almacenes, IReloj reloj)
    {
        _albaranes = albaranes;
        _facturas = facturas;
        _transportistas = transportistas;
        _lineas = lineas;
        _stock = stock;
        _almacenes = almacenes;
        _reloj = reloj;
    }

    /// <summary>Lo que se entrega con un albarán o con una factura sin albarán.</summary>
    /// <param name="Nombre">«El albarán 2026/00012».</param>
    /// <param name="Salida">Con qué se apuntó la salida del almacén, para saber los lotes.</param>
    private sealed record Entrega(Guid Id, string Numero, string Nombre, Guid? ClienteId, string ClienteNombre, string? ClienteNif, string? ClienteDomicilio, string? DireccionEnvio,
        DateOnly Fecha, DateOnly? FechaSalida, DateOnly? FechaLlegada, PortesFactura Portes, Guid? TransportistaId, string? TransportistaNombre, string? Matricula, string? Conductor,
        string? Referencia, Guid? AlmacenId, IReadOnlyList<LineaAlbaranVentaDto> Lineas, EntregaAnterior Salida);

    internal static Error NoExiste() => Error.Validacion("cartaporte.albaran_no_existe", "El albarán indicado no existe.");

    /// <summary>El número del albarán o de la factura, si se puede hacer una carta con él.</summary>
    internal async Task<Resultado<string>> NumeroAsync(Guid empresaId, Guid? albaranId, Guid? facturaId, CancellationToken ct)
    {
        var entrega = await LeerAsync(empresaId, albaranId, facturaId, ct).ConfigureAwait(false);
        return entrega.EsFallo ? Resultado.Fallo<string>(entrega.Error) : Resultado.Ok(entrega.Valor?.Numero ?? string.Empty);
    }

    /// <param name="avisos">Donde se anota lo que hay que elegir a mano porque los documentos no dicen lo mismo.</param>
    public async Task<Resultado<CartaCompletada>> CompletarAsync(Guid empresaId, CrearCartaPorteComando c, List<string> avisos, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(c);
        ArgumentNullException.ThrowIfNull(avisos);
        var pedidos = c.SusEnvios();
        if (pedidos.Count > CartaPorte.MaximoEnvios)
        {
            return Resultado.Fallo<CartaCompletada>(Error.Validacion("cartaporte.demasiados_envios", $"Una carta de porte admite {CartaPorte.MaximoEnvios} envíos como máximo."));
        }

        var leidos = new List<(EnvioCartaComando Envio, Entrega? Entrega)>();
        foreach (var e in pedidos)
        {
            var entrega = await LeerAsync(empresaId, e.AlbaranId, e.FacturaId, ct).ConfigureAwait(false);
            if (entrega.EsFallo)
            {
                return Resultado.Fallo<CartaCompletada>(entrega.Error);
            }

            leidos.Add((e, entrega.Valor));
        }

        var entregas = leidos.Select(l => l.Entrega).OfType<Entrega>().ToList();
        if (entregas.Count == 0)
        {
            return Resultado.Ok(new CartaCompletada(c));
        }

        c = c with { FechaCarga = c.FechaCarga ?? entregas.Max(x => x.FechaSalida ?? (x.Fecha > _reloj.Hoy ? x.Fecha : _reloj.Hoy)) };
        var envios = new List<EnvioCartaComando>();
        string? sinMercancia = null;
        foreach (var (e, entrega) in leidos)
        {
            var envio = entrega is null ? e : await EnvioAsync(empresaId, e, entrega, c, ct).ConfigureAwait(false);
            if (envio is not null)
            {
                envios.Add(envio);
                continue;
            }

            sinMercancia = $"{entrega!.Nombre} solo contiene servicios";
            avisos.Add($"{sinMercancia}: no va en la carta.");
        }

        if (envios.Count == 0)
        {
            return Resultado.Fallo<CartaCompletada>(Error.Validacion("cartaporte.sin_mercancia", $"{sinMercancia}: sin mercancía que transportar."));
        }

        // Lo que dicen todos igual lo dice la carta. De dónde sale lo de algunos puede no saberse.
        c = c with
        {
            Envios = envios,
            LugarOrigen = string.IsNullOrWhiteSpace(c.LugarOrigen) ? DeTodos(envios.Select(e => e.LugarOrigen).Where(o => !string.IsNullOrWhiteSpace(o))) : c.LugarOrigen,
            FechaEntrega = c.FechaEntrega ?? DeTodos(envios.Select(e => e.FechaEntrega)),
            Portes = c.Portes ?? DeTodos(envios.Select(e => e.Portes)),
        };
        return Resultado.Ok(await ConTransportistaAsync(c, entregas, avisos, ct).ConfigureAwait(false));
    }

    private static T? DeTodos<T>(IEnumerable<T?> valores) => valores.Distinct().ToList() is [var unico] ? unico : default;

    private async Task<Resultado<Entrega?>> LeerAsync(Guid empresaId, Guid? albaranId, Guid? facturaId, CancellationToken ct)
    {
        if (albaranId is { } a && a != Guid.Empty)
        {
            return await _albaranes.ObtenerAsync(empresaId, a, ct).ConfigureAwait(false) switch
            {
                null => Resultado.Fallo<Entrega?>(NoExiste()),
                { Estado: nameof(EstadoAlbaranVenta.Anulado) } anulado => No("albaran_anulado", $"El albarán {anulado.NumeroCompleto} está anulado."),
                { } x => Resultado.Ok<Entrega?>(new Entrega(x.Id, x.NumeroCompleto, $"El albarán {x.NumeroCompleto}", x.ClienteId, x.ClienteNombre, null, null, x.DireccionEnvio, x.Fecha, x.FechaSalida, x.FechaLlegada,
                    x.Portes, x.TransportistaId, x.TransportistaNombre, x.Matricula, x.Conductor, x.Referencia, x.AlmacenId, x.Lineas,
                    new EntregaAnterior(x.NumeroCompleto, _reloj.Zona.Dia(x.CreadoEn), x.Id))),
            };
        }

        if (facturaId is not { } id || id == Guid.Empty)
        {
            return Resultado.Ok<Entrega?>(null);
        }

        if (await _facturas.ObtenerAsync(id, ct).ConfigureAwait(false) is not { } f)
        {
            return No("factura_no_existe", "La factura indicada no existe.");
        }

        if (f.Rectificacion is not null)
        {
            return No("factura_rectificativa", $"{f.NumeroCompleto} es una rectificativa: no entrega mercancía.");
        }

        if (f.Estado == nameof(EstadoFactura.Anulada))
        {
            return No("factura_anulada", $"La factura {f.NumeroCompleto} está anulada.");
        }

        var suyas = f.Lineas.Where(l => l.AlbaranId is null && !l.EsImpuestoPlastico && l.Cantidad > 0m).ToList();
        var albaranes = f.Lineas.Where(l => l.AlbaranId is not null).Select(l => l.AlbaranNumero).Distinct().ToList();
        if (albaranes.Count > 0 && !suyas.Exists(l => l.ProductoId is not null))
        {
            return No("factura_con_albaran", $"La factura {f.NumeroCompleto} se entregó con {(albaranes.Count == 1 ? "el albarán" : "los albaranes")} {string.Join(", ", albaranes)}: crea la carta con {(albaranes.Count == 1 ? "él" : "ellos")}.");
        }

        // Con artículos, lo demás que lleve la factura son conceptos que se cobran: portes, descuentos…
        var mercancia = suyas.Exists(l => l.ProductoId is not null) ? suyas.Where(l => l.ProductoId is not null) : suyas;
        var reciben = mercancia.DistinctBy(l => l.EntregadoAId).ToList();
        if (reciben.Count > 1)
        {
            return No("factura_varios_clientes", $"La factura {f.NumeroCompleto} tiene varios destinatarios ({string.Join(", ", reciben.Select(l => l.EntregadoANombre ?? f.ClienteNombre))}): crea la carta con un envío para cada uno.");
        }

        var recibe = reciben is [{ EntregadoAId: not null } otro] ? otro : null;
        return Resultado.Ok<Entrega?>(new Entrega(f.Id, f.NumeroCompleto, $"La factura {f.NumeroCompleto}", recibe?.EntregadoAId ?? f.ClienteId, recibe?.EntregadoANombre ?? f.ClienteNombre, f.ClienteNif,
            ResolutorCartaPorte.Domicilio(f.ClienteCalle, f.ClienteCodigoPostal, f.ClientePoblacion, f.ClienteProvincia, f.ClientePais), f.DireccionEnvio, f.FechaOperacion, null, null,
            f.Portes, f.TransportistaId, f.TransportistaNombre, null, null, f.Referencia ?? DeTodos(suyas.Select(l => l.SuReferencia)), f.AlmacenId,
            mercancia.Select(l => new LineaAlbaranVentaDto(null, l.ProductoId, l.Descripcion, l.Cantidad, l.Kit)).ToList(),
            new EntregaAnterior(f.NumeroCompleto, f.FechaEmision, f.Id, ConFactura: true)));

        static Resultado<Entrega?> No(string codigo, string mensaje) => Resultado.Fallo<Entrega?>(Error.Validacion("cartaporte." + codigo, mensaje));
    }

    /// <summary>Null = no hay nada que transportar.</summary>
    private async Task<EnvioCartaComando?> EnvioAsync(Guid empresaId, EnvioCartaComando e, Entrega entrega, CrearCartaPorteComando c, CancellationToken ct)
    {
        var productos = entrega.Lineas.SelectMany(l => MercanciaDeLinea.De(l.ProductoId, l.Kit, l.Cantidad)).Select(m => m.ProductoId).Distinct().ToList();
        if (e.Lineas is not { Count: > 0 })
        {
            var lotes = await _stock.LotesVendidosAsync(empresaId, entrega.Salida, productos, ct).ConfigureAwait(false);
            var lineas = await _lineas.DeEntregaAsync(entrega.Lineas, lotes, ct).ConfigureAwait(false);
            if (lineas.Count == 0)
            {
                return null;
            }

            e = e with { Lineas = lineas.Select(l => new LineaCartaPorteComando(l.Descripcion, l.Bultos, l.PesoKg, l.Lote, l.Embalaje, l.ProductoId, l.Cantidad, l.Unidad, l.VolumenM3, l.Adr)).ToList() };
        }

        // A otro destinatario no le valen el destino ni el número de pedido del documento.
        var suCliente = e.DestinatarioClienteId is { } cliente && cliente != Guid.Empty ? cliente == entrega.ClienteId : string.IsNullOrWhiteSpace(e.DestinatarioNombre);
        if (suCliente)
        {
            e = e with
            {
                DestinatarioClienteId = entrega.ClienteId,
                DestinatarioNombre = entrega.ClienteId is null ? entrega.ClienteNombre : null,
                DestinatarioNif = entrega.ClienteId is null ? entrega.ClienteNif : null,
                DestinatarioDomicilio = entrega.ClienteId is null ? entrega.ClienteDomicilio : null,
                LugarDestino = string.IsNullOrWhiteSpace(e.LugarDestino) ? EnUnaLinea(entrega.DireccionEnvio) : e.LugarDestino,
                Referencia = string.IsNullOrWhiteSpace(e.Referencia) ? entrega.Referencia : e.Referencia,
            };
        }

        if (string.IsNullOrWhiteSpace(e.LugarOrigen) && string.IsNullOrWhiteSpace(c.LugarOrigen)
            && (entrega.AlmacenId ?? await _stock.AlmacenDeSalidaAsync(empresaId, entrega.Salida, productos, ct).ConfigureAwait(false)) is { } almacenId
            && await _almacenes.DireccionAsync(almacenId, ct).ConfigureAwait(false) is { } d)
        {
            e = e with { LugarOrigen = ResolutorCartaPorte.Domicilio(d.Calle, d.CodigoPostal, d.Poblacion, d.Provincia, d.Pais) };
        }

        return e with
        {
            FechaEntrega = e.FechaEntrega ?? (c.FechaEntrega is null && entrega.FechaLlegada >= c.FechaCarga ? entrega.FechaLlegada : null),
            Portes = e.Portes ?? (c.Portes is null && entrega.Portes != PortesFactura.NoAplica ? entrega.Portes : null),
        };
    }

    // El vehículo y el conductor de cada documento son los de su transportista.
    private async Task<CartaCompletada> ConTransportistaAsync(CrearCartaPorteComando c, List<Entrega> entregas, List<string> avisos, CancellationToken ct)
    {
        var numeros = entregas.GroupBy(x => x.Id).ToDictionary(g => g.Key, g => g.First().Numero);
        var indicado = c.TransportistaId is { } id && id != Guid.Empty ? id : (Guid?)null;
        if (indicado is null && !string.IsNullOrWhiteSpace(c.TransportistaNombre))
        {
            return new CartaCompletada(c, numeros);
        }

        if (indicado is not null)
        {
            entregas = entregas.FindAll(x => x.TransportistaId == indicado);
        }
        else
        {
            var suyos = entregas.Where(x => x.TransportistaId is not null || !string.IsNullOrWhiteSpace(x.TransportistaNombre))
                .DistinctBy(x => x.TransportistaId?.ToString() ?? x.TransportistaNombre!.Trim().ToUpperInvariant()).ToList();
            if (suyos.Count > 1)
            {
                avisos.Add($"Los documentos tienen transportistas distintos ({string.Join(", ", suyos.Select(x => x.TransportistaNombre))}): selecciona el de este transporte.");
                return new CartaCompletada(c, numeros, ProponerTransportista: false);
            }

            if (suyos is [{ TransportistaId: { } suyo }])
            {
                // Si está de baja desde entonces, la carta queda sin transportista y se elige otro.
                if (await _transportistas.ObtenerPorIdAsync(suyo, ct).ConfigureAwait(false) is not { Activo: true })
                {
                    return new CartaCompletada(c, numeros);
                }

                c = c with { TransportistaId = suyo };
            }
            else if (suyos is [var escrito])
            {
                c = c with { TransportistaNombre = escrito.TransportistaNombre };
            }
        }

        return new CartaCompletada(c with
        {
            Matricula = c.VehiculoId is null && string.IsNullOrWhiteSpace(c.Matricula) ? Unico(entregas.Select(x => CartaPorte.NormalizarMatricula(x.Matricula)), "vehículos distintos", "el de este transporte", avisos) : c.Matricula,
            ConductorNombre = c.ConductorId is null && string.IsNullOrWhiteSpace(c.ConductorNombre) ? Unico(entregas.Select(x => x.Conductor?.Trim()), "conductores distintos", "el de este transporte", avisos) : c.ConductorNombre,
        }, numeros);
    }

    private static string? Unico(IEnumerable<string?> valores, string distintos, string cual, List<string> avisos)
    {
        var escritos = valores.Where(v => !string.IsNullOrEmpty(v)).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        if (escritos.Count > 1)
        {
            avisos.Add($"Los documentos tienen {distintos} ({string.Join(", ", escritos)}): selecciona {cual}.");
        }

        return escritos is [var unico] ? unico : null;
    }

    private static readonly char[] SaltosDeLinea = ['\r', '\n'];

    private static string? EnUnaLinea(string? direccion) => string.IsNullOrWhiteSpace(direccion) ? null
        : string.Join(", ", direccion.Split(SaltosDeLinea, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Select(l => l.TrimEnd(',', ' ')));
}

/// <summary>Caso de uso: la carta de porte que sale de unos albaranes o de unas facturas, para revisarla antes de guardarla.</summary>
public sealed class ProponerCartaPorte
{
    private readonly CrearCartaPorte _crear;
    private readonly IConsultaCartasPorte _cartas;

    public ProponerCartaPorte(CrearCartaPorte crear, IConsultaCartasPorte cartas)
    {
        _crear = crear;
        _cartas = cartas;
    }

    /// <summary>Un envío por documento: primero los albaranes, en el orden en que llegan.</summary>
    public async Task<Resultado<PropuestaCartaPorte>> EjecutarAsync(Guid empresaId, IReadOnlyCollection<Guid> albaranIds, IReadOnlyCollection<Guid> facturaIds, CancellationToken ct = default)
    {
        var albaranes = albaranIds.Where(id => id != Guid.Empty).Distinct().ToList();
        var facturas = facturaIds.Where(id => id != Guid.Empty).Distinct().ToList();
        if (albaranes.Count + facturas.Count == 0)
        {
            return Resultado.Fallo<PropuestaCartaPorte>(CartaDesdeDocumentos.NoExiste());
        }

        var avisos = new List<string>();
        var carta = await _crear.ProponerAsync(empresaId, new CrearCartaPorteComando([],
            Envios: [.. albaranes.Select(id => new EnvioCartaComando(AlbaranId: id)), .. facturas.Select(id => new EnvioCartaComando(FacturaId: id))]), avisos, ct).ConfigureAwait(false);
        return carta.EsFallo
            ? Resultado.Fallo<PropuestaCartaPorte>(carta.Error)
            : Resultado.Ok(new PropuestaCartaPorte(carta.Valor, await _cartas.DeEntregasAsync(empresaId, albaranes, facturas, ct).ConfigureAwait(false), avisos));
    }
}
