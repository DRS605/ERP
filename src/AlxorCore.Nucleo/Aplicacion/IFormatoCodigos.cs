namespace AlxorCore.Nucleo.Aplicacion;

/// <summary>
/// Puerto: aplica el parámetro de codificación del grupo (longitud fija con relleno de ceros) a un número
/// correlativo de código. Lo publica Organización a partir de sus parámetros y lo consume Terceros al
/// generar el siguiente código de cliente, proveedor o agricultor. Si no hay parámetro, devuelve el
/// número sin relleno.
/// </summary>
public interface IFormatoCodigos
{
    /// <summary>Formatea el número correlativo según la longitud configurada para la entidad en el grupo.</summary>
    Task<string> FormatearAsync(Guid grupoId, string entidad, long numero, CancellationToken ct = default);
}
