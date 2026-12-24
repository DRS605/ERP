using AlxorCore.Inventario.Dominio;
using AlxorCore.Nucleo.Comun;
using AlxorCore.Nucleo.Resultados;
using AlxorCore.Nucleo.Tiempo;

namespace AlxorCore.Inventario.Aplicacion;

// ---------------------------------------------------------------------------- DTOs y comandos

/// <summary>Una reserva de existencias.</summary>
/// <param name="Cantidad">Lo que queda reservado.</param>
/// <param name="Referencia">El número del pedido o, en una hecha a mano, para qué es.</param>
/// <param name="Estado">«Activa», «Vencida», «Servida» o «Liberada».</param>
public sealed record ReservaStockDto(
    Guid Id, Guid ProductoId, Guid AlmacenId, string AlmacenNombre, Guid? UbicacionId, string? Lote,
    decimal Cantidad, string OrigenTipo, Guid? OrigenId, string? Referencia, string Estado, DateTimeOffset CreadoEn)
{
    public string? Codigo { get; init; }

    public string? Articulo { get; init; }

    public string? Unidad { get; init; }

    public string? Ubicacion { get; init; }

    public Guid? LoteId { get; init; }

    public DateOnly? Caducidad { get; init; }

    public DateOnly? VenceEl { get; init; }

    public Guid? ClienteId { get; init; }

    /// <summary>El nombre del cliente y los de las personas los pone la capa de fuera.</summary>
    public string? Cliente { get; init; }

    public string? Observaciones { get; init; }

    /// <summary>Lo que ya ha salido.</summary>
    public decimal Servido { get; init; }

    /// <summary>Lo que no hay para ella: su lote o su almacén se han quedado cortos.</summary>
    public decimal SinCubrir { get; init; }

    public Guid? UsuarioId { get; init; }

    public string? Usuario { get; init; }

    public DateTimeOffset? ResueltaEn { get; init; }

    public Guid? ResueltaPor { get; init; }

    public string? ResueltaPorNombre { get; init; }

    /// <summary>La última salida de almacén con la que se sirvió.</summary>
    public Guid? DocumentoId { get; init; }

    public const string Vencida = "Vencida";

    public static ReservaStockDto De(FilaReserva fila, DateOnly hoy, ArticuloInventario? articulo = null, decimal sinCubrir = 0m)
    {
        ArgumentNullException.ThrowIfNull(fila);
        var r = fila.Reserva;
        return new ReservaStockDto(r.Id, r.ProductoId, r.AlmacenId, fila.Almacen ?? "—", r.UbicacionId, r.Lote, r.Cantidad, r.OrigenTipo, r.OrigenId, r.Referencia,
            r.Estado == EstadoReserva.Activa && !r.Viva(hoy) ? Vencida : r.Estado.ToString(), r.CreadoEn)
        {
            Codigo = articulo?.Referencia,
            Articulo = articulo?.Nombre,
            Unidad = articulo?.Unidad,
            Ubicacion = fila.Ubicacion,
            LoteId = fila.LoteId,
            Caducidad = fila.Caducidad,
            VenceEl = r.VenceEl,
            ClienteId = r.ClienteId,
            Observaciones = r.Observaciones,
            Servido = r.Servido,
            SinCubrir = sinCubrir,
            UsuarioId = r.UsuarioId,
            ResueltaEn = r.ResueltoEn,
            ResueltaPor = r.ResueltaPor,
            DocumentoId = r.DocumentoId,
        };
    }
}

public sealed record ListaReservasDto(IReadOnlyList<ReservaStockDto> Reservas, bool HayMas);

/// <summary>Una reserva guardada, con los nombres de su sitio y la ficha de su lote.</summary>
public sealed record FilaReserva(ReservaStock Reserva, string? Almacen, string? Ubicacion, Guid? LoteId, DateOnly? Caducidad);

/// <summary>Qué reservas se buscan.</summary>
/// <param name="Estado">«Pendiente» (las que siguen abiertas, también las vencidas), «Activa», «Vencida», «Servida» o «Liberada». Null = todas.</param>
/// <param name="Texto">En la referencia, las observaciones, el lote y el artículo.</param>
public sealed record FiltroReservas(string? Estado = null, Guid? ProductoId = null, Guid? AlmacenId = null, Guid? ClienteId = null, bool? DePedido = null, string? Texto = null)
{
    public const string Pendiente = "Pendiente";

