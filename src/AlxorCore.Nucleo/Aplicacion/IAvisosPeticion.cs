namespace AlxorCore.Nucleo.Aplicacion;

/// <summary>
/// Avisos que una operación correcta quiere que vea quien la hizo (por ejemplo, el aviso puesto en la ficha
/// de un cliente al facturarle). Los casos de uso los anotan durante la petición y la API los devuelve en la
/// cabecera <c>X-Avisos</c> de la respuesta, sin cambiar el cuerpo de cada documento. Vive lo que la petición.
/// </summary>
public interface IAvisosPeticion
{
    /// <summary>Anota un aviso (los repetidos se anotan una vez).</summary>
    void Avisar(string texto);

    /// <summary>Avisos anotados, en orden.</summary>
    IReadOnlyList<string> Avisos { get; }

    /// <summary>Se los lleva quien los va a decir de otra manera: ya no salen en la cabecera.</summary>
    IReadOnlyList<string> Recoger();
}

/// <summary>Implementación en memoria de <see cref="IAvisosPeticion"/> (una por petición).</summary>
public sealed class AvisosPeticion : IAvisosPeticion
{
    private readonly List<string> _avisos = [];

    public IReadOnlyList<string> Avisos => _avisos;

    public void Avisar(string texto)
    {
        if (!string.IsNullOrWhiteSpace(texto) && !_avisos.Contains(texto, StringComparer.Ordinal))
        {
            _avisos.Add(texto.Trim());
        }
    }

    public IReadOnlyList<string> Recoger()
    {
        var dichos = _avisos.ToList();
        _avisos.Clear();
        return dichos;
    }
}
