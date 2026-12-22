using System.Diagnostics;
using AlxorCore.Nucleo.Tiempo;
using AlxorCore.Organizacion.Infraestructura.Persistencia;
using AlxorCore.Persistencia;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace AlxorCore.Api.Comun;

/// <summary>Opciones de las copias de seguridad (sección <c>Backups</c> de la configuración).</summary>
public sealed class OpcionesCopias
{
    /// <summary>Carpeta donde se guardan las copias. Si está vacía, se usa <c>copias</c> junto al programa.</summary>
    public string? Carpeta { get; set; }

    /// <summary>Ruta a <c>pg_dump</c>. Si está vacía, se busca en el PATH y en las rutas habituales.</summary>
    public string? PgDump { get; set; }

    /// <summary>Hora del día (0-23) a la que se hace la copia automática. Por defecto, las 3 de la madrugada.</summary>
    public int HoraDiaria { get; set; } = 3;

    /// <summary>Cuántas copias se conservan (las más antiguas se borran). Por defecto, 14.</summary>
    public int Retener { get; set; } = 14;

    /// <summary>Si la copia automática diaria está activa. Por defecto, sí.</summary>
    public bool Automatica { get; set; } = true;
}

/// <summary>Una copia de seguridad en disco.</summary>
public sealed record CopiaDto(string Nombre, DateTimeOffset Fecha, long TamanoBytes);

/// <summary>Estado del sistema: versión, base de datos y última copia.</summary>
public sealed record EstadoSistemaDto(
    string Version, bool BaseDatosOk, long TamanoBaseDatosBytes, DateTimeOffset HoraServidorUtc,
    int Empresas, bool CopiasAutomaticas, string CarpetaCopias, CopiaDto? UltimaCopia);

/// <summary>
/// Copias de seguridad de la base de datos (con <c>pg_dump</c>, formato comprimido) y estado del
/// sistema. Pensado para dar tranquilidad a una empresa: sus datos se respaldan solos cada día y
/// puede descargar una copia cuando quiera. Sólo accesible para el administrador de la plataforma.
/// </summary>
public sealed class ServicioCopias
{

    private readonly IConfiguration _cfg;
    private readonly OpcionesCopias _opc;
    private readonly IServiceScopeFactory _ambitos;
    private readonly ILogger<ServicioCopias> _log;
    private readonly IReloj _reloj;

    public ServicioCopias(IConfiguration cfg, IOptions<OpcionesCopias> opc, IServiceScopeFactory ambitos, ILogger<ServicioCopias> log, RelojSistema reloj)
    {
        _reloj = reloj;
        _cfg = cfg;
        _opc = opc.Value;
        _ambitos = ambitos;
        _log = log;
    }

    public string Carpeta()
    {
        var carpeta = string.IsNullOrWhiteSpace(_opc.Carpeta)
            ? Path.Combine(AppContext.BaseDirectory, "copias")
            : _opc.Carpeta;
        Directory.CreateDirectory(carpeta);
        return carpeta;
    }

    /// <summary>Lista las copias existentes, de la más reciente a la más antigua.</summary>
    public IReadOnlyList<CopiaDto> Listar()
    {
        var carpeta = Carpeta();
        return new DirectoryInfo(carpeta)
            .GetFiles("*" + NombresCopia.Extension)
            .Where(f => NombresCopia.EsCopia(f.Name))
            .OrderByDescending(f => f.LastWriteTimeUtc)
            .Select(f => new CopiaDto(f.Name, new DateTimeOffset(f.LastWriteTimeUtc, TimeSpan.Zero), f.Length))
            .ToList();
    }

    /// <summary>Ruta en disco de una copia, validando que el nombre no se salga de la carpeta.</summary>
    public string? RutaDe(string nombre)
    {
        if (string.IsNullOrWhiteSpace(nombre) || nombre.Contains('/', StringComparison.Ordinal) || nombre.Contains('\\', StringComparison.Ordinal) || nombre.Contains("..", StringComparison.Ordinal))
        {
            return null;
        }

        var ruta = Path.Combine(Carpeta(), nombre);
        return File.Exists(ruta) ? ruta : null;
    }

