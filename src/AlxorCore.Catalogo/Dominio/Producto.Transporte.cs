using AlxorCore.Nucleo.Resultados;

namespace AlxorCore.Catalogo.Dominio;

/// <summary>Cómo viaja una mercancía peligrosa según cómo va envasada.</summary>
public enum RegimenAdr
{
    /// <summary>Cumple el ADR entero (o la exención por cantidad del vehículo).</summary>
    Completo = 1,

    /// <summary>En cantidades limitadas (LQ): envases interiores pequeños, con su marca en el bulto.</summary>
    CantidadLimitada = 2,

    /// <summary>Fuera del ADR por la disposición especial 375: contaminante en envases de hasta 5 litros o 5 kilos.</summary>
    Exento = 3,
}

/// <summary>Lo que un artículo tiene de mercancía peligrosa.</summary>
/// <param name="NombreTecnico">Lo que contiene («glifosato»), para las designaciones que piden decirlo.</param>
/// <param name="Cantidad">Litros o kilos de mercancía peligrosa en una unidad base. Null = lo que salga de su unidad o de su peso.</param>
/// <param name="Contaminante">Es peligrosa para el medio ambiente además de por su clase.</param>
public sealed record DatosAdrArticulo(Guid MercanciaId, string? NombreTecnico = null, RegimenAdr Regimen = RegimenAdr.Completo, decimal? Cantidad = null, bool Contaminante = false);

/// <summary>Lo que abulta, pesa y ocupa una cantidad del artículo cuando se expide.</summary>
/// <param name="PesoKg">Peso bruto, con el embalaje. Null = la ficha no lleva peso.</param>
/// <param name="VolumenDm3">Null = no se sabe lo que ocupa.</param>
public sealed record CargaArticulo(int Bultos, string Unidad, decimal? PesoKg, decimal? VolumenDm3);

// Lo que hace falta para transportar el artículo: lo que ocupa, en qué bulto va y si es mercancía peligrosa.
public sealed partial class Producto
{
    public const int LongitudMaximaNombreTecnico = 200;

    /// <summary>Volumen escrito de una unidad base, en dm³ (litros). Null = el que sale de sus medidas.</summary>
    public decimal? Volumen { get; private set; }

    /// <summary>Lo que ocupa una unidad base, en dm³: lo escrito o lo que sale de sus medidas. Null = no se sabe.</summary>
    public decimal? VolumenEfectivo => Volumen ?? (Alto * Ancho * Fondo is { } cm3 ? Math.Round(cm3 / 1000m, 3, MidpointRounding.AwayFromZero) : null);

    /// <summary>Unidad en la que va cuando se transporta (la caja, el palé): una de cada es un bulto. Null = la de venta.</summary>
    public string? UnidadBulto { get; private set; }

    public string UnidadBultoEfectiva => UnidadBulto ?? UnidadVentaEfectiva;

    /// <summary>Su entrada en la lista del ADR (<see cref="MercanciaPeligrosa"/>). Null = no es mercancía peligrosa.</summary>
    public Guid? MercanciaPeligrosaId { get; private set; }

    public string? AdrNombreTecnico { get; private set; }

    /// <summary>Null = no es mercancía peligrosa.</summary>
    public RegimenAdr? AdrRegimen { get; private set; }

    /// <summary>Litros o kilos de mercancía peligrosa en una unidad base, si no salen de su unidad o de su peso.</summary>
    public decimal? AdrCantidad { get; private set; }

    public bool AdrContaminante { get; private set; }

    /// <summary>Lo que tiene de mercancía peligrosa. Null = no lo es.</summary>
    public DatosAdrArticulo? Adr => MercanciaPeligrosaId is { } id ? new DatosAdrArticulo(id, AdrNombreTecnico, AdrRegimen ?? RegimenAdr.Completo, AdrCantidad, AdrContaminante) : null;

    /// <summary>
    /// Fija la unidad en la que se transporta: la base u otra de las suyas. La que tenía y ya no es del artículo se quita, y vuelve a
    /// ser la de venta.
    /// </summary>
    public Resultado EstablecerBulto(string? unidad)
    {
        var codigo = NormalizarUnidadOpcional(unidad);
        var propia = codigo is null ? null : UnidadPropia(codigo);
        if (codigo is not null && propia is null && !Iguales(codigo, UnidadBulto))
        {
            return Fallo("producto.bulto_desconocido", $"«{codigo}» no es una unidad de este artículo: añádela antes de decir que se transporta en ella.");
        }

        UnidadBulto = propia;
        return Resultado.Ok();
    }

