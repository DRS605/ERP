using AlxorCore.Contabilidad.Dominio;

namespace AlxorCore.Contabilidad.Aplicacion;

/// <param name="Nombre">El de la cuenta. Null si ya no está en el plan.</param>
public sealed record ApunteDeDocumentoDto(string Cuenta, string? Nombre, string? Concepto, decimal Debe, decimal Haber);

/// <summary>Cómo está un documento en la contabilidad.</summary>
/// <param name="Estado">Un <see cref="EstadoContabilizacion"/>. Null = no ha llegado: la empresa no lleva la contabilidad, o el documento no se contabiliza.</param>
/// <param name="Motivo">Por qué no se ha podido contabilizar todavía.</param>
/// <param name="AsientoId">Null = sin asiento.</param>
/// <param name="Numero">El del asiento, en su ejercicio.</param>
public sealed record AsientoDeDocumentoDto(string? Estado, string? Motivo, Guid? AsientoId, int? Numero, DateOnly? Fecha, string? Concepto, IReadOnlyList<ApunteDeDocumentoDto> Apuntes)
{
    /// <summary>El de un documento que no ha llegado a la contabilidad.</summary>
    public static readonly AsientoDeDocumentoDto Ninguno = new(null, null, null, null, null, null, []);
}

/// <summary>El asiento de un documento de otro módulo, para verlo desde su ficha.</summary>
public sealed class ObtenerAsientoDeDocumento
{
    private readonly IRepositorioDocumentosPendientes _documentos;
    private readonly IRepositorioAsientos _asientos;
    private readonly IRepositorioCuentas _cuentas;

    public ObtenerAsientoDeDocumento(IRepositorioDocumentosPendientes documentos, IRepositorioAsientos asientos, IRepositorioCuentas cuentas) => (_documentos, _asientos, _cuentas) = (documentos, asientos, cuentas);

    /// <param name="origenTipo">El tipo con el que su módulo lo manda a contabilizar.</param>
    /// <param name="origenId">El identificador con el que lo manda.</param>
    public async Task<AsientoDeDocumentoDto> EjecutarAsync(Guid empresaId, string origenTipo, Guid origenId, CancellationToken ct = default)
    {
        if (await _documentos.ObtenerPorOrigenAsync(empresaId, origenTipo, origenId, ct).ConfigureAwait(false) is not { } documento)
        {
            return AsientoDeDocumentoDto.Ninguno;
        }

        var asiento = documento.AsientoId is { } id ? await _asientos.ObtenerAsync(id, ct).ConfigureAwait(false) : null;
        if (asiento is null)
        {
            return new AsientoDeDocumentoDto(documento.Estado.ToString(), documento.UltimoError, null, null, null, null, []);
        }

        var nombres = (await _cuentas.ListarAsync(empresaId, ct).ConfigureAwait(false)).ToLookup(c => c.Codigo, c => c.Nombre, StringComparer.Ordinal);
        return new AsientoDeDocumentoDto(documento.Estado.ToString(), null, asiento.Id, asiento.Numero, asiento.Fecha, asiento.Concepto,
            asiento.Apuntes.Select(a => new ApunteDeDocumentoDto(a.CuentaCodigo, nombres[a.CuentaCodigo].FirstOrDefault(), a.Concepto, a.Debe, a.Haber)).ToList());
    }
}
