using AlxorCore.Nucleo.Comun;
using AlxorCore.Nucleo.Dominio;
using AlxorCore.Nucleo.Resultados;
using AlxorCore.Nucleo.Tiempo;

namespace AlxorCore.Produccion.Dominio;

/// <summary>Estado de una orden de fabricación.</summary>
public enum EstadoOrdenFabricacion
{
    /// <summary>Creada y a la espera de empezar.</summary>
    Planificada = 1,

    /// <summary>En curso (se está fabricando).</summary>
    EnCurso = 2,

    /// <summary>Terminada: se han consumido los componentes y producido el artículo.</summary>
    Terminada = 3,

    /// <summary>Anulada antes de terminar.</summary>
    Cancelada = 4,
}

/// <summary>Un lote (o un número de serie) de lo fabricado, con el que entró en el almacén.</summary>
public sealed record LoteFabricado(string Codigo, decimal Cantidad, DateOnly? Caducidad = null);

/// <summary>
/// Componente planificado de una orden de fabricación: instantánea de la lista de materiales del
/// artículo en el momento de crear la orden (qué y cuánto se prevé consumir).
/// </summary>
public sealed class ComponentePlan
{
    private ComponentePlan() { Nombre = null!; }

    internal ComponentePlan(Guid id, int orden, Guid componenteId, string nombre, decimal cantidadUnitaria, decimal cantidadTotal)
    {
        Id = id;
        Orden = orden;
        ComponenteId = componenteId;
        Nombre = nombre;
        CantidadUnitaria = cantidadUnitaria;
        CantidadTotal = cantidadTotal;
    }

    public Guid Id { get; private set; }

    /// <summary>Puesto del componente en la lista de materiales (1, 2, 3…).</summary>
    public int Orden { get; private set; }

    public Guid ComponenteId { get; private set; }

    public string Nombre { get; private set; }

    /// <summary>Cantidad de componente por unidad del artículo fabricado.</summary>
    public decimal CantidadUnitaria { get; private set; }

    /// <summary>Cantidad total prevista (unitaria × cantidad de la orden).</summary>
    public decimal CantidadTotal { get; private set; }
}

/// <summary>
/// Orden de fabricación: fabricar una cantidad de un artículo compuesto. Al terminarla se consumen
/// del almacén los componentes de su lista de materiales y se da entrada del artículo fabricado.
/// Documento de producción apoyado en el escandallo del Catálogo.
/// </summary>
public sealed class OrdenFabricacion : RaizAgregadoEmpresa<Guid>
{
    public const int LongitudMaximaTexto = 200;
    private readonly List<ComponentePlan> _componentes = new();

    private OrdenFabricacion(Guid id) : base(id, Guid.Empty) { ProductoNombre = null!; }

    private OrdenFabricacion(Guid id, Guid empresaId, int ejercicio, int numero, Guid productoId, string productoNombre,
        decimal cantidad, Guid almacenId, DateOnly fecha, DateTimeOffset ahora)
        : base(id, empresaId)
    {
        Ejercicio = ejercicio;
        Numero = numero;
        ProductoId = productoId;
        ProductoNombre = productoNombre;
        Cantidad = cantidad;
        AlmacenId = almacenId;
        Fecha = fecha;
        Estado = EstadoOrdenFabricacion.Planificada;
        CreadoEn = ahora;
    }

    public int Ejercicio { get; private set; }

    public int Numero { get; private set; }

    public Guid ProductoId { get; private set; }

    public string ProductoNombre { get; private set; }

    public decimal Cantidad { get; private set; }

    public Guid AlmacenId { get; private set; }

    public DateOnly Fecha { get; private set; }

    public EstadoOrdenFabricacion Estado { get; private set; }

    public DateTimeOffset CreadoEn { get; private set; }

    public DateTimeOffset? TerminadaEn { get; private set; }

    /// <summary>Número con el que se la nombra en los movimientos de almacén y, si no se indica otro, el lote de lo que fabrica.</summary>
    public string NumeroCompleto => string.Create(System.Globalization.CultureInfo.InvariantCulture, $"OF{Ejercicio}/{Numero:0000}");

    /// <summary>Con qué lotes o números de serie entró lo fabricado. Vacío si no va por lote o aún no se ha terminado.</summary>
    public IReadOnlyList<LoteFabricado> Lotes { get; private set; } = [];

