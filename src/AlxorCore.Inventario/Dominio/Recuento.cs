using AlxorCore.Nucleo.Dominio;
using AlxorCore.Nucleo.Resultados;
using AlxorCore.Nucleo.Tiempo;

namespace AlxorCore.Inventario.Dominio;

/// <summary>Estado del ciclo de vida de un recuento de inventario.</summary>
public enum EstadoRecuento
{
    /// <summary>En curso: se pueden registrar conteos.</summary>
    Abierto = 1,

    /// <summary>Cerrado: las diferencias ya se han ajustado al stock.</summary>
    Aplicado = 2,

    /// <summary>Descartado sin aplicar.</summary>
    Anulado = 3,
}

/// <summary>
/// Línea de un recuento: una existencia a contar (artículo · ubicación · lote) con su stock teórico
/// (foto en el momento de abrir el recuento) y la cantidad realmente contada.
/// </summary>
public sealed class LineaRecuento : EntidadBase<Guid>
{
    private LineaRecuento(Guid id) : base(id) { }

    internal LineaRecuento(Guid recuentoId, int orden, Guid productoId, Guid? ubicacionId, string? lote, decimal stockTeorico)
        : base(Guid.NewGuid())
    {
        RecuentoId = recuentoId;
        Orden = orden;
        ProductoId = productoId;
        UbicacionId = ubicacionId;
        Lote = string.IsNullOrWhiteSpace(lote) ? null : lote.Trim();
        StockTeorico = Math.Round(stockTeorico, 3, MidpointRounding.AwayFromZero);
    }

    public Guid RecuentoId { get; private set; }

    /// <summary>Puesto de la línea en la hoja de recuento (1, 2, 3…).</summary>
    public int Orden { get; private set; }

    public Guid ProductoId { get; private set; }

    public Guid? UbicacionId { get; private set; }

    public string? Lote { get; private set; }

    /// <summary>Stock registrado en el sistema cuando se abrió el recuento.</summary>
    public decimal StockTeorico { get; private set; }

    /// <summary>Cantidad física contada. Null mientras la línea no se ha contado.</summary>
    public decimal? CantidadContada { get; private set; }

    /// <summary>La línea ya tiene un conteo registrado.</summary>
    public bool Contada => CantidadContada.HasValue;

    /// <summary>Diferencia contada − teórico (0 si aún no se ha contado).</summary>
    public decimal Diferencia => CantidadContada is { } c ? Math.Round(c - StockTeorico, 3, MidpointRounding.AwayFromZero) : 0m;

    internal void Contar(decimal cantidad) => CantidadContada = Math.Round(cantidad, 3, MidpointRounding.AwayFromZero);
}

/// <summary>
/// Recuento de inventario (inventario físico / recuento cíclico): una foto del stock teórico de un
/// almacén en un momento dado, sobre la que se anotan las cantidades contadas. Al aplicarlo, las
/// diferencias se ajustan al stock (movimientos de tipo Ajuste), dejando el sistema cuadrado con la
/// realidad física. Mientras está abierto no bloquea la operativa: el stock sigue moviéndose y la
/// diferencia se mide contra la foto inicial. Al aplicar, esa diferencia (contado − foto) se suma al
/// stock de ese momento, así que lo movido después de abrir el recuento no se pierde.
/// </summary>
public sealed class Recuento : RaizAgregadoEmpresa<Guid>
{
    private readonly List<LineaRecuento> _lineas = [];

    private Recuento(Guid id) : base(id, Guid.Empty) { }

    private Recuento(Guid id, Guid empresaId, Guid almacenId, string? descripcion, DateOnly fecha, DateTimeOffset ahora)
        : base(id, empresaId)
    {
        AlmacenId = almacenId;
        Descripcion = string.IsNullOrWhiteSpace(descripcion) ? null : descripcion.Trim();
        Fecha = fecha;
        Estado = EstadoRecuento.Abierto;
        CreadoEn = ahora;
    }

    public Guid AlmacenId { get; private set; }

