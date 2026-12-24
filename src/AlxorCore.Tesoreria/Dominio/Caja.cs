using AlxorCore.Nucleo.Comun;
using AlxorCore.Nucleo.Dominio;
using AlxorCore.Nucleo.Resultados;
using AlxorCore.Organizacion.Dominio;

namespace AlxorCore.Tesoreria.Dominio;

/// <summary>Los datos de la ficha de una caja.</summary>
/// <param name="Codigo">Único en la empresa.</param>
public sealed record DatosCaja(string? Codigo, string? Nombre)
{
    /// <summary>De dónde sale lo que se vende en ella. Null = del almacén por defecto o, si no lo tiene, de donde haya.</summary>
    public Guid? AlmacenId { get; init; }

    /// <summary>A qué centro de coste van sus ventas. Null = al de cada artículo.</summary>
    public Guid? CentroCosteId { get; init; }

    /// <summary>Con qué serie salen sus tickets. Null = la de la empresa. Cada establecimiento puede llevar la suya (Reglamento de facturación, art. 6.1.a).</summary>
    public string? SerieTickets { get; init; }

    /// <summary>Con qué serie salen las facturas que se dan en ella. Null = la del cliente o la de la empresa.</summary>
    public string? SerieFacturas { get; init; }

    /// <summary>El cambio con el que se suele abrir.</summary>
    public decimal FondoHabitual { get; init; }

    /// <summary>Con más efectivo que este se avisa de que conviene llevarse una parte. Null = no se avisa.</summary>
    public decimal? EfectivoMaximo { get; init; }

    /// <summary>Con qué se puede cobrar en ella. Null o vacío = con todo.</summary>
    public IReadOnlyList<string>? Metodos { get; init; }

    /// <summary>Quien la cierra cuenta lo que hay sin ver lo que debería haber.</summary>
    public bool ArqueoCiego { get; init; }

    public string? Observaciones { get; init; }
}

/// <summary>Un puesto en el que se cobra: el cajón con su dinero, el almacén del que vende y las series con las que emite.</summary>
public sealed class Caja : RaizAgregadoEmpresa<Guid>
{
    public const int LongitudMaximaCodigo = 20;
    public const int LongitudMaximaNombre = 80;
    public const int LongitudMaximaObservaciones = 1000;
    public const int LongitudMaximaMetodo = 40;
    public const int MetodosMaximos = 10;

    /// <summary>Más dinero que este en un cajón es que hay un cero de más.</summary>
    public const decimal ImporteMaximo = 1_000_000m;

    private Caja(Guid id) : base(id, Guid.Empty)
    {
        Codigo = null!;
        Nombre = null!;
    }

    private Caja(Guid id, Guid empresaId, DateTimeOffset ahora) : base(id, empresaId)
    {
        Codigo = string.Empty;
        Nombre = string.Empty;
        Activa = true;
        CreadoEn = ahora;
    }

    public string Codigo { get; private set; }

    public string Nombre { get; private set; }

    public Guid? AlmacenId { get; private set; }

    public Guid? CentroCosteId { get; private set; }

    public string? SerieTickets { get; private set; }

    public string? SerieFacturas { get; private set; }

    public decimal FondoHabitual { get; private set; }

    public decimal? EfectivoMaximo { get; private set; }

    /// <summary>Vacía = con todo.</summary>
    public IReadOnlyList<string> Metodos { get; private set; } = [];

    public bool ArqueoCiego { get; private set; }

    public string? Observaciones { get; private set; }

    /// <summary>De baja no se abre, pero sus cierres se conservan.</summary>
    public bool Activa { get; private set; }

    public DateTimeOffset CreadoEn { get; private set; }

    public static Resultado<Caja> Crear(Guid empresaId, DatosCaja datos, DateTimeOffset ahora)
    {
        var caja = new Caja(Guid.NewGuid(), empresaId, ahora);
        var puestos = caja.Actualizar(datos);
        return puestos.EsFallo ? Resultado.Fallo<Caja>(puestos.Error) : Resultado.Ok(caja);
    }