    /// <summary>Lo que han costado los componentes gastados. Null si no se ha terminado, o si se terminó antes de anotarlo.</summary>
    public decimal? CosteComponentes { get; private set; }

    /// <summary>Lo que ha costado además de los componentes: mano de obra, máquina, un taller de fuera.</summary>
    public decimal? OtrosCostes { get; private set; }

    /// <summary>A lo que ha salido cada unidad, y a lo que entra en el almacén.</summary>
    public decimal? CosteUnitario => CosteComponentes is null && OtrosCostes is null ? null : Redondeo.Precio(((CosteComponentes ?? 0m) + (OtrosCostes ?? 0m)) / Cantidad);

    public IReadOnlyList<ComponentePlan> Componentes => _componentes.OrderBy(c => c.Orden).ToList();

    public static Resultado<OrdenFabricacion> Crear(Guid empresaId, int numero, Guid productoId, string? productoNombre,
        decimal cantidad, Guid almacenId, DateOnly fecha,
        IReadOnlyList<(Guid ComponenteId, string Nombre, decimal CantidadUnitaria)> componentes, IReloj reloj)
    {
        ArgumentNullException.ThrowIfNull(reloj);
        ArgumentNullException.ThrowIfNull(componentes);

        if (string.IsNullOrWhiteSpace(productoNombre))
        {
            return Resultado.Fallo<OrdenFabricacion>(Error.Validacion("orden.producto_vacio", "El artículo a fabricar es obligatorio."));
        }

        if (cantidad <= 0m)
        {
            return Resultado.Fallo<OrdenFabricacion>(Error.Validacion("orden.cantidad", "La cantidad a fabricar debe ser mayor que cero."));
        }

        if (componentes.Count == 0)
        {
            return Resultado.Fallo<OrdenFabricacion>(Error.Validacion("orden.sin_componentes", "El artículo no tiene lista de materiales (no es un artículo compuesto)."));
        }

        var orden = new OrdenFabricacion(Guid.NewGuid(), empresaId, fecha.Year, numero, productoId, productoNombre.Trim(), cantidad, almacenId, fecha, reloj.AhoraUtc);
        foreach (var c in componentes)
        {
            var total = Math.Round(c.CantidadUnitaria * cantidad, 3, MidpointRounding.AwayFromZero);
            orden._componentes.Add(new ComponentePlan(Guid.NewGuid(), orden._componentes.Count + 1, c.ComponenteId, c.Nombre?.Trim() ?? string.Empty, c.CantidadUnitaria, total));
        }

        return Resultado.Ok(orden);
    }

    public Resultado Iniciar()
    {
        if (Estado is not EstadoOrdenFabricacion.Planificada)
        {
            return Resultado.Fallo(Error.Conflicto("orden.estado", "Solo se inicia una orden planificada."));
        }

        Estado = EstadoOrdenFabricacion.EnCurso;
        return Resultado.Ok();
    }

    /// <summary>Marca la orden como terminada. La consumición/producción de stock la orquesta el caso de uso.</summary>
    public Resultado Terminar(DateTimeOffset ahora, IReadOnlyList<LoteFabricado>? lotes = null, decimal? costeComponentes = null, decimal? otrosCostes = null)
    {
        if (Estado is EstadoOrdenFabricacion.Terminada)
        {
            return Resultado.Fallo(Error.Conflicto("orden.ya_terminada", "La orden ya está terminada."));
        }

        if (Estado is EstadoOrdenFabricacion.Cancelada)
        {
            return Resultado.Fallo(Error.Conflicto("orden.cancelada", "No se puede terminar una orden cancelada."));
        }

        Estado = EstadoOrdenFabricacion.Terminada;
        TerminadaEn = ahora;
        Lotes = lotes ?? [];
        CosteComponentes = costeComponentes;
        OtrosCostes = otrosCostes is > 0m ? Redondeo.Dos(otrosCostes.Value) : null;
        return Resultado.Ok();
    }

    public Resultado Cancelar()
    {
        if (Estado is EstadoOrdenFabricacion.Terminada)
        {
            return Resultado.Fallo(Error.Conflicto("orden.terminada", "No se puede cancelar una orden terminada."));
        }

        Estado = EstadoOrdenFabricacion.Cancelada;
        return Resultado.Ok();
    }
}
