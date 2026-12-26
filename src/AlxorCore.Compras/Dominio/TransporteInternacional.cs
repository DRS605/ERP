using System.Text.RegularExpressions;
using AlxorCore.Nucleo.Comun;
using AlxorCore.Nucleo.Resultados;

namespace AlxorCore.Compras.Dominio;

/// <summary>Cómo viaja una mercancía que viene de otro país, para el despacho de aduana y la declaración Intrastat. Cualquier dato puede faltar.</summary>
/// <param name="Modo">Modalidad de transporte en la frontera, con el código de Intrastat (<see cref="ModosTransporte"/>).</param>
/// <param name="Contenedor">El contenedor o los contenedores, separados por comas.</param>
/// <param name="Medio">El buque, el vuelo o el tren.</param>
/// <param name="Conocimiento">Conocimiento de embarque, AWB o CMR.</param>
/// <param name="LugarCarga">El puerto o el aeropuerto de carga.</param>
/// <param name="LugarDescarga">El puerto o el aeropuerto de descarga.</param>
/// <param name="PaisExpedicion">De dónde sale (ISO 3166). Null = del país del proveedor.</param>
/// <param name="Naturaleza">Naturaleza de la transacción, con el código de Intrastat (<see cref="NaturalezasTransaccion"/>). Null = compraventa.</param>
public sealed partial record TransporteInternacional(string? Modo = null, string? Contenedor = null, string? Precinto = null, string? Medio = null, string? Conocimiento = null, string? LugarCarga = null,
    string? LugarDescarga = null, string? PaisExpedicion = null, string? Naturaleza = null)
{
    private static readonly char[] Separadores = [',', ';', '\n'];

    public const int LongitudMaximaContenedor = 200;
    public const int LongitudMaximaTexto = 80;

    /// <summary>Los contenedores que lleva, sin espacios ni guiones.</summary>
    public IEnumerable<string> Contenedores() => (Contenedor ?? string.Empty).Split(Separadores, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

    /// <summary>Los contenedores cuyo dígito de control no corresponde a su número: alguno está mal copiado.</summary>
    public IEnumerable<string> ContenedoresConError() => Contenedores().Where(c => NumeroIso().IsMatch(c) && DigitoDeControl(c) != c[^1] - '0');

    /// <summary>Comprueba los datos y los deja como se guardan. Sin ninguno, null.</summary>
    public static Resultado<TransporteInternacional?> Comprobar(TransporteInternacional? t)
    {
        if (t is null)
        {
            return Resultado.Ok<TransporteInternacional?>(null);
        }

        var suyo = new TransporteInternacional(Limpio(t.Modo), Limpio(string.Join(", ", t.Contenedores().Select(Compacto).Where(c => c.Length > 0).Distinct())), Limpio(t.Precinto), Limpio(t.Medio), Limpio(t.Conocimiento),
            Limpio(t.LugarCarga), Limpio(t.LugarDescarga), Limpio(t.PaisExpedicion)?.ToUpperInvariant(), Limpio(t.Naturaleza));
        var largo = suyo.Contenedor?.Length > LongitudMaximaContenedor ? Largo("Los contenedores no pueden", LongitudMaximaContenedor)
            : NoCabe(suyo.Precinto, "El precinto no puede") ?? NoCabe(suyo.Medio, "El buque o vuelo no puede") ?? NoCabe(suyo.Conocimiento, "El conocimiento de embarque no puede")
                ?? NoCabe(suyo.LugarCarga, "El lugar de carga no puede") ?? NoCabe(suyo.LugarDescarga, "El lugar de descarga no puede");
        return largo is not null ? Resultado.Fallo<TransporteInternacional?>(largo)
            : !ModosTransporte.EsValido(suyo.Modo) ? Resultado.Fallo<TransporteInternacional?>(Error.Validacion("albaran.modo_transporte", $"«{suyo.Modo}» no es una modalidad de transporte."))
            : !NaturalezasTransaccion.EsValida(suyo.Naturaleza) ? Resultado.Fallo<TransporteInternacional?>(Error.Validacion("albaran.naturaleza", $"«{suyo.Naturaleza}» no es una naturaleza de la transacción."))
            : suyo.PaisExpedicion is { } pais && !NombresDePais.Existe(pais) ? Resultado.Fallo<TransporteInternacional?>(Error.Validacion("albaran.pais", $"«{pais}» no es un código de país."))
            : Resultado.Ok(suyo == new TransporteInternacional() ? null : suyo);
    }

    // ISO 6346: cada letra vale lo suyo, saltando los múltiplos de once, y cada posición pesa el doble que la anterior.
    private static int DigitoDeControl(string contenedor)
    {
        const string Valores = "0123456789A?BCDEFGHIJK?LMNOPQRSTU?VWXYZ";
        var suma = contenedor.Take(10).Select((c, i) => Valores.IndexOf(c, StringComparison.Ordinal) << i).Sum();
        return suma % 11 % 10;
    }

    private static string Compacto(string c) => string.Concat(c.Where(x => !char.IsWhiteSpace(x) && x != '-')).ToUpperInvariant();

    private static string? Limpio(string? v) => string.IsNullOrWhiteSpace(v) ? null : v.Trim();

    private static Error? NoCabe(string? texto, string quien) => texto?.Length > LongitudMaximaTexto ? Largo(quien, LongitudMaximaTexto) : null;

    private static Error Largo(string quien, int maximo) => Error.Validacion("albaran.texto_largo", $"{quien} pasar de {maximo} caracteres.");

    [GeneratedRegex("^[A-Z]{4}[0-9]{7}$")]
    private static partial Regex NumeroIso();
}