    /// <summary>Los artículos a los que se refiere el texto.</summary>
    public IReadOnlyList<Guid> ArticulosDelTexto { get; init; } = [];
}

/// <summary>Disponibilidad de un artículo en un almacén: físico, reservado y disponible.</summary>
/// <param name="NoServible">Parte del físico que no está disponible: en lotes caducados o a los que les queda menos vida de la que hay que servir, en sitios bloqueados o en un almacén que no sirve ventas.</param>
/// <param name="Huecos">Dónde está el físico, en el orden en que sale; lo que no se sirve, al final.</param>
public sealed record DisponibilidadAlmacenDto(Guid AlmacenId, string AlmacenNombre, decimal Fisico, decimal Reservado, decimal Disponible, decimal NoServible = 0m,
    IReadOnlyList<HuecoDto>? Huecos = null);

/// <summary>Lo que hay de un artículo en una ubicación y un lote.</summary>
/// <param name="Entrada">Cuándo entró el lote por primera vez.</param>
/// <param name="Estado">«Servible», «PocaVida», «Caducado», «Retenido» o «FueraDeVentas».</param>
/// <param name="Retenido">Si está retenido, por qué.</param>
/// <param name="Apartado">Lo que hay reservado con este lote o esta ubicación.</param>
public sealed record HuecoDto(Guid? UbicacionId, string? Ubicacion, string? Lote, DateOnly? Caducidad, DateOnly? Entrada, decimal Cantidad, string Estado, string? Retenido = null, Guid? LoteId = null, decimal Apartado = 0m);

/// <summary>Disponibilidad de un artículo (total y por almacén).</summary>
public sealed record DisponibilidadDto(
    Guid ProductoId, decimal FisicoTotal, decimal ReservadoTotal, decimal DisponibleTotal,
    IReadOnlyList<DisponibilidadAlmacenDto> PorAlmacen, decimal NoServibleTotal = 0m);

/// <summary>Una reserva a mano.</summary>
/// <param name="Referencia">Para qué es.</param>
/// <param name="VenceEl">Hasta qué día vale. Null = hasta que se libere.</param>
public sealed record ReservarComando(
    Guid ProductoId, Guid AlmacenId, decimal Cantidad,
    Guid? UbicacionId = null, string? Lote = null, string? OrigenTipo = null, Guid? OrigenId = null, string? Referencia = null,
    DateOnly? VenceEl = null, Guid? ClienteId = null, string? Observaciones = null);

/// <summary>Cómo queda una reserva que se cambia.</summary>
/// <param name="DejarResto">Si se le quita cantidad, lo demás sigue reservado donde estaba, en otra reserva. Si no, se libera.</param>
public sealed record CambiarReserva(Guid AlmacenId, decimal Cantidad, Guid? UbicacionId = null, string? Lote = null, DateOnly? VenceEl = null, string? Referencia = null, Guid? ClienteId = null,
    string? Observaciones = null, bool DejarResto = false);

/// <summary>Cómo sale lo reservado a mano.</summary>
/// <param name="Cantidad">Null = todo lo que queda.</param>
/// <param name="MotivoId">Un motivo de los de salidas de almacén. Null = «Otro», y queda escrito de qué reserva era.</param>
/// <param name="Persona">Quién se lo lleva.</param>
public sealed record ServirReserva(decimal? Cantidad = null, Guid? MotivoId = null, DateOnly? Fecha = null, string? Persona = null, string? Observaciones = null);

// ---------------------------------------------------------------------------- Puerto
public interface IRepositorioReservas
{
    void Agregar(ReservaStock reserva);

    Task<ReservaStock?> ObtenerAsync(Guid empresaId, Guid id, CancellationToken ct = default);

    /// <summary>Espera a que nadie más esté reservando ese artículo, hasta que se guarde. Va antes de mirar lo que hay.</summary>
    Task BloquearAsync(Guid empresaId, Guid productoId, CancellationToken ct = default);

    /// <summary>Las que hoy apartan mercancía de un artículo: activas y sin vencer.</summary>
    Task<IReadOnlyList<ReservaStock>> VivasAsync(Guid empresaId, Guid productoId, CancellationToken ct = default);

    /// <summary>Las de varios artículos a la vez, las más antiguas primero.</summary>
    Task<IReadOnlyList<ReservaStock>> VivasDeVariosAsync(Guid empresaId, IReadOnlyCollection<Guid> productoIds, CancellationToken ct = default);

