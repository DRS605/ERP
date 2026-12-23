using AlxorCore.Inventario.Dominio;
using AlxorCore.Nucleo.Aplicacion;
using AlxorCore.Nucleo.Resultados;

namespace AlxorCore.Inventario.Aplicacion;

/// <param name="AlmacenId">Null = en todos.</param>
/// <param name="Compensar">Descontar antes lo que falta de lo que hay del mismo artículo en otros sitios o lotes de ese almacén.</param>
public sealed record PrepararNegativos(Guid? AlmacenId = null, bool Compensar = true);

/// <summary>Un borrador preparado para dejar a cero lo que está en negativo en un almacén.</summary>
/// <param name="Negativos">En cuántos sitios faltaba.</param>
public sealed record NegativosPreparados(Guid DocumentoId, Guid AlmacenId, string Almacen, int Negativos, int Lineas);

/// <summary>
/// Las existencias en negativo salen de servir lo que el programa no tenía: casi siempre una entrada sin apuntar, o una venta sin decir de qué
/// lote. Prepara por almacén un borrador de regularización que las deja a cero, para revisarlo y registrarlo.
/// </summary>
public sealed class ExistenciasNegativas
{
    /// <summary>Lo que lleva de referencia el borrador: al prepararlos otra vez, se rehace en lugar de hacer otro.</summary>
    public const string Referencia = "Existencias en negativo";

    private readonly IRepositorioExistencias _existencias;
    private readonly IRepositorioAlmacenes _almacenes;
    private readonly IRepositorioLotes _lotes;
    private readonly IRepositorioDocumentosAlmacen _documentos;
    private readonly GestionDocumentosAlmacen _gestion;
    private readonly GestionMotivosAlmacen _habituales;

    public ExistenciasNegativas(IRepositorioExistencias existencias, IRepositorioAlmacenes almacenes, IRepositorioLotes lotes, IRepositorioDocumentosAlmacen documentos, GestionDocumentosAlmacen gestion,
        GestionMotivosAlmacen habituales)
    {
        _existencias = existencias;
        _almacenes = almacenes;
        _lotes = lotes;
        _documentos = documentos;
        _gestion = gestion;
        _habituales = habituales;
    }

