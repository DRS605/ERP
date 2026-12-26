using AlxorCore.Nucleo.Resultados;

namespace AlxorCore.Nucleo.Aplicacion;

/// <summary>
/// Dice si un registro maestro (cliente, proveedor…) ya se ha usado en algún documento de cualquier empresa del
/// grupo. Los módulos se referencian entre sí por identificador, sin claves foráneas entre esquemas, así que ningún
/// módulo puede saberlo solo: lo implementa la API sobre el mapa de referencias de la base de datos.
/// </summary>
public interface IComprobadorUso
{
    /// <summary>Descripción del primer uso encontrado («facturas», «pedidos de compra»…) o null si no se ha usado.</summary>
    Task<string?> BuscarUsoAsync(string tipoRegistro, Guid id, CancellationToken ct = default);

    /// <summary>
    /// Tras eliminar un tercero sin uso, suelta lo que otros módulos guardan de él sin que sea uso: su subcuenta
    /// contable sin apuntes deja de estar ligada a él (se queda en el plan) en todas las empresas del grupo.
    /// </summary>
    Task SoltarTerceroAsync(Guid terceroId, CancellationToken ct = default);

    /// <summary>
    /// Tras eliminar un artículo o una familia sin uso, quita lo que el almacén de cada empresa del grupo tenía puesto para él:
    /// sus ubicaciones por defecto.
    /// </summary>
    Task SoltarArticuloAsync(Guid articuloOFamiliaId, CancellationToken ct = default);
}

/// <summary>Tipos de registro maestro que se pueden eliminar o dar de baja.</summary>
public static class TiposRegistro
{
    public const string Cliente = "cliente";
    public const string Proveedor = "proveedor";
    public const string Comercial = "comercial";
    public const string Transportista = "transportista";
    public const string Agricultor = "agricultor";
    public const string Articulo = "articulo";
    public const string Familia = "familia";
    public const string Tarifa = "tarifa";
    public const string Almacen = "almacen";
    public const string Ubicacion = "ubicacion";
    public const string MotivoAlmacen = "motivo_almacen";
    public const string MotivoIncidencia = "motivo_incidencia";
    public const string CuentaBancaria = "cuenta_bancaria";
}

/// <summary>Reglas comunes para eliminar un maestro: solo si no se ha usado; si se ha usado, se da de baja.</summary>
public static class Bajas
{
    /// <summary>Código de error (sufijo) que la interfaz reconoce para ofrecer la baja en lugar del borrado.</summary>
    public const string SufijoEnUso = ".en_uso";

    public static Error EnUso(string prefijo, string nombre, string uso) =>
        Error.Conflicto(prefijo + SufijoEnUso,
            $"No se puede eliminar {nombre} porque ya tiene {uso}. Puedes {(nombre.StartsWith("la ", StringComparison.Ordinal) ? "darla" : "darlo")} de baja: dejará de ofrecerse en los documentos nuevos y se conserva su histórico.");
}

/// <summary>Resultado de eliminar, dar de baja o reactivar un maestro.</summary>
public sealed record BajaDto(Guid Id, bool Eliminado, bool Activo);