    /// <summary>Crea una copia de seguridad ahora y, de paso, borra las sobrantes según la retención.</summary>
    public async Task<CopiaDto> CrearAsync(CancellationToken ct = default)
    {
        var (host, puerto, bd, usuario, clave) = ParsearConexion();
        var pgDump = LocalizarPgDump() ?? throw new InvalidOperationException(
            "No encuentro pg_dump. Instala PostgreSQL o indica la ruta en Backups:PgDump.");

        var nombre = NombresCopia.Nuevo(_reloj.Ahora);
        var destino = Path.Combine(Carpeta(), nombre);

        var psi = new ProcessStartInfo(pgDump)
        {
            RedirectStandardError = true,
            UseShellExecute = false,
            CreateNoWindow = true,
        };
        psi.ArgumentList.Add("-h"); psi.ArgumentList.Add(host);
        psi.ArgumentList.Add("-p"); psi.ArgumentList.Add(puerto);
        psi.ArgumentList.Add("-U"); psi.ArgumentList.Add(usuario);
        psi.ArgumentList.Add("-d"); psi.ArgumentList.Add(bd);
        psi.ArgumentList.Add("-F"); psi.ArgumentList.Add("c");   // formato comprimido (restaurable con pg_restore)
        psi.ArgumentList.Add("--no-owner");
        psi.ArgumentList.Add("--no-privileges"); // los permisos del rol de la aplicación se dan al arrancar (RolDatos)
        psi.ArgumentList.Add("-f"); psi.ArgumentList.Add(destino);
        if (!string.IsNullOrEmpty(clave))
        {
            psi.Environment["PGPASSWORD"] = clave;
        }

        using var proceso = Process.Start(psi) ?? throw new InvalidOperationException("No se pudo lanzar pg_dump.");
        var error = await proceso.StandardError.ReadToEndAsync(ct).ConfigureAwait(false);
        await proceso.WaitForExitAsync(ct).ConfigureAwait(false);
        if (proceso.ExitCode != 0)
        {
            TryBorrar(destino);
            throw new InvalidOperationException("La copia falló: " + (string.IsNullOrWhiteSpace(error) ? "código " + proceso.ExitCode : error.Trim()));
        }

        Podar();
        var info = new FileInfo(destino);
        _log.LogInformation("Copia de seguridad creada: {Nombre} ({Bytes} bytes)", nombre, info.Length);
        return new CopiaDto(nombre, new DateTimeOffset(info.LastWriteTimeUtc, TimeSpan.Zero), info.Length);
    }

    /// <summary>Borra las copias que sobran por encima de la retención configurada.</summary>
    public void Podar()
    {
        var retener = Math.Max(1, _opc.Retener);
        foreach (var vieja in Listar().Skip(retener))
        {
            TryBorrar(Path.Combine(Carpeta(), vieja.Nombre));
        }
    }

    public async Task<EstadoSistemaDto> EstadoAsync(CancellationToken ct = default)
    {
        var version = typeof(ServicioCopias).Assembly.GetName().Version?.ToString() ?? "1.0";
        var ok = false;
        long tamano = 0;
        var empresas = 0;
        try
        {
            using var ambito = _ambitos.CreateScope();
            using var lectura = LecturaGlobal.Abrir();
            var ctx = ambito.ServiceProvider.GetRequiredService<OrganizacionDbContext>();
            tamano = (await ctx.Database.SqlQueryRaw<long>("SELECT pg_database_size(current_database()) AS \"Value\"").ToListAsync(ct).ConfigureAwait(false)).FirstOrDefault();
            empresas = (await ctx.Database.SqlQueryRaw<int>("SELECT count(*)::int AS \"Value\" FROM organizacion.empresa").ToListAsync(ct).ConfigureAwait(false)).FirstOrDefault();
            ok = true;
        }
        catch (Exception ex)
        {
            _log.LogWarning(ex, "No se pudo leer el estado de la base de datos.");
        }

        var copias = Listar();
        return new EstadoSistemaDto(version, ok, tamano, _reloj.AhoraUtc, empresas,
            _opc.Automatica, Carpeta(), copias.Count > 0 ? copias[0] : null);
    }

