using AlxorCore.Catalogo.Aplicacion;
using AlxorCore.Catalogo.Dominio;
using AlxorCore.Facturacion.Dominio;
using AlxorCore.Nucleo.Aplicacion;
using AlxorCore.Nucleo.Comun;
using AlxorCore.Nucleo.Resultados;
using AlxorCore.Nucleo.Tiempo;
using AlxorCore.Organizacion.Aplicacion.Puertos;
using AlxorCore.Organizacion.Dominio;
using AlxorCore.Terceros.Aplicacion;
using AlxorCore.Terceros.Dominio;

namespace AlxorCore.Facturacion.Aplicacion;

/// <summary>Qué pedidos se quieren entregar a la vez y cómo.</summary>
/// <param name="Fecha">La de los albaranes. Null = hoy.</param>
/// <param name="Hasta">Los que haya que entregar ese día o antes. Null = hasta la fecha de los albaranes.</param>
/// <param name="AlmacenId">Los que salen de ese almacén y los que no dicen de cuál: todo se coge de él.</param>
/// <param name="Juntar">Un albarán con todos los pedidos de cada cliente que van al mismo sitio y con las mismas condiciones. Si no, uno por pedido. Solo cuenta para los
/// clientes a los que les da igual: a los que lo han pedido de una manera se les hace así.</param>
/// <param name="PedidosFuera">Los que se dejan para otra vez. Lo que tienen reservado sigue siendo suyo.</param>
/// <param name="Pedidos">Solo estos, elegidos a mano, sea cual sea su fecha de entrega.</param>
/// <param name="Cantidades">Lo que se quiere entregar de algunas líneas. De las demás, todo lo pendiente. Lo que no se lleva uno queda para los siguientes.</param>
public sealed record PrepararEntregasComando(DateOnly? Fecha = null, DateOnly? Hasta = null, Guid? ClienteId = null, string? TipoCliente = null, Guid? ZonaId = null, Guid? ComercialId = null,
    Guid? AlmacenId = null, Guid? TransportistaId = null, QueSeEntrega Entregar = QueSeEntrega.LoQueHay, bool Juntar = false, IReadOnlyList<Guid>? PedidosFuera = null,
    IReadOnlyList<EntregaLineaComando>? Cantidades = null, IReadOnlyList<Guid>? Pedidos = null);

/// <summary>Un pedido que va en un albarán.</summary>
/// <param name="Entera">Con este albarán queda entregado del todo.</param>
/// <param name="Referencia">El número que le da el cliente.</param>
/// <param name="Urgente">Va antes que los demás al repartir la mercancía.</param>
public sealed record PedidoAEntregar(Guid Id, string NumeroCompleto, DateOnly Fecha, DateOnly? FechaEntrega, bool Entera, string? Referencia = null, bool Urgente = false);

/// <summary>Una línea de un pedido en la propuesta, también si de ella no se entrega nada.</summary>
/// <param name="Hay">Lo que se le puede dar de lo pendiente. Null = no sale del almacén.</param>
/// <param name="Cantidad">Lo que se propone entregar.</param>
/// <param name="Unidad">En qué se cuenta. Null si la línea no lleva artículo.</param>
/// <param name="Base">Lo que suma, sin IVA y en euros.</param>
public sealed record LineaAEntregar(Guid PedidoId, Guid LineaPedidoId, Guid? ProductoId, string? Codigo, string Descripcion, string? Unidad, decimal Pendiente, decimal? Hay, decimal Cantidad, decimal Base);

