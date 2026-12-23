using AlxorCore.Nucleo.Aplicacion;
using AlxorCore.Nucleo.Resultados;
using AlxorCore.Nucleo.Tiempo;
using AlxorCore.Produccion.Dominio;

namespace AlxorCore.Produccion.Aplicacion;

// ---------------------------------------------------------------------------- DTOs
public sealed record ComponentePlanDto(Guid ComponenteId, string Nombre, decimal CantidadUnitaria, decimal CantidadTotal);

public sealed record OrdenFabricacionDto(Guid Id, int Ejercicio, int Numero, Guid ProductoId, string ProductoNombre,
    decimal Cantidad, Guid AlmacenId, DateOnly Fecha, string Estado, DateTimeOffset CreadoEn, DateTimeOffset? TerminadaEn,
    IReadOnlyList<ComponentePlanDto> Componentes, string NumeroCompleto, IReadOnlyList<LoteFabricado> Lotes)
{
    /// <summary>Lo que han costado los componentes que se gastaron al terminarla.</summary>
    public decimal? CosteComponentes { get; init; }

    public decimal? OtrosCostes { get; init; }

    /// <summary>A lo que ha salido cada unidad.</summary>
    public decimal? CosteUnitario { get; init; }

    public static OrdenFabricacionDto Desde(OrdenFabricacion o) => new(o.Id, o.Ejercicio, o.Numero, o.ProductoId, o.ProductoNombre,
        o.Cantidad, o.AlmacenId, o.Fecha, o.Estado.ToString(), o.CreadoEn, o.TerminadaEn,
        o.Componentes.Select(c => new ComponentePlanDto(c.ComponenteId, c.Nombre, c.CantidadUnitaria, c.CantidadTotal)).ToList(), o.NumeroCompleto, o.Lotes)
    {
        CosteComponentes = o.CosteComponentes, OtrosCostes = o.OtrosCostes, CosteUnitario = o.CosteUnitario,
    };
}

// ---------------------------------------------------------------------------- Puertos
public interface IRepositorioOrdenes
{
    void Agregar(OrdenFabricacion orden);
    Task<OrdenFabricacion?> ObtenerPorIdAsync(Guid id, CancellationToken ct = default);
    Task<IReadOnlyList<OrdenFabricacionDto>> ListarAsync(Guid empresaId, CancellationToken ct = default);
    Task<OrdenFabricacionDto?> ObtenerDtoAsync(Guid id, CancellationToken ct = default);
    Task<int> SiguienteNumeroAsync(Guid empresaId, int ejercicio, CancellationToken ct = default);
}

public interface IUnidadDeTrabajoProduccion : IUnidadDeTrabajo;

/// <summary>Lee la lista de materiales (escandallo) de un artículo del Catálogo para planificar la orden.</summary>
public interface IConsultaListaMateriales
{
    /// <summary>Devuelve nombre del artículo + sus componentes; null si el artículo no es compuesto o no existe.</summary>
    Task<(string Nombre, IReadOnlyList<(Guid ComponenteId, string Nombre, decimal Cantidad)> Componentes)?> ObtenerAsync(Guid productoId, CancellationToken ct = default);
}

/// <summary>Lo que se fabrica al terminar una orden.</summary>
/// <param name="Numero">Número de la orden: va en los movimientos y es el lote si no se indica otro.</param>
/// <param name="OrdenId">La orden, para llegar a ella desde el movimiento.</param>
/// <param name="OtrosCostes">Lo que ha costado además de los componentes, por toda la cantidad.</param>
public sealed record Fabricacion(Guid ProductoId, decimal Cantidad, Guid AlmacenId, DateOnly Fecha, string Numero, IReadOnlyList<LoteAFabricar> Lotes, Guid? OrdenId = null, decimal? OtrosCostes = null);

/// <summary>Lo que ha salido de una fabricación.</summary>
/// <param name="Lotes">Los lotes con los que ha entrado lo fabricado.</param>
/// <param name="CosteComponentes">Lo que han costado los componentes gastados.</param>
public sealed record Fabricado(IReadOnlyList<LoteFabricado> Lotes, decimal CosteComponentes);

/// <summary>Cómo se llevan los lotes del artículo que se fabrica.</summary>
/// <param name="Trazabilidad">Ninguna, Lote o Serie.</param>
public sealed record ReglasFabricado(string Trazabilidad, int? VidaUtilDias);

/// <summary>Ejecuta el montaje real en Inventario (consume componentes y produce el compuesto).</summary>
public interface IMontajeProduccion
{
    /// <summary>Consume los componentes y da entrada a lo fabricado, a lo que ha costado.</summary>
    Task<Resultado<Fabricado>> MontarAsync(Guid empresaId, Fabricacion fabricacion, CancellationToken ct = default);

