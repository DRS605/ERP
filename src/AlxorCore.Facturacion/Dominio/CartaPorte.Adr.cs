using System.Text.RegularExpressions;
using AlxorCore.Catalogo.Dominio;
using AlxorCore.Nucleo.Resultados;

namespace AlxorCore.Facturacion.Dominio;

/// <summary>La mercancía peligrosa de una línea de la carta de porte, copiada de la ficha del artículo o escrita.</summary>
/// <param name="Texto">La descripción en el orden que pide el ADR: «UN 1263 PINTURA, 3, II, (D/E)».</param>
/// <param name="NumeroOnu">Sin indicarlo, se lee del texto.</param>
/// <param name="Categoria">Categoría de transporte, de 0 a 4.</param>
/// <param name="Cantidad">Litros o kilos en total.</param>
public sealed record AdrLineaCarta(string? Texto, string? NumeroOnu = null, int? Categoria = null, decimal? Cantidad = null, MedidaAdr Medida = MedidaAdr.Kilos, RegimenAdr Regimen = RegimenAdr.Completo);

/// <summary>Lo que lleva el vehículo de una categoría de transporte.</summary>
/// <param name="Puntos">Lo que cuenta para la exención. Null = con cualquier cantidad hay que cumplir todo el ADR.</param>
public sealed record CategoriaAdrCarta(int Categoria, decimal Litros, decimal Kilos, decimal? Puntos);

/// <summary>La mercancía peligrosa de una carta de porte.</summary>
/// <param name="Categorias">Lo que cumple el ADR, por categoría de transporte (1.1.3.6.3).</param>
/// <param name="Puntos">El valor calculado de 1.1.3.6.4.</param>
/// <param name="PideAdr">Pasa de lo que se puede llevar sin conductor con certificado ni paneles naranja.</param>
/// <param name="KilosLimitada">Peso bruto de lo que va en cantidades limitadas (3.4.12).</param>
public sealed record ResumenAdrCarta(IReadOnlyList<CategoriaAdrCarta> Categorias, decimal Puntos, bool PideAdr, decimal KilosLimitada)
{
    /// <summary>Hay mercancía que cumple el ADR y no llega al límite.</summary>
    public bool ExentoPorCantidad => Categorias.Count > 0 && !PideAdr;
}

public sealed partial class LineaCartaPorte
{
    public const int LongitudMaximaAdr = 800;

    public string? AdrTexto { get; private set; }

    public string? AdrNumeroOnu { get; private set; }

    public int? AdrCategoria { get; private set; }

    public decimal? AdrCantidad { get; private set; }

    public MedidaAdr? AdrMedida { get; private set; }

    /// <summary>Null = no es mercancía peligrosa.</summary>
    public RegimenAdr? AdrRegimen { get; private set; }

    /// <summary>Null = no es mercancía peligrosa.</summary>
    public AdrLineaCarta? Adr => AdrRegimen is { } regimen ? new AdrLineaCarta(AdrTexto, AdrNumeroOnu, AdrCategoria, AdrCantidad, AdrMedida ?? MedidaAdr.Kilos, regimen) : null;

    /// <summary>Lo que cuenta para la exención por cantidad. Null = no la tiene (categoría 0) o no se sabe.</summary>
    internal decimal? PuntosAdr => AdrCategoria is { } c && ExencionAdr.PuntosPorUnidad(c, AdrNumeroOnu) is { } p ? p * (AdrCantidad ?? 0m) : null;

    internal string NombreAdr => AdrNumeroOnu is null ? Descripcion : $"UN {AdrNumeroOnu}";

    /// <summary>Error si lo de mercancía peligrosa no se puede guardar.</summary>
    internal static Error? RevisarAdr(AdrLineaCarta? adr, int linea)
    {
        if (adr is null)
        {
            return null;
        }

        var texto = adr.Texto?.Trim();
        return !Enum.IsDefined(adr.Regimen) || !Enum.IsDefined(adr.Medida) ? Fallo("adr_no_valido", "la forma de transporte o la medida de la mercancía peligrosa no son válidas.")
            : string.IsNullOrEmpty(texto) ? Fallo("adr_sin_texto", "escribe la mercancía peligrosa como tiene que ir en la carta de porte: «UN 1263 PINTURA, 3, II, (D/E)».")
            : texto.Length > LongitudMaximaAdr ? Fallo("adr_largo", $"la descripción de la mercancía peligrosa no puede pasar de {LongitudMaximaAdr} caracteres.")
            : adr.Categoria is < 0 or > 4 ? Fallo("adr_categoria", "la categoría de transporte va de 0 a 4.")
            : adr.Cantidad is < 0 or >= 100_000_000m ? Fallo("adr_cantidad", "la cantidad de mercancía peligrosa no es válida.")
            : null;

        Error Fallo(string codigo, string mensaje) => Error.Validacion("cartaporte." + codigo, $"Mercancía {linea}: {mensaje}");
    }