    private (string Host, string Puerto, string BaseDatos, string Usuario, string Clave) ParsearConexion()
    {
        var cadena = _cfg.GetConnectionString("AlxorCore") ?? string.Empty;
        string host = "localhost", puerto = "5432", bd = "alxor", usuario = "postgres", clave = "";
        foreach (var parte in cadena.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            var i = parte.IndexOf('=', StringComparison.Ordinal);
            if (i <= 0)
            {
                continue;
            }

            var clv = parte[..i].Trim().ToLowerInvariant();
            var val = parte[(i + 1)..].Trim();
            switch (clv)
            {
                case "host" or "server": host = val; break;
                case "port": puerto = val; break;
                case "database": bd = val; break;
                case "username" or "user id" or "userid" or "uid": usuario = val; break;
                case "password" or "pwd": clave = val; break;
                default: break;
            }
        }

        return (host, puerto, bd, usuario, clave);
    }

    private string? LocalizarPgDump()
    {
        if (!string.IsNullOrWhiteSpace(_opc.PgDump) && File.Exists(_opc.PgDump))
        {
            return _opc.PgDump;
        }

        var nombre = OperatingSystem.IsWindows() ? "pg_dump.exe" : "pg_dump";

        // Rutas habituales de instalación de PostgreSQL.
        var candidatos = new List<string>();
        if (OperatingSystem.IsWindows())
        {
            foreach (var baseDir in new[] { @"C:\Program Files\PostgreSQL", @"C:\Program Files (x86)\PostgreSQL" })
            {
                if (Directory.Exists(baseDir))
                {
                    candidatos.AddRange(Directory.GetDirectories(baseDir).Select(d => Path.Combine(d, "bin", nombre)));
                }
            }
        }
        else
        {
            candidatos.AddRange(new[] { "/usr/bin/pg_dump", "/usr/local/bin/pg_dump", "/usr/lib/postgresql" });
        }

        foreach (var c in candidatos.Where(File.Exists).OrderByDescending(x => x))
        {
            return c;
        }

        // Como último recurso, confiar en el PATH.
        return nombre;
    }

    private static void TryBorrar(string ruta)
    {
        try
        {
            if (File.Exists(ruta))
            {
                File.Delete(ruta);
            }
        }
        catch (IOException)
        {
            // Da igual: se reintentará en la próxima poda.
        }
    }
}

/// <summary>
/// Nombres de los ficheros de copia. Las nuevas se llaman <c>core-evolution_aaaammdd_hhmmss.backup</c>;
/// las hechas antes del cambio de nombre (<c>alxor_…</c>) se siguen listando, descargando y podando.
/// </summary>
public static class NombresCopia
{
    public const string Prefijo = "core-evolution_";
    public const string PrefijoAntiguo = "alxor_";
    public const string Extension = ".backup";

    /// <summary>«core-evolution_20261219_080503.backup», con la hora de aquí: es la que se busca al querer volver a un momento.</summary>
    public static string Nuevo(DateTimeOffset cuando) =>
        Prefijo + cuando.ToString("yyyyMMdd_HHmmss", System.Globalization.CultureInfo.InvariantCulture) + Extension;

    public static bool EsCopia(string nombre) =>
        nombre.EndsWith(Extension, StringComparison.OrdinalIgnoreCase)
        && (nombre.StartsWith(Prefijo, StringComparison.OrdinalIgnoreCase)
            || nombre.StartsWith(PrefijoAntiguo, StringComparison.OrdinalIgnoreCase));
}