    public string? Descripcion { get; private set; }

    public DateOnly Fecha { get; private set; }

    public EstadoRecuento Estado { get; private set; }

    public DateTimeOffset CreadoEn { get; private set; }

    public DateTimeOffset? AplicadoEn { get; private set; }

    public IReadOnlyList<LineaRecuento> Lineas => _lineas.OrderBy(l => l.Orden).ToList();

    /// <summary>Foto del stock de una existencia para abrir el recuento.</summary>
    public readonly record struct ExistenciaTeorica(Guid ProductoId, Guid? UbicacionId, string? Lote, decimal StockTeorico);

    public static Resultado<Recuento> Abrir(Guid empresaId, Guid almacenId, string? descripcion, DateOnly fecha,
        IReadOnlyList<ExistenciaTeorica> existencias, IReloj reloj)
    {
        ArgumentNullException.ThrowIfNull(reloj);
        ArgumentNullException.ThrowIfNull(existencias);

        if (almacenId == Guid.Empty)
        {
            return Resultado.Fallo<Recuento>(Error.Validacion("recuento.almacen_vacio", "Indica el almacén a recontar."));
        }

        if (existencias.Count == 0)
        {
            return Resultado.Fallo<Recuento>(Error.Validacion("recuento.sin_existencias", "El almacén no tiene existencias que recontar."));
        }

        var recuento = new Recuento(Guid.NewGuid(), empresaId, almacenId, descripcion, fecha, reloj.AhoraUtc);
        foreach (var e in existencias)
        {
            recuento._lineas.Add(new LineaRecuento(recuento.Id, recuento._lineas.Count + 1, e.ProductoId, e.UbicacionId, e.Lote, e.StockTeorico));
        }

        return Resultado.Ok(recuento);
    }

    /// <summary>Registra la cantidad contada de una línea. Solo con el recuento abierto.</summary>
    public Resultado Contar(Guid lineaId, decimal cantidad)
    {
        if (Estado != EstadoRecuento.Abierto)
        {
            return Resultado.Fallo(Error.Validacion("recuento.no_abierto", "El recuento ya no admite conteos."));
        }

        if (cantidad < 0m)
        {
            return Resultado.Fallo(Error.Validacion("recuento.cantidad_negativa", "La cantidad contada no puede ser negativa."));
        }

        var linea = _lineas.SingleOrDefault(l => l.Id == lineaId);
        if (linea is null)
        {
            return Resultado.Fallo(Error.NoEncontrado("recuento.linea_no_encontrada", "La línea no pertenece al recuento."));
        }

        linea.Contar(cantidad);
        return Resultado.Ok();
    }

    /// <summary>
    /// Cierra el recuento y devuelve las líneas contadas con diferencia distinta de cero, que el caso
    /// de uso ajustará al stock. Las líneas sin contar se dan por buenas (sin diferencia).
    /// </summary>
    public Resultado<IReadOnlyList<LineaRecuento>> Aplicar(IReloj reloj)
    {
        ArgumentNullException.ThrowIfNull(reloj);
        if (Estado != EstadoRecuento.Abierto)
        {
            return Resultado.Fallo<IReadOnlyList<LineaRecuento>>(Error.Validacion("recuento.no_abierto", "El recuento ya está cerrado."));
        }

        Estado = EstadoRecuento.Aplicado;
        AplicadoEn = reloj.AhoraUtc;
        IReadOnlyList<LineaRecuento> ajustes = _lineas.Where(l => l.Contada && l.Diferencia != 0m).ToList();
        return Resultado.Ok(ajustes);
    }

    /// <summary>Descarta el recuento sin ajustar nada.</summary>
    public Resultado Anular()
    {
        if (Estado != EstadoRecuento.Abierto)
        {
            return Resultado.Fallo(Error.Validacion("recuento.no_abierto", "Solo se puede anular un recuento abierto."));
        }

        Estado = EstadoRecuento.Anulado;
        return Resultado.Ok();
    }
}