/// <summary>Un albarán que se propone.</summary>
/// <param name="Almacen">De dónde sale. Null si no hay nada que sacar.</param>
/// <param name="Base">Lo que suma, sin IVA y en euros.</param>
/// <param name="Kilos">Lo que pesa lo que se sabe. Null si no se sabe de nada.</param>
/// <param name="SinPeso">Lleva algo cuya ficha no dice lo que pesa.</param>
/// <param name="Peticion">Lo que hay que enviar para hacerlo.</param>
public sealed record EntregaPropuesta(string Clave, Guid ClienteId, string ClienteNombre, string? Destino, string? Almacen, string? Transportista, IReadOnlyList<PedidoAEntregar> Pedidos,
    IReadOnlyList<LineaAEntregar> Lineas, decimal Base, decimal? Kilos, bool SinPeso, IReadOnlyList<string> Avisos, CrearAlbaranVentaComando Peticion)
{
    /// <summary>El cliente al que se factura, si no es el que lo recibe.</summary>
    public string? FacturarANombre { get; init; }

    /// <summary>En qué moneda irá el albarán: la de sus pedidos.</summary>
    public string Divisa { get; init; } = DivisasConocidas.Euro;

    /// <summary>Lo que suma en su moneda, sin IVA, si no es el euro.</summary>
    public decimal? BaseDivisa { get; init; }
}

/// <summary>Un pedido del que no se entrega nada, y por qué.</summary>
/// <param name="Elegido">Se ha dejado fuera a propósito.</param>
public sealed record PedidoFuera(Guid Id, string NumeroCompleto, DateOnly Fecha, DateOnly? FechaEntrega, string ClienteNombre, string Motivo, bool Elegido);

/// <param name="MasTarde">Cuántos pedidos pendientes hay que entregar después del día que se ha pedido.</param>
/// <param name="SinPreparar">Cuántos albaranes más saldrían después de estos: se preparan cuando estos estén hechos.</param>
public sealed record PropuestaEntregas(DateOnly Fecha, IReadOnlyList<EntregaPropuesta> Entregas, IReadOnlyList<PedidoFuera> Fuera, int MasTarde, int SinPreparar);

/// <summary>
/// Prepara los albaranes de los pedidos pendientes de servir: reparte lo que hay en el almacén empezando por lo urgente y lo que antes hay que entregar, y dice qué se le
/// daría a cada uno y qué le falta. No guarda nada.
/// </summary>
public sealed class PrepararEntregas
{
    /// <summary>Cuántos albaranes se preparan de una vez.</summary>
    public const int Maximo = 300;

    private readonly IRepositorioPedidosVenta _pedidos;
    private readonly IConsultaClientes _clientes;
    private readonly ControlBloqueosTercero _bloqueos;
    private readonly IConsultaAlmacenes _almacenes;
    private readonly IStockParaEntregar _stock;
    private readonly IConsultaProductos _productos;
    private readonly CalculoExpedicion _expedicion;
    private readonly CabecerasDeVenta _cabeceras;
    private readonly IControlBloqueoDocumentos _control;
    private readonly IReloj _reloj;

    public PrepararEntregas(IRepositorioPedidosVenta pedidos, IConsultaClientes clientes, ControlBloqueosTercero bloqueos, IConsultaAlmacenes almacenes, IStockParaEntregar stock,
        IConsultaProductos productos, CalculoExpedicion expedicion, CabecerasDeVenta cabeceras, IControlBloqueoDocumentos control, IReloj reloj)
    {
        _control = control;
        _pedidos = pedidos;
        _clientes = clientes;
        _bloqueos = bloqueos;
        _almacenes = almacenes;
        _stock = stock;
        _productos = productos;
        _expedicion = expedicion;
        _cabeceras = cabeceras;
        _reloj = reloj;
    }

    /// <summary>Un pedido con lo que se entrega de él.</summary>
    /// <param name="AlmacenId">El que se pide para su albarán: uno, varios (identificador vacío) o, si no hay nada que sacar, ninguno.</param>
    private sealed record Servido(PedidoVenta Pedido, PedidoRepartido Reparto, Guid? AlmacenId);

