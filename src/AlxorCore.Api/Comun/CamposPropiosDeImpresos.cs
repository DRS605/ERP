using System.Globalization;
using AlxorCore.Documentos.Disenos;
using AlxorCore.Nucleo.Formulas;
using AlxorCore.Personalizacion.Aplicacion;
using AlxorCore.Personalizacion.Dominio;

namespace AlxorCore.Api.Comun;

/// <summary>Los campos personalizados de la empresa que se pueden imprimir: los de la factura, los de su cliente o su proveedor y los de sus artículos.</summary>
internal sealed class CamposPropiosDeImpresos(IRepositorioPersonalizacion personalizacion) : ICamposPropios
{
    private static readonly string[] Entidades = ["factura", "cliente", "proveedor", "articulo"];

    public async Task<IReadOnlyList<CampoPropio>> ListarAsync(Guid empresaId, CancellationToken ct = default) =>
        (await personalizacion.ListarCamposAsync(empresaId, null, soloActivos: true, ct).ConfigureAwait(false)).Where(c => Entidades.Contains(c.Entidad))
            .OrderBy(c => Array.IndexOf(Entidades, c.Entidad)).ThenBy(c => c.Orden).ThenBy(c => c.Etiqueta, StringComparer.CurrentCultureIgnoreCase)
            .Select(c => new CampoPropio(c.Entidad, c.Clave, c.Etiqueta, FormatoDe(c.Tipo))).ToList();

    public async Task<IReadOnlyDictionary<Guid, IReadOnlyDictionary<string, object?>>> ValoresAsync(Guid empresaId, IReadOnlyCollection<Guid> fichas, CancellationToken ct = default)
    {
        var campos = (await personalizacion.ListarCamposAsync(empresaId, null, soloActivos: true, ct).ConfigureAwait(false)).ToDictionary(c => c.Id);
        return (await personalizacion.ListarValoresAsync(empresaId, fichas, ct).ConfigureAwait(false)).Where(v => campos.ContainsKey(v.CampoId)).GroupBy(v => v.EntidadId)
            .ToDictionary(g => g.Key, g => (IReadOnlyDictionary<string, object?>)g.ToDictionary(v => campos[v.CampoId].Clave, v => Valor(campos[v.CampoId].Tipo, v.Valor), StringComparer.OrdinalIgnoreCase));
    }

    private static FormatoValor FormatoDe(TipoCampo tipo) => tipo switch
    {
        TipoCampo.Numero => FormatoValor.Numero,
        TipoCampo.Fecha => FormatoValor.Fecha,
        TipoCampo.Booleano => FormatoValor.Logico,
        _ => FormatoValor.Texto,
    };

    /// <summary>Se guardan como texto. Uno que no se entienda, porque el campo haya cambiado de tipo, sale vacío.</summary>
    private static object? Valor(TipoCampo tipo, string? guardado) => string.IsNullOrWhiteSpace(guardado) ? null : tipo switch
    {
        TipoCampo.Numero => decimal.TryParse(guardado, NumberStyles.Number, CultureInfo.InvariantCulture, out var n) ? n : null,
        TipoCampo.Fecha => DateOnly.TryParseExact(guardado, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var f) ? f : null,
        TipoCampo.Booleano => bool.TryParse(guardado, out var b) ? b : null,
        _ => guardado,
    };
}
