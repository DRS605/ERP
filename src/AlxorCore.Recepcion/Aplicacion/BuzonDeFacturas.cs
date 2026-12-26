using System.Text;
using AlxorCore.Nucleo.Aplicacion;
using AlxorCore.Nucleo.Autorizacion;
using AlxorCore.Nucleo.Comun;
using AlxorCore.Nucleo.Resultados;
using AlxorCore.Nucleo.Tiempo;
using AlxorCore.Recepcion.Dominio;

namespace AlxorCore.Recepcion.Aplicacion;

/// <summary>Un correo con sus adjuntos.</summary>
/// <param name="Correo">Su número en la carpeta.</param>
/// <param name="Validez">La numeración a la que pertenece.</param>
public sealed record CorreoEntrante(string Remitente, string Asunto, DateTimeOffset Fecha, IReadOnlyList<FicheroEntrante> Adjuntos, long Validez = 0, long Correo = 0);

/// <summary>Con qué se entra en un buzón.</summary>
public sealed record ConexionBuzon(string Servidor, int Puerto, SeguridadBuzon Seguridad, string Usuario, string Clave, string Carpeta, string? CarpetaProcesados);

/// <summary>Lee correos por IMAP. Los fallos de conexión no son excepciones: se devuelven con un mensaje que entiende quien configura el buzón.</summary>
public interface ILectorCorreo
{
    /// <summary>Entra en el buzón y abre sus carpetas, sin leer nada.</summary>
    /// <returns>Los correos que hay en la carpeta.</returns>
    Task<Resultado<int>> ProbarAsync(ConexionBuzon conexion, CancellationToken ct = default);

    /// <summary>Entrega uno a uno, por orden, los correos que faltan por leer. Cada uno se marca como leído, y se mueve si procede, cuando ya se ha tratado.</summary>
    /// <param name="validez">La numeración de la última lectura. Null = es la primera: solo los no leídos.</param>
    /// <param name="ultimo">El número del último que se leyó.</param>
    Task<Resultado<LecturaBuzon>> LeerAsync(ConexionBuzon conexion, long? validez, long? ultimo, Func<CorreoEntrante, CancellationToken, Task> tratar, CancellationToken ct = default);
}

/// <param name="Ultimo">El número del último correo de la carpeta, tenga o no adjuntos.</param>
public sealed record LecturaBuzon(long Validez, long Ultimo);

/// <summary>Avisa a quien se encarga del buzón.</summary>
public interface IAvisosDelBuzon
{
    Task AvisarAsync(Guid empresaId, Guid responsable, string asunto, string mensaje, bool urgente, CancellationToken ct = default);
}

public interface IRepositorioBuzones
{
    Task<BuzonCorreo?> ObtenerAsync(Guid empresaId, CancellationToken ct = default);

    void Agregar(BuzonCorreo buzon);

    void Quitar(BuzonCorreo buzon);

    /// <summary>Las empresas con un buzón activo al que le toca revisión.</summary>
    Task<IReadOnlyList<Guid>> EmpresasPorRevisarAsync(DateTimeOffset ahora, CancellationToken ct = default);
}

/// <summary>El buzón de una empresa. La contraseña no se devuelve nunca.</summary>
public sealed record BuzonDto(string Servidor, int Puerto, SeguridadBuzon Seguridad, string Usuario, bool ConClave, string Carpeta, string? CarpetaProcesados, int IntervaloMinutos, bool Activo, Guid? ResponsableId,
    string? Responsable, DateTimeOffset? RevisadoEn, string? UltimoError);

/// <param name="Clave">Null = la que tiene guardada.</param>
public sealed record BuzonComando(string? Servidor, int Puerto, SeguridadBuzon Seguridad, string? Usuario, string? Clave, string? Carpeta, string? CarpetaProcesados, int IntervaloMinutos, bool Activo, Guid? ResponsableId);

/// <summary>Consulta, guarda y prueba la configuración del buzón de facturas de la empresa.</summary>
public sealed class ConfiguracionBuzon
{
    private readonly IRepositorioBuzones _buzones;
    private readonly IUnidadDeTrabajoRecepcion _unidad;
    private readonly ICifradorSecretos _cifrador;
    private readonly ILectorCorreo _correo;
    private readonly IUsuariosDeEmpresa _usuarios;

