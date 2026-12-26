using AlxorCore.Nucleo.Aplicacion;
using AlxorCore.Nucleo.Dominio;
using AlxorCore.Nucleo.Multiempresa;
using AlxorCore.Nucleo.Tiempo;
using AlxorCore.Persistencia;
using AlxorCore.Recepcion.Aplicacion;
using AlxorCore.Recepcion.Dominio;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace AlxorCore.Recepcion.Infraestructura;

/// <summary>Contexto de persistencia del módulo Recepción de facturas de proveedor.</summary>
public sealed class RecepcionDbContext : DbContextEmpresaBase, IUnidadDeTrabajoRecepcion
{
    public RecepcionDbContext(DbContextOptions<RecepcionDbContext> opciones, IPublicadorEventos publicador, IContextoEmpresa contexto)
        : base(opciones, publicador, contexto)
    {
    }

    public const string Esquema = "recepcion";

    public DbSet<FacturaRecibida> FacturasRecibidas => Set<FacturaRecibida>();

    public DbSet<BuzonCorreo> Buzones => Set<BuzonCorreo>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.HasDefaultSchema(Esquema);
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(RecepcionDbContext).Assembly);
        AplicarFiltroMultiempresa(modelBuilder);
    }
}

internal sealed class ConfiguracionFacturaRecibida : IEntityTypeConfiguration<FacturaRecibida>
{
    public void Configure(EntityTypeBuilder<FacturaRecibida> builder)
    {
        builder.ToTable("factura_recibida");
        builder.HasKey(f => f.Id);
        builder.Property(f => f.Id).HasColumnName("id").ValueGeneratedNever();
        builder.Property(f => f.EmpresaId).HasColumnName("empresa_id").IsRequired();
        builder.Property(f => f.Origen).HasColumnName("origen").HasMaxLength(20).HasConversion<string>().IsRequired();
        builder.Property(f => f.FechaRecepcion).HasColumnName("fecha_recepcion").IsRequired();
        builder.Property(f => f.RemitenteCorreo).HasColumnName("remitente_correo").HasMaxLength(FacturaRecibida.LongitudMaximaRemitente);
        builder.Property(f => f.AsuntoCorreo).HasColumnName("asunto_correo").HasMaxLength(FacturaRecibida.LongitudMaximaAsunto);
        builder.Property(f => f.NombreArchivo).HasColumnName("nombre_archivo").HasMaxLength(FacturaRecibida.LongitudMaximaArchivo).IsRequired();
        builder.Property(f => f.TipoContenido).HasColumnName("tipo_contenido").HasMaxLength(120).IsRequired();
        builder.Property(f => f.Contenido).HasColumnName("contenido").HasColumnType("bytea").IsRequired();
        builder.Property(f => f.Tamano).HasColumnName("tamano").IsRequired();
        builder.Property(f => f.Huella).HasColumnName("huella").HasMaxLength(80).IsRequired();
        builder.Property(f => f.Leida).HasColumnName("leida").HasColumnType("jsonb").HasConversion(ConversionJson.Objeto<FacturaLeida>());
        builder.Property(f => f.Formato).HasColumnName("formato").HasMaxLength(20).HasConversion<string>();
        builder.Property(f => f.Texto).HasColumnName("texto");
        builder.Property(f => f.RecibidaPor).HasColumnName("recibida_por").HasMaxLength(FacturaRecibida.LongitudMaximaPersona);
        builder.Property(f => f.Estado).HasColumnName("estado").HasMaxLength(20).HasConversion<string>().IsRequired();
        builder.Property(f => f.ProveedorId).HasColumnName("proveedor_id");
        builder.Property(f => f.ProveedorTexto).HasColumnName("proveedor_texto").HasMaxLength(FacturaRecibida.LongitudMaximaProveedor);
        builder.Property(f => f.NumeroFactura).HasColumnName("numero_factura").HasMaxLength(FacturaRecibida.LongitudMaximaNumero);
        builder.Property(f => f.FechaFactura).HasColumnName("fecha_factura");
        builder.Property(f => f.BaseImponible).HasColumnName("base_imponible").HasColumnType("numeric(14,2)");
        builder.Property(f => f.Total).HasColumnName("total").HasColumnType("numeric(14,2)");
        builder.Property(f => f.Divisa).HasColumnName("divisa").HasMaxLength(3);
        builder.Property(f => f.CodigoIva).HasColumnName("codigo_iva").HasMaxLength(AlxorCore.Nucleo.Comun.Impuesto.LongitudMaximaCodigo);
        builder.Property(f => f.PorcentajeIrpf).HasColumnName("porcentaje_irpf").HasColumnType("numeric(5,2)");
        builder.Property(f => f.GastoId).HasColumnName("gasto_id");
        builder.Property(f => f.NumeroRegistro).HasColumnName("numero_registro").HasMaxLength(60);
        builder.Property(f => f.MotivoRechazo).HasColumnName("motivo_rechazo").HasMaxLength(FacturaRecibida.LongitudMaximaMotivo);
        builder.Property(f => f.ResueltaPor).HasColumnName("resuelta_por").HasMaxLength(FacturaRecibida.LongitudMaximaPersona);
        builder.Property(f => f.ResueltaEn).HasColumnName("resuelta_en");

        builder.OwnsMany(f => f.Archivos, a =>
        {
            a.ToTable("archivo_recibido");
            a.WithOwner().HasForeignKey("factura_recibida_id");
            a.HasKey(x => x.Id);
            a.Property(x => x.Id).HasColumnName("id").ValueGeneratedNever();
            a.Property(x => x.Nombre).HasColumnName("nombre").HasMaxLength(FacturaRecibida.LongitudMaximaArchivo).IsRequired();
            a.Property(x => x.Tipo).HasColumnName("tipo").HasMaxLength(120).IsRequired();
            a.Property(x => x.Contenido).HasColumnName("contenido").HasColumnType("bytea").IsRequired();
            a.Property(x => x.Tamano).HasColumnName("tamano").IsRequired();
        });
        builder.Navigation(f => f.Archivos).UsePropertyAccessMode(PropertyAccessMode.Field);

        builder.HasIndex(f => new { f.EmpresaId, f.Estado }).HasDatabaseName("ix_factura_recibida_empresa_estado");
        builder.HasIndex(f => new { f.EmpresaId, f.Huella }).HasDatabaseName("ix_factura_recibida_huella");
        builder.HasIndex(f => f.GastoId).HasDatabaseName("ix_factura_recibida_gasto");
        builder.Ignore(f => f.EventosDominio);
        builder.Ignore(f => f.Pendiente);
    }
}

