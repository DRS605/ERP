using AlxorCore.Catalogo.Dominio;
using AlxorCore.Gastos.Aplicacion;
using AlxorCore.Gastos.Dominio;
using AlxorCore.Nucleo.Aplicacion;

namespace AlxorCore.Informes.Aplicacion;

/// <summary>
/// Reconoce los gastos en los que se pagó la <b>compensación a tanto alzado del REAGP</b> (art. 130 LIVA) en lugar de IVA:
/// los de un código del catálogo de IVA de la empresa de la clase «compensación agraria» (REAGP12, REAGP105… aunque se
/// haya desactivado después) y los que tienen recibo de compensación. Esa compensación es deducible, pero se declara aparte
/// del IVA soportado: casilla 42 del 303, casillas 60 y 61 del 390, tipo F6 con clave 02 en el SII y columna propia en el
/// libro de recibidas.
/// </summary>
public sealed class CompensacionesReagp
{
    private readonly IReadOnlySet<string> _codigos;

    private CompensacionesReagp(IReadOnlySet<string> codigos) => _codigos = codigos;

    /// <summary>Con los códigos de compensación del catálogo de la empresa; sin catálogo, los del catálogo estándar.</summary>
    public static async Task<CompensacionesReagp> CargarAsync(Guid empresaId, IConsultaUsoIva? usoIva, CancellationToken ct = default) =>
        usoIva is null
            ? Estandar
            : new CompensacionesReagp(await usoIva.CodigosAsync(empresaId, UsoCodigoIva.CompensacionAgraria, ct).ConfigureAwait(false));

    /// <summary>Con los códigos indicados (para pruebas y cálculos sin catálogo).</summary>
    public static CompensacionesReagp De(IEnumerable<string> codigos) =>
        new(codigos.ToHashSet(StringComparer.OrdinalIgnoreCase));

    /// <summary>Los códigos de compensación del catálogo estándar (REAGP12 y REAGP105).</summary>
    public static CompensacionesReagp Estandar { get; } =
        De(TipoIva.Predeterminados.Where(p => p.Clase == ClaseIva.AgriculturaCompensacion).Select(p => p.Codigo));

    /// <summary>¿En este gasto se pagó la compensación del REAGP (su «cuota» es la compensación, no IVA)?</summary>
    public bool Es(GastoDto gasto)
    {
        ArgumentNullException.ThrowIfNull(gasto);
        return gasto.DocumentoExpedido == nameof(DocumentoExpedido.ReciboCompensacion) || _codigos.Contains(gasto.CodigoIva);
    }

    /// <summary>¿Es la compensación del REAGP lo que lleva ese impuesto del gasto?</summary>
    public bool Es(GastoDto gasto, DesgloseGasto fila)
    {
        ArgumentNullException.ThrowIfNull(gasto);
        ArgumentNullException.ThrowIfNull(fila);
        return gasto.DocumentoExpedido == nameof(DocumentoExpedido.ReciboCompensacion) || _codigos.Contains(fila.CodigoIva);
    }
}
