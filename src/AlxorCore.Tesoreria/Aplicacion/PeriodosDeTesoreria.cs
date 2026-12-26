using AlxorCore.Nucleo.Resultados;
using AlxorCore.Organizacion.Aplicacion.Puertos;
using AlxorCore.Organizacion.Dominio;
using AlxorCore.Tesoreria.Dominio;

namespace AlxorCore.Tesoreria.Aplicacion;

/// <summary>El cierre de periodo de los cobros y los pagos de un documento.</summary>
internal static class PeriodosDeTesoreria
{
    public static Task<Error?> NoAdmiteMovimientoAsync(this IControlBloqueoDocumentos periodos, Guid empresaId, SentidoMovimiento sentido, DateOnly fecha, CancellationToken ct) =>
        periodos.NoAdmiteAsync(empresaId, De(sentido), fecha, "movimiento", ct);

    /// <summary>Si no se puede deshacer uno que ya se ha registrado, por qué. Las compensaciones no mueven dinero: no se cierran.</summary>
    public static Task<Error?> NoDejaTocarMovimientoAsync(this IControlBloqueoDocumentos periodos, Movimiento m, CancellationToken ct) => m.CompensacionId is not null ? Task.FromResult<Error?>(null)
        : periodos.NoDejaTocarAsync(m.EmpresaId, De(m.Sentido), m.Fecha, "movimiento", m.Sentido == SentidoMovimiento.Pago ? "El pago" : "El cobro", "abre el periodo para deshacerlo", ct);

    private static TipoDocumento De(SentidoMovimiento sentido) => sentido == SentidoMovimiento.Pago ? TipoDocumento.Pago : TipoDocumento.Cobro;
}