    /// <summary>Pone los datos de la ficha. Si algo no vale no cambia nada.</summary>
    public Resultado Actualizar(DatosCaja datos)
    {
        ArgumentNullException.ThrowIfNull(datos);
        var codigo = Limpio(datos.Codigo);
        var nombre = Limpio(datos.Nombre);
        var observaciones = Limpio(datos.Observaciones);
        if (codigo is null || nombre is null)
        {
            return Fallo("caja.sin_nombre", "La caja necesita un código y un nombre.");
        }

        if (codigo.Length > LongitudMaximaCodigo || nombre.Length > LongitudMaximaNombre || observaciones?.Length > LongitudMaximaObservaciones)
        {
            return Fallo("caja.texto_largo", $"El código admite {LongitudMaximaCodigo} caracteres, el nombre {LongitudMaximaNombre} y las observaciones {LongitudMaximaObservaciones}.");
        }

        var tickets = Limpio(datos.SerieTickets)?.ToUpperInvariant();
        var facturas = Limpio(datos.SerieFacturas)?.ToUpperInvariant();
        foreach (var serie in new[] { tickets, facturas })
        {
            if (serie is not null && (serie.Length > SerieNumeracion.LongitudMaximaPrefijo || serie.Contains('/') || serie.Any(char.IsWhiteSpace)))
            {
                return Fallo("caja.serie_no_valida", $"Una serie lleva como mucho {SerieNumeracion.LongitudMaximaPrefijo} letras y números, sin espacios ni barras.");
            }
        }

        // Tickets, facturas y rectificativas van en series distintas (Reglamento de facturación, arts. 6.1.a y 7.1.a).
        if (tickets is SerieNumeracion.PrefijoFacturaPorDefecto or SerieRectificativas || (tickets ?? SerieTicketsPorDefecto) == facturas || facturas == SerieRectificativas)
        {
            return Fallo("caja.serie_mezclada", "Los tickets, las facturas y las rectificativas van cada uno en su serie: elige otra.");
        }

        var fondo = Redondeo.Dos(datos.FondoHabitual);
        var maximo = datos.EfectivoMaximo is { } tope and not 0m ? Redondeo.Dos(tope) : (decimal?)null;
        if (fondo is < 0m or > ImporteMaximo || maximo is < 0m or > ImporteMaximo)
        {
            return Fallo("caja.importe_no_valido", "Los importes de la caja no pueden ser negativos ni tan altos.");
        }

        if (maximo < fondo)
        {
            return Fallo("caja.maximo_menor", "El efectivo máximo no puede ser menos que el cambio con el que se abre.");
        }

        var metodos = (datos.Metodos ?? []).Select(Limpio).OfType<string>().Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        if (metodos.Count > MetodosMaximos || metodos.Exists(m => m.Length > LongitudMaximaMetodo))
        {
            return Fallo("caja.metodos_no_validos", $"Una caja cobra como mucho de {MetodosMaximos} maneras, con nombres de hasta {LongitudMaximaMetodo} caracteres.");
        }

        (Codigo, Nombre, Observaciones) = (codigo, nombre, observaciones);
        (AlmacenId, CentroCosteId) = (Alguno(datos.AlmacenId), Alguno(datos.CentroCosteId));
        (SerieTickets, SerieFacturas) = (tickets, facturas);
        (FondoHabitual, EfectivoMaximo) = (fondo, maximo);
        (Metodos, ArqueoCiego) = (metodos, datos.ArqueoCiego);
        return Resultado.Ok();
    }

    public void Activar(bool activa) => Activa = activa;

    /// <summary>¿Se puede cobrar así en ella?</summary>
    public bool Admite(string metodo) => Metodos.Count == 0 || Metodos.Contains(metodo, StringComparer.OrdinalIgnoreCase);

    /// <summary>La de los tickets, si no se dice otra.</summary>
    private const string SerieTicketsPorDefecto = "T";

    private const string SerieRectificativas = "R";

    private static string? Limpio(string? texto) => string.IsNullOrWhiteSpace(texto) ? null : texto.Trim();

    private static Guid? Alguno(Guid? id) => id == Guid.Empty ? null : id;

    private static Resultado Fallo(string codigo, string mensaje) => Resultado.Fallo(Error.Validacion(codigo, mensaje));
}
