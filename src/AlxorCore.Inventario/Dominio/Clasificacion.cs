using AlxorCore.Nucleo.Dominio;
using AlxorCore.Nucleo.Resultados;
using AlxorCore.Nucleo.Tiempo;

namespace AlxorCore.Inventario.Dominio;

/// <summary>Una salida de clasificación: categoría/calibre resultante y cuánto sale.</summary>
public sealed class LineaClasificacion : EntidadBase<Guid>
{
    private LineaClasificacion(Guid id) : base(id) { }

    internal LineaClasificacion(Guid clasificacionId, int orden, Guid productoDestinoId, string? categoria, decimal cantidad, string? loteDestino)
        : base(Guid.NewGuid())
    {
        ClasificacionId = clasificacionId;
        Orden = orden;
        ProductoDestinoId = productoDestinoId;
        Categoria = string.IsNullOrWhiteSpace(categoria) ? null : categoria.Trim();
        Cantidad = cantidad;
        LoteDestino = string.IsNullOrWhiteSpace(loteDestino) ? null : loteDestino.Trim();
    }

    public Guid ClasificacionId { get; private set; }

    /// <summary>Puesto de la línea en el documento (1, 2, 3…): el orden en que se escribió.</summary>
    public int Orden { get; private set; }

    public Guid ProductoDestinoId { get; private set; }

    /// <summary>Categoría comercial o calibre (p. ej. «Categoría I», «Calibre M»). Opcional.</summary>
    public string? Categoria { get; private set; }

    public decimal Cantidad { get; private set; }

    /// <summary>Lote del producto clasificado resultante. Si es null, hereda el de la partida.</summary>
    public string? LoteDestino { get; private set; }
}

/// <summary>Datos de una salida de clasificación (comando).</summary>
public sealed record SalidaClasificacion(Guid ProductoDestinoId, decimal Cantidad, string? Categoria = null, string? LoteDestino = null, Guid? AlmacenDestinoId = null);

/// <summary>
/// Clasificación (calibrado) de una partida de campo: consume la materia bruta recibida y la reparte
/// en categorías/calibres comerciales, dejando la merma (destrío). Conserva la trazabilidad: cada
/// salida queda enlazada a la misma partida de origen. Sin clasificar, la mercancía de campo no se
/// puede vender ni facturar como producto comercial.
/// </summary>
public sealed class Clasificacion : RaizAgregadoEmpresa<Guid>
{
    private readonly List<LineaClasificacion> _lineas = [];

    private Clasificacion(Guid id) : base(id, Guid.Empty) { }

    private Clasificacion(Guid id, Guid empresaId, Guid partidaId, Guid productoOrigenId, Guid almacenId, decimal cantidadOrigen, decimal merma, DateOnly fecha, DateTimeOffset ahora)
        : base(id, empresaId)
    {
        PartidaId = partidaId;
        ProductoOrigenId = productoOrigenId;
        AlmacenId = almacenId;
        CantidadOrigen = cantidadOrigen;
        Merma = merma;
        Fecha = fecha;
        CreadoEn = ahora;
    }

    public Guid PartidaId { get; private set; }

    public Guid ProductoOrigenId { get; private set; }

    public Guid AlmacenId { get; private set; }

    public decimal CantidadOrigen { get; private set; }

    /// <summary>Merma (destrío): materia bruta que no sale a ninguna categoría (origen − salidas).</summary>
    public decimal Merma { get; private set; }

    public DateOnly Fecha { get; private set; }

    public DateTimeOffset CreadoEn { get; private set; }

    public IReadOnlyList<LineaClasificacion> Lineas => _lineas.OrderBy(l => l.Orden).ToList();

    public static Resultado<Clasificacion> Crear(Guid empresaId, Guid partidaId, Guid productoOrigenId, Guid almacenId, decimal cantidadOrigen, DateOnly fecha, IReadOnlyList<SalidaClasificacion> salidas, IReloj reloj)
    {
        ArgumentNullException.ThrowIfNull(reloj);
        ArgumentNullException.ThrowIfNull(salidas);

        if (cantidadOrigen <= 0m)
        {
            return Resultado.Fallo<Clasificacion>(Error.Validacion("clasificacion.cantidad_invalida", "La cantidad de origen debe ser mayor que cero."));
        }

        if (salidas.Count == 0)
        {
            return Resultado.Fallo<Clasificacion>(Error.Validacion("clasificacion.sin_salidas", "Indica al menos una categoría de salida."));
        }

        if (salidas.Any(s => s.Cantidad <= 0m))
        {
            return Resultado.Fallo<Clasificacion>(Error.Validacion("clasificacion.salida_invalida", "Cada salida debe tener cantidad mayor que cero."));
        }

        var totalSalidas = salidas.Sum(s => s.Cantidad);
        if (totalSalidas > cantidadOrigen)
        {
            return Resultado.Fallo<Clasificacion>(Error.Validacion("clasificacion.excede_origen", $"Las salidas ({totalSalidas}) superan la materia bruta clasificada ({cantidadOrigen})."));
        }

        var merma = Math.Round(cantidadOrigen - totalSalidas, 3, MidpointRounding.AwayFromZero);
        var clasificacion = new Clasificacion(Guid.NewGuid(), empresaId, partidaId, productoOrigenId, almacenId, cantidadOrigen, merma, fecha, reloj.AhoraUtc);
        foreach (var s in salidas)
        {
            clasificacion._lineas.Add(new LineaClasificacion(clasificacion.Id, clasificacion._lineas.Count + 1, s.ProductoDestinoId, s.Categoria, s.Cantidad, s.LoteDestino));
        }

        return Resultado.Ok(clasificacion);
    }
}