internal sealed class ConfiguracionBuzonCorreo : IEntityTypeConfiguration<BuzonCorreo>
{
    public void Configure(EntityTypeBuilder<BuzonCorreo> builder)
    {
        builder.ToTable("buzon_correo");
        builder.HasKey(b => b.Id);
        builder.Property(b => b.Id).HasColumnName("id").ValueGeneratedNever();
        builder.Property(b => b.EmpresaId).HasColumnName("empresa_id").IsRequired();
        builder.Property(b => b.Servidor).HasColumnName("servidor").HasMaxLength(BuzonCorreo.LongitudServidor).IsRequired();
        builder.Property(b => b.Puerto).HasColumnName("puerto").IsRequired();
        builder.Property(b => b.Seguridad).HasColumnName("seguridad").HasMaxLength(20).HasConversion<string>().IsRequired();
        builder.Property(b => b.Usuario).HasColumnName("usuario").HasMaxLength(BuzonCorreo.LongitudUsuario).IsRequired();
        builder.Property(b => b.ClaveCifrada).HasColumnName("clave_cifrada").HasColumnType("bytea").IsRequired();
        builder.Property(b => b.Carpeta).HasColumnName("carpeta").HasMaxLength(BuzonCorreo.LongitudCarpeta).IsRequired();
        builder.Property(b => b.CarpetaProcesados).HasColumnName("carpeta_procesados").HasMaxLength(BuzonCorreo.LongitudCarpeta);
        builder.Property(b => b.IntervaloMinutos).HasColumnName("intervalo_minutos").IsRequired();
        builder.Property(b => b.Activo).HasColumnName("activo").IsRequired();
        builder.Property(b => b.ResponsableId).HasColumnName("responsable_id");
        builder.Property(b => b.Validez).HasColumnName("validez");
        builder.Property(b => b.UltimoCorreo).HasColumnName("ultimo_correo");
        builder.Property(b => b.RevisadoEn).HasColumnName("revisado_en");
        builder.Property(b => b.UltimoError).HasColumnName("ultimo_error").HasMaxLength(BuzonCorreo.LongitudError);
        builder.Property(b => b.FallosSeguidos).HasColumnName("fallos_seguidos").IsRequired();
        builder.HasIndex(b => b.EmpresaId).IsUnique().HasDatabaseName("ux_buzon_correo_empresa");
        builder.Ignore(b => b.EventosDominio);
    }
}