    public async Task<Resultado<PropuestaEntregas>> EjecutarAsync(Guid empresaId, Guid grupoId, PrepararEntregasComando comando, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(comando);
        var fecha = comando.Fecha ?? _reloj.Hoy;
        var hasta = comando.Hasta ?? fecha;
        if (await _control.NoAdmiteAsync(empresaId, TipoDocumento.AlbaranVenta, fecha, "albaranventa", ct).ConfigureAwait(false) is { } cerrado)
        {
            return Resultado.Fallo<PropuestaEntregas>(cerrado);
        }

        if (comando.AlmacenId is { } deEste && await _almacenes.ParaServirAsync(deEste, ct).ConfigureAwait(false) is { EsFallo: true } noSirve)
        {
            return Resultado.Fallo<PropuestaEntregas>(noSirve.Error);
        }

        var clientes = (await _clientes.ListarAsync(grupoId, incluirInactivos: true, ct: ct).ConfigureAwait(false)).ToDictionary(c => c.Id);
        var pendientes = (await _pedidos.ListarAbiertosAsync(empresaId, comando.ClienteId, PapelCliente.Recibe, ct).ConfigureAwait(false))
            .Where(p => p.Lineas.Any(l => l.PendienteServir > 0m) && Entra(comando, p, clientes.GetValueOrDefault(p.ClienteId))).ToList();
        var tocan = PorOrdenDeEntrega(pendientes.Where(p => comando.Pedidos is not null || p.ParaCuando <= hasta));
        var fuera = new List<PedidoFuera>();
        var elegidos = await ApartarAsync(tocan, comando, clientes, fecha, fuera, ct).ConfigureAwait(false);

        var articulos = ArticulosPendientes(elegidos);
        var fichas = await _productos.ObtenerVariosAsync(articulos, ct).ConfigureAwait(false);
        var stock = await _stock.ObtenerAsync(empresaId, articulos, DecidirPedidoVenta.OrigenReserva, ct).ConfigureAwait(false);
        var reparto = new RepartoDeStock(stock, id => fichas.TryGetValue(id, out var a) && (a.Tipo == TipoProducto.Servicio || a.Clase == ClaseArticulo.Servicio));
        var cantidades = (comando.Cantidades ?? []).GroupBy(c => c.LineaPedidoId).ToDictionary(g => g.Key, g => g.Last().Cantidad);
        var servidos = new List<Servido>();
        foreach (var p in elegidos)
        {
            var soloDe = comando.AlmacenId ?? p.AlmacenId;
            var suyo = reparto.Repartir(p, soloDe, comando.Entregar, cantidades);
            if (suyo.Sale)
            {
                servidos.Add(new Servido(p, suyo, soloDe ?? suyo.Almacenes switch { [] => null, [var uno] => uno, _ => Guid.Empty }));
            }
            else
            {
                var aCero = suyo.Lineas.All(l => l.Quiere == 0m);
                fuera.Add(new PedidoFuera(p.Id, p.NumeroCompleto, p.Fecha, p.FechaEntrega, p.ClienteNombre, aCero ? "Todas las cantidades están a cero." : PorQueNo(suyo, comando.Entregar), aCero));
            }
        }

        var habituales = servidos.TrueForAll(s => s.Pedido.FormaPagoId is null) ? new Dictionary<Guid, Guid>()
            : await _cabeceras.HabitualesAsync(empresaId, servidos.Select(s => clientes.GetValueOrDefault(s.Pedido.PagadorId)).OfType<ClienteDto>().ToList(), ct).ConfigureAwait(false);
        var grupos = servidos.GroupBy(s => SeJuntan(comando, clientes.GetValueOrDefault(s.Pedido.ClienteId)) ? Junta(s, habituales) : s.Pedido.Id.ToString("N"), StringComparer.Ordinal).Select(g => g.ToList()).ToList();
        var salen = grupos.Take(Maximo).ToList();
        var pesos = await PesosAsync(salen, ct).ConfigureAwait(false);
        var avisos = await _bloqueos.RevisarAsync(salen.Select(g => clientes.GetValueOrDefault(g[0].Pedido.ClienteId)).OfType<ClienteDto>().Select(TerceroControlado.De), ProcesoBloqueado.AlbaranesVenta, fecha, ct).ConfigureAwait(false);
        return Resultado.Ok(new PropuestaEntregas(fecha,
            salen.ConvertAll(g => Proponer(g, fecha, comando.Entregar, stock, fichas, pesos, clientes.GetValueOrDefault(g[0].Pedido.ClienteId)?.SujetoId is { } sujeto && avisos.TryGetValue(sujeto, out var suyos) ? suyos.Avisos : [])),
            fuera.OrderBy(p => p.Elegido ? 0 : 1).ThenBy(p => p.FechaEntrega ?? p.Fecha).ThenBy(p => p.ClienteNombre, StringComparer.CurrentCultureIgnoreCase).ToList(),
            pendientes.Count - tocan.Count, Math.Max(0, grupos.Count - Maximo)));
    }