    /// <summary>Lo que hay en el almacén de cada componente sin caducar, que es de donde saldrá.</summary>
    Task<IReadOnlyDictionary<Guid, decimal>> UtilizableAsync(Guid empresaId, Guid almacenId, IReadOnlyCollection<Guid> componentes, CancellationToken ct = default);

    Task<ReglasFabricado> ReglasAsync(Guid productoId, CancellationToken ct = default);

    /// <summary>Null si en ese almacén puede entrar lo que se fabrique.</summary>
    Task<Error?> AdmiteAsync(Guid almacenId, CancellationToken ct = default);
}

// ---------------------------------------------------------------------------- Comandos
/// <summary>Un lote de lo fabricado, o el número de serie de una unidad.</summary>
/// <param name="Cantidad">Null con un solo lote (todo lo fabricado) y con números de serie.</param>
/// <param name="Caducidad">Null = la que salga de la vida útil del artículo.</param>
public sealed record LoteAFabricar(string Codigo, decimal? Cantidad = null, DateOnly? Caducidad = null);

/// <param name="Fecha">Día en que se fabricó. Null = hoy.</param>
/// <param name="Lotes">Lotes de lo fabricado. Sin ninguno, un artículo por lote toma el número de la orden.</param>
/// <param name="OtrosCostes">Mano de obra, máquina o taller de fuera de toda la orden: encarece lo fabricado.</param>
public sealed record TerminarOrdenComando(DateOnly? Fecha = null, IReadOnlyList<LoteAFabricar>? Lotes = null, decimal? OtrosCostes = null);

public sealed record CrearOrdenComando(Guid ProductoId, decimal Cantidad, Guid AlmacenId, DateOnly? Fecha = null);

// ---------------------------------------------------------------------------- Casos de uso
public sealed class CrearOrden
{
    private readonly IRepositorioOrdenes _ordenes;
    private readonly IConsultaListaMateriales _listaMateriales;
    private readonly IMontajeProduccion _montaje;
    private readonly IUnidadDeTrabajoProduccion _unidad;
    private readonly IReloj _reloj;

    public CrearOrden(IRepositorioOrdenes ordenes, IConsultaListaMateriales listaMateriales, IMontajeProduccion montaje, IUnidadDeTrabajoProduccion unidad, IReloj reloj)
    {
        _montaje = montaje;
        _ordenes = ordenes; _listaMateriales = listaMateriales; _unidad = unidad; _reloj = reloj;
    }

    public async Task<Resultado<OrdenFabricacionDto>> EjecutarAsync(Guid empresaId, CrearOrdenComando comando, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(comando);
        if (comando.Cantidad <= 0m)
        {
            return Resultado.Fallo<OrdenFabricacionDto>(Error.Validacion("orden.cantidad", "La cantidad a fabricar debe ser mayor que cero."));
        }

        var bom = await _listaMateriales.ObtenerAsync(comando.ProductoId, ct).ConfigureAwait(false);
        if (bom is null)
        {
            return Resultado.Fallo<OrdenFabricacionDto>(Error.Validacion("orden.no_compuesto", "El artículo no existe o no tiene lista de materiales."));
        }

        if (await _montaje.AdmiteAsync(comando.AlmacenId, ct).ConfigureAwait(false) is { } noEntra)
        {
            return Resultado.Fallo<OrdenFabricacionDto>(noEntra);
        }

        var fecha = comando.Fecha ?? _reloj.Hoy;
        var numero = await _ordenes.SiguienteNumeroAsync(empresaId, fecha.Year, ct).ConfigureAwait(false);
        var orden = OrdenFabricacion.Crear(empresaId, numero, comando.ProductoId, bom.Value.Nombre, comando.Cantidad, comando.AlmacenId, fecha,
            bom.Value.Componentes.Select(c => (c.ComponenteId, c.Nombre, c.Cantidad)).ToList(), _reloj);
        if (orden.EsFallo)
        {
            return Resultado.Fallo<OrdenFabricacionDto>(orden.Error);
        }

        _ordenes.Agregar(orden.Valor);
        await _unidad.GuardarCambiosAsync(ct).ConfigureAwait(false);
        return Resultado.Ok(OrdenFabricacionDto.Desde(orden.Valor));
    }
}

public sealed class DecidirOrden
{
    private readonly IRepositorioOrdenes _ordenes;
    private readonly IMontajeProduccion _montaje;
    private readonly IUnidadDeTrabajoProduccion _unidad;
    private readonly IReloj _reloj;

