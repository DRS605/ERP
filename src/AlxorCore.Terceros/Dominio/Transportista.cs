using AlxorCore.Nucleo.Dominio;
using AlxorCore.Nucleo.Resultados;
using AlxorCore.Nucleo.Tiempo;

namespace AlxorCore.Terceros.Dominio;

/// <summary>
/// Transportista (agencia o empresa de transporte) del grupo. Maestro para elegir quién reparte la
/// mercancía en albaranes, envíos y cartas de porte, y para asignar un transportista habitual al cliente.
/// </summary>
public sealed class Transportista : RaizAgregadoGrupo<Guid>
{
    public const int LongitudMaximaNombre = 150;
    public const int LongitudMaximaCodigo = 20;
    public const int LongitudMaximaTelefono = 30;

    private Transportista(Guid id)
        : base(id, Guid.Empty)
    {
        Nombre = null!;
    }

    private Transportista(Guid id, Guid grupoId, string nombre, string? codigo, string? nifFiscal, string? telefono, string? email, DateTimeOffset ahora)
        : base(id, grupoId)
    {
        Nombre = nombre;
        Codigo = codigo;
        NifFiscal = nifFiscal;
        Telefono = telefono;
        Email = email;
        Activo = true;
        CreadoEn = ahora;
        ActualizadoEn = ahora;
    }

    public string Nombre { get; private set; }

    /// <summary>Código corto opcional del transportista (p. ej. «SEUR», «MRW»).</summary>
    public string? Codigo { get; private set; }

    public string? NifFiscal { get; private set; }

    public string? Telefono { get; private set; }

    public string? Email { get; private set; }

    public bool Activo { get; private set; }

    public DateTimeOffset CreadoEn { get; private set; }

    public DateTimeOffset ActualizadoEn { get; private set; }

    public static Resultado<Transportista> Crear(Guid grupoId, string? nombre, string? codigo, string? nifFiscal, string? telefono, string? email, IReloj reloj)
    {
        ArgumentNullException.ThrowIfNull(reloj);

        var error = Validar(nombre);
        if (error is not null)
        {
            return Resultado.Fallo<Transportista>(error);
        }

        return Resultado.Ok(new Transportista(
            Guid.NewGuid(), grupoId, nombre!.Trim(), NormalizarCodigo(codigo), Normalizar(nifFiscal), Recortar(telefono, LongitudMaximaTelefono), Normalizar(email), reloj.AhoraUtc));
    }

    public Resultado Actualizar(string? nombre, string? codigo, string? nifFiscal, string? telefono, string? email, bool activo, IReloj reloj)
    {
        ArgumentNullException.ThrowIfNull(reloj);

        var error = Validar(nombre);
        if (error is not null)
        {
            return Resultado.Fallo(error);
        }

        Nombre = nombre!.Trim();
        Codigo = NormalizarCodigo(codigo);
        NifFiscal = Normalizar(nifFiscal);
        Telefono = Recortar(telefono, LongitudMaximaTelefono);
        Email = Normalizar(email);
        Activo = activo;
        ActualizadoEn = reloj.AhoraUtc;
        return Resultado.Ok();
    }

    private static Error? Validar(string? nombre)
    {
        if (string.IsNullOrWhiteSpace(nombre))
        {
            return Error.Validacion("transportista.nombre_vacio", "El transportista necesita un nombre.");
        }

        if (nombre.Trim().Length > LongitudMaximaNombre)
        {
            return Error.Validacion("transportista.nombre_largo", "El nombre del transportista es demasiado largo.");
        }

        return null;
    }

    private static string? Normalizar(string? valor) => string.IsNullOrWhiteSpace(valor) ? null : valor.Trim();

    private static string? Recortar(string? valor, int max)
    {
        var limpio = Normalizar(valor);
        return limpio is not null && limpio.Length > max ? limpio[..max] : limpio;
    }

    private static string? NormalizarCodigo(string? codigo)
    {
        if (string.IsNullOrWhiteSpace(codigo))
        {
            return null;
        }

        var limpio = codigo.Trim().ToUpperInvariant();
        return limpio.Length > LongitudMaximaCodigo ? limpio[..LongitudMaximaCodigo] : limpio;
    }
}
