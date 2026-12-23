using AlxorCore.Nucleo.Comun;
using AlxorCore.Nucleo.Resultados;

namespace AlxorCore.Nucleo.Aplicacion;

/// <summary>
/// Puerto de lectura de almacenes. Lo implementa el módulo Inventario y lo consume Facturación para saber si se puede servir de un
/// almacén y congelar su nombre en el documento, sin depender del módulo de Inventario.
/// </summary>
public interface IConsultaAlmacenes
{
    /// <summary>Nombre de un almacén de la empresa o compartido con ella, o <c>null</c> si no existe.</summary>
    Task<string?> NombreAsync(Guid almacenId, CancellationToken ct = default);

    /// <summary>Dónde está, o <c>null</c> si su ficha no lo dice.</summary>
    Task<Direccion?> DireccionAsync(Guid almacenId, CancellationToken ct = default);

    /// <summary>El nombre del almacén, si ahora se puede servir de él a un cliente; si no, por qué no.</summary>
    Task<Resultado<string>> ParaServirAsync(Guid almacenId, CancellationToken ct = default);
}
