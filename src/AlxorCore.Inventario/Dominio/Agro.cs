using AlxorCore.Nucleo.Dominio;
using AlxorCore.Nucleo.Resultados;
using AlxorCore.Nucleo.Tiempo;

namespace AlxorCore.Inventario.Dominio;

/// <summary>
/// Finca (parcela de cultivo): el origen físico de la mercancía agrícola. Base de la trazabilidad
/// de campo (palé → partida → finca). Identidad lógica: empresa · código.
/// </summary>
public sealed class Finca : RaizAgregadoEmpresa<Guid>
{
    public const int LongitudMaximaCodigo = 40;
    public const int LongitudMaximaNombre = 120;

    private Finca(Guid id) : base(id, Guid.Empty) { Codigo = null!; Nombre = null!; }

    private Finca(Guid id, Guid empresaId, string codigo, string nombre, string? provincia, string? referenciaSigpac, decimal? superficieHa)
        : base(id, empresaId)
    {
        Codigo = codigo;
        Nombre = nombre;
        Provincia = provincia;
        ReferenciaSigpac = referenciaSigpac;
        SuperficieHa = superficieHa;
        Activa = true;
    }

    public string Codigo { get; private set; }

    public string Nombre { get; private set; }

    public string? Provincia { get; private set; }

    /// <summary>Referencia SIGPAC de la parcela (catastro agrícola), si se conoce.</summary>
    public string? ReferenciaSigpac { get; private set; }

    public decimal? SuperficieHa { get; private set; }

    public bool Activa { get; private set; }

    public static Resultado<Finca> Crear(Guid empresaId, string? codigo, string? nombre, string? provincia = null, string? referenciaSigpac = null, decimal? superficieHa = null)
    {
        if (string.IsNullOrWhiteSpace(codigo))
        {
            return Resultado.Fallo<Finca>(Error.Validacion("finca.codigo_vacio", "El código de la finca es obligatorio."));
        }

        if (string.IsNullOrWhiteSpace(nombre))
        {
            return Resultado.Fallo<Finca>(Error.Validacion("finca.nombre_vacio", "El nombre de la finca es obligatorio."));
        }

        if (superficieHa is < 0m)
        {
            return Resultado.Fallo<Finca>(Error.Validacion("finca.superficie_invalida", "La superficie no puede ser negativa."));
        }

        return Resultado.Ok(new Finca(Guid.NewGuid(), empresaId, codigo!.Trim(), nombre!.Trim(),
            string.IsNullOrWhiteSpace(provincia) ? null : provincia.Trim(),
            string.IsNullOrWhiteSpace(referenciaSigpac) ? null : referenciaSigpac.Trim(),
            superficieHa));
    }
}

/// <summary>
/// Partida de campo: una recolección concreta de un artículo en una finca (lo que entra del campo
/// antes de clasificar). Enlaza el lote de almacén con su finca y cultivo de origen, cerrando la
/// trazabilidad agro. Identidad lógica: empresa · código.
/// </summary>
public sealed class Partida : RaizAgregadoEmpresa<Guid>
{
    public const int LongitudMaximaCodigo = 60;

    private Partida(Guid id) : base(id, Guid.Empty) { Codigo = null!; }

    private Partida(Guid id, Guid empresaId, string codigo, Guid? productoId, Guid? fincaId, string? cultivo, DateOnly? fechaRecoleccion, int? campania, string? observaciones, DateTimeOffset ahora)
        : base(id, empresaId)
    {
        Codigo = codigo;
        ProductoId = productoId;
        FincaId = fincaId;
        Cultivo = cultivo;
        FechaRecoleccion = fechaRecoleccion;
        Campania = campania;
        Observaciones = observaciones;
        CreadoEn = ahora;
    }

    public string Codigo { get; private set; }

    public Guid? ProductoId { get; private set; }

    public Guid? FincaId { get; private set; }

    /// <summary>Cultivo o variedad (p. ej. «Tomate rama», «Naranja Navelina»).</summary>
    public string? Cultivo { get; private set; }

    public DateOnly? FechaRecoleccion { get; private set; }

    /// <summary>Campaña agrícola (año de la cosecha).</summary>
    public int? Campania { get; private set; }

    public string? Observaciones { get; private set; }

    public DateTimeOffset CreadoEn { get; private set; }

    public static Resultado<Partida> Crear(Guid empresaId, string? codigo, Guid? productoId, Guid? fincaId, string? cultivo, DateOnly? fechaRecoleccion, int? campania, string? observaciones, IReloj reloj)
    {
        ArgumentNullException.ThrowIfNull(reloj);
        if (string.IsNullOrWhiteSpace(codigo))
        {
            return Resultado.Fallo<Partida>(Error.Validacion("partida.codigo_vacio", "El código de la partida es obligatorio."));
        }

        if (campania is < 2000 or > 2100)
        {
            return Resultado.Fallo<Partida>(Error.Validacion("partida.campania_invalida", "La campaña debe ser un año válido."));
        }

        return Resultado.Ok(new Partida(Guid.NewGuid(), empresaId, codigo!.Trim(), productoId, fincaId,
            string.IsNullOrWhiteSpace(cultivo) ? null : cultivo.Trim(), fechaRecoleccion, campania,
            string.IsNullOrWhiteSpace(observaciones) ? null : observaciones.Trim(), reloj.AhoraUtc));
    }
}
