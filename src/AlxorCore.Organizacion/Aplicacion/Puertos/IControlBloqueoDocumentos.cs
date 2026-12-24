using System.Globalization;
using AlxorCore.Nucleo.Resultados;
using AlxorCore.Organizacion.Dominio;

namespace AlxorCore.Organizacion.Aplicacion.Puertos;

/// <summary>Hasta qué día está cerrado el periodo para cada tipo de documento. Lo publica Organización y lo miran los módulos antes de hacer, cambiar o anular uno.</summary>
public interface IControlBloqueoDocumentos
{
    /// <summary>El último día cerrado para esos documentos. Null = no hay ninguno.</summary>
    Task<DateOnly?> CerradoHastaAsync(Guid empresaId, TipoDocumento tipo, CancellationToken ct = default);
}

/// <summary>Lo que no deja hacer un periodo cerrado, dicho siempre igual.</summary>
public static class CierreDePeriodo
{
    /// <summary>Si no se puede hacer un documento con esa fecha, por qué.</summary>
    /// <param name="codigo">El del documento: «factura», «albaranventa»…</param>
    public static async Task<Error?> NoAdmiteAsync(this IControlBloqueoDocumentos control, Guid empresaId, TipoDocumento tipo, DateOnly fecha, string codigo, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(control);
        return await control.CerradoHastaAsync(empresaId, tipo, ct).ConfigureAwait(false) is { } cerrado && fecha <= cerrado
            ? Error.Validacion($"{codigo}.periodo_bloqueado", $"El periodo está cerrado hasta el {Dia(cerrado)} para {DocumentosDeSerie.De(tipo).EnPlural}: tiene que llevar una fecha posterior.")
            : null;
    }

    /// <summary>Si un documento que ya existe no se puede cambiar o anular, por qué.</summary>
    /// <param name="cual">«La factura FA2026/000012».</param>
    /// <param name="queHacer">Lo que sí se puede hacer.</param>
    public static async Task<Error?> NoDejaTocarAsync(this IControlBloqueoDocumentos control, Guid empresaId, TipoDocumento tipo, DateOnly fecha, string codigo, string cual, string queHacer,
        CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(control);
        return await control.CerradoHastaAsync(empresaId, tipo, ct).ConfigureAwait(false) is { } cerrado && fecha <= cerrado
            ? Error.Conflicto($"{codigo}.periodo_bloqueado", $"{cual} es del {Dia(fecha)} y el periodo está cerrado hasta el {Dia(cerrado)}: {queHacer}.")
            : null;
    }

    private static string Dia(DateOnly dia) => dia.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture);
}
