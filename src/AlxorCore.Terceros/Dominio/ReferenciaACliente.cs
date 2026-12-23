namespace AlxorCore.Terceros.Dominio;

/// <summary>Cómo se nombra a un cliente en un fichero que se importa: por su código o por su NIF.</summary>
public sealed record ReferenciaACliente
{
    /// <summary>De ocho caracteres en adelante, si lleva letras, es un NIF y no un código.</summary>
    private const int LongitudMinimaNif = 8;

    private readonly string _nif;
    private readonly string? _codigo;

    private ReferenciaACliente(string nif, string? codigo) => (_nif, _codigo) = (nif, codigo);

    /// <summary>Lo escrito, sin distinguir mayúsculas, espacios ni signos. Null si no hay nada.</summary>
    public static ReferenciaACliente? De(string? texto)
    {
        var limpio = SinSignos(texto);
        return limpio.Length == 0 ? null : new ReferenciaACliente(limpio, limpio.Length < LongitudMinimaNif || limpio.All(char.IsDigit) ? Cliente.NormalizarCodigo(limpio) : null);
    }

    public bool EsSuNif(string? nif) => SinSignos(nif) == _nif;

    /// <summary>¿Es su código? «0012», «C-12» y «12» son el mismo.</summary>
    public bool EsSuCodigo(string? codigo) => _codigo is not null && Cliente.NormalizarCodigo(codigo) == _codigo;

    /// <summary>El de la lista que tiene ese NIF o, si no lo tiene ninguno, el que tiene ese código.</summary>
    public T? En<T>(IEnumerable<T> lista, Func<T, string?> nif, Func<T, string?> codigo)
        where T : class
    {
        ArgumentNullException.ThrowIfNull(lista);
        var todos = lista as IReadOnlyCollection<T> ?? lista.ToList();
        return todos.FirstOrDefault(x => EsSuNif(nif(x))) ?? todos.FirstOrDefault(x => EsSuCodigo(codigo(x)));
    }

    private static string SinSignos(string? texto) => new string((texto ?? string.Empty).Where(char.IsLetterOrDigit).ToArray()).ToUpperInvariant();
}
