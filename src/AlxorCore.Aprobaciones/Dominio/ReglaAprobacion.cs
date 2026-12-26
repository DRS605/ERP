using AlxorCore.Nucleo.Aplicacion;
using AlxorCore.Nucleo.Dominio;
using AlxorCore.Nucleo.Resultados;
using AlxorCore.Nucleo.Tiempo;

namespace AlxorCore.Aprobaciones.Dominio;

/// <summary>Una de las firmas que pide una regla.</summary>
/// <param name="Desde">Importe a partir del cual (≥) hace falta esta firma.</param>
/// <param name="Aprobadores">Quiénes pueden firmarla: basta con uno. Vacío = cualquier usuario con permiso para aprobar.</param>
public sealed record NivelAprobacion(decimal Desde, IReadOnlyList<Guid> Aprobadores)
{
    /// <summary>Cómo lo llama la empresa: «Responsable de compras», «Dirección»…</summary>
    public string? Nombre { get; init; }

    /// <summary>Un nivel que firma cualquiera con permiso.</summary>
    public static NivelAprobacion Abierto(decimal desde) => new(desde, []);
}

/// <summary>
/// Regla de aprobación de la empresa: qué firmas necesita un documento de cierto <b>tipo</b> según su <b>importe</b>. La de un centro de coste manda
/// sobre la general. Un documento necesita, una detrás de otra, las de todos los niveles que alcanza su importe; un primer nivel desde 0 exige aprobar siempre,
/// y una regla inactiva no exige nada.
/// </summary>
public sealed class ReglaAprobacion : RaizAgregadoEmpresa<Guid>
{
    public const int LongitudMaximaTipo = 40;
    public const int LongitudMaximaNivel = 60;
    public const int NivelesMaximos = 6;
    public const int AprobadoresMaximos = 20;

    private ReglaAprobacion(Guid id)
        : base(id, Guid.Empty)
    {
        TipoDocumento = null!;
        Niveles = [];
    }

    private ReglaAprobacion(Guid id, Guid empresaId, string tipoDocumento, Guid? centroCosteId, IReadOnlyList<NivelAprobacion> niveles, bool activa, DateTimeOffset ahora)
        : base(id, empresaId)
    {
        TipoDocumento = tipoDocumento;
        CentroCosteId = centroCosteId;
        Niveles = niveles;
        UmbralImporte = niveles[0].Desde;
        Activa = activa;
        CreadoEn = ahora;
        ActualizadoEn = ahora;
    }

    /// <summary>Tipo de documento al que aplica, de <see cref="TiposAprobacion"/>.</summary>
    public string TipoDocumento { get; private set; }

    /// <summary>El centro de coste al que se limita. Null = la general de la empresa.</summary>
    public Guid? CentroCosteId { get; private set; }

    /// <summary>Importe a partir del cual (≥) se exige aprobación: el de su primer nivel.</summary>
    public decimal UmbralImporte { get; private set; }

    /// <summary>Las firmas que pide, de menor a mayor importe. Siempre tiene al menos una.</summary>
    public IReadOnlyList<NivelAprobacion> Niveles { get; private set; }

    public bool Activa { get; private set; }

    public DateTimeOffset CreadoEn { get; private set; }

    public DateTimeOffset ActualizadoEn { get; private set; }

    public static Resultado<ReglaAprobacion> Crear(Guid empresaId, string? tipoDocumento, Guid? centroCosteId, IReadOnlyList<NivelAprobacion> niveles, bool activa, IReloj reloj)
    {
        ArgumentNullException.ThrowIfNull(niveles);
        ArgumentNullException.ThrowIfNull(reloj);

        if (TiposAprobacion.Normalizar(tipoDocumento) is not { } tipo)
        {
            return Resultado.Fallo<ReglaAprobacion>(Error.Validacion("aprobacion.tipo_vacio", "Indica el tipo de documento de la regla."));
        }

        if (!TiposAprobacion.Existe(tipo))
        {
            return Resultado.Fallo<ReglaAprobacion>(Error.Validacion("aprobacion.tipo_desconocido", $"Los documentos «{tipo}» no pasan por aprobación."));
        }

        return Comprobar(niveles) is { EsFallo: true, Error: var error }
            ? Resultado.Fallo<ReglaAprobacion>(error)
            : Resultado.Ok(new ReglaAprobacion(Guid.NewGuid(), empresaId, tipo, centroCosteId is { } c && c != Guid.Empty ? c : null, Limpios(niveles), activa, reloj.AhoraUtc));
    }

    public Resultado Actualizar(IReadOnlyList<NivelAprobacion> niveles, bool activa, IReloj reloj)
    {
        ArgumentNullException.ThrowIfNull(niveles);
        ArgumentNullException.ThrowIfNull(reloj);

        var resultado = Comprobar(niveles);
        if (resultado.EsFallo)
        {
            return resultado;
        }

        Niveles = Limpios(niveles);
        UmbralImporte = Niveles[0].Desde;
        Activa = activa;
        ActualizadoEn = reloj.AhoraUtc;
        return Resultado.Ok();
    }

    /// <summary>¿Un documento de este importe requiere aprobación con esta regla?</summary>
    public bool Requiere(decimal importe) => Activa && importe >= UmbralImporte;

    /// <summary>Las firmas que necesita un documento de este importe, en su orden.</summary>
    public IReadOnlyList<PasoAprobacion> Pasos(decimal importe) =>
        Niveles.Where(n => importe >= n.Desde).Select((n, i) => new PasoAprobacion(i + 1, n.Nombre, n.Aprobadores)).ToList();

    private static Resultado Comprobar(IReadOnlyList<NivelAprobacion> niveles)
    {
        if (niveles.Count is 0 or > NivelesMaximos)
        {
            return Resultado.Fallo(Error.Validacion("aprobacion.niveles", $"Una regla tiene entre 1 y {NivelesMaximos} niveles."));
        }

        if (niveles.Any(n => n.Desde < 0m))
        {
            return Resultado.Fallo(Error.Validacion("aprobacion.umbral_negativo", "El umbral no puede ser negativo."));
        }

        if (niveles.Zip(niveles.Skip(1)).Any(x => x.Second.Desde < x.First.Desde))
        {
            return Resultado.Fallo(Error.Validacion("aprobacion.niveles_orden", "El importe de cada nivel no puede ser menor que el del nivel anterior."));
        }

        if (niveles.Any(n => n.Nombre?.Trim().Length > LongitudMaximaNivel))
        {
            return Resultado.Fallo(Error.Validacion("aprobacion.nivel_largo", $"El nombre de un nivel admite {LongitudMaximaNivel} caracteres."));
        }

        return niveles.Any(n => n.Aprobadores.Count > AprobadoresMaximos)
            ? Resultado.Fallo(Error.Validacion("aprobacion.aprobadores", $"Cada nivel admite {AprobadoresMaximos} aprobadores."))
            : Resultado.Ok();
    }

    private static List<NivelAprobacion> Limpios(IReadOnlyList<NivelAprobacion> niveles) =>
        niveles.Select(n => new NivelAprobacion(decimal.Round(n.Desde, 2, MidpointRounding.AwayFromZero), n.Aprobadores.Where(a => a != Guid.Empty).Distinct().ToList())
        {
            Nombre = string.IsNullOrWhiteSpace(n.Nombre) ? null : n.Nombre.Trim(),
        }).ToList();
}