    /// <summary>Reservas activas de un documento de origen, también las vencidas (rastreadas, para poder resolverlas).</summary>
    Task<IReadOnlyList<ReservaStock>> ListarActivasPorOrigenAsync(Guid empresaId, string origenTipo, Guid origenId, CancellationToken ct = default);

    /// <summary>Las que cumplen el filtro, las últimas primero, y si hay más de las que se piden.</summary>
    Task<(IReadOnlyList<FilaReserva> Reservas, bool HayMas)> BuscarAsync(Guid empresaId, FiltroReservas filtro, int maximo, CancellationToken ct = default);
}

// ---------------------------------------------------------------------------- Disponibilidad
/// <summary>Calcula la disponibilidad (físico que se puede servir − reservado activo) de un artículo, total y por almacén.</summary>
public sealed class ConsultarDisponibilidad
{
    private readonly StockPorLotes _stock;

    public ConsultarDisponibilidad(StockPorLotes stock) => _stock = stock;

    public async Task<DisponibilidadDto> EjecutarAsync(Guid empresaId, Guid productoId, CancellationToken ct = default)
    {
        var stock = await _stock.ObtenerAsync(empresaId, productoId, ct).ConfigureAwait(false);
        var porAlmacen = stock.Almacenes.Keys.Union(stock.Reservas.Select(r => r.AlmacenId))
            .Select(a => new DisponibilidadAlmacenDto(a, stock.Almacenes.GetValueOrDefault(a, "—"), stock.FisicoEn(a), stock.ReservadoEn(a), stock.DisponibleEn(a), stock.NoServibleEn(a), Huecos(stock, a)))
            .OrderByDescending(a => a.Disponible)
            .ToList();
        return new DisponibilidadDto(
            productoId,
            Round(porAlmacen.Sum(a => a.Fisico)), Round(porAlmacen.Sum(a => a.Reservado)), Round(porAlmacen.Sum(a => a.Disponible)),
            porAlmacen, Round(porAlmacen.Sum(a => a.NoServible)));
    }

    private static List<HuecoDto> Huecos(StockArticulo stock, Guid almacenId) =>
        ReglaReparto.Ordenar(stock.Huecos.Where(h => h.AlmacenId == almacenId && h.Cantidad != 0m), stock.ParaServir.SalePrimero)
            .Select(h => new HuecoDto(h.UbicacionId, h.UbicacionCodigo, h.Lote, h.Caducidad, h.Entrada, h.Cantidad,
                stock.ParaServir.PorQueNo(h)?.ToString() ?? "Servible", h.Retenido, h.LoteId, h.Apartado))
            .OrderBy(h => h.Estado == "Servible" ? 0 : 1)
            .ToList();

    internal static decimal Round(decimal v) => Math.Round(v, 3, MidpointRounding.AwayFromZero);
}

// ---------------------------------------------------------------------------- Reservar / cambiar / liberar / servir

/// <summary>Las reservas que se llevan a mano: se hacen, se cambian, se liberan y se sirven. Las de los pedidos las hace <see cref="ServicioReservasStock"/>.</summary>
public sealed class GestionReservas
{
    /// <summary>Las que se liberan de una vez como mucho.</summary>
    public const int MaximoLiberar = 500;

    private const string MotivoSinDecir = "OTRO";

    private readonly IRepositorioReservas _reservas;
    private readonly StockPorLotes _stock;
    private readonly LugaresStock _lugares;
    private readonly GestionDocumentosAlmacen _documentos;
    private readonly GestionMotivosAlmacen _motivos;
    private readonly IUnidadDeTrabajoInventario _unidad;
    private readonly IReloj _reloj;

    public GestionReservas(IRepositorioReservas reservas, StockPorLotes stock, LugaresStock lugares, GestionDocumentosAlmacen documentos, GestionMotivosAlmacen motivos,
        IUnidadDeTrabajoInventario unidad, IReloj reloj)
    {
        _reservas = reservas;
        _stock = stock;
        _lugares = lugares;
        _documentos = documentos;
        _motivos = motivos;
        _unidad = unidad;
        _reloj = reloj;
    }