    /// <summary>El orden en que se reparte la mercancía: los urgentes y, después, por fecha de entrega.</summary>
    internal static List<PedidoVenta> PorOrdenDeEntrega(IEnumerable<PedidoVenta> pedidos) =>
        pedidos.OrderBy(p => p.Urgente ? 0 : 1).ThenBy(p => p.ParaCuando).ThenBy(p => p.Fecha).ThenBy(p => p.Ejercicio).ThenBy(p => p.Numero).ToList();

    /// <summary>Los artículos pendientes de servir de esos pedidos, y los componentes de sus kits.</summary>
    internal static List<Guid> ArticulosPendientes(IEnumerable<PedidoVenta> pedidos) =>
        pedidos.SelectMany(p => p.Lineas.Where(l => l.PendienteServir > 0m)).SelectMany(l => l.Mercancia(l.PendienteServir).Select(m => m.ProductoId).Append(l.ProductoId ?? Guid.Empty))
            .Where(id => id != Guid.Empty).Distinct().ToList();

    private static bool Entra(PrepararEntregasComando c, PedidoVenta p, ClienteDto? cliente) =>
        (c.Pedidos is null || c.Pedidos.Contains(p.Id))
        && (c.AlmacenId is null || p.AlmacenId is null || p.AlmacenId == c.AlmacenId)
        && (c.ComercialId is null || p.ComercialId == c.ComercialId)
        && (c.TransportistaId is null || p.TransportistaId == c.TransportistaId)
        && (c.ZonaId is null || cliente?.ZonaRepartoId == c.ZonaId)
        && (string.IsNullOrWhiteSpace(c.TipoCliente) || string.Equals(cliente?.Tipo?.Trim(), c.TipoCliente.Trim(), StringComparison.OrdinalIgnoreCase));

    /// <summary>Aparta los que se han dejado fuera, los de clientes bloqueados y los de un almacén del que ahora no se sirve: no se les da mercancía.</summary>
    private async Task<List<PedidoVenta>> ApartarAsync(List<PedidoVenta> tocan, PrepararEntregasComando comando, Dictionary<Guid, ClienteDto> clientes, DateOnly fecha, List<PedidoFuera> fuera, CancellationToken ct)
    {
        var dejados = (comando.PedidosFuera ?? []).ToHashSet();
        var bloqueados = await _bloqueos.RevisarAsync(tocan.Select(p => clientes.GetValueOrDefault(p.ClienteId)).OfType<ClienteDto>().Select(TerceroControlado.De), ProcesoBloqueado.AlbaranesVenta, fecha, ct).ConfigureAwait(false);
        var cerrados = new Dictionary<Guid, string?>();
        foreach (var id in tocan.Select(p => p.AlmacenId).OfType<Guid>().Where(id => id != comando.AlmacenId).Distinct())
        {
            cerrados[id] = await _almacenes.ParaServirAsync(id, ct).ConfigureAwait(false) is { EsFallo: true } no ? no.Error.Mensaje : null;
        }

        var elegidos = new List<PedidoVenta>();
        foreach (var p in tocan)
        {
            var motivo = dejados.Contains(p.Id) ? "Excluido manualmente."
                : clientes.GetValueOrDefault(p.ClienteId)?.SujetoId is { } sujeto && bloqueados.TryGetValue(sujeto, out var suyo) && suyo.Veto is { } veto ? veto
                : p.AlmacenId is { } almacen ? cerrados.GetValueOrDefault(almacen)
                : null;
            if (motivo is null)
            {
                elegidos.Add(p);
            }
            else
            {
                fuera.Add(new PedidoFuera(p.Id, p.NumeroCompleto, p.Fecha, p.FechaEntrega, p.ClienteNombre, motivo, dejados.Contains(p.Id)));
            }
        }

        return elegidos;
    }

