namespace AlxorCore.Nucleo.Aplicacion;

/// <summary>
/// Puerto de lectura de almacenes (nombre por id). Lo implementa el módulo Inventario y lo consume
/// Facturación al emitir, para congelar el nombre del almacén de salida en la factura sin depender del
/// módulo de Inventario.
/// </summary>
public interface IConsultaAlmacenes
{
    /// <summary>Nombre del almacén de la empresa, o <c>null</c> si no existe.</summary>
    Task<string?> NombreAsync(Guid empresaId, Guid almacenId, CancellationToken ct = default);
}
