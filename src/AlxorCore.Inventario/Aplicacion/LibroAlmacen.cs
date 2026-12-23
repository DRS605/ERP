using AlxorCore.Inventario.Dominio;
using AlxorCore.Nucleo.Comun;

namespace AlxorCore.Inventario.Aplicacion;

// ---------------------------------------------------------------------------- Kardex

/// <summary>Una fila del kardex: un movimiento con lo que queda después de él.</summary>
/// <param name="Tipo">El del movimiento (<see cref="TipoMovimientoInventario"/>).</param>
public sealed record KardexLineaDto(DateOnly Fecha, string Tipo, decimal Cantidad, decimal Saldo, Guid AlmacenId, string? Lote, string? Motivo, string? Referencia)
{
    public Guid Id { get; init; }

    public ClaseMovimiento Clase { get; init; }

    public string? Almacen { get; init; }

    public string? Ubicacion { get; init; }

    /// <summary>A cuánto va cada unidad, con el método de la empresa.</summary>
    public decimal Coste { get; init; }

    /// <summary>Lo que vale lo que se mueve: en positivo lo que entra.</summary>
    public decimal Importe { get; init; }

    /// <summary>Lo que vale lo que queda.</summary>
    public decimal Valor { get; init; }

    public string? OrigenTipo { get; init; }

    public Guid? OrigenId { get; init; }

    public Guid? UsuarioId { get; init; }

    public string? Usuario { get; init; }
}

/// <summary>
/// Kardex de un artículo: lo que había, cada movimiento y lo que queda, en cantidad y en valor. Lo que se ha anulado no sale. Lo que va de un
/// almacén a otro solo sale al mirar un almacén o un lote: no cambia lo que tiene la empresa.
/// </summary>
public sealed record KardexDto(Guid ProductoId, Guid? AlmacenId, string? Lote, DateOnly? Desde, DateOnly? Hasta, decimal SaldoInicial, decimal SaldoFinal, IReadOnlyList<KardexLineaDto> Lineas)
{
    public decimal ValorInicial { get; init; }

    public decimal ValorFinal { get; init; }

    public MetodoValoracion Metodo { get; init; }

    /// <summary>De todo el periodo: lo que ha entrado y, en negativo, lo que ha salido.</summary>
    public Movido Entradas { get; init; }

    public Movido Salidas { get; init; }

    /// <summary>Lo que ha cambiado el valor de lo que ya había sin moverse: porque se compró a otro precio.</summary>
    public decimal CambioDeValor => ValorFinal - ValorInicial - Entradas.Importe - Salidas.Importe;

    public string? Codigo { get; init; }

    public string? Articulo { get; init; }

    public string? Unidad { get; init; }

    public string? Almacen { get; init; }
}

// ---------------------------------------------------------------------------- Resúmenes

/// <summary>Una cantidad y lo que vale.</summary>
public readonly record struct Movido(decimal Cantidad, decimal Importe)
{
    public static Movido operator +(Movido a, Movido b) => a.Mas(b);

    public Movido Mas(Movido otro) => new(Cantidad + otro.Cantidad, Importe + otro.Importe);
}

/// <summary>Lo que se ha movido de un artículo en un periodo.</summary>
/// <param name="Clases">Por qué se movió, con su signo.</param>
/// <param name="CambioDeValor">Lo que ha cambiado el valor de lo que ya había, sin moverse: porque se compró a otro precio.</param>
/// <param name="Medio">Lo que ha habido de media cada día, desde el primero en que lo hubo.</param>
/// <param name="Dias">Los del periodo desde que lo hay: todos, si ya lo había al empezar.</param>
/// <param name="UltimaEntrada">La última vez que se compró, se fabricó o entró, hasta el final del periodo.</param>
/// <param name="UltimaSalida">La última vez que se vendió o se gastó. Una merma o un recuento no cuentan.</param>
public sealed record ResumenMovimientos(Guid ProductoId, Movido Inicial, IReadOnlyDictionary<ClaseMovimiento, Movido> Clases, decimal CambioDeValor, Movido Final, Movido Medio, int Dias, DateOnly? UltimaEntrada, DateOnly? UltimaSalida)
{
    public Movido De(ClaseMovimiento clase) => Clases.GetValueOrDefault(clase);
}

/// <summary>Lo que había de un artículo en un sitio, y lo que valía.</summary>
/// <param name="Coste">El de la empresa para ese artículo, con su método.</param>
/// <param name="CosteLote">A cuánto entró ese lote. Null si no va por lote o no se sabe.</param>
public sealed record SitioValorado(Guid ProductoId, Guid AlmacenId, Guid? UbicacionId, string? Ubicacion, string? Lote, Guid? LoteId, DateOnly? Caducidad, decimal Cantidad, decimal Coste, decimal Valor, decimal? CosteLote);

/// <summary>
/// El libro del almacén: recorre los movimientos de cada artículo valorándolos con el método de la empresa. El coste es uno para toda la
/// empresa, esté la mercancía en el almacén que esté; lo que hay sale de las existencias, así que siempre cuadra con ellas.
/// </summary>
public interface ILibroAlmacen
{
    /// <summary>Los movimientos de un artículo con lo que va quedando. Sin <paramref name="hasta"/>, hasta el último.</summary>
    Task<KardexDto> KardexAsync(Guid empresaId, Guid productoId, Guid? almacenId, string? lote, DateOnly? desde, DateOnly? hasta, CancellationToken ct = default);

    /// <summary>Lo que se ha movido de cada artículo entre dos fechas. No salen los que ni tenían ni se movieron.</summary>
    Task<(MetodoValoracion Metodo, IReadOnlyList<ResumenMovimientos> Articulos)> ResumirAsync(Guid empresaId, DateOnly desde, DateOnly hasta, Guid? almacenId, CancellationToken ct = default);

    /// <summary>Lo que había en cada sitio al acabar ese día. Sin fecha, lo que hay ahora.</summary>
    Task<(MetodoValoracion Metodo, IReadOnlyList<SitioValorado> Sitios)> SitiosAsync(Guid empresaId, DateOnly? fecha, CancellationToken ct = default);
}