    /// <summary>
    /// Reserva stock de un artículo en un almacén si hay disponible suficiente. Lo que no se sirve a un cliente (caducado o con
    /// poca vida) no cuenta, salvo que se reserve ese lote expresamente; lo que está en un sitio bloqueado, nunca.
    /// </summary>
    public async Task<Resultado<ReservaStockDto>> ReservarAsync(Guid empresaId, ReservarComando comando, Guid? usuarioId = null, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(comando);
        if (string.Equals(comando.OrigenTipo, ReservaStock.DePedidoVenta, StringComparison.OrdinalIgnoreCase))
        {
            return Fallo(Error.Validacion("reserva.de_pedido", "Las reservas de un pedido se crean al confirmarlo: aquí solo se modifican el lote y la ubicación."));
        }

        var reserva = ReservaStock.Crear(empresaId, comando.ProductoId, comando.AlmacenId, comando.UbicacionId, comando.Lote, comando.Cantidad, comando.OrigenTipo, comando.OrigenId,
            comando.Referencia, _reloj, comando.VenceEl, comando.ClienteId, comando.Observaciones, usuarioId);
        if (reserva.EsFallo)
        {
            return Fallo(reserva.Error);
        }

        await _reservas.BloquearAsync(empresaId, comando.ProductoId, ct).ConfigureAwait(false);
        if (await ComprobarAsync(reserva.Valor, reserva.Valor.AlmacenId, reserva.Valor.UbicacionId, reserva.Valor.Lote, reserva.Valor.Cantidad, ct).ConfigureAwait(false) is { } error)
        {
            return Fallo(error);
        }

        _reservas.Agregar(reserva.Valor);
        await _unidad.GuardarCambiosAsync(ct).ConfigureAwait(false);
        return Resultado.Ok(ReservaStockDto.De(new FilaReserva(reserva.Valor, string.Empty, null, null, null), _reloj.Hoy));
    }

    /// <summary>Cambia de dónde es una reserva, cuánta y hasta cuándo. Así se le da a un pedido un lote concreto.</summary>
    public async Task<Resultado> CambiarAsync(Guid empresaId, Guid id, CambiarReserva c, Guid? usuarioId, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(c);
        if (await _reservas.ObtenerAsync(empresaId, id, ct).ConfigureAwait(false) is not { } reserva)
        {
            return Resultado.Fallo(NoExiste);
        }

        await _reservas.BloquearAsync(empresaId, reserva.ProductoId, ct).ConfigureAwait(false);
        var lote = string.IsNullOrWhiteSpace(c.Lote) ? null : c.Lote.Trim();
        var resto = reserva.Estado == EstadoReserva.Activa && c.Cantidad > 0m ? ReglaReparto.Redondear(reserva.Cantidad - c.Cantidad) : 0m;

        // Alargar o quitar cantidad de una que ya no se cubre no pide más mercancía de la que tenía.
        var mismoSitio = (reserva.AlmacenId, reserva.UbicacionId, reserva.Lote) == (c.AlmacenId, c.UbicacionId, lote);
        if ((!mismoSitio || resto < 0m || !reserva.Viva(_reloj.Hoy)) && await ComprobarAsync(reserva, c.AlmacenId, c.UbicacionId, lote, c.Cantidad, ct).ConfigureAwait(false) is { } error)
        {
            return Resultado.Fallo(error);
        }

        if (c.DejarResto && resto > 0m)
        {
            _reservas.Agregar(reserva.Separar(resto, usuarioId, _reloj));
        }

        var cambio = reserva.Cambiar(c.AlmacenId, c.UbicacionId, lote, c.Cantidad, c.VenceEl, c.Referencia, c.ClienteId, c.Observaciones, _reloj);
        if (cambio.EsFallo)
        {
            return cambio;
        }

        await _unidad.GuardarCambiosAsync(ct).ConfigureAwait(false);
        return Resultado.Ok();
    }

    /// <summary>Libera una reserva (cancelada): su stock vuelve a estar disponible.</summary>
    public Task<Resultado> LiberarAsync(Guid empresaId, Guid reservaId, Guid? usuarioId = null, CancellationToken ct = default) => LiberarAsync(empresaId, [reservaId], usuarioId, ct);