    public DecidirOrden(IRepositorioOrdenes ordenes, IMontajeProduccion montaje, IUnidadDeTrabajoProduccion unidad, IReloj reloj)
    {
        _ordenes = ordenes; _montaje = montaje; _unidad = unidad; _reloj = reloj;
    }

    public Task<Resultado<OrdenFabricacionDto>> IniciarAsync(Guid empresaId, Guid id, CancellationToken ct = default)
        => CambiarAsync(id, o => o.Iniciar(), ct);

    public Task<Resultado<OrdenFabricacionDto>> CancelarAsync(Guid empresaId, Guid id, CancellationToken ct = default)
        => CambiarAsync(id, o => o.Cancelar(), ct);

    /// <summary>Termina la orden: consume componentes y produce el artículo (montaje), y marca la orden terminada.</summary>
    public async Task<Resultado<OrdenFabricacionDto>> TerminarAsync(Guid empresaId, Guid id, TerminarOrdenComando? comando = null, CancellationToken ct = default)
    {
        var fecha = comando?.Fecha ?? _reloj.Hoy;
        if (fecha > _reloj.Hoy)
        {
            return Resultado.Fallo<OrdenFabricacionDto>(Error.Validacion("orden.fecha_futura", "La fecha de fabricación no puede ser posterior a hoy."));
        }

        if (comando?.OtrosCostes < 0m)
        {
            return Resultado.Fallo<OrdenFabricacionDto>(Error.Validacion("orden.otros_costes", "Los otros costes no pueden ser negativos."));
        }

        var orden = await _ordenes.ObtenerPorIdAsync(id, ct).ConfigureAwait(false);
        if (orden is null)
        {
            return Resultado.Fallo<OrdenFabricacionDto>(Error.NoEncontrado("orden.no_encontrada", "No se encontró la orden."));
        }

        if (orden.Estado is EstadoOrdenFabricacion.Terminada)
        {
            return Resultado.Fallo<OrdenFabricacionDto>(Error.Conflicto("orden.ya_terminada", "La orden ya está terminada."));
        }

        if (orden.Estado is EstadoOrdenFabricacion.Cancelada)
        {
            return Resultado.Fallo<OrdenFabricacionDto>(Error.Conflicto("orden.cancelada", "No se puede terminar una orden cancelada."));
        }

        var montaje = await _montaje.MontarAsync(empresaId,
            new Fabricacion(orden.ProductoId, orden.Cantidad, orden.AlmacenId, fecha, orden.NumeroCompleto, comando?.Lotes ?? [], orden.Id, comando?.OtrosCostes), ct).ConfigureAwait(false);
        if (montaje.EsFallo)
        {
            return Resultado.Fallo<OrdenFabricacionDto>(montaje.Error);
        }

        var terminar = orden.Terminar(_reloj.AhoraUtc, montaje.Valor.Lotes, montaje.Valor.CosteComponentes, comando?.OtrosCostes);
        if (terminar.EsFallo)
        {
            return Resultado.Fallo<OrdenFabricacionDto>(terminar.Error);
        }

        await _unidad.GuardarCambiosAsync(ct).ConfigureAwait(false);
        return Resultado.Ok(OrdenFabricacionDto.Desde(orden));
    }

    private async Task<Resultado<OrdenFabricacionDto>> CambiarAsync(Guid id, Func<OrdenFabricacion, Resultado> accion, CancellationToken ct)
    {
        var orden = await _ordenes.ObtenerPorIdAsync(id, ct).ConfigureAwait(false);
        if (orden is null)
        {
            return Resultado.Fallo<OrdenFabricacionDto>(Error.NoEncontrado("orden.no_encontrada", "No se encontró la orden."));
        }

        var r = accion(orden);
        if (r.EsFallo)
        {
            return Resultado.Fallo<OrdenFabricacionDto>(r.Error);
        }

        await _unidad.GuardarCambiosAsync(ct).ConfigureAwait(false);
        return Resultado.Ok(OrdenFabricacionDto.Desde(orden));
    }
}

public sealed class ListarOrdenes
{
    private readonly IRepositorioOrdenes _ordenes;
    public ListarOrdenes(IRepositorioOrdenes ordenes) => _ordenes = ordenes;
    public Task<IReadOnlyList<OrdenFabricacionDto>> EjecutarAsync(Guid empresaId, CancellationToken ct = default) => _ordenes.ListarAsync(empresaId, ct);
}

public sealed class ObtenerOrden
{
    private readonly IRepositorioOrdenes _ordenes;
    public ObtenerOrden(IRepositorioOrdenes ordenes) => _ordenes = ordenes;
    public Task<OrdenFabricacionDto?> EjecutarAsync(Guid id, CancellationToken ct = default) => _ordenes.ObtenerDtoAsync(id, ct);
}
