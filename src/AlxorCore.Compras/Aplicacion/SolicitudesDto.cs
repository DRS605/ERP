using AlxorCore.Compras.Dominio;
using AlxorCore.Nucleo.Aplicacion;
using AlxorCore.Nucleo.Comun;

namespace AlxorCore.Compras.Aplicacion;

/// <summary>Una línea de una solicitud. Las cantidades, en su <paramref name="Unidad"/>.</summary>
/// <param name="PrecioEstimado">En euros, sin impuestos.</param>
public sealed record LineaSolicitudDto(Guid Id, string Descripcion, decimal Cantidad, Guid? ProductoId, string? Unidad, decimal FactorUnidad, decimal? PrecioEstimado, decimal Importe,
    Guid? ProveedorId, string? ProveedorTexto, DateOnly? FechaNecesaria)
{
    /// <summary>Lo que ya está en pedidos que siguen en pie.</summary>
    public decimal Pedida { get; init; }

    /// <summary>Lo que al final no se va a pedir.</summary>
    public decimal Cerrada { get; init; }

    public string? MotivoCerrada { get; init; }

    /// <summary>Lo que falta por pedir. Cero mientras no está aprobada.</summary>
    public decimal Pendiente { get; init; }

    /// <summary>Los pedidos en los que está.</summary>
    public IReadOnlyList<PedidoDeSolicitudDto> Pedidos { get; init; } = [];

    /// <summary>Las peticiones de oferta abiertas en las que está.</summary>
    public IReadOnlyList<DocumentoDeFacturaDto> PeticionesOferta { get; init; } = [];

    internal static LineaSolicitudDto De(LineaSolicitud l, bool aprobada, IReadOnlyList<PedidoDeLinea> pedidos)
    {
        var pedida = pedidos.Sum(p => p.EnStock);
        return new(l.Id, l.Descripcion, l.Cantidad, l.ProductoId, l.Unidad, l.FactorUnidad, l.PrecioEstimado, l.Importe, l.ProveedorId, l.ProveedorTexto, l.FechaNecesaria)
        {
            Pedida = l.EnSuUnidad(pedida),
            Cerrada = l.CantidadCerrada,
            MotivoCerrada = l.MotivoCerrada,
            Pendiente = aprobada ? l.Pendiente(pedida) : 0m,
            Pedidos = pedidos.Where(p => p.EnStock > 0m).Select(p => new PedidoDeSolicitudDto(p.PedidoId, p.Numero, p.Situacion, p.Proveedor, l.EnSuUnidad(p.EnStock), l.EnSuUnidad(p.RecibidaEnStock), p.Prevista)).ToList(),
        };
    }
}

/// <summary>Un pedido en el que está una línea de una solicitud.</summary>
/// <param name="Cantidad">Lo que lleva de ella, en la unidad de la solicitud.</param>
/// <param name="Prevista">Cuándo se espera.</param>
public sealed record PedidoDeSolicitudDto(Guid Id, string Numero, string Situacion, string Proveedor, decimal Cantidad, decimal Recibida, DateOnly? Prevista);

/// <summary>Una solicitud de compra.</summary>
/// <param name="ProveedorSugerido">El de todas sus líneas, si es el mismo.</param>
public sealed record SolicitudDto(Guid Id, string Estado, string? ProveedorSugerido, string? Notas, DateTimeOffset CreadoEn, IReadOnlyList<LineaSolicitudDto> Lineas)
{
    public string Numero { get; init; } = string.Empty;

    public string Serie { get; init; } = SolicitudCompra.SeriePorDefecto;

    public DateOnly Fecha { get; init; }

    public SituacionSolicitud Situacion { get; init; }

    public Guid? SolicitanteId { get; init; }

    public string Solicitante { get; init; } = string.Empty;

    public DateOnly? FechaNecesaria { get; init; }

    public bool Urgente { get; init; }

    public Guid? CentroCosteId { get; init; }

    /// <summary>Solo al consultar una.</summary>
    public string? CentroCoste { get; init; }

    public Guid? AlmacenId { get; init; }

    public string? AlmacenNombre { get; init; }

    public string? Justificacion { get; init; }

    public string? DecididaPor { get; init; }

    public DateTimeOffset? DecididaEn { get; init; }