    private static string PorQueNo(PedidoRepartido reparto, QueSeEntrega que)
    {
        const int Nombrados = 3;
        var faltan = reparto.Lineas.Where(l => l.Falta > 0m).ToList();
        var texto = que == QueSeEntrega.SoloCompletos
            ? "Faltan " + string.Join(", ", faltan.Take(Nombrados).Select(l => $"{l.Falta.EnEspanol()} de «{l.Linea.Descripcion}»"))
            : "Sin stock de " + string.Join(", ", faltan.Take(Nombrados).Select(l => $"«{l.Linea.Descripcion}»"));
        return faltan.Count > Nombrados ? $"{texto} y {faltan.Count - Nombrados} más." : texto + ".";
    }

    /// <summary>Los pedidos de ese cliente van en un solo albarán: como él lo quiera o, si le da igual, como se decida para esta entrega.</summary>
    private static bool SeJuntan(PrepararEntregasComando comando, ClienteDto? cliente) => cliente?.AgrupacionAlbaran switch
    {
        AgrupacionAlbaran.UnoPorPedido => false,
        AgrupacionAlbaran.Juntos => true,
        _ => comando.Juntar,
    };

    /// <summary>Lo que ha de coincidir para que dos pedidos vayan en el mismo albarán.</summary>
    /// <param name="habituales">Cómo paga cada cliente: es lo mismo que el pedido lo diga o no.</param>
    private static string Junta(Servido s, IReadOnlyDictionary<Guid, Guid> habituales) => string.Join('|', s.Pedido.ClienteId, s.Pedido.PagadorId, (s.Pedido.DireccionEnvio ?? string.Empty).Trim().ToUpperInvariant(), s.AlmacenId, s.Pedido.TransportistaId, s.Pedido.ComercialId,
        s.Pedido.Incoterm, s.Pedido.Portes, s.Pedido.CentroCosteId, s.Pedido.Divisa, s.Pedido.CambioPactado ? s.Pedido.Cambio : null, s.Pedido.FormaPagoId ?? (habituales.TryGetValue(s.Pedido.PagadorId, out var suya) ? suya : null));

    /// <summary>Los kilos de cada línea. Un kit sin peso, los de sus componentes. Null = no se sabe.</summary>
    private async Task<Dictionary<Guid, decimal?>> PesosAsync(List<List<Servido>> grupos, CancellationToken ct)
    {
        var lineas = grupos.SelectMany(g => g).SelectMany(s => s.Reparto.Lineas).Where(l => l.Cantidad > 0m && l.Linea.ProductoId is not null).ToList();
        var piezas = lineas.SelectMany(l => (l.Linea.Kit?.Componentes ?? []).Select(c => (Linea: l.Linea.Id, Suya: false, Expide: new LineaExpedicion(c.ProductoId, c.Para(l.Cantidad))))
            .Prepend((Linea: l.Linea.Id, Suya: true, Expide: new LineaExpedicion(l.Linea.ProductoId!.Value, l.Cantidad)))).Where(p => p.Expide.Cantidad > 0m).ToList();

        // Las de un artículo que ya no existe no salen: se vuelven a emparejar por su artículo y su cantidad.
        var pesadas = (await _expedicion.CalcularAsync(piezas.ConvertAll(p => p.Expide), ct).ConfigureAwait(false)).GroupBy(a => (a.ProductoId, a.Cantidad)).ToDictionary(g => g.Key, g => g.First());
        decimal? Peso(LineaExpedicion l) => pesadas.GetValueOrDefault((l.ProductoId, l.Cantidad)) is { } a ? a.EsServicio ? 0m : a.PesoKg : null;
        return piezas.GroupBy(p => p.Linea).ToDictionary(g => g.Key, g => Peso(g.First(p => p.Suya).Expide)
            ?? (g.Any(p => !p.Suya) && g.Where(p => !p.Suya).All(p => Peso(p.Expide) is not null) ? g.Where(p => !p.Suya).Sum(p => Peso(p.Expide)) : null));
    }

