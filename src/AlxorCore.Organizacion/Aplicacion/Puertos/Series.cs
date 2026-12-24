using AlxorCore.Nucleo.Aplicacion;
using AlxorCore.Nucleo.Resultados;
using AlxorCore.Organizacion.Dominio;

namespace AlxorCore.Organizacion.Aplicacion.Puertos;

/// <summary>Repositorio de series de numeración.</summary>
public interface IRepositorioSeries
{
    void Agregar(SerieNumeracion serie);

    void Eliminar(SerieNumeracion serie);

    Task<SerieNumeracion?> ObtenerAsync(Guid id, CancellationToken ct = default);

    Task<IReadOnlyList<SerieNumeracion>> ListarAsync(Guid empresaId, CancellationToken ct = default);
}

/// <summary>Repositorio de las series asignadas a la empresa, a un cliente, a un proveedor o a un centro.</summary>
public interface IRepositorioAsignacionesSerie
{
    void Agregar(AsignacionSerie asignacion);

    Task<AsignacionSerie?> ObtenerAsync(Guid id, CancellationToken ct = default);

    void Eliminar(AsignacionSerie asignacion);

    Task<IReadOnlyList<AsignacionSerie>> ListarAsync(Guid empresaId, CancellationToken ct = default);

    /// <summary>La general de la empresa para ese documento y las de quien se dice.</summary>
    Task<IReadOnlyList<AsignacionSerie>> DeAsync(Guid empresaId, TipoDocumento tipo, IReadOnlyCollection<Guid> quienes, CancellationToken ct = default);
}

/// <summary>Una serie que se puede elegir.</summary>
public sealed record SerieParaElegir(string Prefijo, string Nombre);

/// <summary>Con qué se puede numerar un documento.</summary>
/// <param name="PorDefecto">El prefijo de la que se usa si no se elige otra: la del cliente o proveedor, la del centro o la general. Null si no hay ninguna.</param>
public sealed record SeriesParaElegir(string? PorDefecto, IReadOnlyList<SerieParaElegir> Series);

/// <summary>Con qué serie se numera un documento. La usan todos los módulos que numeran.</summary>
public interface IResolverSerie
{
    /// <summary>
    /// La serie que se ha pedido, que tiene que ser de ese documento y estar activa. Si no se pide ninguna, la del cliente o proveedor; si no tiene, la del
    /// centro, y si tampoco, la general de la empresa.
    /// </summary>
    /// <param name="ejercicio">El año de la fecha del documento.</param>
    /// <param name="pedida">El prefijo de la que se ha elegido, o de la que tiene la caja.</param>
    Task<Resultado<NumeracionSerie>> ParaAsync(Guid empresaId, TipoDocumento tipo, int ejercicio, string? pedida = null, Guid? terceroId = null, Guid? centroId = null,
        CancellationToken ct = default);

    /// <summary>Las que se pueden elegir al hacer uno de esos documentos, y con cuál se numera si no se elige.</summary>
    Task<SeriesParaElegir> ParaElegirAsync(Guid empresaId, TipoDocumento tipo, Guid? terceroId = null, Guid? centroId = null, CancellationToken ct = default);

    /// <summary>La serie con ese prefijo, que se crea si no la hay. Falla si es de otros documentos o está de baja.</summary>
    Task<Resultado<SerieNumeracion>> AsegurarAsync(Guid empresaId, TipoDocumento tipo, string prefijo, CancellationToken ct = default);
}

/// <summary>Los números que ha dado una serie un año.</summary>
/// <param name="Tipo">El que lleva la cuenta (<see cref="DocumentoDeSerie.Contador"/>): los tickets y las rectificativas salen como facturas.</param>
/// <param name="Prefijo">Vacío en los documentos sin serie.</param>
/// <param name="Documentos">Cuántos hay.</param>
/// <param name="Distintos">Cuántos números distintos llevan. Son menos si alguno se repite.</param>
public sealed record UsoDeNumeros(TipoDocumento Tipo, string Prefijo, int Ejercicio, long Primero, long Ultimo, int Documentos, int Distintos, DateOnly UltimaFecha);

/// <summary>Un número que lleva un documento.</summary>
public sealed record NumeroUsado(long Numero, DateOnly Fecha);

/// <summary>Los números de los documentos de un módulo. Lo cumple cada módulo que numera.</summary>
public interface INumerosUsados
{
    Task<IReadOnlyList<UsoDeNumeros>> ResumenAsync(Guid empresaId, CancellationToken ct = default);

    /// <summary>Los de una serie y un año, en cualquier orden. Null si esos documentos no son de este módulo.</summary>
    /// <param name="contador">El que lleva la cuenta (<see cref="DocumentoDeSerie.Contador"/>).</param>
    Task<IReadOnlyList<NumeroUsado>?> NumerosAsync(Guid empresaId, TipoDocumento contador, string prefijo, int ejercicio, CancellationToken ct = default);
}

/// <summary>Algo que tiene puesta una serie: una caja, una factura periódica.</summary>
/// <param name="Que">«Caja».</param>
public sealed record UsoDeSerie(string Que, string Nombre);

/// <summary>Quién tiene puesta una serie fuera de las asignaciones.</summary>
public interface IUsosDeSerie
{
    Task<IReadOnlyList<UsoDeSerie>> DeAsync(Guid empresaId, TipoDocumento tipo, string prefijo, CancellationToken ct = default);
}