    public string? MotivoDecision { get; init; }

    /// <summary>Lo que se calcula que costará, sin impuestos y en euros.</summary>
    public decimal Total { get; init; }

    internal static SolicitudDto Desde(SolicitudCompra s, ILookup<Guid, PedidoDeLinea> pedidos)
    {
        var lineas = s.Lineas;
        var sugeridos = lineas.Select(l => l.ProveedorTexto).Distinct().ToList();
        return new(s.Id, s.Estado.ToString(), sugeridos.Count == 1 ? sugeridos[0] : null, s.Notas, s.CreadoEn,
            lineas.Select(l => LineaSolicitudDto.De(l, s.Estado is EstadoSolicitud.Aprobada, pedidos[l.Id].ToList())).ToList())
        {
            Numero = s.NumeroCompleto,
            Serie = s.Serie,
            Fecha = s.Fecha,
            Situacion = s.Situacion(lineas.ToDictionary(l => l.Id, l => pedidos[l.Id].Sum(p => p.EnStock))),
            SolicitanteId = s.SolicitanteId,
            Solicitante = s.Solicitante,
            FechaNecesaria = s.FechaNecesaria,
            Urgente = s.Urgente,
            CentroCosteId = s.CentroCosteId,
            AlmacenId = s.AlmacenId,
            AlmacenNombre = s.AlmacenNombre,
            Justificacion = s.Justificacion,
            DecididaPor = s.DecididaPor,
            DecididaEn = s.DecididaEn,
            MotivoDecision = s.MotivoDecision,
            Total = s.Total,
        };
    }
}

/// <summary>Una solicitud en la lista.</summary>
/// <param name="Texto">Sus primeras líneas.</param>
/// <param name="Pedidos">Los que ya se han hecho con ella.</param>
public sealed record SolicitudCompraResumen(Guid Id, string Numero, DateOnly Fecha, SituacionSolicitud Situacion, string Solicitante, DateOnly? FechaNecesaria, bool Urgente, Guid? CentroCosteId, string? CentroCoste,
    string? AlmacenNombre, string? Justificacion, int Lineas, string Texto, decimal Total, IReadOnlyList<string> Pedidos);

public sealed record ListaSolicitudesCompra(IReadOnlyList<SolicitudCompraResumen> Solicitudes, bool HayMas);

/// <param name="Texto">En su número, el solicitante, la justificación, las líneas o el proveedor sugerido.</param>
/// <param name="Pendientes">Solo las que están sin acabar: en borrador, por aprobar o por pedir.</param>
/// <param name="SolicitanteId">Null = las de todos.</param>
public sealed record FiltroSolicitudesCompra(DateOnly? Desde = null, DateOnly? Hasta = null, SituacionSolicitud? Situacion = null, bool Pendientes = false, bool Urgentes = false, Guid? CentroCosteId = null,
    string? Texto = null, Guid? SolicitanteId = null)
{
    public const int Maximo = 500;
}

/// <summary>Lo que lleva un pedido de una línea de una solicitud, en unidades de stock.</summary>
public sealed record PedidoDeLinea(Guid LineaSolicitudId, Guid PedidoId, string Numero, string Situacion, string Proveedor, decimal EnStock, decimal RecibidaEnStock, DateOnly? Prevista);

/// <summary>Una línea aprobada que falta por pedir.</summary>
/// <param name="Pendiente">En su unidad.</param>
/// <param name="FechaNecesaria">La suya o la de la solicitud.</param>
public sealed record LineaPorPedirDto(Guid LineaId, Guid SolicitudId, string Solicitud, DateOnly Fecha, string Solicitante, bool Urgente, Guid? CentroCosteId, string? CentroCoste, string? AlmacenNombre, Guid? ProductoId,
    string Descripcion, string? Unidad, decimal Cantidad, decimal Pendiente, decimal? PrecioEstimado, Guid? ProveedorId, string? ProveedorTexto, DateOnly? FechaNecesaria)
{
    /// <summary>Las peticiones de oferta abiertas en las que está.</summary>
    public IReadOnlyList<DocumentoDeFacturaDto> PeticionesOferta { get; init; } = [];
}

