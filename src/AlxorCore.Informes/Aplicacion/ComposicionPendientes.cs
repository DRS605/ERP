using System.Globalization;
using AlxorCore.Nucleo.Resultados;
using static AlxorCore.Informes.Aplicacion.FormatoPrecios;

namespace AlxorCore.Informes.Aplicacion;

/// <summary>De qué grupo es algo.</summary>
/// <param name="Orden">Para los que no van por nombre: las fechas y las situaciones. Los que no tienen el dato, al final.</param>
internal sealed record GrupoSuyo(string Clave, string Nombre, string Orden = "", Guid? Id = null, string? Unidad = null)
{
    private const string AlFinal = "\uffff";

    private static readonly string[] Meses = ["Enero", "Febrero", "Marzo", "Abril", "Mayo", "Junio", "Julio", "Agosto", "Septiembre", "Octubre", "Noviembre", "Diciembre"];

    public static GrupoSuyo Sin(string nombre) => new("", nombre, AlFinal);

    public static GrupoSuyo Nombrado(string? nombre, string sinEl) => string.IsNullOrWhiteSpace(nombre) ? Sin(sinEl) : new GrupoSuyo(Plano(nombre), nombre);

    public static GrupoSuyo DelTercero(Guid? id, string nombre, string sinEl) => id is { } suyo ? new GrupoSuyo(suyo.ToString("N"), nombre, Id: suyo) : Nombrado(nombre, sinEl);

    public static GrupoSuyo DelMes(DateOnly? dia, string sinFecha) => dia is { } d
        ? new GrupoSuyo(d.ToString("yyyy-MM", CultureInfo.InvariantCulture), $"{Meses[d.Month - 1]} de {d.Year.ToString(CultureInfo.InvariantCulture)}", d.ToString("yyyy-MM", CultureInfo.InvariantCulture))
        : Sin(sinFecha);

    public static GrupoSuyo DelDia(DateOnly? dia, string sinFecha) => dia is { } d
        ? new GrupoSuyo(d.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), Fecha(d), d.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture))
        : Sin(sinFecha);

    public static GrupoSuyo DeLaSemana(DateOnly? dia, string sinFecha)
    {
        if (dia is not { } d)
        {
            return Sin(sinFecha);
        }

        var momento = d.ToDateTime(TimeOnly.MinValue);
        var (anio, semana) = (ISOWeek.GetYear(momento), ISOWeek.GetWeekOfYear(momento));
        var lunes = DateOnly.FromDateTime(ISOWeek.ToDateTime(anio, semana, DayOfWeek.Monday));
        var clave = string.Create(CultureInfo.InvariantCulture, $"{anio:0000}-S{semana:00}");
        return new GrupoSuyo(clave, string.Create(CultureInfo.InvariantCulture, $"Semana {semana} · {Fecha(lunes)} a {Fecha(lunes.AddDays(6))}"), clave);
    }

    public static GrupoSuyo DelArticulo(Guid? id, string? codigo, string nombre, string? unidad) => id is { } articulo
        ? new GrupoSuyo(articulo.ToString("N"), codigo is { Length: > 0 } ? $"{codigo} · {nombre}" : nombre, Id: articulo, Unidad: unidad)
        : Sin("Líneas sin artículo");

    public static GrupoSuyo DeLaFamilia(Guid? id, string? nombre) => id is { } familia ? new GrupoSuyo(familia.ToString("N"), nombre ?? SinFamilia) : Sin(SinFamilia);
}

/// <summary>Junta en grupos con subtotales lo que está pendiente, sea de ventas o de compras.</summary>
internal static class ComposicionPendientes
{
    /// <param name="situacion">Null = todas.</param>
    /// <param name="esta">Si algo está en una situación: puede estar en más de una.</param>
    /// <param name="documento">El documento al que pertenece cada línea.</param>
    /// <param name="completar">Lo que se suma además del importe. Con <c>true</c>, las líneas son todas del mismo artículo.</param>
    public static InformePendientes<T> Componer<T, TSituacion>(DateOnly hoy, List<T> lineas, AgrupacionPendientes por, TSituacion? situacion, Func<T, TSituacion, bool> esta, Func<T, Guid> documento,
        Func<T, decimal> importe, Func<T, AgrupacionPendientes, GrupoSuyo> grupo, bool hayMas, Func<TotalesPendientes, List<T>, bool, TotalesPendientes>? completar = null)
        where TSituacion : struct, Enum
    {
        CifraPendiente Cifra(string nombre, List<T> suyas) => new(nombre, suyas.Select(documento).Distinct().Count(), suyas.Sum(importe));
        TotalesPendientes Totales(List<T> suyas, bool deUnArticulo)
        {
            var suma = new TotalesPendientes(suyas.Select(documento).Distinct().Count(), suyas.Count, suyas.Sum(importe));
            return completar is null || suyas.Count == 0 ? suma : completar(suma, suyas, deUnArticulo);
        }

        var cifras = Enum.GetValues<TSituacion>().Select(s => Cifra(s.ToString(), lineas.Where(l => esta(l, s)).ToList())).ToList();
        var visibles = situacion is { } pedida ? lineas.Where(l => esta(l, pedida)).ToList() : lineas;
        var grupos = por == AgrupacionPendientes.Ninguna
            ? visibles.Count == 0 ? [] : new List<GrupoPendiente<T>> { new("", "", null, null, Totales(visibles, false), visibles) }
            : visibles.Select(l => (Linea: l, Suyo: grupo(l, por))).GroupBy(x => x.Suyo.Clave, StringComparer.Ordinal).Select(g => (g.First().Suyo, Lineas: g.Select(x => x.Linea).ToList()))
                .OrderBy(g => g.Suyo.Orden, StringComparer.Ordinal).ThenBy(g => Plano(g.Suyo.Nombre), StringComparer.Ordinal)
                .Select(g => new GrupoPendiente<T>(g.Suyo.Clave, g.Suyo.Nombre, g.Suyo.Id, g.Suyo.Unidad, Totales(g.Lineas, por == AgrupacionPendientes.Articulo && g.Suyo.Id is not null), g.Lineas)).ToList();
        return new InformePendientes<T>(hoy, por, Cifra("", lineas), cifras, Totales(visibles, false), grupos, hayMas);
    }

    public static Error? Comprobar(DateOnly? desde, DateOnly? hasta, AgrupacionPendientes? agrupar, params AgrupacionPendientes[] admitidas) =>
        desde is { } primero && hasta is { } ultimo && ultimo < primero ? Error.Validacion("informe.fechas", "La fecha final no puede ser anterior a la inicial.")
        : agrupar is { } por && por != AgrupacionPendientes.Ninguna && !admitidas.Contains(por) ? Error.Validacion("informe.agrupacion", "Agrupación no disponible para estos documentos.")
        : null;
}
