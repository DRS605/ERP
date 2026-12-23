using AlxorCore.Contabilidad.Dominio.Plastico;
using AlxorCore.Nucleo.Aplicacion;

namespace AlxorCore.Contabilidad.Aplicacion.Plastico;

/// <summary>Una declaración presentada, sin su libro.</summary>
/// <param name="AFavor">Lo que queda por compensar de ella.</param>
/// <param name="Caduca">Hasta cuándo se puede compensar.</param>
public sealed record LiquidacionPlasticoDto(Guid Id, ActividadPlastico Actividad, int Ejercicio, string Periodo, DateOnly Desde, DateOnly Hasta, string Cip, DateOnly Fecha,
    decimal Kg, decimal KgNoReciclado, decimal Tipo, decimal Cuota, decimal Deduccion, decimal Compensacion, decimal Resultado, DestinoPlastico Destino, string? Justificante, string? Nrc,
    string? Iban, EstadoLiquidacionPlastico Estado, Guid? AsientoId, int? AsientoNumero, DateOnly? FechaPago, int? PagoNumero, decimal AFavor, DateOnly? Caduca,
    IReadOnlyList<CompensacionPlastico> Compensaciones);

/// <summary>Los datos de la empresa en el impuesto, con la oficina que dio cada CIP.</summary>
public sealed record ConfiguracionPlasticoDto(string? CipFabricante, string? CipAdquirente, bool Mensual, string? ContactoNombre, string? ContactoTelefono, string? ContactoEmail,
    string? OficinaFabricante, string? OficinaAdquirente);

/// <summary>Una línea del asiento que se propone al presentar.</summary>
public sealed record LineaAsientoPlastico(string Cuenta, string Nombre, decimal Debe, decimal Haber, string? Concepto);

/// <summary>Lo que se apuntaría en el diario al presentar.</summary>
/// <param name="Impedimento">Por qué no se puede contabilizar; null si se puede.</param>
/// <param name="EnFacturas">Fabricante: lo que las facturas del periodo dejaron en la 4755.</param>
public sealed record AsientoPropuestoPlastico(IReadOnlyList<LineaAsientoPlastico> Lineas, string? Impedimento, decimal? EnFacturas);

/// <summary>Un periodo de una declaración: sus casillas, su libro y lo que hay que mirar antes de presentarla.</summary>
/// <param name="Casillas">Si está presentada, las que se presentaron.</param>
/// <param name="Presentada">La presentación de ese periodo, si ya está.</param>
/// <param name="Cambios">Lo que ha cambiado desde que se presentó.</param>
/// <param name="AFavor">Lo que queda por compensar de declaraciones anteriores.</param>
/// <param name="Impedimento">Por qué no se puede presentar todavía.</param>
public sealed record PeriodoPlasticoDto(ActividadPlastico Actividad, int Ejercicio, string Periodo, bool Mensual, DateOnly Desde, DateOnly Hasta, DateOnly FinPlazo, DateOnly? FinDomiciliacion,
    DateOnly? FinPlazoLibro, string? Cip, CasillasPlastico Casillas, IReadOnlyList<DestinoPlastico> Destinos, IReadOnlyList<CompensacionPlastico> Compensaciones, decimal AFavor,
    IReadOnlyList<AsientoPlastico> Libro, IReadOnlyList<AsientoPlastico> SinEfecto, IReadOnlyList<CuadrePlastico> Cuadre, IReadOnlyList<RectificacionPlastico> PorRevisar,
    IReadOnlyList<OperacionPlastico> Propuestas, IReadOnlyList<string> Avisos, LiquidacionPlasticoDto? Presentada, string? Cambios, string? Impedimento, AsientoPropuestoPlastico? Asiento);

/// <summary>Lo que se pide al presentar.</summary>
/// <param name="Contabilizar">Hace el asiento, con la fecha del último día del periodo si no se da otra.</param>
public sealed record PresentarPlastico(ActividadPlastico Actividad, int Ejercicio, string? Periodo, DateOnly Fecha, DestinoPlastico Destino, string? Justificante, string? Nrc, string? Iban,
    bool Contabilizar = false, DateOnly? FechaAsiento = null);

public interface IRepositorioPlastico
{
    /// <summary>Los datos del impuesto de la empresa, con seguimiento. Null si nunca se han puesto.</summary>
    Task<ConfiguracionPlastico?> ConfiguracionAsync(Guid empresaId, CancellationToken ct = default);

    void Agregar(ConfiguracionPlastico configuracion);

    /// <summary>Los apuntes a mano de una declaración hasta esa fecha.</summary>
    Task<IReadOnlyList<ApuntePlastico>> ApuntesAsync(Guid empresaId, ActividadPlastico actividad, DateOnly hasta, CancellationToken ct = default);

    Task<ApuntePlastico?> ApunteAsync(Guid empresaId, Guid id, CancellationToken ct = default);

    void Agregar(ApuntePlastico apunte);

    void Quitar(ApuntePlastico apunte);

    void Agregar(LiquidacionPlastico liquidacion);

    /// <summary>Una presentación con su libro.</summary>
    Task<LiquidacionPlastico?> LiquidacionAsync(Guid empresaId, Guid id, CancellationToken ct = default);

    /// <summary>Las presentadas de una declaración, de la más antigua a la más reciente, con lo que queda por compensar de cada una.</summary>
    Task<IReadOnlyList<LiquidacionPlasticoDto>> LiquidacionesAsync(Guid empresaId, ActividadPlastico actividad, bool conAnuladas = false, CancellationToken ct = default);
}