    internal void FijarAdr(AdrLineaCarta? adr)
    {
        AdrTexto = adr?.Texto?.Trim();
        AdrNumeroOnu = adr is null ? null : MercanciaPeligrosa.LimpiarOnu(adr.NumeroOnu) ?? (OnuEnElTexto().Match(adr.Texto ?? string.Empty) is { Success: true } m ? m.Groups[1].Value : null);
        AdrCategoria = adr?.Categoria;
        AdrCantidad = adr?.Cantidad is { } c ? Math.Round(c, 3, MidpointRounding.AwayFromZero) : null;
        AdrMedida = adr?.Medida;
        AdrRegimen = adr?.Regimen;
    }

    [GeneratedRegex(@"\bUN\s*(\d{4})\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex OnuEnElTexto();
}

// Mercancías peligrosas: lo que suma el vehículo y lo que falta para poder circular con ellas.
public sealed partial class CartaPorte
{
    /// <summary>Lo que lleva de mercancía peligrosa. Null = nada.</summary>
    public ResumenAdrCarta? Adr
    {
        get
        {
            if (!_lineas.Exists(l => l.AdrRegimen is not null))
            {
                return null;
            }

            var completas = LineasAdr;
            var categorias = completas.Where(l => l.AdrCategoria is not null).GroupBy(l => l.AdrCategoria!.Value).OrderBy(g => g.Key)
                .Select(g => new CategoriaAdrCarta(g.Key, g.Where(l => l.AdrMedida == MedidaAdr.Litros).Sum(l => l.AdrCantidad ?? 0m), g.Where(l => l.AdrMedida != MedidaAdr.Litros).Sum(l => l.AdrCantidad ?? 0m),
                    g.Key == 0 ? null : g.Sum(l => l.PuntosAdr ?? 0m)))
                .ToList();
            var puntos = categorias.Sum(c => c.Puntos ?? 0m);
            return new ResumenAdrCarta(categorias, puntos, puntos > ExencionAdr.PuntosMaximos || categorias.Exists(c => c.Puntos is null),
                _lineas.Where(l => l.AdrRegimen == RegimenAdr.CantidadLimitada).Sum(l => l.PesoKg));
        }
    }

    private List<LineaCartaPorte> LineasAdr => _lineas.Where(l => l.AdrRegimen == RegimenAdr.Completo).OrderBy(l => l.Orden).ToList();

    // El ADR pide su documento también a quien transporta lo suyo.
    private IEnumerable<string> PendientesAdr()
    {
        foreach (var l in LineasAdr)
        {
            if (l.AdrCantidad is not > 0)
            {
                yield return $"{(l.AdrMedida == MedidaAdr.Litros ? "litros" : "kilos")} de {l.NombreAdr}";
            }

            if (l.AdrCategoria is null)
            {
                yield return $"categoría de transporte de {l.NombreAdr}";
            }

            if (l.Bultos == 0 && !string.Equals(l.Embalaje, "Granel", StringComparison.OrdinalIgnoreCase))
            {
                yield return $"bultos de {l.NombreAdr}";
            }
        }

        // El conductor de una agencia lo pone ella.
        if (Adr is not { PideAdr: true } || Modalidad == ModalidadTransporte.Agencia)
        {
            yield break;
        }

        if (ConductorNombre is null)
        {
            yield return "conductor con certificado ADR";
        }
        else if (ConductorAdrHasta is not { } hasta)
        {
            yield return "certificado ADR del conductor";
        }
        else if (hasta < (FechaCarga ?? FechaExpedicion))
        {
            yield return $"certificado ADR del conductor en vigor (caduca el {hasta:dd/MM/yyyy})";
        }
    }
}
