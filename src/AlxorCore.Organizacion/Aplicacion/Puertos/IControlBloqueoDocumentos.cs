using AlxorCore.Organizacion.Dominio;

namespace AlxorCore.Organizacion.Aplicacion.Puertos;

/// <summary>
/// Puerto: comprueba el <b>bloqueo de periodo</b> por tipo de documento. Lo publica Organización a partir de
/// sus bloqueos y lo consumen los módulos que emiten documentos (Facturación…) antes de crearlos, para
/// impedir documentos con fecha dentro de un periodo cerrado. Sin bloqueo configurado, permite cualquier fecha.
/// </summary>
public interface IControlBloqueoDocumentos
{
    /// <summary>¿Se permite un documento de ese tipo y empresa con esa fecha?</summary>
    Task<bool> PermiteAsync(Guid empresaId, TipoDocumento tipo, DateOnly fecha, CancellationToken ct = default);
}
