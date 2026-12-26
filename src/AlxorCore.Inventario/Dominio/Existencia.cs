using AlxorCore.Nucleo.Aplicacion;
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

    /// <summary>Lo que se devuelve a un proveedor. En positivo, lo que vuelve al anular la devolución.</summary>
    DevolucionCompra = 9,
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

    /// <summary>Coste de una unidad. En una entrada, a cuánto entró (de ahí salen el PMP, el FIFO y la última compra). Null si no se conoce.</summary>
    public decimal? CosteUnitario { get; private set; }

    /// <summary>
    /// El coste no viene de ningún papel: es lo que valía el artículo en ese momento. Se guarda para saber lo que valía lo que se
    /// movió, pero no cuenta para valorar las existencias.
    /// </summary>
    public bool CosteEstimado { get; private set; }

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

    /// <summary>El movimiento que anula este: deshace lo que hizo, en el mismo sitio y lote. Null en los demás.</summary>
    public Guid? AnulaMovimientoId { get; private set; }

    public DateTimeOffset CreadoEn { get; private set; }

    /// <summary>Quién lo hizo. Null en lo que se hace solo y en los movimientos antiguos.</summary>
    public Guid? UsuarioId { get; private set; }

    /// <summary>De qué clase de documento sale (<see cref="OrigenesMovimiento"/>). Null si se hizo suelto.</summary>
    public string? OrigenTipo { get; private set; }

    public Guid? OrigenId { get; private set; }

    /// <summary>Importe del movimiento, en positivo: lo que se movió a su coste.</summary>
    public decimal Importe => Redondeo.Dos(Math.Abs(Cantidad) * (CosteUnitario ?? 0m));

    public static MovimientoInventario Registrar(Guid empresaId, Guid productoId, Guid almacenId, Guid? ubicacionId,
        TipoMovimientoInventario tipo, decimal cantidadConSigno, DateOnly fecha, string? motivo, string? referencia, IReloj reloj,
        string? lote = null, decimal? costeUnitario = null, Guid? centroCosteId = null, Guid? proyectoId = null, Guid? imputacionId = null,
        Guid? centroOrigenId = null, Guid? operacionId = null, DocumentoOrigen? origen = null, bool costeEstimado = false)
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
            OrigenTipo = origen?.Tipo,
            OrigenId = origen?.Id,
            CosteEstimado = costeEstimado && costeUnitario is not null,
        };
    }

    /// <summary>Firma el movimiento. Lo hace el repositorio al guardarlo, para que ninguno se quede sin firmar.</summary>
    public void HechoPor(Guid? usuarioId) => UsuarioId ??= usuarioId;

    /// <summary>Apunta lo que vale lo que se mueve, según la valoración: no viene de ningún papel.</summary>
    public void Valorar(decimal costeUnitario)
    {
        CosteUnitario = Redondeo.Precio(costeUnitario);
        CosteEstimado = true;
    }

    /// <summary>Corrige a cuánto entró, cuando el documento con el que entró cambia de precio.</summary>
    /// <param name="estimado">El documento no lo dice: es lo que valía el artículo.</param>
    public void CorregirCoste(decimal? costeUnitario, bool estimado) => (CosteUnitario, CosteEstimado) = (costeUnitario is { } c ? Redondeo.Precio(c) : null, estimado && costeUnitario is not null);

    /// <summary>Adónde va el coste de lo consumido, y de qué centro viene.</summary>
    public void Destinar(Guid? centroCosteId, Guid? proyectoId, Guid? centroOrigenId)
    {
        CentroCosteId = centroCosteId;
        ProyectoId = proyectoId;
        CentroOrigenId = centroOrigenId;
    }

    /// <summary>Apunta la imputación que ha hecho en su proyecto.</summary>
    public void Imputar(Guid imputacionId) => ImputacionId = imputacionId;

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

        return Resultado.Ok(Anular(reloj));
    }

    /// <summary>
    /// El movimiento que deshace este: la misma cantidad al revés, en el mismo sitio y lote y al mismo coste. Lleva la fecha de
    /// hoy (o la suya, si es posterior), porque es cuando se deshace.
    /// </summary>
    public MovimientoInventario Anular(IReloj reloj)
    {
        ArgumentNullException.ThrowIfNull(reloj);
        return Anular(reloj, reloj.Hoy > Fecha ? reloj.Hoy : Fecha, "Anulación");
    }

    /// <summary>El movimiento que lo deshace porque su documento dice otra cosa. Lleva su misma fecha: nunca fue como se apuntó.</summary>
    public MovimientoInventario Corregir(IReloj reloj)
    {
        ArgumentNullException.ThrowIfNull(reloj);
        return Anular(reloj, Fecha, "Corrección");
    }

    private MovimientoInventario Anular(IReloj reloj, DateOnly fecha, string que)
    {
        return new MovimientoInventario(Guid.NewGuid(), EmpresaId, ProductoId, AlmacenId, UbicacionId, Tipo, -Cantidad,
            fecha, Recortar($"{que}: {Motivo ?? Tipo.ToString()}"), Referencia, Lote, CosteUnitario, CentroCosteId, ProyectoId, null, Id, reloj.AhoraUtc)
        {
            CentroOrigenId = CentroOrigenId,
            OrigenTipo = OrigenTipo,
            OrigenId = OrigenId,
            CosteEstimado = CosteEstimado,
        };
    }

    private static string Recortar(string texto) => texto.Length > LongitudMaximaMotivo ? texto[..LongitudMaximaMotivo] : texto;
}
