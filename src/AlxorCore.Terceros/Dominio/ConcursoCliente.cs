using System.Text.Json.Serialization;
using AlxorCore.Nucleo.Resultados;

namespace AlxorCore.Terceros.Dominio;

/// <summary>Por qué se ha concluido el concurso de un cliente.</summary>
public enum ConclusionConcurso
{
    /// <summary>Se liquidó, se cumplió el convenio o no quedaba con qué pagar.</summary>
    Otra = 0,

    /// <summary>Se revocó el auto que lo declaraba.</summary>
    Revocado = 1,

    /// <summary>Se ha pagado a todos los acreedores, o ya no hay insolvencia.</summary>
    Pagado = 2,

    /// <summary>Los acreedores han desistido o renunciado.</summary>
    Desistimiento = 3,
}

/// <summary>
/// El concurso de acreedores de un cliente. De sus fechas depende hasta cuándo se puede recuperar el IVA de lo que ha dejado a deber (art. 80.Tres de la
/// Ley del IVA).
/// </summary>
/// <param name="FechaAuto">La del auto que lo declara.</param>
/// <param name="FechaPublicacion">Cuándo salió en el BOE: desde ese día corre el plazo.</param>
/// <param name="AdministradorEmail">A la administración concursal se le manda copia de las rectificativas.</param>
public sealed record ConcursoCliente(
    DateOnly FechaAuto,
    DateOnly FechaPublicacion,
    string? Juzgado = null,
    string? Procedimiento = null,
    string? Administrador = null,
    string? AdministradorEmail = null,
    DateOnly? FechaConclusion = null,
    [property: JsonConverter(typeof(JsonStringEnumConverter))] ConclusionConcurso? Conclusion = null)
{
    public const int LongitudMaxima = 150;

    [JsonIgnore]
    public bool Concluido => FechaConclusion is not null;

    /// <summary>
    /// Hasta cuándo se puede rectificar: dos meses desde que acaba el mes que tienen los acreedores para comunicar sus créditos (art. 80.Tres de la Ley del IVA
    /// y art. 28.1.4.º del texto refundido de la Ley Concursal).
    /// </summary>
    [JsonIgnore]
    public DateOnly LimiteIva => FechaPublicacion.AddMonths(1).AddMonths(2);

    /// <summary>Se ha concluido por una de las causas que obligan a volver a repercutir el IVA que se recuperó.</summary>
    [JsonIgnore]
    public bool ObligaAVolverARepercutir => Concluido && Conclusion is ConclusionConcurso.Revocado or ConclusionConcurso.Pagado or ConclusionConcurso.Desistimiento;

    /// <summary>Con los textos recortados, si los datos valen.</summary>
    public static Resultado<ConcursoCliente> Revisar(ConcursoCliente concurso)
    {
        ArgumentNullException.ThrowIfNull(concurso);
        static Resultado<ConcursoCliente> No(string mensaje) => Resultado.Fallo<ConcursoCliente>(Error.Validacion("cliente.concurso", mensaje));

        if (concurso.FechaAuto == default || concurso.FechaPublicacion == default)
        {
            return No("Del concurso hacen falta la fecha del auto y la de su publicación en el BOE.");
        }

        if (concurso.FechaPublicacion < concurso.FechaAuto)
        {
            return No("El concurso no puede haberse publicado antes que el auto que lo declara.");
        }

        if (concurso.FechaConclusion < concurso.FechaAuto)
        {
            return No("El concurso no puede haberse concluido antes de declararse.");
        }

        if (concurso.Conclusion is { } motivo && !Enum.IsDefined(motivo))
        {
            return No("El motivo por el que se concluyó el concurso no es válido.");
        }

        var limpio = concurso with
        {
            Juzgado = Texto(concurso.Juzgado),
            Procedimiento = Texto(concurso.Procedimiento),
            Administrador = Texto(concurso.Administrador),
            AdministradorEmail = Texto(concurso.AdministradorEmail),
            Conclusion = concurso.FechaConclusion is null ? null : concurso.Conclusion ?? ConclusionConcurso.Otra,
        };
        if (new[] { limpio.Juzgado, limpio.Procedimiento, limpio.Administrador, limpio.AdministradorEmail }.Any(t => t?.Length > LongitudMaxima))
        {
            return No($"El juzgado, el procedimiento y la administración concursal admiten hasta {LongitudMaxima} caracteres.");
        }

        return limpio.AdministradorEmail is { } email && !email.Contains('@', StringComparison.Ordinal)
            ? No($"«{email}» no es una dirección de correo: revisa la de la administración concursal.")
            : Resultado.Ok(limpio);
    }

    private static string? Texto(string? texto) => string.IsNullOrWhiteSpace(texto) ? null : texto.Trim();
}