    /// <summary>Libera varias: o todas o ninguna.</summary>
    public async Task<Resultado> LiberarAsync(Guid empresaId, IReadOnlyCollection<Guid> ids, Guid? usuarioId, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(ids);
        if (ids.Count is 0 or > MaximoLiberar)
        {
            return Resultado.Fallo(Error.Validacion("reserva.cuantas", $"Selecciona entre una y {MaximoLiberar} reservas."));
        }

        foreach (var id in ids.Distinct())
        {
            if (await _reservas.ObtenerAsync(empresaId, id, ct).ConfigureAwait(false) is not { } reserva)
            {
                return Resultado.Fallo(NoExiste);
            }

            if (reserva.Resolver(EstadoReserva.Liberada, _reloj, usuarioId) is { EsFallo: true } fallo)
            {
                return fallo;
            }
        }

        await _unidad.GuardarCambiosAsync(ct).ConfigureAwait(false);
        return Resultado.Ok();
    }

    /// <summary>
    /// Sirve toda o parte de una reserva hecha a mano: sale con un documento de almacén, del almacén reservado (y de su ubicación o lote, si los fija) según las reglas
    /// del artículo. Si no hay bastante no se toca nada. La de un pedido no: sale con su albarán, y si no saldría dos veces.
    /// </summary>
    public async Task<Resultado<DocumentoAlmacenDto>> ServirAsync(Guid empresaId, Guid reservaId, ServirReserva? datos, Guid? usuarioId, CancellationToken ct = default)
    {
        datos ??= new ServirReserva();
        if (await _reservas.ObtenerAsync(empresaId, reservaId, ct).ConfigureAwait(false) is not { } reserva)
        {
            return Resultado.Fallo<DocumentoAlmacenDto>(NoExiste);
        }

        if (reserva.EsDePedido)
        {
            return Resultado.Fallo<DocumentoAlmacenDto>(Error.Conflicto("reserva.de_pedido", $"Reserva del pedido {reserva.Referencia}: se libera con su albarán."));
        }

        var cantidad = datos.Cantidad ?? reserva.Cantidad;
        if (reserva.Consumir(cantidad, _reloj, usuarioId) is { EsFallo: true } fallo)
        {
            return Resultado.Fallo<DocumentoAlmacenDto>(fallo.Error);
        }

        var deQue = $"Reserva{(reserva.Referencia is null ? string.Empty : $": {reserva.Referencia}")}";
        var motivo = datos.MotivoId ?? (await _motivos.ListarAsync(ct).ConfigureAwait(false)).FirstOrDefault(m => m is { Codigo: MotivoSinDecir, ParaSalidas: true, Activo: true })?.Id;
        if (motivo is not { } motivoId)
        {
            return Resultado.Fallo<DocumentoAlmacenDto>(Error.Validacion("reserva.sin_motivo", "Selecciona el motivo de la salida."));
        }

        // El documento se guarda junto con la reserva, o no se guarda ninguno.
        var salida = await _documentos.GuardarAsync(empresaId, null, new GuardarDocumentoAlmacen(TipoDocumentoAlmacen.Salida, reserva.AlmacenId, motivoId,
            [new GuardarLineaAlmacen(reserva.ProductoId, cantidad, reserva.UbicacionId, reserva.Lote)], datos.Fecha, Referencia: Corta(reserva.Referencia, MovimientoInventario.LongitudMaximaReferencia),
            Persona: datos.Persona, Observaciones: string.IsNullOrWhiteSpace(datos.Observaciones) ? deQue : datos.Observaciones, Registrar: true), usuarioId, ct).ConfigureAwait(false);
        if (salida.EsCorrecto)
        {
            reserva.ServidaCon(salida.Valor.Id);
            await _unidad.GuardarCambiosAsync(ct).ConfigureAwait(false);
        }

        return salida;
    }