internal sealed class RepositorioFacturasRecibidas : IRepositorioFacturasRecibidas, IConsultaFacturasRecibidas
{
    private readonly RecepcionDbContext _contexto;
    private readonly IReloj _reloj;

    public RepositorioFacturasRecibidas(RecepcionDbContext contexto, IReloj reloj) => (_contexto, _reloj) = (contexto, reloj);

    public Task<FacturaRecibida?> ObtenerPorIdAsync(Guid id, CancellationToken ct = default) =>
        _contexto.FacturasRecibidas.SingleOrDefaultAsync(f => f.Id == id, ct);

    public void Agregar(FacturaRecibida factura) => _contexto.FacturasRecibidas.Add(factura);

    public async Task<IReadOnlyList<FacturaRecibida>> DeGastoAsync(Guid empresaId, Guid gastoId, CancellationToken ct = default) =>
        await _contexto.FacturasRecibidas.Where(f => f.EmpresaId == empresaId && f.GastoId == gastoId).ToListAsync(ct).ConfigureAwait(false);

    public Task<FacturaRecibidaDto?> ConHuellaAsync(Guid empresaId, IReadOnlyCollection<string> huellas, CancellationToken ct = default) =>
        Vista(_contexto.FacturasRecibidas.AsNoTracking().Where(f => f.EmpresaId == empresaId && huellas.Contains(f.Huella)).OrderByDescending(f => f.FechaRecepcion)).FirstOrDefaultAsync(ct);

    public async Task<Guid?> ProveedorDeRemitenteAsync(Guid empresaId, string remitente, CancellationToken ct = default)
    {
        // Con una sola factura no se sabe si quien la envió es el proveedor o alguien que reenvía las de todos.
        var suyas = await _contexto.FacturasRecibidas.AsNoTracking()
            .Where(f => f.EmpresaId == empresaId && f.Estado == EstadoRecepcion.Contabilizada && f.ProveedorId != null && EF.Functions.ILike(f.RemitenteCorreo!, Literal(remitente), "\\"))
            .GroupBy(f => f.ProveedorId).Select(g => new { g.Key, Cuantas = g.Count() }).Take(2).ToListAsync(ct).ConfigureAwait(false);
        return suyas is [{ Cuantas: >= 2 } unico] ? unico.Key : null;
    }

    public async Task<FacturaRecibidaDto?> ObtenerAsync(Guid id, CancellationToken ct = default)
    {
        if (await Vista(_contexto.FacturasRecibidas.AsNoTracking().Where(f => f.Id == id)).SingleOrDefaultAsync(ct).ConfigureAwait(false) is not { } factura)
        {
            return null;
        }

        var archivos = await _contexto.FacturasRecibidas.AsNoTracking().Where(f => f.Id == id).SelectMany(f => f.Archivos).Select(a => new ArchivoRecibidoDto(a.Id, a.Nombre, a.Tipo, a.Tamano)).ToListAsync(ct).ConfigureAwait(false);
        var leida = await _contexto.FacturasRecibidas.AsNoTracking().Where(f => f.Id == id).Select(f => f.Leida).SingleAsync(ct).ConfigureAwait(false);
        return factura with { Leida = leida, Archivos = archivos };
    }

    public async Task<IReadOnlyList<FacturaRecibidaDto>> ListarAsync(Guid empresaId, string? estado = null, CancellationToken ct = default)
    {
        var consulta = _contexto.FacturasRecibidas.AsNoTracking().Where(f => f.EmpresaId == empresaId);
        if (!string.IsNullOrWhiteSpace(estado) && Enum.TryParse<EstadoRecepcion>(estado, ignoreCase: true, out var e))
        {
            consulta = consulta.Where(f => f.Estado == e);
        }

        return await Vista(consulta.OrderByDescending(f => f.FechaRecepcion)).ToListAsync(ct).ConfigureAwait(false);
    }