    public ConfiguracionBuzon(IRepositorioBuzones buzones, IUnidadDeTrabajoRecepcion unidad, ICifradorSecretos cifrador, ILectorCorreo correo, IUsuariosDeEmpresa usuarios) =>
        (_buzones, _unidad, _cifrador, _correo, _usuarios) = (buzones, unidad, cifrador, correo, usuarios);

    /// <summary>Null si no se ha configurado.</summary>
    public async Task<BuzonDto?> ObtenerAsync(Guid empresaId, CancellationToken ct = default) =>
        await _buzones.ObtenerAsync(empresaId, ct).ConfigureAwait(false) is { } b ? await VistaAsync(b, ct).ConfigureAwait(false) : null;

    /// <summary>Quienes pueden recibir los avisos del buzón.</summary>
    public Task<IReadOnlyList<Autor>> ResponsablesAsync(Guid empresaId, CancellationToken ct = default) => _usuarios.ConPermisoAsync(empresaId, Permisos.RecepcionLeer, ct);

    public async Task<Resultado<BuzonDto>> GuardarAsync(Guid empresaId, BuzonComando c, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(c);
        await _unidad.BloquearAsync(Turnos.De("buzon", empresaId), ct).ConfigureAwait(false);
        var actual = await _buzones.ObtenerAsync(empresaId, ct).ConfigureAwait(false);
        var buzon = actual ?? BuzonCorreo.Nuevo(empresaId);
        if (c.Clave?.Length > BuzonCorreo.LongitudClave)
        {
            return Fallo(Error.Validacion("buzon.clave", $"La contraseña admite {BuzonCorreo.LongitudClave} caracteres como máximo."));
        }

        if (c.ResponsableId is { } quien && quien != buzon.ResponsableId && (await ResponsablesAsync(empresaId, ct).ConfigureAwait(false)).All(u => u.Id != quien))
        {
            return Fallo(Error.Validacion("buzon.responsable", "El responsable debe poder consultar las facturas recibidas de la empresa."));
        }

        // La contraseña guardada no se envía a un servidor distinto de aquel para el que se escribió.
        var conClave = string.IsNullOrEmpty(c.Clave) ? null : _cifrador.Cifrar(Encoding.UTF8.GetBytes(c.Clave));
        if (conClave is null && actual is not null && !string.Equals(actual.Servidor, c.Servidor?.Trim(), StringComparison.OrdinalIgnoreCase))
        {
            return Fallo(Error.Validacion("buzon.clave", "Indica la contraseña del buzón en el nuevo servidor."));
        }

        var configurado = buzon.Configurar(new DatosBuzon(c.Servidor, c.Puerto, c.Seguridad, c.Usuario, c.Carpeta, c.CarpetaProcesados, c.IntervaloMinutos, c.Activo, c.ResponsableId), conClave);
        if (configurado.EsFallo)
        {
            return Fallo(configurado.Error);
        }

        if (actual is null)
        {
            _buzones.Agregar(buzon);
        }

        await _unidad.GuardarCambiosAsync(ct).ConfigureAwait(false);
        return Resultado.Ok(await VistaAsync(buzon, ct).ConfigureAwait(false));
    }

    public async Task<Resultado> QuitarAsync(Guid empresaId, CancellationToken ct = default)
    {
        await _unidad.BloquearAsync(Turnos.De("buzon", empresaId), ct).ConfigureAwait(false);
        if (await _buzones.ObtenerAsync(empresaId, ct).ConfigureAwait(false) is not { } buzon)
        {
            return Resultado.Fallo(RevisarBuzon.SinBuzon());
        }

        _buzones.Quitar(buzon);
        await _unidad.GuardarCambiosAsync(ct).ConfigureAwait(false);
        return Resultado.Ok();
    }

