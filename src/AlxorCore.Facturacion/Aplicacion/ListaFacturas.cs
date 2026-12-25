namespace AlxorCore.Facturacion.Aplicacion;

/// <summary>En qué está una factura: si vale y si se ha cobrado.</summary>
public enum SituacionFactura
{
    /// <summary>Le falta algo por cobrar y aún no ha vencido.</summary>
    PorCobrar,

    /// <summary>Ha vencido algo que no se ha cobrado.</summary>
    Vencida,

    /// <summary>No le falta nada por cobrar.</summary>
    Cobrada,

    /// <summary>Se le debe dinero al cliente: es un abono, o pagó más de lo que ahora vale.</summary>
    AFavor,

    /// <summary>La sustituye una rectificativa.</summary>
    Rectificada,

    Anulada,

    /// <summary>Se hizo a cambio de tickets: lo cobrado y lo que falta se llevan en ellos.</summary>
    EnTickets,
}

/// <summary>Una factura en la lista.</summary>
/// <param name="Pendiente">Lo que falta por cobrar. En negativo, lo que el cliente tiene a favor.</param>
/// <param name="ProximoVencimiento">Cuándo vence lo primero que le falta por cobrar.</param>
public sealed record FacturaEnLista(Guid Id, string NumeroCompleto, string Tipo, DateOnly FechaEmision, DateOnly FechaOperacion, Guid? ClienteId, string ClienteNombre, string? ClienteNif,
    SituacionFactura Situacion, decimal BaseImponible, decimal Total, decimal Cobrado, decimal Pendiente, DateOnly? ProximoVencimiento, string? FormaPagoNombre, string? ComercialNombre,
    string? Referencia, DateTimeOffset? EnviadaEn, IReadOnlyList<string> Pedidos, IReadOnlyList<string> Albaranes)
{
    /// <summary>Los que se facturaron sin pasar por un pedido ni por un albarán.</summary>
    public IReadOnlyList<string> Presupuestos { get; init; } = [];

    /// <summary>Los clientes que lo recibieron, si no son al que se factura.</summary>
    public IReadOnlyList<string> EntregadoA { get; init; } = [];

    /// <summary>La moneda en la que se le factura. Los importes de la lista son en euros.</summary>
    public string Divisa { get; init; } = Nucleo.Comun.DivisasConocidas.Euro;

    /// <summary>El total en su moneda. Null si es el euro.</summary>
    public decimal? TotalDivisa { get; init; }

    /// <summary>Lo que falta por cobrar en su moneda. Null si es el euro.</summary>
    public decimal? PendienteDivisa { get; init; }

    /// <summary>Las rectificativas que la corrigen.</summary>
    public IReadOnlyList<string> CorregidaPor { get; init; } = [];

    /// <summary>Las rectificativas que recuperan su IVA porque no se cobra. No la corrigen: se sigue debiendo.</summary>
    public IReadOnlyList<string> IvaRecuperadoCon { get; init; } = [];

    /// <summary>Las que lo han vuelto a repercutir después.</summary>
    public IReadOnlyList<string> IvaRepercutidoCon { get; init; } = [];

    /// <summary>En una rectificativa por impago, si recupera el IVA o lo vuelve a repercutir. Null en las demás.</summary>
    public bool? RecuperaIva { get; init; }

    /// <summary>Las facturas que corrige, si es una rectificativa.</summary>
    public IReadOnlyList<string> Corrige { get; init; } = [];

    /// <summary>Los tickets a cambio de los que se hizo. Sus importes ya están en ellos.</summary>
    public IReadOnlyList<string> Tickets { get; init; } = [];

    /// <summary>De un ticket, la factura por la que se cambió.</summary>
    public string? CanjeadaEn { get; init; }

    /// <summary>En qué punto está su último registro de facturación. Null si no se remite a la AEAT.</summary>
    public SituacionRegistro? Registro { get; init; }
}

/// <param name="HayMas">Hay más de las que se enseñan: conviene acotar la búsqueda.</param>
public sealed record ListaFacturasDto(IReadOnlyList<FacturaEnLista> Facturas, bool HayMas);

/// <summary>Filtros de la lista de facturas. Lo que va a null no filtra.</summary>
/// <param name="Situacion">«PorCobrar» trae también las vencidas.</param>
/// <param name="SinEnviar">Solo las que valen y no se le han mandado al cliente.</param>
/// <param name="RecurrenteId">Las que han salido de una factura periódica.</param>
/// <param name="Texto">En su número, el cliente y su NIF, la referencia, sus pedidos, albaranes y presupuestos y lo que se vendió.</param>
public sealed record FiltroListaFacturas(DateOnly? Desde = null, DateOnly? Hasta = null, Guid? ClienteId = null, Guid? ComercialId = null, Dominio.TipoFactura? Tipo = null, SituacionFactura? Situacion = null,
    bool SinEnviar = false, string? Texto = null, Guid? RecurrenteId = null)
{
    public const int Maximo = 1000;
}

/// <summary>La lista de facturas emitidas, filtrada en la base de datos y con lo que se ha cobrado de cada una.</summary>
public interface IConsultaListaFacturas
{
    Task<ListaFacturasDto> ListarAsync(Guid empresaId, FiltroListaFacturas filtro, DateOnly hoy, CancellationToken ct = default);
}

/// <summary>En qué situación deja a una factura lo que le falta por cobrar.</summary>
public static class CobroDeFactura
{
    /// <param name="estado">El de la factura: si no vale, da igual lo que se haya cobrado.</param>
    /// <param name="pendiente">Lo que falta por cobrar. En negativo, lo que el cliente tiene a favor.</param>
    /// <param name="vencida">Ha vencido algo que no se ha cobrado.</param>
    public static SituacionFactura Situacion(string estado, decimal pendiente, bool vencida) => estado switch
    {
        nameof(Dominio.EstadoFactura.Anulada) => SituacionFactura.Anulada,
        nameof(Dominio.EstadoFactura.Rectificada) => SituacionFactura.Rectificada,
        _ => pendiente < 0m ? SituacionFactura.AFavor : pendiente == 0m ? SituacionFactura.Cobrada : vencida ? SituacionFactura.Vencida : SituacionFactura.PorCobrar,
    };
}
