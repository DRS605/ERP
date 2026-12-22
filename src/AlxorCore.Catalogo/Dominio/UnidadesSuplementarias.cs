using AlxorCore.Nucleo.Comun;

namespace AlxorCore.Catalogo.Dominio;

/// <summary>Una unidad suplementaria de la nomenclatura combinada.</summary>
/// <param name="Codigo">Como la escribe la nomenclatura («p/st», «l alc. 100 %»).</param>
/// <param name="Magnitud">Qué mide, si se puede calcular desde la unidad del artículo. Null = depende de su composición: hay que decirlo.</param>
/// <param name="Equivalencia">A cuántas unidades de referencia de su magnitud equivale (1 000 l = 1000 litros).</param>
public sealed record UnidadSuplementaria(string Codigo, string Nombre, MagnitudUnidad? Magnitud = null, decimal? Equivalencia = null);

/// <summary>
/// Las unidades suplementarias de la nomenclatura combinada (Reglamento (CEE) 2658/87, anexo I): además de los kilos, hay
/// mercancías que en Intrastat y en las declaraciones de aduana se cuentan también en piezas, litros, pares… Cuál lleva cada
/// código lo dice la propia nomenclatura.
/// </summary>
public static class UnidadesSuplementarias
{
    public static IReadOnlyList<UnidadSuplementaria> Todas { get; } =
    [
        new("p/st", "Número de unidades", MagnitudUnidad.Unidades, 1m),
        new("100 p/st", "Cien unidades", MagnitudUnidad.Unidades, 100m),
        new("1 000 p/st", "Mil unidades", MagnitudUnidad.Unidades, 1000m),
        new("pa", "Número de pares", MagnitudUnidad.Unidades, 2m),
        new("l", "Litro", MagnitudUnidad.Volumen, 1m),
        new("1 000 l", "Mil litros", MagnitudUnidad.Volumen, 1000m),
        new("l alc. 100 %", "Litro de alcohol puro (100 %)"),
        new("m", "Metro", MagnitudUnidad.Longitud, 1m),
        new("m2", "Metro cuadrado", MagnitudUnidad.Superficie, 1m),
        new("m3", "Metro cúbico", MagnitudUnidad.Volumen, 1000m),
        new("1 000 m3", "Mil metros cúbicos", MagnitudUnidad.Volumen, 1_000_000m),
        new("g", "Gramo", MagnitudUnidad.Peso, 0.001m),
        new("c/k", "Quilate métrico (0,2 g)", MagnitudUnidad.Peso, 0.0002m),
        new("kg/net eda", "Kilogramo de peso neto escurrido"),
        new("kg 90 % sdt", "Kilogramo de materia seca al 90 %"),
        new("kg N", "Kilogramo de nitrógeno"),
        new("kg P2O5", "Kilogramo de pentóxido de difósforo"),
        new("kg K2O", "Kilogramo de óxido de potasio"),
        new("kg NaOH", "Kilogramo de hidróxido de sodio"),
        new("kg KOH", "Kilogramo de hidróxido de potasio"),
        new("kg H2O2", "Kilogramo de peróxido de hidrógeno"),
        new("kg met.am.", "Kilogramo de metilaminas"),
        new("kg U", "Kilogramo de uranio"),
        new("gi F/S", "Gramo de isótopos fisionables"),
        new("ct/l", "Capacidad de carga en toneladas"),
        new("ce/el", "Número de células"),
        new("1 000 kWh", "Mil kilovatios hora"),
        new("TJ", "Terajulio (valor calorífico bruto)"),
    ];

    private static readonly Dictionary<string, UnidadSuplementaria> PorClave = Todas.ToDictionary(u => Clave(u.Codigo), StringComparer.Ordinal);

    /// <summary>
    /// Busca la unidad escrita de cualquier forma («1000 p/st», «m²», «L»). «-», «NO SU» o vacío es que el código no lleva
    /// ninguna. <paramref name="reconocida"/> es falso si hay algo escrito y no es ninguna.
    /// </summary>
    public static UnidadSuplementaria? Buscar(string? texto, out bool reconocida)
    {
        var clave = Clave(texto);
        reconocida = true;
        if (clave.Length == 0 || clave is "-" or "—" or "–" or "NOSU" or "NINGUNA")
        {
            return null;
        }

        reconocida = PorClave.TryGetValue(clave, out var unidad);
        return unidad;
    }

    /// <summary>
    /// Cuántas unidades suplementarias hay en una unidad base del artículo, si se puede saber: por lo que mide su unidad (un
    /// artículo que se cuenta en hectolitros lleva 100 l) o, en las de peso, por su peso neto. Null = hay que indicarlo.
    /// </summary>
    public static decimal? PorUnidadBase(UnidadSuplementaria suplementaria, UnidadMedida? unidadBase, decimal? pesoNeto)
    {
        ArgumentNullException.ThrowIfNull(suplementaria);
        if (suplementaria.Codigo == "1 000 kWh")
        {
            return unidadBase?.CodigoEdi == "KWH" ? 0.001m : null;
        }

        if (suplementaria is not { Magnitud: { } magnitud, Equivalencia: { } entre })
        {
            return null;
        }

        if (unidadBase is { Equivalencia: { } base_ } && unidadBase.Magnitud == magnitud)
        {
            // Una docena de zapatos, ¿son doce pares o seis? Solo se sabe si se cuentan en pares.
            return suplementaria.Codigo == "pa" && base_ != 2m ? null : Redondear(base_ / entre);
        }

        return magnitud == MagnitudUnidad.Peso && pesoNeto is > 0m ? Redondear(pesoNeto.Value / entre) : null;
    }

    private static decimal? Redondear(decimal valor) => Math.Round(valor, CodigoMercancia.DecimalesFactor, MidpointRounding.AwayFromZero) is > 0m and var r ? r : null;

    private static string Clave(string? texto) =>
        new(TextoPlano.SinAcentos(texto ?? string.Empty).Replace('²', '2').Replace('³', '3').ToUpperInvariant().Where(c => !char.IsWhiteSpace(c)).ToArray());
}