    /// <summary>Entra en el buzón con esos datos, sin guardarlos.</summary>
    /// <returns>Los correos que hay en la carpeta.</returns>
    public async Task<Resultado<int>> ProbarAsync(Guid empresaId, BuzonComando c, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(c);
        var guardado = await _buzones.ObtenerAsync(empresaId, ct).ConfigureAwait(false);
        var clave = c.Clave;
        if (string.IsNullOrEmpty(clave) && guardado is not null && string.Equals(guardado.Servidor, c.Servidor?.Trim(), StringComparison.OrdinalIgnoreCase))
        {
            clave = Clave(guardado, _cifrador);
        }

        if (string.IsNullOrEmpty(clave))
        {
            return Resultado.Fallo<int>(Error.Validacion("buzon.clave", "Indica la contraseña del buzón."));
        }

        var borrador = BuzonCorreo.Nuevo(empresaId);
        var vale = borrador.Configurar(new DatosBuzon(c.Servidor, c.Puerto, c.Seguridad, c.Usuario, c.Carpeta, c.CarpetaProcesados, c.IntervaloMinutos, c.Activo, null), [0]);
        return vale.EsFallo ? Resultado.Fallo<int>(vale.Error) : await _correo.ProbarAsync(Conexion(borrador, clave), ct).ConfigureAwait(false);
    }

    internal static ConexionBuzon Conexion(BuzonCorreo b, string clave) => new(b.Servidor, b.Puerto, b.Seguridad, b.Usuario, clave, b.Carpeta, b.CarpetaProcesados);

    /// <summary>Null si no se puede descifrar: se ha cambiado de servidor sin llevar sus claves.</summary>
    internal static string? Clave(BuzonCorreo b, ICifradorSecretos cifrador) => cifrador.Descifrar(b.ClaveCifrada) is { } bytes ? Encoding.UTF8.GetString(bytes) : null;

    private async Task<BuzonDto> VistaAsync(BuzonCorreo b, CancellationToken ct)
    {
        var responsable = b.ResponsableId is { } id ? (await _usuarios.NombresAsync([id], ct).ConfigureAwait(false)).GetValueOrDefault(id) : null;
        return new BuzonDto(b.Servidor, b.Puerto, b.Seguridad, b.Usuario, b.ClaveCifrada.Length > 0, b.Carpeta, b.CarpetaProcesados, b.IntervaloMinutos, b.Activo, b.ResponsableId, responsable, b.RevisadoEn, b.UltimoError);
    }

    private static Resultado<BuzonDto> Fallo(Error error) => Resultado.Fallo<BuzonDto>(error);
}

/// <param name="Altas">Las facturas nuevas.</param>
/// <param name="Repetidas">Las que ya se habían recibido.</param>
/// <param name="NoAdmitidos">Los adjuntos que no se han podido recoger, con su motivo.</param>
public sealed record RevisionBuzon(int Correos, int Altas, int Repetidas, IReadOnlyList<string> NoAdmitidos);

/// <summary>
/// Revisa el buzón de la empresa y da entrada a las facturas de los correos nuevos. Cada correo se guarda antes de marcarlo como leído: si algo falla a medias, el siguiente intento
/// continúa donde se quedó y no se pierde ni se repite ninguna factura.
/// </summary>
public sealed class RevisarBuzon
{
    private readonly IRepositorioBuzones _buzones;
    private readonly ILectorCorreo _correo;
    private readonly EntradaDeFacturas _entrada;
    private readonly ICifradorSecretos _cifrador;
    private readonly IUnidadDeTrabajoRecepcion _unidad;
    private readonly IAvisosDelBuzon _avisos;
    private readonly IReloj _reloj;

    public RevisarBuzon(IRepositorioBuzones buzones, ILectorCorreo correo, EntradaDeFacturas entrada, ICifradorSecretos cifrador, IUnidadDeTrabajoRecepcion unidad, IAvisosDelBuzon avisos, IReloj reloj) =>
        (_buzones, _correo, _entrada, _cifrador, _unidad, _avisos, _reloj) = (buzones, correo, entrada, cifrador, unidad, avisos, reloj);

    public static Error SinBuzon() => Error.Conflicto("buzon.sin_configurar", "La empresa no tiene configurado el buzón de facturas.");