    /// <summary>Fija lo que tiene de mercancía peligrosa (null = nada).</summary>
    public Resultado EstablecerAdr(DatosAdrArticulo? adr)
    {
        var nombre = TextoCorto(adr?.NombreTecnico, int.MaxValue);
        if (nombre is { Length: > LongitudMaximaNombreTecnico })
        {
            return Fallo("producto.nombre_tecnico_largo", $"El nombre técnico de la mercancía peligrosa tiene como mucho {LongitudMaximaNombreTecnico} caracteres.");
        }

        if (adr is not null && !Enum.IsDefined(adr.Regimen))
        {
            return Fallo("producto.regimen_adr", "El régimen de transporte de la mercancía peligrosa no es válido.");
        }

        MercanciaPeligrosaId = adr?.MercanciaId;
        AdrNombreTecnico = nombre;
        AdrRegimen = adr?.Regimen;
        AdrCantidad = Positivo(adr?.Cantidad is { } c ? Math.Round(c, 6, MidpointRounding.AwayFromZero) : null);
        AdrContaminante = adr?.Contaminante ?? false;
        return Resultado.Ok();
    }

    /// <summary>
    /// Lo que ocupa una <paramref name="unidad"/> del artículo, en dm³: lo escrito en ella o, si no, lo que contiene. Null si no se sabe o
    /// si el artículo no se maneja en esa unidad.
    /// </summary>
    public decimal? VolumenDe(string? unidad)
    {
        var codigo = NormalizarUnidadOpcional(unidad);
        if (codigo is null || Iguales(codigo, Unidad))
        {
            return VolumenEfectivo;
        }

        return _unidades.Find(x => Iguales(x.Unidad, codigo)) is not { } u ? null
            : u.Volumen ?? (VolumenDe(u.EnUnidad) is { } contenido ? Math.Round(u.Cantidad * contenido, 3, MidpointRounding.AwayFromZero) : null);
    }

    /// <summary>Unidades base que lleva el bulto en el que se transporta.</summary>
    public decimal UnidadesPorBulto => FactorDe(UnidadBultoEfectiva) is { } f and > 0 ? f : 1m;

    /// <summary>Unidades base que lleva un palé. Null si no se maneja en palés.</summary>
    /// <param name="maestro">Las unidades de medida, que dicen cuál es un palé.</param>
    public decimal? UnidadesPorPale(IReadOnlyCollection<UnidadMedida> maestro) =>
        _unidades.Find(u => UnidadMedida.Buscar(maestro, u.Unidad) is { EsPale: true }) is { Factor: > 0m } pale ? pale.Factor : null;

    /// <summary>
    /// Lo que supone expedir una cantidad (en la unidad base): los bultos, contando entero el que no va lleno, el peso bruto y lo que
    /// ocupa. El último bulto pesa su embalaje y lo que lleva, y si se sabe lo que mide por fuera, ocupa lo mismo que lleno.
    /// </summary>
    public CargaArticulo Expedir(decimal cantidad)
    {
        var unidad = UnidadPropia(UnidadBultoEfectiva) ?? Unidad;
        var llenos = Math.Max(0m, cantidad) / UnidadesPorBulto;
        var bultos = (int)Math.Min(int.MaxValue, Math.Ceiling(Math.Round(llenos, 6)));
        var envase = _unidades.Find(x => Iguales(x.Unidad, unidad));
        var tara = envase?.Tara ?? 0m;
        return new CargaArticulo(
            bultos,
            unidad,
            PesoBrutoDe(unidad) is { } peso ? Math.Round((llenos * (peso - tara)) + (bultos * tara), 3, MidpointRounding.AwayFromZero) : null,
            VolumenDe(unidad) is { } volumen ? Math.Round((envase?.Volumen is null ? llenos : bultos) * volumen, 3, MidpointRounding.AwayFromZero) : null);
    }
}