    private static EntregaPropuesta Proponer(List<Servido> grupo, DateOnly fecha, QueSeEntrega que, StockParaEntregar stock, IReadOnlyDictionary<Guid, ProductoDto> fichas, Dictionary<Guid, decimal?> pesos,
        IReadOnlyList<string> avisos)
    {
        var primero = grupo[0];
        var lineas = grupo.SelectMany(s => s.Reparto.Lineas.Select(l => (s.Pedido, Reparto: l))).ToList();
        // Lo de cada pedido, al cambio que tenga: el del albarán se pondrá al hacerlo.
        var suma = grupo.Sum(s => s.Pedido.Moneda.AEuros(Redondeo.Dos(s.Reparto.Lineas.Sum(l => l.Linea.BaseDe(l.Cantidad)))));
        var pesan = lineas.Where(l => l.Reparto.Cantidad > 0m && pesos.ContainsKey(l.Reparto.Linea.Id)).Select(l => pesos[l.Reparto.Linea.Id]).ToList();
        var propios = avisos.ToList();
        if (que == QueSeEntrega.Todo)
        {
            propios.AddRange(lineas.Where(l => l.Reparto.Falta > 0m).Select(l => $"De «{l.Reparto.Linea.Descripcion}» faltan {l.Reparto.Falta.EnEspanol()}: el almacén quedará en negativo."));
        }

        // Al juntar pedidos valen las observaciones de todos, no solo las del primero.
        var observaciones = grupo.Select(s => s.Pedido.Observaciones).OfType<string>().Distinct(StringComparer.Ordinal).ToList();
        return new EntregaPropuesta(primero.Pedido.Id.ToString("N"), primero.Pedido.ClienteId, primero.Pedido.ClienteNombre, primero.Pedido.DireccionEnvio,
            NombreDe(primero, stock), primero.Pedido.TransportistaNombre,
            grupo.ConvertAll(s => new PedidoAEntregar(s.Pedido.Id, s.Pedido.NumeroCompleto, s.Pedido.Fecha, s.Pedido.FechaEntrega, s.Reparto.Lineas.All(l => l.Cantidad >= l.Linea.PendienteServir), s.Pedido.Referencia, s.Pedido.Urgente)),
            lineas.ConvertAll(l =>
            {
                var ficha = l.Reparto.Linea.ProductoId is { } id ? fichas.GetValueOrDefault(id) : null;
                return new LineaAEntregar(l.Pedido.Id, l.Reparto.Linea.Id, l.Reparto.Linea.ProductoId, ficha?.Referencia, l.Reparto.Linea.Descripcion, ficha?.Unidad, l.Reparto.Linea.PendienteServir, l.Reparto.Hay,
                    l.Reparto.Cantidad, l.Pedido.Moneda.AEuros(l.Reparto.Linea.BaseDe(l.Reparto.Cantidad)));
            }),
            suma, pesan.Exists(p => p is not null) ? pesan.Sum(p => p ?? 0m) : null, pesan.Exists(p => p is null), propios,
            new CrearAlbaranVentaComando(primero.Pedido.ClienteId,
                lineas.Where(l => l.Reparto.Cantidad > 0m).Select(l => new LineaAlbaranComando(l.Reparto.Cantidad, PedidoId: l.Pedido.Id, LineaPedidoId: l.Reparto.Linea.Id)).ToList(), fecha,
                AlmacenId: primero.AlmacenId, Observaciones: observaciones.Count > 1 ? Recortar(string.Join('\n', observaciones)) : null, SoloSiHay: que != QueSeEntrega.Todo))
        {
            FacturarANombre = primero.Pedido.FacturarANombre,
            Divisa = primero.Pedido.Divisa,
            BaseDivisa = primero.Pedido.Moneda.EsEuro ? null : Redondeo.Dos(lineas.Sum(l => l.Reparto.Linea.BaseDe(l.Reparto.Cantidad))),
        };
    }

