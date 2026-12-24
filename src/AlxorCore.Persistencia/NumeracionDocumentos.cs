using System.Globalization;
using System.Linq.Expressions;
using AlxorCore.Nucleo.Aplicacion;
using Microsoft.EntityFrameworkCore;

namespace AlxorCore.Persistencia;

/// <summary>Da el siguiente número de una serie mirando los documentos que ya lo llevan.</summary>
public static class NumeracionDocumentos
{
    /// <summary>
    /// El número que le toca al documento que se va a guardar. Lo reserva hasta que se guarda: otro que pida número de la misma serie espera, y si este al final
    /// no se guarda, su número lo lleva el siguiente. Así no quedan huecos ni se repite ninguno.
    /// </summary>
    /// <param name="que">Lo que se numera: «factura», «pedido_venta»…</param>
    /// <param name="deLaSerie">Los documentos de esa empresa y esa serie, de cualquier año.</param>
    public static async Task<long> SiguienteNumeroAsync<T>(this DbContextBase contexto, string que, Guid empresaId, NumeracionSerie serie,
        Expression<Func<T, bool>> deLaSerie, Expression<Func<T, int>> ejercicio, Expression<Func<T, long>> numero, CancellationToken ct = default)
        where T : class
    {
        ArgumentNullException.ThrowIfNull(contexto);
        ArgumentNullException.ThrowIfNull(serie);
        ArgumentNullException.ThrowIfNull(deLaSerie);
        ArgumentNullException.ThrowIfNull(ejercicio);
        ArgumentNullException.ThrowIfNull(numero);

        // Todos los años esperan el mismo turno: la que no se reinicia empieza por donde acabó el anterior.
        await contexto.BloquearAsync(Turnos.De($"serie_{que}_{serie.Prefijo}", empresaId), ct).ConfigureAwait(false);

        var guardados = contexto.Set<T>().Where(deLaSerie);
        var delAnio = await guardados.Where(Compara(ejercicio, Expression.Equal, serie.Ejercicio)).MaxAsync(OpcionalDe(numero), ct).ConfigureAwait(false);

        // Los que ya lo llevan y aún no están guardados: varios documentos que se hacen de una vez.
        var (suyo, anio, num) = (deLaSerie.Compile(), ejercicio.Compile(), numero.Compile());
        var enCurso = contexto.ChangeTracker.Entries<T>().Where(e => e.State == EntityState.Added).Select(e => e.Entity).Where(d => suyo(d) && anio(d) == serie.Ejercicio)
            .Select(d => (long?)num(d)).Max();
        var ultimo = delAnio is null || enCurso > delAnio ? enCurso ?? delAnio : delAnio;

        long? deAntes = null;
        if (ultimo is null && !serie.ReiniciaCadaAnio)
        {
            var anterior = await guardados.Where(Compara(ejercicio, Expression.LessThan, serie.Ejercicio)).MaxAsync(OpcionalDe(ejercicio), ct).ConfigureAwait(false);
            deAntes = anterior is not { } a ? null
                : await guardados.Where(Compara(ejercicio, Expression.Equal, a)).MaxAsync(OpcionalDe(numero), ct).ConfigureAwait(false);
        }

        return serie.Siguiente(ultimo, deAntes);
    }

    /// <summary>Un número que cabe en un entero de 32 bits.</summary>
    public static int EnEntero(long numero) => numero <= int.MaxValue ? (int)numero
        : throw new InvalidOperationException($"La serie ha llegado al {numero.ToString(CultureInfo.InvariantCulture)}: empieza otra.");

    private static Expression<Func<T, bool>> Compara<T>(Expression<Func<T, int>> que, Func<Expression, Expression, BinaryExpression> como, int con) =>
        Expression.Lambda<Func<T, bool>>(como(que.Body, Expression.Constant(con)), que.Parameters);

    private static Expression<Func<T, TValor?>> OpcionalDe<T, TValor>(Expression<Func<T, TValor>> que)
        where TValor : struct =>
        Expression.Lambda<Func<T, TValor?>>(Expression.Convert(que.Body, typeof(TValor?)), que.Parameters);
}

/// <summary>El número de un documento, para repasar los de su serie.</summary>
public sealed class FilaNumerada
{
    /// <summary>Null en los documentos sin serie.</summary>
    public string? Serie { get; init; }

    public int Ejercicio { get; init; }

    public long Numero { get; init; }

    public DateOnly Fecha { get; init; }
}

/// <summary>Los números que ha dado una serie un año.</summary>
/// <param name="Distintos">Menos que los documentos si alguno se repite.</param>
public sealed record NumerosDeSerie(string Serie, int Ejercicio, long Primero, long Ultimo, int Documentos, int Distintos, DateOnly UltimaFecha);

/// <summary>Repasa los números de los documentos de un módulo.</summary>
public static class RepasoDeNumeros
{
    public static async Task<IReadOnlyList<NumerosDeSerie>> PorSerieAsync(this IQueryable<FilaNumerada> filas, CancellationToken ct = default)
    {
        var grupos = await filas.GroupBy(f => new { f.Serie, f.Ejercicio })
            .Select(g => new
            {
                g.Key.Serie,
                g.Key.Ejercicio,
                Primero = g.Min(f => f.Numero),
                Ultimo = g.Max(f => f.Numero),
                Documentos = g.Count(),
                Distintos = g.Select(f => f.Numero).Distinct().Count(),
                Fecha = g.Max(f => f.Fecha),
            }).ToListAsync(ct).ConfigureAwait(false);
        return grupos.ConvertAll(g => new NumerosDeSerie(g.Serie ?? string.Empty, g.Ejercicio, g.Primero, g.Ultimo, g.Documentos, g.Distintos, g.Fecha));
    }

    public static async Task<IReadOnlyList<(long Numero, DateOnly Fecha)>> DeSerieAsync(this IQueryable<FilaNumerada> filas, string prefijo, int ejercicio, CancellationToken ct = default) =>
        (await filas.Where(f => (f.Serie ?? string.Empty) == prefijo && f.Ejercicio == ejercicio).Select(f => new { f.Numero, f.Fecha }).ToListAsync(ct).ConfigureAwait(false))
            .ConvertAll(f => (f.Numero, f.Fecha));
}
