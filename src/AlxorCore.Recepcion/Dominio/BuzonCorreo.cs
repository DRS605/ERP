using AlxorCore.Nucleo.Comun;
using AlxorCore.Nucleo.Dominio;
using AlxorCore.Nucleo.Resultados;

namespace AlxorCore.Recepcion.Dominio;

/// <summary>Cómo se cifra la conexión con el servidor de correo.</summary>
public enum SeguridadBuzon
{
    /// <summary>Cifrada desde el principio (puerto 993).</summary>
    Ssl = 1,

    /// <summary>Se cifra después de conectar (puerto 143).</summary>
    StartTls = 2,
}

/// <summary>Los datos de conexión de un buzón, sin su contraseña.</summary>
/// <param name="CarpetaProcesados">A la que se mueven los correos leídos. Null = se quedan donde están.</param>
/// <param name="Responsable">Quien recibe los avisos del buzón. Null = nadie.</param>
public sealed record DatosBuzon(string? Servidor, int Puerto, SeguridadBuzon Seguridad, string? Usuario, string? Carpeta, string? CarpetaProcesados, int IntervaloMinutos, bool Activo, Guid? Responsable);

/// <summary>
/// El buzón de correo en el que una empresa recibe las facturas de sus proveedores. La contraseña se guarda cifrada con las claves de la instalación. Recuerda el último correo leído,
/// de modo que uno que alguien ya ha abierto desde otro programa no se queda sin recoger.
/// </summary>
public sealed class BuzonCorreo : RaizAgregadoEmpresa<Guid>
{
    public const int LongitudServidor = 200;
    public const int LongitudUsuario = 320;
    public const int LongitudCarpeta = 200;
    public const int LongitudError = 500;
    public const int LongitudClave = 500;
    public const string Entrada = "INBOX";
    public const int IntervaloMinimo = 1;
    public const int IntervaloMaximo = 1440;

    /// <summary>Las veces seguidas que falla antes de avisar: un corte pasajero no es un aviso.</summary>
    public const int FallosParaAvisar = 3;

    private BuzonCorreo(Guid id)
        : base(id, Guid.Empty)
    {
        Servidor = Usuario = Carpeta = null!;
        ClaveCifrada = [];
    }

    private BuzonCorreo(Guid id, Guid empresaId)
        : base(id, empresaId)
    {
        Servidor = Usuario = string.Empty;
        Carpeta = Entrada;
        ClaveCifrada = [];
    }

    public string Servidor { get; private set; }

    public int Puerto { get; private set; }

    public SeguridadBuzon Seguridad { get; private set; }

    public string Usuario { get; private set; }

    public byte[] ClaveCifrada { get; private set; }

    public string Carpeta { get; private set; }

    public string? CarpetaProcesados { get; private set; }

    public int IntervaloMinutos { get; private set; }

    public bool Activo { get; private set; }

    public Guid? ResponsableId { get; private set; }

    /// <summary>La numeración de los correos de la carpeta: si el servidor la cambia, la posición ya no sirve.</summary>
    public long? Validez { get; private set; }

    /// <summary>El número del último correo leído.</summary>
    public long? UltimoCorreo { get; private set; }

    public DateTimeOffset? RevisadoEn { get; private set; }

    public string? UltimoError { get; private set; }

    public int FallosSeguidos { get; private set; }

    public static BuzonCorreo Nuevo(Guid empresaId) => new(Guid.NewGuid(), empresaId);

    /// <param name="claveCifrada">Null = la que tenía.</param>
    public Resultado Configurar(DatosBuzon d, byte[]? claveCifrada)
    {
        ArgumentNullException.ThrowIfNull(d);
        var (servidor, usuario) = (d.Servidor?.Trim() ?? string.Empty, d.Usuario?.Trim() ?? string.Empty);
        var carpeta = string.IsNullOrWhiteSpace(d.Carpeta) ? Entrada : d.Carpeta.Trim();
        var procesados = string.IsNullOrWhiteSpace(d.CarpetaProcesados) ? null : d.CarpetaProcesados.Trim();
        var falta = servidor.Length == 0 || Uri.CheckHostName(servidor) == UriHostNameType.Unknown || servidor.Length > LongitudServidor ? ("buzon.servidor", "Indica el servidor de correo entrante (IMAP).")
            : d.Puerto is < 1 or > 65535 ? ("buzon.puerto", "El puerto debe estar entre 1 y 65535.")
            : !Enum.IsDefined(d.Seguridad) ? ("buzon.seguridad", "Indica la seguridad de la conexión.")
            : usuario.Length is 0 or > LongitudUsuario ? ("buzon.usuario", "Indica el usuario del buzón.")
            : claveCifrada is null && ClaveCifrada.Length == 0 ? ("buzon.clave", "Indica la contraseña del buzón.")
            : carpeta.Length > LongitudCarpeta || procesados?.Length > LongitudCarpeta ? ("buzon.carpeta", $"El nombre de una carpeta admite {LongitudCarpeta} caracteres como máximo.")
            : string.Equals(carpeta, procesados, StringComparison.OrdinalIgnoreCase) ? ("buzon.carpeta", "La carpeta de correos procesados debe ser distinta de la carpeta de entrada.")
            : d.IntervaloMinutos is < IntervaloMinimo or > IntervaloMaximo ? ("buzon.intervalo", $"La revisión debe hacerse cada {IntervaloMinimo} a {IntervaloMaximo} minutos.")
            : ((string, string)?)null;
        if (falta is { } f)
        {
            return Resultado.Fallo(Error.Validacion(f.Item1, f.Item2));
        }

        // En otro buzón u otra carpeta los correos se numeran de nuevo.
        if (!string.Equals(servidor, Servidor, StringComparison.OrdinalIgnoreCase) || !string.Equals(usuario, Usuario, StringComparison.OrdinalIgnoreCase) || !string.Equals(carpeta, Carpeta, StringComparison.Ordinal))
        {
            (Validez, UltimoCorreo) = (null, null);
        }

        (Servidor, Puerto, Seguridad, Usuario, Carpeta, CarpetaProcesados) = (servidor, d.Puerto, d.Seguridad, usuario, carpeta, procesados);
        (IntervaloMinutos, Activo, ResponsableId) = (d.IntervaloMinutos, d.Activo, d.Responsable);
        ClaveCifrada = claveCifrada ?? ClaveCifrada;
        (UltimoError, FallosSeguidos) = (null, 0);
        return Resultado.Ok();
    }

    public bool TocaRevisar(DateTimeOffset ahora) => Activo && (RevisadoEn is not { } r || ahora - r >= TimeSpan.FromMinutes(IntervaloMinutos));

    /// <summary>Hasta dónde se ha leído.</summary>
    public void Leido(long validez, long correo) => (Validez, UltimoCorreo) = (validez, Validez == validez && UltimoCorreo > correo ? UltimoCorreo : correo);

    /// <returns>Si toca avisar del fallo a su responsable.</returns>
    public bool Revisado(DateTimeOffset ahora, string? error)
    {
        RevisadoEn = ahora;
        UltimoError = error is { Length: > LongitudError } ? error[..LongitudError] : error;
        FallosSeguidos = error is null ? 0 : FallosSeguidos + 1;
        return FallosSeguidos == FallosParaAvisar;
    }
}
