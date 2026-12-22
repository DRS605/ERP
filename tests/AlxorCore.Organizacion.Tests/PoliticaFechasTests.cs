using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;
using FluentAssertions;
using Xunit;

namespace AlxorCore.Organizacion.Tests;

/// <summary>
/// El día y la hora salen siempre del reloj de la empresa (<c>IReloj.Hoy</c>, <c>IReloj.Ahora</c>). Sacarlos de UTC o del reloj de la
/// máquina pone la fecha del día anterior a lo que se hace de madrugada.
/// </summary>
public partial class PoliticaFechasTests
{
    [GeneratedRegex(@"\bDateTime\.(UtcNow|Now|Today)\b|\bDateTimeOffset\.Now\b|\bDateTimeOffset\.UtcNow\.(Year|Month|Day|Date|DateTime|UtcDateTime|LocalDateTime|ToString)\b"
        + @"|\bAhoraUtc\.(Year|Month|Day|Date|DateTime|UtcDateTime|LocalDateTime|ToString)\b|\bAhoraUtc:|AT TIME ZONE 'UTC'|\bcurrent_date\b", RegexOptions.IgnoreCase)]
    private static partial Regex DiaDeOtroReloj();

    [Fact]
    public void Nadie_saca_el_dia_de_la_hora_utc_ni_del_reloj_de_la_maquina()
    {
        var src = Path.GetFullPath(Path.Combine(Path.GetDirectoryName(EsteFichero())!, "..", "..", "src"));
        Directory.Exists(src).Should().BeTrue();
        var separador = Path.DirectorySeparatorChar;
        var malos = Directory.EnumerateFiles(src, "*.cs", SearchOption.AllDirectories)
            .Where(f => !f.Contains($"{separador}obj{separador}", StringComparison.Ordinal) && !f.Contains($"{separador}bin{separador}", StringComparison.Ordinal)
                && !f.Contains($"{separador}Migraciones{separador}", StringComparison.Ordinal))
            .SelectMany(f => File.ReadLines(f).Select((linea, i) => (Donde: $"{Path.GetRelativePath(src, f)}:{i + 1}", Linea: linea)))
            .Where(x => DiaDeOtroReloj().IsMatch(x.Linea))
            .Select(x => $"{x.Donde} {x.Linea.Trim()}")
            .ToList();
        malos.Should().BeEmpty();
    }

    private static string EsteFichero([CallerFilePath] string ruta = "") => ruta;
}