    public async Task<Resultado<RevisionBuzon>> EjecutarAsync(Guid empresaId, CancellationToken ct = default)
    {
        if (await _buzones.ObtenerAsync(empresaId, ct).ConfigureAwait(false) is not { } buzon)
        {
            return Resultado.Fallo<RevisionBuzon>(SinBuzon());
        }

        var (correos, altas, repetidas) = (0, 0, 0);
        var noAdmitidos = new List<string>();
        var nuevas = new List<FacturaRecibida>();
        Resultado<LecturaBuzon> leido;
        if (ConfiguracionBuzon.Clave(buzon, _cifrador) is not { } clave)
        {
            leido = Resultado.Fallo<LecturaBuzon>(Error.Conflicto("buzon.clave", "La contraseña guardada no se puede descifrar en este servidor: indícala de nuevo en la configuración del buzón."));
        }
        else
        {
            leido = await _correo.LeerAsync(ConfiguracionBuzon.Conexion(buzon, clave), buzon.Validez, buzon.UltimoCorreo, async (correo, c) =>
            {
                var entrada = await _entrada.RecibirAsync(empresaId, new Remesa(OrigenRecepcion.Correo, correo.Remitente, correo.Asunto, null, correo.Adjuntos), c).ConfigureAwait(false);
                buzon.Leido(correo.Validez, correo.Correo);
                await _unidad.GuardarCambiosAsync(c).ConfigureAwait(false);
                (correos, altas, repetidas) = (correos + 1, altas + entrada.Nuevas.Count, repetidas + entrada.Repetidas);
                nuevas.AddRange(entrada.Nuevas);
                noAdmitidos.AddRange(entrada.NoAdmitidos.Select(n => $"{correo.Remitente} · {n}"));
            }, ct).ConfigureAwait(false);
        }

        if (leido.EsCorrecto)
        {
            buzon.Leido(leido.Valor.Validez, leido.Valor.Ultimo);
        }

        var avisar = buzon.Revisado(_reloj.AhoraUtc, leido.EsFallo ? leido.Error.Mensaje : null);
        await _unidad.GuardarCambiosAsync(ct).ConfigureAwait(false);
        if (buzon.ResponsableId is { } responsable)
        {
            if (avisar)
            {
                await _avisos.AvisarAsync(empresaId, responsable, "Buzón de facturas sin conexión", $"No se ha podido leer el buzón {buzon.Usuario}: {leido.Error.Mensaje}", urgente: true, ct).ConfigureAwait(false);
            }

            if (altas > 0 || noAdmitidos.Count > 0)
            {
                var asunto = altas switch { 0 => "Documentos no recogidos del buzón", 1 => "Una factura recibida", _ => $"{altas} facturas recibidas" };
                await _avisos.AvisarAsync(empresaId, responsable, asunto, Detalle(nuevas, noAdmitidos), urgente: false, ct).ConfigureAwait(false);
            }
        }

        return leido.EsFallo ? Resultado.Fallo<RevisionBuzon>(leido.Error) : Resultado.Ok(new RevisionBuzon(correos, altas, repetidas, noAdmitidos));
    }

    private static string Detalle(List<FacturaRecibida> nuevas, List<string> noAdmitidos)
    {
        const int Maximo = 10;
        var texto = new StringBuilder();
        foreach (var f in nuevas.Take(Maximo))
        {
            texto.Append("· ").Append(f.ProveedorTexto ?? f.RemitenteCorreo ?? f.NombreArchivo);
            texto.Append(f.NumeroFactura is null ? string.Empty : $" · {f.NumeroFactura}");
            texto.AppendLine(f.Total is { } t ? $" · {Redondeo.Formatear(t)} {(f.Divisa is null or DivisasConocidas.Euro ? "€" : f.Divisa)}" : string.Empty);
        }

        if (nuevas.Count > Maximo)
        {
            texto.Append("· Y ").Append(nuevas.Count - Maximo).AppendLine(" más");
        }

        if (noAdmitidos.Count > 0)
        {
            texto.AppendLine(texto.Length > 0 ? "\nAdjuntos no recogidos:" : "Adjuntos no recogidos:");
            foreach (var n in noAdmitidos.Take(Maximo))
            {
                texto.Append("· ").AppendLine(n);
            }
        }

        var todo = texto.ToString().TrimEnd();
        return todo.Length > 2000 ? todo[..1999] + "…" : todo;
    }
}