/// <summary>Una línea de una solicitud como se escribe.</summary>
/// <param name="Descripcion">Null = la del artículo.</param>
/// <param name="Unidad">Null = la de compra del artículo.</param>
/// <param name="PrecioEstimado">Null = el del proveedor sugerido o el de la ficha del artículo.</param>
/// <param name="ProveedorId">Null = el habitual del artículo, salvo que se escriba otro en <paramref name="ProveedorTexto"/>. Un identificador vacío = ninguno.</param>
public sealed record LineaSolicitudComando(string? Descripcion, decimal Cantidad, Guid? Id = null, Guid? ProductoId = null, string? Unidad = null, decimal? PrecioEstimado = null, Guid? ProveedorId = null,
    string? ProveedorTexto = null, DateOnly? FechaNecesaria = null);

/// <summary>Una solicitud nueva o como ha de quedar.</summary>
/// <param name="ProveedorSugerido">El de las líneas que no digan otro.</param>
/// <param name="Fecha">Null = hoy. No cambia después.</param>
/// <param name="Enviar">La deja ya enviada.</param>
public sealed record CrearSolicitudComando(IReadOnlyList<LineaSolicitudComando> Lineas, string? ProveedorSugerido = null, string? Notas = null, DateOnly? Fecha = null, DateOnly? FechaNecesaria = null,
    bool Urgente = false, Guid? CentroCosteId = null, Guid? AlmacenId = null, string? Justificacion = null, string? Serie = null, bool Enviar = false);

/// <summary>Las líneas de una solicitud cuyo pendiente se cierra o se vuelve a abrir.</summary>
/// <param name="LineaIds">Null = todas las que correspondan.</param>
public sealed record PendienteDeSolicitudComando(IReadOnlyList<Guid>? LineaIds = null, string? Motivo = null);

/// <summary>Una línea que se pide ahora.</summary>
/// <param name="Cantidad">En la unidad de la solicitud. Null = todo lo pendiente.</param>
/// <param name="ProveedorId">Null = el sugerido.</param>
/// <param name="ProveedorTexto">Si el proveedor no tiene ficha.</param>
public sealed record PedirLineaComando(Guid LineaId, decimal? Cantidad = null, Guid? ProveedorId = null, string? ProveedorTexto = null);

/// <param name="Confirmar">Los pedidos quedan ya confirmados, o pendientes de aprobación si su importe la requiere.</param>
public sealed record PedirSolicitudesComando(IReadOnlyList<PedirLineaComando> Lineas, bool Confirmar = false);

/// <summary>Un pedido que se ha hecho, o el que no ha podido hacerse.</summary>
public sealed record PedidoDeSolicitudesDto(string Proveedor, Guid? PedidoId, string? Numero, string? Situacion, decimal? Total, string? Divisa, string? Error);

/// <summary>Repositorio de solicitudes de compra.</summary>
public interface IRepositorioSolicitudes
{
    Task<SolicitudCompra?> ObtenerAsync(Guid empresaId, Guid id, CancellationToken ct = default);

    /// <summary>Las que tienen alguna de estas líneas.</summary>
    Task<IReadOnlyList<SolicitudCompra>> DeLineasAsync(Guid empresaId, IReadOnlyCollection<Guid> lineaIds, CancellationToken ct = default);

    void Agregar(SolicitudCompra solicitud);

    Task<int> SiguienteNumeroAsync(Guid empresaId, NumeracionSerie serie, CancellationToken ct = default);

    /// <summary>Lo que ya está en pedidos en pie de cada línea.</summary>
    Task<IReadOnlyList<PedidoDeLinea>> PedidosDeLineasAsync(Guid empresaId, IReadOnlyCollection<Guid> lineaIds, CancellationToken ct = default);

    /// <summary>Todas, la última primero.</summary>
    Task<IReadOnlyList<SolicitudCompra>> ListarAsync(Guid empresaId, Guid? solicitanteId, CancellationToken ct = default);

    /// <summary>Con una de más si hay más de las que se devuelven.</summary>
    Task<IReadOnlyList<SolicitudCompra>> BuscarAsync(Guid empresaId, FiltroSolicitudesCompra filtro, CancellationToken ct = default);

    /// <summary>Las aprobadas a las que les queda algo por pedir.</summary>
    Task<IReadOnlyList<SolicitudCompra>> PorPedirAsync(Guid empresaId, CancellationToken ct = default);
}