    public async Task<ListaRecibidas> BuscarAsync(Guid empresaId, FiltroRecibidas filtro, int limite, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(filtro);
        var todas = _contexto.FacturasRecibidas.AsNoTracking().Where(f => f.EmpresaId == empresaId);
        var pendientes = todas.Where(f => f.Estado == EstadoRecepcion.Recibida || f.Estado == EstadoRecepcion.Validada);
        var consulta = filtro.Situacion switch
        {
            SituacionRecibida.Pendiente => pendientes,
            SituacionRecibida.Registrada => todas.Where(f => f.Estado == EstadoRecepcion.Contabilizada),
            SituacionRecibida.Rechazada => todas.Where(f => f.Estado == EstadoRecepcion.Rechazada),
            _ => todas,
        };
        if (filtro.ProveedorId is { } proveedor)
        {
            consulta = consulta.Where(f => f.ProveedorId == proveedor);
        }

        if (filtro.Desde is { } desde)
        {
            var inicio = _reloj.Zona.Inicio(desde);
            consulta = consulta.Where(f => f.FechaRecepcion >= inicio);
        }

        if (filtro.Hasta is { } hasta)
        {
            var fin = _reloj.Zona.Inicio(hasta.AddDays(1));
            consulta = consulta.Where(f => f.FechaRecepcion < fin);
        }

        if (!string.IsNullOrWhiteSpace(filtro.Texto))
        {
            var patron = $"%{Literal(filtro.Texto.Trim())}%";
            consulta = consulta.Where(f => EF.Functions.ILike(f.ProveedorTexto!, patron, "\\") || EF.Functions.ILike(f.NumeroFactura!, patron, "\\") || EF.Functions.ILike(f.NumeroRegistro!, patron, "\\")
                || EF.Functions.ILike(f.RemitenteCorreo!, patron, "\\") || EF.Functions.ILike(f.AsuntoCorreo!, patron, "\\") || EF.Functions.ILike(f.NombreArchivo, patron, "\\") || EF.Functions.ILike(f.Texto!, patron, "\\"));
        }

        var filas = await Vista(consulta.OrderByDescending(f => f.FechaRecepcion).ThenBy(f => f.Id).Take(limite + 1)).ToListAsync(ct).ConfigureAwait(false);
        return new ListaRecibidas(filas.Take(limite).ToList(), filas.Count > limite, await pendientes.CountAsync(ct).ConfigureAwait(false));
    }

    public async Task<ContenidoAdjunto?> ObtenerContenidoAsync(Guid id, Guid? archivoId = null, CancellationToken ct = default)
    {
        var suya = _contexto.FacturasRecibidas.AsNoTracking().Where(f => f.Id == id);
        return archivoId is { } a
            ? await suya.SelectMany(f => f.Archivos).Where(x => x.Id == a).Select(x => new ContenidoAdjunto(x.Nombre, x.Tipo, x.Contenido)).SingleOrDefaultAsync(ct).ConfigureAwait(false)
            : await suya.Select(f => new ContenidoAdjunto(f.NombreArchivo, f.TipoContenido, f.Contenido)).SingleOrDefaultAsync(ct).ConfigureAwait(false);
    }

    private static string Literal(string texto) => texto.Replace("\\", "\\\\", StringComparison.Ordinal).Replace("%", "\\%", StringComparison.Ordinal).Replace("_", "\\_", StringComparison.Ordinal);

    /// <summary>Sin el contenido, el texto ni lo leído, que ocupan mucho y en una lista no se ven.</summary>
    private static IQueryable<FacturaRecibidaDto> Vista(IQueryable<FacturaRecibida> facturas) => facturas.Select(f => new FacturaRecibidaDto(f.Id, f.Origen.ToString(), f.FechaRecepcion, f.RemitenteCorreo, f.AsuntoCorreo, f.NombreArchivo,
        f.TipoContenido, f.Tamano, f.Estado.ToString(), f.ProveedorId, f.ProveedorTexto, f.NumeroFactura, f.FechaFactura, f.BaseImponible, f.CodigoIva, f.PorcentajeIrpf, f.GastoId, f.MotivoRechazo)
    {
        Total = f.Total, Divisa = f.Divisa, Formato = f.Formato, NumeroRegistro = f.NumeroRegistro, RecibidaPor = f.RecibidaPor, ResueltaPor = f.ResueltaPor, ResueltaEn = f.ResueltaEn,
    });
}