    private static string? NombreDe(Servido s, StockParaEntregar stock) => s.AlmacenId switch
    {
        null => null,
        { } id when id == Guid.Empty => string.Join(" y ", s.Reparto.Almacenes.Select(a => stock.Almacenes.GetValueOrDefault(a)).OfType<string>()),
        { } id => stock.Almacenes.GetValueOrDefault(id) ?? s.Pedido.AlmacenNombre,
    };

    private static string Recortar(string texto) => texto.Length > AlbaranVenta.LongitudMaximaObservaciones ? texto[..AlbaranVenta.LongitudMaximaObservaciones] : texto;
}

/// <summary>Cómo ha ido uno de los albaranes de un bloque: el albarán hecho o por qué no se ha hecho.</summary>
/// <param name="Base">Lo que suma, sin IVA y en euros.</param>
public sealed record AlbaranDeBloque(Guid? AlbaranId, string? NumeroCompleto, decimal? Base, string? Error, string? CodigoError);

/// <summary>
/// Hace varios albaranes seguidos, cada uno por su cuenta: si uno no se puede hacer, se dice por qué y se sigue con el siguiente. Los números se dan en el
/// orden en que se piden.
/// </summary>
public sealed class EntregarEnBloque
{
    /// <summary>Cuántos se hacen en una petición. La pantalla envía los que haya de pocos en pocos, y así puede enseñar por dónde va y parar.</summary>
    public const int Maximo = 25;

    private readonly IEjecutorAislado _aislado;

    public EntregarEnBloque(IEjecutorAislado aislado) => _aislado = aislado;

    public async Task<Resultado<IReadOnlyList<AlbaranDeBloque>>> EjecutarAsync(Guid empresaId, IReadOnlyList<CrearAlbaranVentaComando>? albaranes, CancellationToken ct = default)
    {
        if (albaranes is not { Count: > 0 and <= Maximo })
        {
            return Resultado.Fallo<IReadOnlyList<AlbaranDeBloque>>(Error.Validacion("entregas.cuantas", $"Envía entre 1 y {Maximo} albaranes cada vez."));
        }

        var hechos = new List<AlbaranDeBloque>();
        foreach (var a in albaranes)
        {
            // Si quien lo pidió ya no espera, no se empieza otro; el que esté a medias se termina.
            if (ct.IsCancellationRequested)
            {
                break;
            }

            var r = await _aislado.EjecutarAsync<CrearAlbaranVenta, AlbaranVentaDto>(empresaId, caso => caso.EjecutarAsync(empresaId, a, CancellationToken.None)).ConfigureAwait(false);
            hechos.Add(r.EsCorrecto ? new AlbaranDeBloque(r.Valor.Id, r.Valor.NumeroCompleto, r.Valor.BaseEuros, null, null) : new AlbaranDeBloque(null, null, null, r.Error.Mensaje, r.Error.Codigo));
        }

        return Resultado.Ok<IReadOnlyList<AlbaranDeBloque>>(hechos);
    }
}
