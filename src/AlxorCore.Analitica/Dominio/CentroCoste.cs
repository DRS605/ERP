using AlxorCore.Nucleo.Dominio;
using AlxorCore.Nucleo.Resultados;
using AlxorCore.Nucleo.Tiempo;

namespace AlxorCore.Analitica.Dominio;

/// <summary>
/// Centro de coste: una dimensión analítica propia de la empresa para imputar gastos e ingresos
/// (departamentos, obras, delegaciones, líneas de negocio…) y analizar el resultado por centro.
/// La <see cref="Codigo"/> es un identificador corto y único por empresa.
/// </summary>
public sealed class CentroCoste : RaizAgregadoEmpresa<Guid>
{
    public const int LongitudMaximaCodigo = 20;
    public const int LongitudMaximaNombre = 100;

    private CentroCoste(Guid id)
        : base(id, Guid.Empty)
    {
        Codigo = null!;
        Nombre = null!;
    }

    private CentroCoste(Guid id, Guid empresaId, string codigo, string nombre, DateTimeOffset ahora)
        : base(id, empresaId)
    {
        Codigo = codigo;
        Nombre = nombre;
        Activo = true;
        CreadoEn = ahora;
        ActualizadoEn = ahora;
    }

    /// <summary>Código corto del centro (único por empresa, p. ej. «ADM», «OBRA-12»).</summary>
    public string Codigo { get; private set; }

    public string Nombre { get; private set; }

    /// <summary>Si el centro está activo (uno inactivo deja de ofrecerse pero conserva su histórico).</summary>
    public bool Activo { get; private set; }

    public DateTimeOffset CreadoEn { get; private set; }

    public DateTimeOffset ActualizadoEn { get; private set; }

    public static Resultado<CentroCoste> Crear(Guid empresaId, string? codigo, string? nombre, IReloj reloj)
    {
        ArgumentNullException.ThrowIfNull(reloj);

        var cod = codigo?.Trim();
        if (string.IsNullOrWhiteSpace(cod))
        {
            return Resultado.Fallo<CentroCoste>(Error.Validacion("centro.codigo_vacio", "El código del centro es obligatorio."));
        }

        if (cod.Length > LongitudMaximaCodigo)
        {
            return Resultado.Fallo<CentroCoste>(Error.Validacion("centro.codigo_largo", "El código es demasiado largo."));
        }

        var nom = nombre?.Trim();
        if (string.IsNullOrWhiteSpace(nom))
        {
            return Resultado.Fallo<CentroCoste>(Error.Validacion("centro.nombre_vacio", "El nombre del centro es obligatorio."));
        }

        if (nom.Length > LongitudMaximaNombre)
        {
            return Resultado.Fallo<CentroCoste>(Error.Validacion("centro.nombre_largo", "El nombre es demasiado largo."));
        }

        return Resultado.Ok(new CentroCoste(Guid.NewGuid(), empresaId, cod.ToUpperInvariant(), nom, reloj.AhoraUtc));
    }

    public Resultado Actualizar(string? codigo, string? nombre, bool activo, IReloj reloj)
    {
        ArgumentNullException.ThrowIfNull(reloj);

        var cod = codigo?.Trim();
        if (string.IsNullOrWhiteSpace(cod) || cod.Length > LongitudMaximaCodigo)
        {
            return Resultado.Fallo(Error.Validacion("centro.codigo_invalido", "El código del centro no es válido."));
        }

        var nom = nombre?.Trim();
        if (string.IsNullOrWhiteSpace(nom) || nom.Length > LongitudMaximaNombre)
        {
            return Resultado.Fallo(Error.Validacion("centro.nombre_invalido", "El nombre del centro no es válido."));
        }

        Codigo = cod.ToUpperInvariant();
        Nombre = nom;
        Activo = activo;
        ActualizadoEn = reloj.AhoraUtc;
        return Resultado.Ok();
    }
}
