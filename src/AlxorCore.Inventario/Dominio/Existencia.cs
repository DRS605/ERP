using AlxorCore.Nucleo.Comun;
using AlxorCore.Nucleo.Dominio;
using AlxorCore.Nucleo.Resultados;
using AlxorCore.Nucleo.Tiempo;

namespace AlxorCore.Inventario.Dominio;

/// <summary>Tipo de movimiento de inventario.</summary>
public enum TipoMovimientoInventario
{
    Entrada = 1,
    Salida = 2,
    Ajuste = 3,
    TraspasoSalida = 4,
    TraspasoEntrada = 5,

    /// <summary>
    /// Consumo de material con destino analítico (centro de coste y/o proyecto). En positivo, lo que vuelve al anularlo.
    /// </summary>
    Consumo = 6,

    /// <summary>Salida por una venta: factura, ticket o albarán de entrega al cliente.</summary>
    Venta = 7,

    /// <summary>Vuelta al almacén de lo vendido (anulación de la factura o rectificativa a la baja).</summary>
    DevolucionVenta = 8,
}

/// <summary>
/// Existencia (stock) de un artículo en un almacén y, opcionalmente, en una ubicación y un lote
/// concretos. Es el <b>único libro de existencias</b> del ERP: Catálogo lee de aquí el stock del
/// artículo. Los movimientos de almacén no la dejan en negativo (<see cref="Disminuir"/>); solo una
/// venta o una entrega sin stock suficiente puede hacerlo (<see cref="Sacar"/>), para que el documento
/// no se bloquee y el descuadre quede a la vista.
/// </summary>
public sealed class Existencia : RaizAgregadoEmpresa<Guid>
{
    private Existencia(Guid id) : base(id, Guid.Empty) { }

    private Existencia(Guid id, Guid empresaId, Guid productoId, Guid almacenId, Guid? ubicacionId, string? lote)
        : base(id, empresaId)
    {
        ProductoId = productoId;
        AlmacenId = almacenId;
        UbicacionId = ubicacionId;
        Lote = lote;
        Cantidad = 0m;
    }

    public Guid ProductoId { get; private set; }

    public Guid AlmacenId { get; private set; }

    public Guid? UbicacionId { get; private set; }

    /// <summary>Lote o número de serie al que pertenece esta existencia (null si el artículo no se traza así).</summary>
    public string? Lote { get; private set; }

    public decimal Cantidad { get; private set; }

    public static Existencia Nueva(Guid empresaId, Guid productoId, Guid almacenId, Guid? ubicacionId, string? lote = null) =>
        new(Guid.NewGuid(), empresaId, productoId, almacenId, ubicacionId, lote);

    public void Aumentar(decimal cantidad) => Cantidad = Math.Round(Cantidad + cantidad, 3, MidpointRounding.AwayFromZero);

    public Resultado Disminuir(decimal cantidad)
    {
        if (cantidad > Cantidad)
        {
            return Resultado.Fallo(Error.Validacion("existencia.insuficiente", $"No hay stock suficiente (disponible {Cantidad})."));
        }

        Cantidad = Math.Round(Cantidad - cantidad, 3, MidpointRounding.AwayFromZero);
        return Resultado.Ok();
    }

    /// <summary>
    /// Saca la cantidad aunque la existencia quede en negativo. Solo para ventas y entregas: la factura,
    /// el ticket o el albarán ya son un hecho y no pueden fallar por falta de stock.
    /// </summary>
    public void Sacar(decimal cantidad)
    {
        if (cantidad < 0m)
        {
            throw new ArgumentOutOfRangeException(nameof(cantidad), "La cantidad a sacar no puede ser negativa.");
        }

        Cantidad = Math.Round(Cantidad - cantidad, 3, MidpointRounding.AwayFromZero);
    }

    public void Fijar(decimal cantidad) => Cantidad = Math.Round(cantidad, 3, MidpointRounding.AwayFromZero);
}

/// <summary>Registro (histórico) de un movimiento de inventario. Alimenta la trazabilidad.</summary>
public sealed class MovimientoInventario : RaizAgregadoEmpresa<Guid>
{
    public const int LongitudMaximaMotivo = 200;
    public const int LongitudMaximaReferencia = 120;

    private MovimientoInventario(Guid id) : base(id, Guid.Empty) { }

    private MovimientoInventario(Guid id, Guid empresaId, Guid productoId, Guid almacenId, Guid? ubicacionId,
        TipoMovimientoInventario tipo, decimal cantidad, DateOnly fecha, string? motivo, string? referencia, string? lote, decimal? costeUnitario,
        Guid? centroCosteId, Guid? proyectoId, Guid? imputacionId, Guid? anulaMovimientoId, DateTimeOffset ahora)
        : base(id, empresaId)
    {
        ProductoId = productoId;
        AlmacenId = almacenId;
        UbicacionId = ubicacionId;
        Tipo = tipo;
        Cantidad = cantidad;
        Fecha = fecha;
        Motivo = motivo;
        Referencia = referencia;
        Lote = lote;
        CosteUnitario = costeUnitario;
        CentroCosteId = centroCosteId;
        ProyectoId = proyectoId;
        ImputacionId = imputacionId;
        AnulaMovimientoId = anulaMovimientoId;
        CreadoEn = ahora;
    }

