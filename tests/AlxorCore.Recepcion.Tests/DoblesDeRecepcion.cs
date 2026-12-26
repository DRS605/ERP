using System.Text;
using AlxorCore.Nucleo.Aplicacion;
using AlxorCore.Nucleo.Comun;
using AlxorCore.Nucleo.Consultas;
using AlxorCore.Nucleo.Resultados;
using AlxorCore.Organizacion.Aplicacion.Modelos;
using AlxorCore.Organizacion.Aplicacion.Puertos;
using AlxorCore.Organizacion.Dominio;
using AlxorCore.Recepcion.Aplicacion;
using AlxorCore.Recepcion.Aplicacion.Lectura;
using AlxorCore.Recepcion.Dominio;
using AlxorCore.Terceros.Aplicacion;

namespace AlxorCore.Recepcion.Tests;

/// <summary>Una empresa con sus facturas recibidas, sin base de datos ni servidor de correo.</summary>
internal sealed class DoblesDeRecepcion : IRepositorioFacturasRecibidas, IUnidadDeTrabajoRecepcion, ILectorPdf, IConsultaProveedores, IConsultaEmpresas, IRepositorioBuzones, ILectorCorreo, ICifradorSecretos, IAvisosDelBuzon,
    IUsuariosDeEmpresa
{
    public static readonly Guid Empresa = Guid.NewGuid();
    public const string NifEmpresa = "A28123453";

    public List<FacturaRecibida> Facturas { get; } = [];

    public int Guardados { get; private set; }

    public Dictionary<string, Guid> DeRemitente { get; } = [];

    public List<(ProveedorIdentificado Ficha, string? Correo)> Proveedores { get; } = [];

    public BuzonCorreo? Buzon { get; set; }

    public List<CorreoEntrante> Correos { get; } = [];

    /// <summary>Con qué se ha entrado.</summary>
    public List<ConexionBuzon> Conexiones { get; } = [];

    public Error? FalloDelCorreo { get; set; }

    public List<(string Asunto, string Mensaje, bool Urgente)> Avisos { get; } = [];

    public Guid Ana { get; } = Guid.NewGuid();

    public EntradaDeFacturas Entrada => new(this, this, this, this, this, new RelojFijo());

    public RevisarBuzon Revisar(DateTimeOffset? ahora = null) => new(this, this, Entrada, this, this, this, ahora is { } a ? new RelojFijo { AhoraUtc = a } : new RelojFijo());

    public ConfiguracionBuzon Configuracion => new(this, this, this, this, this);

    /// <summary>Un PDF cuyo texto es el que se indica: el lector de verdad se prueba aparte.</summary>
    public static byte[] Pdf(string texto) => Encoding.UTF8.GetBytes("%PDF-1.7\n" + texto);

    public static byte[] Foto(int tamano) => [0xFF, 0xD8, 0xFF, 0xE0, .. new byte[tamano]];

    public Guid Proveedor(string nombre, string? nif, string? correo = null, bool activo = true)
    {
        var id = Guid.NewGuid();
        Proveedores.Add((new ProveedorIdentificado(id, nombre, nif, nif is not null, activo), correo));
        return id;
    }

    // ---- Las facturas

    public Task<FacturaRecibida?> ObtenerPorIdAsync(Guid id, CancellationToken ct = default) => Task.FromResult(Facturas.Find(f => f.Id == id));

    public Task<IReadOnlyList<FacturaRecibida>> DeGastoAsync(Guid empresaId, Guid gastoId, CancellationToken ct = default) => Task.FromResult<IReadOnlyList<FacturaRecibida>>(Facturas.FindAll(f => f.GastoId == gastoId));

    public Task<FacturaRecibidaDto?> ConHuellaAsync(Guid empresaId, IReadOnlyCollection<string> huellas, CancellationToken ct = default) =>
        Task.FromResult(Facturas.Find(f => huellas.Contains(f.Huella) || f.Archivos.Any(a => huellas.Contains(a.Huella()))) is { } ya ? FacturaRecibidaDto.Desde(ya) : null);

    public Task<Guid?> ProveedorDeRemitenteAsync(Guid empresaId, string remitente, CancellationToken ct = default) => Task.FromResult(DeRemitente.TryGetValue(remitente, out var id) ? (Guid?)id : null);

    public void Agregar(FacturaRecibida factura) => Facturas.Add(factura);

    public Task<int> GuardarCambiosAsync(CancellationToken ct = default) => Task.FromResult(++Guardados);

    public Task BloquearAsync(string clave, CancellationToken ct = default) => Task.CompletedTask;

    public DocumentoPdf? Leer(byte[] contenido) =>
        new(Encoding.UTF8.GetString(contenido).Split('\n').Skip(1).Where(l => l.Length > 0).Select(l => new LineaPdf([new TrozoPdf(l, 0d, 100d)])).ToList(), [], []);

    // ---- Los proveedores y la empresa

    public Task<IReadOnlyList<ProveedorIdentificado>> IdentificarAsync(IReadOnlyCollection<string> nifs, string? correo, CancellationToken ct = default) => Task.FromResult<IReadOnlyList<ProveedorIdentificado>>(Proveedores
        .Where(p => (p.Ficha.Nif is { } n && nifs.Any(x => x == n || x == $"ES{n}")) || (correo is not null && p.Correo == correo))
        .Select(p => p.Ficha with { Nif = p.Ficha.Nif is { } n && nifs.Any(x => x == n || x == $"ES{n}") ? n : null }).ToList());

    Task<ProveedorDto?> IConsultaProveedores.ObtenerAsync(Guid proveedorId, CancellationToken ct) => Task.FromResult<ProveedorDto?>(null);

    public Task<IReadOnlyList<ProveedorDto>> ListarAsync(Guid grupoId, bool incluirInactivos = false, IReadOnlyCollection<Guid>? actividadesPermitidas = null, CancellationToken ct = default) => throw new NotSupportedException();

    public Task<PaginaResultado<ProveedorDto>> BuscarAsync(Guid grupoId, FiltroTerceros filtro, Paginacion paginacion, CancellationToken ct = default) => throw new NotSupportedException();

    Task<EmpresaDto?> IConsultaEmpresas.ObtenerAsync(Guid empresaId, CancellationToken ct) => Task.FromResult<EmpresaDto?>(new EmpresaDto(empresaId, NifEmpresa, "Empresa de Pruebas SA", RegimenIva.General, "EUR", "ES", null, null,
        default, default, "Calle 1", "04001", "Almería", "Almería", null, null, null, null, null, null));

    // ---- El buzón

    Task<BuzonCorreo?> IRepositorioBuzones.ObtenerAsync(Guid empresaId, CancellationToken ct) => Task.FromResult(Buzon);

    public void Agregar(BuzonCorreo buzon) => Buzon = buzon;

    public void Quitar(BuzonCorreo buzon) => Buzon = null;

    public Task<IReadOnlyList<Guid>> EmpresasPorRevisarAsync(DateTimeOffset ahora, CancellationToken ct = default) => Task.FromResult<IReadOnlyList<Guid>>(Buzon?.TocaRevisar(ahora) == true ? [Empresa] : []);

    public Task<Resultado<int>> ProbarAsync(ConexionBuzon conexion, CancellationToken ct = default)
    {
        Conexiones.Add(conexion);
        return Task.FromResult(FalloDelCorreo is { } fallo ? Resultado.Fallo<int>(fallo) : Resultado.Ok(Correos.Count));
    }

    public async Task<Resultado<LecturaBuzon>> LeerAsync(ConexionBuzon conexion, long? validez, long? ultimo, Func<CorreoEntrante, CancellationToken, Task> tratar, CancellationToken ct = default)
    {
        Conexiones.Add(conexion);
        foreach (var correo in Correos.Where(c => validez != c.Validez || c.Correo > (ultimo ?? 0)).ToList())
        {
            await tratar(correo, ct);
        }

        return FalloDelCorreo is { } fallo ? Resultado.Fallo<LecturaBuzon>(fallo) : Resultado.Ok(new LecturaBuzon(1, Correos.Count == 0 ? 0 : Correos.Max(c => c.Correo)));
    }

    public byte[] Cifrar(byte[] secreto) => [.. secreto.Reverse()];

    public byte[]? Descifrar(byte[] cifrado) => [.. cifrado.Reverse()];

    public Task AvisarAsync(Guid empresaId, Guid responsable, string asunto, string mensaje, bool urgente, CancellationToken ct = default)
    {
        Avisos.Add((asunto, mensaje, urgente));
        return Task.CompletedTask;
    }

    public Task<Autor> ActualAsync(CancellationToken ct = default) => Task.FromResult(new Autor(Ana, "Ana"));

    public Task<IReadOnlyList<Autor>> ActivosAsync(Guid empresaId, CancellationToken ct = default) => Task.FromResult<IReadOnlyList<Autor>>([new Autor(Ana, "Ana")]);

    public Task<IReadOnlyList<Autor>> ConPermisoAsync(Guid empresaId, string permiso, CancellationToken ct = default) => ActivosAsync(empresaId, ct);

    public Task<IReadOnlyDictionary<Guid, string>> NombresAsync(IReadOnlyCollection<Guid> ids, CancellationToken ct = default) =>
        Task.FromResult<IReadOnlyDictionary<Guid, string>>(ids.Where(i => i == Ana).ToDictionary(i => i, _ => "Ana"));
}

internal static class HuellasDePrueba
{
    public static string Huella(this ArchivoRecibido archivo) => ArchivoRecibido.HuellaDe(archivo.Contenido);
}
