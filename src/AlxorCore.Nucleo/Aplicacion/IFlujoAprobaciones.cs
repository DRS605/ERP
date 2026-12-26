namespace AlxorCore.Nucleo.Aplicacion;

/// <summary>Lo que decide si un documento necesita aprobación, y de quién.</summary>
/// <param name="Tipo">El código con el que lo conoce su módulo: «Factura», «Gasto», «Pedido»…</param>
/// <param name="Importe">En euros.</param>
/// <param name="CentroCosteId">El de su cabecera: puede tener su propia regla.</param>
public sealed record DocumentoPorAprobar(string Tipo, decimal Importe, Guid? CentroCosteId = null);

/// <summary>
/// Puerto transversal del flujo de aprobaciones. Permite a otros módulos (Facturación, Gastos,
/// Compras…) preguntar si una operación supera el umbral que exige aprobación y, en su caso, abrir
/// una solicitud. Lo implementa el módulo Aprobaciones.
/// </summary>
public interface IFlujoAprobaciones
{
    /// <summary>¿El documento requiere aprobación según las reglas de la empresa?</summary>
    Task<bool> RequiereAprobacionAsync(Guid empresaId, DocumentoPorAprobar documento, CancellationToken ct = default);

    /// <summary>Abre su solicitud de aprobación, con las firmas que pide la regla, y avisa a quien toca firmar.</summary>
    Task AbrirSolicitudAsync(Guid empresaId, DocumentoPorAprobar documento, Guid documentoId, string referencia, Guid solicitanteUsuarioId, CancellationToken ct = default);

    /// <summary>La solicitud que tuviera abierta un documento ya no vale: ha cambiado o se ha cancelado.</summary>
    Task AnularSolicitudAsync(Guid empresaId, string tipoDocumento, Guid documentoId, CancellationToken ct = default);
}