internal sealed class RepositorioBuzones : IRepositorioBuzones
{
    private readonly RecepcionDbContext _contexto;

    public RepositorioBuzones(RecepcionDbContext contexto) => _contexto = contexto;

    public Task<BuzonCorreo?> ObtenerAsync(Guid empresaId, CancellationToken ct = default) => _contexto.Buzones.SingleOrDefaultAsync(b => b.EmpresaId == empresaId, ct);

    public void Agregar(BuzonCorreo buzon) => _contexto.Buzones.Add(buzon);

    public void Quitar(BuzonCorreo buzon) => _contexto.Buzones.Remove(buzon);

    public async Task<IReadOnlyList<Guid>> EmpresasPorRevisarAsync(DateTimeOffset ahora, CancellationToken ct = default)
    {
        using var lectura = LecturaGlobal.Abrir();
        var activos = await _contexto.Buzones.IgnoreQueryFilters().AsNoTracking().Where(b => b.Activo).ToListAsync(ct).ConfigureAwait(false);
        return activos.Where(b => b.TocaRevisar(ahora)).Select(b => b.EmpresaId).ToList();
    }
}

/// <summary>Si se anula o se elimina la factura de compra de una recibida, esta vuelve a estar pendiente de registrar.</summary>
internal sealed class OrigenGastoRecepcion : IOrigenGasto
{
    private readonly RepositorioFacturasRecibidas _facturas;
    private readonly RecepcionDbContext _contexto;

    public OrigenGastoRecepcion(RepositorioFacturasRecibidas facturas, RecepcionDbContext contexto) => (_facturas, _contexto) = (facturas, contexto);

    public async Task LiberarGastoAsync(Guid empresaId, Guid gastoId, CancellationToken ct = default)
    {
        var suyas = await _facturas.DeGastoAsync(empresaId, gastoId, ct).ConfigureAwait(false);
        if (suyas.Count == 0)
        {
            return;
        }

        foreach (var f in suyas)
        {
            f.Liberar();
        }

        await _contexto.GuardarCambiosAsync(ct).ConfigureAwait(false);
    }
}

/// <summary>Las facturas recibidas sin registrar.</summary>
internal sealed class PendientesDeRecepcion : IPendientesDePeriodo
{
    private readonly RecepcionDbContext _contexto;
    private readonly IReloj _reloj;

    public PendientesDeRecepcion(RecepcionDbContext contexto, IReloj reloj) => (_contexto, _reloj) = (contexto, reloj);

    public async Task<IReadOnlyList<PendienteDePeriodo>> HastaAsync(Guid empresaId, DateOnly hasta, CancellationToken ct = default)
    {
        // La fecha de la factura, y si no se sabe, la de su recepción.
        var fin = _reloj.Zona.Inicio(hasta.AddDays(1));
        var cuantas = await _contexto.FacturasRecibidas.AsNoTracking()
            .CountAsync(f => f.EmpresaId == empresaId && (f.Estado == EstadoRecepcion.Recibida || f.Estado == EstadoRecepcion.Validada) && (f.FechaFactura != null ? f.FechaFactura <= hasta : f.FechaRecepcion < fin), ct).ConfigureAwait(false);
        return [new("Facturas recibidas por registrar", cuantas, "/recepcion?situacion=Pendiente")];
    }
}

/// <summary>Factoría en tiempo de diseño para migraciones.</summary>
public sealed class RecepcionDbContextFactory : IDesignTimeDbContextFactory<RecepcionDbContext>
{
    public RecepcionDbContext CreateDbContext(string[] args)
    {
        var conexion = Environment.GetEnvironmentVariable("ALXOR_MIGRACIONES_CONEXION")
            ?? "Host=localhost;Port=5432;Database=alxor;Username=postgres;Password=postgres";
        var opciones = new DbContextOptionsBuilder<RecepcionDbContext>().UseNpgsql(conexion).Options;
        return new RecepcionDbContext(opciones, new PublicadorInactivo(), new ContextoVacio());
    }

    private sealed class PublicadorInactivo : IPublicadorEventos
    {
        public Task PublicarAsync(IReadOnlyCollection<IEventoDominio> eventos, CancellationToken ct = default) => Task.CompletedTask;
    }

    private sealed class ContextoVacio : IContextoEmpresa
    {
        public Guid? EmpresaId => null;
    }
}