    public async Task<Resultado<IReadOnlyList<NegativosPreparados>>> PrepararAsync(Guid empresaId, PrepararNegativos p, Guid? usuarioId, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(p);
        // Los motivos primero: si la empresa aún no los tiene, se crean al leerlos.
        var motivo = (await _habituales.ListarAsync(ct).ConfigureAwait(false)).Where(m => m is { Activo: true, ParaRegularizaciones: true })
            .OrderBy(m => m.Codigo == GestionRecuentos.MotivoInventario ? 0 : m.Clase == nameof(ClaseMotivoAlmacen.Inventario) ? 1 : 2).FirstOrDefault();
        if (motivo is null)
        {
            return Fallo(Error.Validacion("existencias.sin_motivo", "No hay ningún motivo de almacén para regularizar: da de alta uno o reactiva «Diferencia de inventario»."));
        }

        var (borradores, _) = await _documentos.BuscarAsync(empresaId, new FiltroDocumentosAlmacen(TipoDocumentoAlmacen.Regularizacion, EstadoDocumentoAlmacen.Borrador, Texto: Referencia), GestionDocumentosAlmacen.MaximoLista, ct)
            .ConfigureAwait(false);
        var preparados = new List<NegativosPreparados>();
        foreach (var almacen in (await _almacenes.ListarAsync(ct).ConfigureAwait(false)).Where(a => a.Tipo != TipoAlmacen.Transito && (p.AlmacenId is null || a.Id == p.AlmacenId)))
        {
            var hay = (await _existencias.ListarPorAlmacenAsync(empresaId, almacen.Id, ct).ConfigureAwait(false)).ToLookup(e => e.ProductoId);
            var enNegativo = hay.Where(a => a.Any(e => e.Cantidad < 0m)).ToList();
            if (enNegativo.Count == 0)
            {
                continue;
            }

            var caducan = p.Compensar
                ? (await _lotes.PorCodigosAsync(empresaId, enNegativo.SelectMany(a => a).Where(e => e.Lote is not null).Select(e => (e.ProductoId, e.Lote!)).Distinct().ToList(), ct).ConfigureAwait(false))
                    .ToDictionary(l => l.Key, l => l.Value.Caducidad)
                : [];
            var lineas = enNegativo.SelectMany(a => Arreglar(a.ToList(), p.Compensar, e => e.Lote is { } l ? caducan.GetValueOrDefault((e.ProductoId, l)) : null)).ToList();
            if (lineas.Count > DocumentoAlmacen.MaximoLineas)
            {
                return Fallo(Error.Validacion("existencias.demasiados_negativos",
                    $"En {almacen.Nombre} habría que corregir {lineas.Count} renglones y un documento admite {DocumentoAlmacen.MaximoLineas}: con tantos, haz un recuento del almacén."));
            }

            var suyo = borradores.FirstOrDefault(d => d.AlmacenId == almacen.Id && d.Referencia == Referencia);
            var guardado = await _gestion.GuardarAsync(empresaId, suyo?.Id, new GuardarDocumentoAlmacen(TipoDocumentoAlmacen.Regularizacion, almacen.Id, motivo.Id, lineas, Referencia: Referencia,
                Observaciones: p.Compensar ? "Lo que falta se descuenta de lo que hay del mismo artículo en otros sitios del almacén; lo demás se deja a cero." : "Se deja a cero lo que está en negativo."), usuarioId, ct).ConfigureAwait(false);
            if (guardado.EsFallo)
            {
                return Fallo(guardado.Error with { Mensaje = $"{almacen.Nombre}: {guardado.Error.Mensaje}" });
            }

            preparados.Add(new NegativosPreparados(guardado.Valor.Id, almacen.Id, almacen.Nombre, enNegativo.Sum(a => a.Count(e => e.Cantidad < 0m)), lineas.Count));
        }

        return preparados.Count > 0
            ? Resultado.Ok<IReadOnlyList<NegativosPreparados>>(preparados)
            : Fallo(Error.Validacion("existencias.sin_negativos", "No hay existencias en negativo."));
    }

    /// <summary>Las líneas que dejan a cero lo que falta de un artículo en un almacén, y lo que queda en los sitios de los que se descuenta.</summary>
    public static IEnumerable<GuardarLineaAlmacen> Arreglar(IReadOnlyList<ExistenciaDto> suyas, bool compensar, Func<ExistenciaDto, DateOnly?> caduca)
    {
        var falta = -suyas.Where(e => e.Cantidad < 0m).Sum(e => e.Cantidad);
        foreach (var e in suyas.Where(e => e.Cantidad < 0m))
        {
            yield return Linea(e, 0m, null);
        }

        // Como habría salido: lo suelto primero y, de los lotes, lo que antes caduca.
        foreach (var e in compensar ? suyas.Where(e => e.Cantidad > 0m).OrderBy(e => e.Lote is null ? 0 : 1).ThenBy(e => caduca(e) ?? DateOnly.MaxValue).ThenBy(e => e.Lote, StringComparer.Ordinal).ToList() : [])
        {
            if (falta <= 0m)
            {
                yield break;
            }

            var quita = Math.Min(falta, e.Cantidad);
            falta -= quita;
            yield return Linea(e, ReglaReparto.Redondear(e.Cantidad - quita), "De aquí salió lo que falta");
        }
    }

    private static GuardarLineaAlmacen Linea(ExistenciaDto e, decimal queda, string? nota) => new(e.ProductoId, queda, e.UbicacionId, e.Lote, Observaciones: nota, Exacta: true);

    private static Resultado<IReadOnlyList<NegativosPreparados>> Fallo(Error error) => Resultado.Fallo<IReadOnlyList<NegativosPreparados>>(error);
}