    /// <summary>¿Hay para esa reserva en ese sitio? Null si lo hay.</summary>
    private async Task<Error?> ComprobarAsync(ReservaStock reserva, Guid almacenId, Guid? ubicacionId, string? lote, decimal cantidad, CancellationToken ct)
    {
        if (await _lugares.ExisteAsync(almacenId, ubicacionId, ct).ConfigureAwait(false) is { } sitio)
        {
            return sitio;
        }

        var stock = await _stock.ObtenerAsync(reserva.EmpresaId, reserva.ProductoId, ct).ConfigureAwait(false);
        var fuera = stock.FueraEn(almacenId, lote);
        var disponible = ReglaReparto.Redondear(stock.FisicoEn(almacenId) - fuera.Total - stock.ReservadoEn(almacenId, reserva.Id));
        if (cantidad > disponible)
        {
            return Error.Validacion("reserva.sin_disponible", $"No hay disponible suficiente en el almacén (disponible {Math.Max(0m, disponible).EnEspanol()}{fuera.Nota}).");
        }

        if (ubicacionId is null && lote is null)
        {
            return null;
        }

        // Del lote o el sitio elegidos se descuenta lo que ya está reservado justo de ahí.
        var criterio = lote is null ? stock.ParaServir : stock.ParaServir.ParaLotePedido();
        var hay = stock.Huecos.Where(h => h.AlmacenId == almacenId && h.Cantidad > 0m && (ubicacionId is null || h.UbicacionId == ubicacionId)
            && (lote is null || string.Equals(h.Lote, lote, StringComparison.Ordinal)) && criterio.Sale(h)).Sum(h => h.Cantidad);
        var reservado = stock.Reservas.Where(r => r.Id != reserva.Id && r.AlmacenId == almacenId && (ubicacionId is null || r.UbicacionId == ubicacionId)
            && (lote is null || string.Equals(r.Lote, lote, StringComparison.Ordinal))).Sum(r => r.Cantidad);
        var libre = ReglaReparto.Redondear(Math.Max(0m, hay - reservado));
        return cantidad <= libre ? null
            : Error.Validacion("reserva.sin_disponible", $"{(lote is null ? "En esa ubicación" : $"Del lote «{lote}»{(ubicacionId is null ? "" : " en esa ubicación")}")} solo hay {libre.EnEspanol()} sin reservar.");
    }

    private static string? Corta(string? t, int maximo) => t is { } x && x.Length > maximo ? x[..maximo] : t;

    private static readonly Error NoExiste = Error.NoEncontrado("reserva.no_encontrada", "La reserva no existe.");

    private static Resultado<ReservaStockDto> Fallo(Error e) => Resultado.Fallo<ReservaStockDto>(e);
}

/// <summary>Lista las reservas de stock, con lo que no se puede cubrir de cada una.</summary>
public sealed class ListarReservas
{
    public const int Maximo = 2_000;

    private readonly IRepositorioReservas _reservas;
    private readonly IConsultaArticulosInventario _articulos;
    private readonly IConsultaHuecos _huecos;
    private readonly IReloj _reloj;

    public ListarReservas(IRepositorioReservas reservas, IConsultaArticulosInventario articulos, IConsultaHuecos huecos, IReloj reloj)
    {
        _reservas = reservas;
        _articulos = articulos;
        _huecos = huecos;
        _reloj = reloj;
    }

    public async Task<ListaReservasDto> EjecutarAsync(Guid empresaId, FiltroReservas filtro, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(filtro);
        if (!string.IsNullOrWhiteSpace(filtro.Texto))
        {
            filtro = filtro with { ArticulosDelTexto = await _articulos.QueCoincidenAsync(filtro.Texto.Trim(), ct).ConfigureAwait(false) };
        }

        var (filas, hayMas) = await _reservas.BuscarAsync(empresaId, filtro, Maximo, ct).ConfigureAwait(false);
        var articulos = await _articulos.PorIdsAsync(filas.Select(f => f.Reserva.ProductoId).Distinct().ToList(), ct).ConfigureAwait(false);

        // Lo que falta se mira con todas las reservas del artículo, no solo con las que salen en la lista.
        var abiertas = filas.Where(f => f.Reserva.Viva(_reloj.Hoy)).Select(f => f.Reserva.ProductoId).Distinct().ToList();
        var falta = abiertas.Count == 0 ? [] : (await _huecos.LeerAsync(empresaId, abiertas, ct).ConfigureAwait(false))
            .SelectMany(s => s.SinCubrir).ToDictionary(x => x.Key, x => x.Value);
        return new ListaReservasDto(filas.Select(f => ReservaStockDto.De(f, _reloj.Hoy, articulos.GetValueOrDefault(f.Reserva.ProductoId), falta.GetValueOrDefault(f.Reserva.Id))).ToList(), hayMas);
    }
}

/// <summary>Las existencias de muchos artículos de una vez, hueco a hueco, con sus reservas y lo que se puede servir de ellas.</summary>
public interface IConsultaHuecos
{
    /// <param name="productos">Null = todos los que tienen existencias o reservas.</param>
    Task<IReadOnlyList<StockArticulo>> LeerAsync(Guid empresaId, IReadOnlyCollection<Guid>? productos, CancellationToken ct = default);
}