    public Guid ProductoId { get; private set; }

    public Guid AlmacenId { get; private set; }

    public Guid? UbicacionId { get; private set; }

    /// <summary>Lote o número de serie afectado por el movimiento (null si no aplica). Base de la trazabilidad.</summary>
    public string? Lote { get; private set; }

    /// <summary>Coste unitario de la entrada (para PMP/FIFO/última compra). Null en salidas o si no se conoce.</summary>
    public decimal? CosteUnitario { get; private set; }

    public TipoMovimientoInventario Tipo { get; private set; }

    /// <summary>Cantidad con signo (+ entra, − sale).</summary>
    public decimal Cantidad { get; private set; }

    public DateOnly Fecha { get; private set; }

    public string? Motivo { get; private set; }

    public string? Referencia { get; private set; }

    /// <summary>Centro de coste al que se imputa el movimiento (dimensión analítica). Null = sin centro.</summary>
    public Guid? CentroCosteId { get; private set; }

    /// <summary>
    /// En un consumo, el centro por defecto del artículo en ese momento: el que cargó con su compra. El consumo pasa el coste
    /// de ese centro al que consume. Null = la compra quedó sin centro.
    /// </summary>
    public Guid? CentroOrigenId { get; private set; }

    /// <summary>Proyecto al que se imputa el movimiento (dimensión analítica). Null = sin proyecto.</summary>
    public Guid? ProyectoId { get; private set; }

    /// <summary>La imputación que hizo en el proyecto, para quitarla si se anula.</summary>
    public Guid? ImputacionId { get; private set; }

    /// <summary>
    /// Lo que se movió junto: los componentes que se gastaron con lo que se fabricó, la partida con lo que salió de clasificarla.
    /// Une unos lotes con otros en la trazabilidad. Null si el movimiento va solo.
    /// </summary>
    public Guid? OperacionId { get; private set; }

    /// <summary>El consumo que anula este movimiento (devuelve al almacén lo que salió). Null en los demás.</summary>
    public Guid? AnulaMovimientoId { get; private set; }

    public DateTimeOffset CreadoEn { get; private set; }

    /// <summary>Importe del movimiento, en positivo: lo que se movió a su coste.</summary>
    public decimal Importe => Redondeo.Dos(Math.Abs(Cantidad) * (CosteUnitario ?? 0m));

    public static MovimientoInventario Registrar(Guid empresaId, Guid productoId, Guid almacenId, Guid? ubicacionId,
        TipoMovimientoInventario tipo, decimal cantidadConSigno, DateOnly fecha, string? motivo, string? referencia, IReloj reloj,
        string? lote = null, decimal? costeUnitario = null, Guid? centroCosteId = null, Guid? proyectoId = null, Guid? imputacionId = null,
        Guid? centroOrigenId = null, Guid? operacionId = null)
    {
        ArgumentNullException.ThrowIfNull(reloj);
        return new MovimientoInventario(Guid.NewGuid(), empresaId, productoId, almacenId, ubicacionId, tipo,
            cantidadConSigno, fecha, string.IsNullOrWhiteSpace(motivo) ? null : motivo.Trim(),
            string.IsNullOrWhiteSpace(referencia) ? null : referencia.Trim(),
            string.IsNullOrWhiteSpace(lote) ? null : lote.Trim(), costeUnitario,
            centroCosteId is { } c && c != Guid.Empty ? c : null,
            proyectoId is { } p && p != Guid.Empty ? p : null,
            imputacionId, null,
            reloj.AhoraUtc)
        {
            CentroOrigenId = centroOrigenId,
            OperacionId = operacionId,
        };
    }

    /// <summary>
    /// El movimiento que anula este consumo: devuelve al mismo sitio y lote la misma cantidad, al mismo coste y con el mismo
    /// destino. Lleva la fecha de hoy (o la del consumo, si es posterior), porque es cuando vuelve la mercancía.
    /// </summary>
    public Resultado<MovimientoInventario> AnularConsumo(IReloj reloj)
    {
        ArgumentNullException.ThrowIfNull(reloj);
        if (Tipo != TipoMovimientoInventario.Consumo || AnulaMovimientoId is not null)
        {
            return Resultado.Fallo<MovimientoInventario>(Error.Validacion("consumo.no_anulable", "Solo se anulan los consumos internos."));
        }

        var hoy = reloj.Hoy;
        return Resultado.Ok(new MovimientoInventario(Guid.NewGuid(), EmpresaId, ProductoId, AlmacenId, UbicacionId, Tipo, -Cantidad,
            hoy > Fecha ? hoy : Fecha, Recortar($"Anulación: {Motivo ?? "Consumo"}"), Referencia, Lote, CosteUnitario, CentroCosteId, ProyectoId, null, Id, reloj.AhoraUtc)
        {
            CentroOrigenId = CentroOrigenId,
        });
    }

    private static string Recortar(string texto) => texto.Length > LongitudMaximaMotivo ? texto[..LongitudMaximaMotivo] : texto;
}
