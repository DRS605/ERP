using AlxorCore.Contabilidad.Aplicacion;
using AlxorCore.Contabilidad.Dominio;
using AlxorCore.Nucleo.Aplicacion;
using AlxorCore.Nucleo.Dominio;
using AlxorCore.Nucleo.Multiempresa;
using AlxorCore.Persistencia;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace AlxorCore.Contabilidad.Infraestructura;

/// <summary>Contexto de persistencia del módulo Contabilidad.</summary>
public sealed class ContabilidadDbContext : DbContextEmpresaBase, IUnidadDeTrabajoContabilidad
{
    public ContabilidadDbContext(DbContextOptions<ContabilidadDbContext> opciones, IPublicadorEventos publicador, IContextoEmpresa contexto)
        : base(opciones, publicador, contexto)
    {
    }

    public const string Esquema = "contabilidad";

    public DbSet<Cuenta> Cuentas => Set<Cuenta>();

    public DbSet<Asiento> Asientos => Set<Asiento>();

    public DbSet<ConfiguracionContabilidad> Configuraciones => Set<ConfiguracionContabilidad>();

    public DbSet<DocumentoPendiente> DocumentosPendientes => Set<DocumentoPendiente>();

    public DbSet<ReglaContabilizacion> ReglasContabilizacion => Set<ReglaContabilizacion>();

    public DbSet<Inmovilizado> Inmovilizados => Set<Inmovilizado>();

    public DbSet<PresupuestoCuenta> Presupuestos => Set<PresupuestoCuenta>();

    public DbSet<RegularizacionExistencias> RegularizacionesExistencias => Set<RegularizacionExistencias>();

    public DbSet<Dominio.Plastico.ConfiguracionPlastico> ConfiguracionesPlastico => Set<Dominio.Plastico.ConfiguracionPlastico>();

    public DbSet<Dominio.Plastico.ApuntePlastico> ApuntesPlastico => Set<Dominio.Plastico.ApuntePlastico>();

    public DbSet<Dominio.Plastico.LiquidacionPlastico> LiquidacionesPlastico => Set<Dominio.Plastico.LiquidacionPlastico>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.HasDefaultSchema(Esquema);
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(ContabilidadDbContext).Assembly);
        AplicarFiltroMultiempresa(modelBuilder);
    }
}

internal sealed class ConfiguracionCuenta : IEntityTypeConfiguration<Cuenta>
{
    public void Configure(EntityTypeBuilder<Cuenta> builder)
    {
        builder.ToTable("cuenta");
        builder.HasKey(c => c.Id);
        builder.Property(c => c.Id).HasColumnName("id").ValueGeneratedNever();
        builder.Property(c => c.EmpresaId).HasColumnName("empresa_id").IsRequired();
        builder.Property(c => c.Codigo).HasColumnName("codigo").HasMaxLength(Cuenta.LongitudMaximaCodigo).IsRequired();
        builder.Property(c => c.Nombre).HasColumnName("nombre").HasMaxLength(Cuenta.LongitudMaximaNombre).IsRequired();
        builder.Property(c => c.Grupo).HasColumnName("grupo").IsRequired();
        builder.Property(c => c.TerceroId).HasColumnName("tercero_id");
        builder.Property(c => c.TipoTercero).HasColumnName("tipo_tercero").HasMaxLength(20);
        builder.HasIndex(c => new { c.EmpresaId, c.Codigo }).IsUnique().HasDatabaseName("ux_cuenta_empresa_codigo");
        builder.HasIndex(c => new { c.EmpresaId, c.TerceroId }).HasDatabaseName("ix_cuenta_empresa_tercero");
        builder.Ignore(c => c.EventosDominio);
    }
}

internal sealed class ConfiguracionAsiento : IEntityTypeConfiguration<Asiento>
{
    public void Configure(EntityTypeBuilder<Asiento> builder)
    {
        builder.ToTable("asiento");
        builder.HasKey(a => a.Id);
        builder.Property(a => a.Id).HasColumnName("id").ValueGeneratedNever();
        builder.Property(a => a.EmpresaId).HasColumnName("empresa_id").IsRequired();
        builder.Property(a => a.Ejercicio).HasColumnName("ejercicio").IsRequired();
        builder.Property(a => a.Numero).HasColumnName("numero").IsRequired();
        builder.Property(a => a.Fecha).HasColumnName("fecha").IsRequired();
        builder.Property(a => a.Concepto).HasColumnName("concepto").HasMaxLength(Asiento.LongitudMaximaConcepto).IsRequired();
        builder.Property(a => a.Origen).HasColumnName("origen").HasMaxLength(20).IsRequired();
        builder.Property(a => a.CreadoEn).HasColumnName("creado_en").IsRequired();

        builder.OwnsMany(a => a.Apuntes, apunte =>
        {
            apunte.ToTable("apunte");
            apunte.WithOwner().HasForeignKey("asiento_id");
            apunte.HasKey(p => p.Id);
            apunte.Property(p => p.Id).HasColumnName("id").ValueGeneratedNever();
            apunte.Property(p => p.Orden).HasColumnName("orden").IsRequired();
            apunte.Property(p => p.CuentaCodigo).HasColumnName("cuenta_codigo").HasMaxLength(Cuenta.LongitudMaximaCodigo).IsRequired();
            apunte.Property(p => p.Concepto).HasColumnName("concepto").HasMaxLength(Asiento.LongitudMaximaConcepto);
            apunte.Property(p => p.Debe).HasColumnName("debe").HasColumnType("numeric(14,2)").IsRequired();
            apunte.Property(p => p.Haber).HasColumnName("haber").HasColumnType("numeric(14,2)").IsRequired();
            apunte.Property(p => p.Punteado).HasColumnName("punteado").IsRequired().HasDefaultValue(false);
            apunte.Property(p => p.PunteoReferencia).HasColumnName("punteo_referencia").HasMaxLength(Apunte.LongitudMaximaPunteo);
            apunte.Property(p => p.PunteadoEn).HasColumnName("punteado_en");
        });

        builder.HasIndex(a => new { a.EmpresaId, a.Ejercicio, a.Numero }).IsUnique().HasDatabaseName("ux_asiento_empresa_ejercicio_numero");
        builder.Ignore(a => a.EventosDominio);
    }
}

internal sealed class ConfiguracionConfigContabilidad : IEntityTypeConfiguration<ConfiguracionContabilidad>
{
    public void Configure(EntityTypeBuilder<ConfiguracionContabilidad> builder)
    {
        builder.ToTable("config_contabilidad");
        builder.HasKey(c => c.Id);
        builder.Property(c => c.Id).HasColumnName("id").ValueGeneratedNever();
        builder.Property(c => c.EmpresaId).HasColumnName("empresa_id").IsRequired();
        builder.Property(c => c.Modo).HasColumnName("modo").HasMaxLength(20).HasConversion<string>().IsRequired();
        builder.Property(c => c.ContabilizacionAutomatica).HasColumnName("contabilizacion_automatica").IsRequired();
        builder.Property(c => c.ContabilizarAlbaranes).HasColumnName("contabilizar_albaranes").IsRequired().HasDefaultValue(false);
        builder.Property(c => c.ContabilizarTesoreria).HasColumnName("contabilizar_tesoreria").IsRequired().HasDefaultValue(false);
        builder.Property(c => c.LongitudSubcuenta).HasColumnName("longitud_subcuenta").IsRequired().HasDefaultValue(ConfiguracionContabilidad.LongitudSubcuentaDefecto);
        builder.Property(c => c.PermitirAsientosDescuadrados).HasColumnName("permitir_asientos_descuadrados").IsRequired().HasDefaultValue(false);
        builder.Property(c => c.RaizClientes).HasColumnName("raiz_clientes").HasMaxLength(ConfiguracionContabilidad.LongitudRaizMaxima);
        builder.Property(c => c.RaizProveedores).HasColumnName("raiz_proveedores").HasMaxLength(ConfiguracionContabilidad.LongitudRaizMaxima);
        builder.Property(c => c.RaizAcreedores).HasColumnName("raiz_acreedores").HasMaxLength(ConfiguracionContabilidad.LongitudRaizMaxima);
        builder.Property(c => c.RaizTrabajadores).HasColumnName("raiz_trabajadores").HasMaxLength(ConfiguracionContabilidad.LongitudRaizMaxima);
        builder.Property(c => c.FechaBloqueo).HasColumnName("fecha_bloqueo");
        builder.Property(c => c.BloqueoActualizadoEn).HasColumnName("bloqueo_actualizado_en");
        builder.Ignore(c => c.EventosDominio);
    }
}

internal sealed class ConfiguracionDocumentoPendiente : IEntityTypeConfiguration<DocumentoPendiente>
{
    public void Configure(EntityTypeBuilder<DocumentoPendiente> builder)
    {
        builder.ToTable("documento_pendiente");
        builder.HasKey(d => d.Id);
        builder.Property(d => d.Id).HasColumnName("id").ValueGeneratedNever();
        builder.Property(d => d.EmpresaId).HasColumnName("empresa_id").IsRequired();
        builder.Property(d => d.Sentido).HasColumnName("sentido").HasMaxLength(10).HasConversion<string>().IsRequired();
        builder.Property(d => d.OrigenTipo).HasColumnName("origen_tipo").HasMaxLength(40).IsRequired();
        builder.Property(d => d.OrigenId).HasColumnName("origen_id").IsRequired();
        builder.Property(d => d.Referencia).HasColumnName("referencia").HasMaxLength(DocumentoPendiente.LongitudMaximaReferencia).IsRequired();
        builder.Property(d => d.TerceroId).HasColumnName("tercero_id");
        builder.Property(d => d.TerceroNombre).HasColumnName("tercero_nombre").HasMaxLength(DocumentoPendiente.LongitudMaximaTercero).IsRequired();
        builder.Property(d => d.FechaDocumento).HasColumnName("fecha_documento").IsRequired();
        builder.Property(d => d.FechaRegistro).HasColumnName("fecha_registro").IsRequired();
        builder.Property(d => d.BaseImponible).HasColumnName("base_imponible").HasColumnType("numeric(14,2)").IsRequired();
        builder.Property(d => d.CodigoIva).HasColumnName("codigo_iva").HasMaxLength(AlxorCore.Nucleo.Comun.Impuesto.LongitudMaximaCodigo).IsRequired();
        builder.Property(d => d.CuotaIva).HasColumnName("cuota_iva").HasColumnType("numeric(14,2)").IsRequired();
        builder.Property(d => d.CuotaRecargo).HasColumnName("cuota_recargo").HasColumnType("numeric(14,2)").IsRequired().HasDefaultValue(0m);
        builder.Property(d => d.PorcentajeIrpf).HasColumnName("porcentaje_irpf").HasColumnType("numeric(5,2)").IsRequired();
        builder.Property(d => d.RetencionIrpf).HasColumnName("retencion_irpf").HasColumnType("numeric(14,2)").IsRequired();
        builder.Property(d => d.Total).HasColumnName("total").HasColumnType("numeric(14,2)").IsRequired();
        builder.Property(d => d.BaseReconocidaPendiente).HasColumnName("base_reconocida_pendiente").HasColumnType("numeric(14,2)").IsRequired().HasDefaultValue(0m);
        builder.Property(d => d.CuotaIgic).HasColumnName("cuota_igic").HasColumnType("numeric(14,2)").IsRequired().HasDefaultValue(0m);
        builder.Property(d => d.CuotaAutoliquidada).HasColumnName("cuota_autoliquidada").HasColumnType("numeric(14,2)").IsRequired().HasDefaultValue(0m);
        builder.Property(d => d.Lineas).HasColumnName("lineas").HasColumnType("jsonb").IsRequired().HasDefaultValueSql("'[]'::jsonb")
            .HasConversion(AlxorCore.Persistencia.ConversionJson.Lista<AlxorCore.Nucleo.Aplicacion.LineaContabilizable>(),
                AlxorCore.Persistencia.ConversionJson.ComparadorLista<AlxorCore.Nucleo.Aplicacion.LineaContabilizable>());
        builder.Property(d => d.Suplidos).HasColumnName("suplidos").HasColumnType("jsonb").IsRequired().HasDefaultValueSql("'[]'::jsonb")
            .HasConversion(AlxorCore.Persistencia.ConversionJson.Lista<AlxorCore.Nucleo.Aplicacion.SuplidoContabilizable>(),
                AlxorCore.Persistencia.ConversionJson.ComparadorLista<AlxorCore.Nucleo.Aplicacion.SuplidoContabilizable>());
        builder.Property(d => d.Apuntes).HasColumnName("apuntes").HasColumnType("jsonb").IsRequired().HasDefaultValueSql("'[]'::jsonb")
            .HasConversion(AlxorCore.Persistencia.ConversionJson.Lista<AlxorCore.Nucleo.Aplicacion.ApunteContabilizable>(),
                AlxorCore.Persistencia.ConversionJson.ComparadorLista<AlxorCore.Nucleo.Aplicacion.ApunteContabilizable>());
        builder.Property(d => d.CuentaManual).HasColumnName("cuenta_manual").IsRequired().HasDefaultValue(false);
        builder.Property(d => d.ProductoId).HasColumnName("producto_id");
        builder.Property(d => d.Familia).HasColumnName("familia").HasMaxLength(80);
        builder.Property(d => d.TipoTercero).HasColumnName("tipo_tercero").HasMaxLength(80);
        builder.Property(d => d.CuentaResultado).HasColumnName("cuenta_resultado").HasMaxLength(DocumentoPendiente.LongitudMaximaCuenta);
        builder.Property(d => d.Estado).HasColumnName("estado").HasMaxLength(20).HasConversion<string>().IsRequired();
        builder.Property(d => d.AsientoId).HasColumnName("asiento_id");
        builder.Property(d => d.UltimoError).HasColumnName("ultimo_error").HasMaxLength(DocumentoPendiente.LongitudMaximaError);
        builder.Property(d => d.CreadoEn).HasColumnName("creado_en").IsRequired();
        builder.HasIndex(d => new { d.EmpresaId, d.Estado }).HasDatabaseName("ix_documento_pendiente_empresa_estado");
        builder.Ignore(d => d.EventosDominio);
    }
}

internal sealed class RepositorioDocumentosPendientes : IRepositorioDocumentosPendientes
{
    private readonly ContabilidadDbContext _contexto;

    public RepositorioDocumentosPendientes(ContabilidadDbContext contexto) => _contexto = contexto;

    public void Agregar(DocumentoPendiente documento) => _contexto.DocumentosPendientes.Add(documento);

    public Task<DocumentoPendiente?> ObtenerAsync(Guid id, CancellationToken ct = default) =>
        _contexto.DocumentosPendientes.SingleOrDefaultAsync(d => d.Id == id, ct);

    public Task<bool> ExistePorOrigenAsync(Guid empresaId, string origenTipo, Guid origenId, CancellationToken ct = default) =>
        _contexto.DocumentosPendientes.AnyAsync(d => d.EmpresaId == empresaId && d.OrigenTipo == origenTipo && d.OrigenId == origenId, ct);

    public Task<DocumentoPendiente?> ObtenerPorOrigenAsync(Guid empresaId, string origenTipo, Guid origenId, CancellationToken ct = default) =>
        _contexto.DocumentosPendientes.SingleOrDefaultAsync(d => d.EmpresaId == empresaId && d.OrigenTipo == origenTipo && d.OrigenId == origenId, ct);

    public async Task<IReadOnlyList<DocumentoPendiente>> ListarPendientesAsync(Guid empresaId, CancellationToken ct = default) =>
        await _contexto.DocumentosPendientes.AsNoTracking()
            .Where(d => d.EmpresaId == empresaId && d.Estado == Dominio.EstadoContabilizacion.Pendiente)
            .OrderBy(d => d.FechaDocumento).ThenBy(d => d.CreadoEn).ToListAsync(ct).ConfigureAwait(false);

    public async Task<IReadOnlyList<DocumentoPendiente>> ListarAsync(Guid empresaId, CancellationToken ct = default) =>
        await _contexto.DocumentosPendientes.AsNoTracking()
            .Where(d => d.EmpresaId == empresaId)
            .OrderByDescending(d => d.CreadoEn).ToListAsync(ct).ConfigureAwait(false);
}

internal sealed class ConfiguracionReglaContabilizacion : IEntityTypeConfiguration<ReglaContabilizacion>
{
    public void Configure(EntityTypeBuilder<ReglaContabilizacion> builder)
    {
        builder.ToTable("regla_contabilizacion");
        builder.HasKey(r => r.Id);
        builder.Property(r => r.Id).HasColumnName("id").ValueGeneratedNever();
        builder.Property(r => r.EmpresaId).HasColumnName("empresa_id").IsRequired();
        builder.Property(r => r.Sentido).HasColumnName("sentido").HasMaxLength(10).HasConversion<string>().IsRequired();
        builder.Property(r => r.Familia).HasColumnName("familia").HasMaxLength(ReglaContabilizacion.LongitudMaximaClave);
        builder.Property(r => r.TipoTercero).HasColumnName("tipo_tercero").HasMaxLength(ReglaContabilizacion.LongitudMaximaClave);
        builder.Property(r => r.CuentaCodigo).HasColumnName("cuenta_codigo").HasMaxLength(ReglaContabilizacion.LongitudMaximaCuenta).IsRequired();
        builder.HasIndex(r => new { r.EmpresaId, r.Sentido }).HasDatabaseName("ix_regla_contabilizacion_empresa_sentido");
        builder.Ignore(r => r.EventosDominio);
    }
}

internal sealed class ConfiguracionPresupuestoCuenta : IEntityTypeConfiguration<PresupuestoCuenta>
{
    public void Configure(EntityTypeBuilder<PresupuestoCuenta> builder)
    {
        builder.ToTable("presupuesto_cuenta");
        builder.HasKey(p => p.Id);
        builder.Property(p => p.Id).HasColumnName("id").ValueGeneratedNever();
        builder.Property(p => p.EmpresaId).HasColumnName("empresa_id").IsRequired();
        builder.Property(p => p.Ejercicio).HasColumnName("ejercicio").IsRequired();
        builder.Property(p => p.CuentaCodigo).HasColumnName("cuenta_codigo").HasMaxLength(PresupuestoCuenta.LongitudMaximaCuenta).IsRequired();
        builder.Property(p => p.ImporteAnual).HasColumnName("importe_anual").HasColumnType("numeric(14,2)").IsRequired();
        builder.HasIndex(p => new { p.EmpresaId, p.Ejercicio, p.CuentaCodigo }).IsUnique().HasDatabaseName("ux_presupuesto_empresa_ejercicio_cuenta");
        builder.Ignore(p => p.EventosDominio);
    }
}

internal sealed class RepositorioReglasContabilizacion : IRepositorioReglasContabilizacion
{
    private readonly ContabilidadDbContext _contexto;

    public RepositorioReglasContabilizacion(ContabilidadDbContext contexto) => _contexto = contexto;

    public void Agregar(ReglaContabilizacion regla) => _contexto.ReglasContabilizacion.Add(regla);

    public Task<ReglaContabilizacion?> ObtenerAsync(Guid id, CancellationToken ct = default) =>
        _contexto.ReglasContabilizacion.SingleOrDefaultAsync(r => r.Id == id, ct);

    public async Task<IReadOnlyList<ReglaContabilizacion>> ListarAsync(Guid empresaId, CancellationToken ct = default) =>
        await _contexto.ReglasContabilizacion.AsNoTracking()
            .Where(r => r.EmpresaId == empresaId).ToListAsync(ct).ConfigureAwait(false);

    public void Eliminar(ReglaContabilizacion regla) => _contexto.ReglasContabilizacion.Remove(regla);
}

internal sealed class RepositorioCuentas : IRepositorioCuentas
{
    private readonly ContabilidadDbContext _contexto;

    public RepositorioCuentas(ContabilidadDbContext contexto) => _contexto = contexto;

    public async Task<IReadOnlyList<CuentaDto>> ListarAsync(Guid empresaId, CancellationToken ct = default)
    {
        var cuentas = await _contexto.Cuentas.AsNoTracking()
            .Where(c => c.EmpresaId == empresaId).OrderBy(c => c.Codigo).ToListAsync(ct).ConfigureAwait(false);
        return cuentas.Select(CuentaDto.Desde).ToList();
    }

    public void Agregar(Cuenta cuenta) => _contexto.Cuentas.Add(cuenta);

    public Task BloquearAsync(Guid empresaId, CancellationToken ct = default) => _contexto.BloquearAsync(Turnos.Contabilidad(empresaId), ct);

    public async Task<IReadOnlySet<string>> CodigosExistentesAsync(Guid empresaId, CancellationToken ct = default)
    {
        var codigos = await _contexto.Cuentas.Where(c => c.EmpresaId == empresaId).Select(c => c.Codigo).ToListAsync(ct).ConfigureAwait(false);
        var conjunto = codigos.ToHashSet(StringComparer.Ordinal);

        // Incluye también las cuentas ya añadidas pero aún NO guardadas en esta unidad de trabajo, para
        // no volver a sembrar el plan (ni recrear una subcuenta) al procesar varios documentos en un
        // mismo lote antes de guardar (evita duplicar el código y violar el índice único).
        foreach (var e in _contexto.ChangeTracker.Entries<Cuenta>().Where(e => e.State == EntityState.Added && e.Entity.EmpresaId == empresaId))
        {
            conjunto.Add(e.Entity.Codigo);
        }

        return conjunto;
    }

    public Task<Cuenta?> ObtenerPorTerceroAsync(Guid empresaId, Guid terceroId, CancellationToken ct = default) =>
        _contexto.Cuentas.FirstOrDefaultAsync(c => c.EmpresaId == empresaId && c.TerceroId == terceroId, ct);

    public Task<Cuenta?> ObtenerPorCodigoAsync(Guid empresaId, string codigo, CancellationToken ct = default) =>
        _contexto.Cuentas.FirstOrDefaultAsync(c => c.EmpresaId == empresaId && c.Codigo == codigo, ct);

    public async Task<IReadOnlyDictionary<Guid, string>> SubcuentasPorTipoAsync(Guid empresaId, string tipoTercero, CancellationToken ct = default)
    {
        var filas = await _contexto.Cuentas.AsNoTracking()
            .Where(c => c.EmpresaId == empresaId && c.TipoTercero == tipoTercero && c.TerceroId != null)
            .Select(c => new { c.TerceroId, c.Codigo }).ToListAsync(ct).ConfigureAwait(false);
        return filas.ToDictionary(f => f.TerceroId!.Value, f => f.Codigo);
    }
}

internal sealed class RepositorioAsientos : IRepositorioAsientos
{
    private readonly ContabilidadDbContext _contexto;

    public RepositorioAsientos(ContabilidadDbContext contexto) => _contexto = contexto;

    public void Agregar(Asiento asiento) => _contexto.Asientos.Add(asiento);

    // Los apuntes son una colección «owned» del asiento: EF los incluye automáticamente con el agregado.
    public Task<Asiento?> ObtenerAsync(Guid id, CancellationToken ct = default) =>
        _contexto.Asientos.SingleOrDefaultAsync(a => a.Id == id, ct);

    public async Task<int> SiguienteNumeroAsync(Guid empresaId, int ejercicio, CancellationToken ct = default)
    {
        await _contexto.BloquearAsync(Turnos.Contabilidad(empresaId), ct).ConfigureAwait(false);
        var maxBd = await _contexto.Asientos.Where(a => a.EmpresaId == empresaId && a.Ejercicio == ejercicio)
            .Select(a => (int?)a.Numero).MaxAsync(ct).ConfigureAwait(false) ?? 0;

        // También cuenta los asientos ya añadidos pero aún NO guardados en esta unidad de trabajo. Así,
        // al crear varios asientos en un mismo lote —contabilizar varios pendientes de una vez, el cierre
        // de ejercicio, la amortización— cada uno recibe un número distinto sin necesidad de guardar entre
        // medias (antes colisionaban en el índice único).
        var maxLocal = _contexto.ChangeTracker.Entries<Asiento>()
            .Where(e => e.State == EntityState.Added && e.Entity.EmpresaId == empresaId && e.Entity.Ejercicio == ejercicio)
            .Select(e => e.Entity.Numero)
            .DefaultIfEmpty(0)
            .Max();

        return Math.Max(maxBd, maxLocal) + 1;
    }

    public async Task<IReadOnlyList<AsientoDto>> DiarioAsync(Guid empresaId, int ejercicio, CancellationToken ct = default)
    {
        var asientos = await _contexto.Asientos.AsNoTracking()
            .Where(a => a.EmpresaId == empresaId && a.Ejercicio == ejercicio)
            .OrderBy(a => a.Fecha).ThenBy(a => a.Numero).ToListAsync(ct).ConfigureAwait(false);
        return asientos.Select(AsientoDto.Desde).ToList();
    }

    public async Task<IReadOnlyList<AsientoDto>> AsientosDeCuentaAsync(Guid empresaId, int ejercicio, string cuentaCodigo, CancellationToken ct = default)
    {
        var asientos = await _contexto.Asientos.AsNoTracking()
            .Where(a => a.EmpresaId == empresaId && a.Ejercicio == ejercicio && a.Apuntes.Any(p => p.CuentaCodigo == cuentaCodigo))
            .OrderBy(a => a.Fecha).ThenBy(a => a.Numero).ToListAsync(ct).ConfigureAwait(false);
        return asientos.Select(AsientoDto.Desde).ToList();
    }

    public async Task<IReadOnlyList<AsientoDto>> TodosAsync(Guid empresaId, int ejercicio, CancellationToken ct = default)
    {
        var asientos = await _contexto.Asientos.AsNoTracking()
            .Where(a => a.EmpresaId == empresaId && a.Ejercicio == ejercicio).ToListAsync(ct).ConfigureAwait(false);
        return asientos.Select(AsientoDto.Desde).ToList();
    }

    public async Task<IReadOnlyList<SaldoCuentaAgregado>> SaldosAgregadosAsync(Guid empresaId, int ejercicio, CancellationToken ct = default) =>
        await _contexto.Asientos.AsNoTracking()
            .Where(a => a.EmpresaId == empresaId && a.Ejercicio == ejercicio)
            .SelectMany(a => a.Apuntes)
            .GroupBy(p => p.CuentaCodigo)
            .Select(g => new SaldoCuentaAgregado(g.Key, g.Sum(x => x.Debe), g.Sum(x => x.Haber)))
            .ToListAsync(ct).ConfigureAwait(false);

    public async Task<IReadOnlyList<SaldoCuentaAgregado>> SaldosAFechaAsync(Guid empresaId, DateOnly fecha, string prefijo, CancellationToken ct = default)
    {
        var suyos = _contexto.Asientos.AsNoTracking().Where(a => a.EmpresaId == empresaId && a.Fecha <= fecha);
        var desde = await suyos.Where(a => a.Origen == "Apertura" || a.Origen == RegistrarSaldosIniciales.Origen)
            .Select(a => (int?)a.Ejercicio).MaxAsync(ct).ConfigureAwait(false) ?? 0;
        return await suyos
            .Where(a => a.Ejercicio >= desde && !(a.Ejercicio == fecha.Year && a.Origen == "Cierre"))
            .SelectMany(a => a.Apuntes)
            .Where(p => p.CuentaCodigo.StartsWith(prefijo))
            .GroupBy(p => p.CuentaCodigo)
            .Select(g => new SaldoCuentaAgregado(g.Key, g.Sum(x => x.Debe), g.Sum(x => x.Haber)))
            .ToListAsync(ct).ConfigureAwait(false);
    }

    public Task<bool> TieneCierreAsync(Guid empresaId, int ejercicio, CancellationToken ct = default) =>
        _contexto.Asientos.AnyAsync(a => a.EmpresaId == empresaId && a.Ejercicio == ejercicio && a.Origen == "Cierre", ct);

    public async Task<IReadOnlyList<Asiento>> ConApuntesAsync(Guid empresaId, IReadOnlyCollection<Guid> apunteIds, CancellationToken ct = default)
    {
        if (apunteIds is null || apunteIds.Count == 0)
        {
            return Array.Empty<Asiento>();
        }

        var ids = apunteIds.ToList();
        // Con seguimiento (sin AsNoTracking): se cargan los agregados para mutar el punteo de sus apuntes.
        return await _contexto.Asientos
            .Where(a => a.EmpresaId == empresaId && a.Apuntes.Any(p => ids.Contains(p.Id)))
            .ToListAsync(ct).ConfigureAwait(false);
    }

    public async Task<IReadOnlyList<int>> NumerosAsync(Guid empresaId, int ejercicio, CancellationToken ct = default) =>
        await _contexto.Asientos.AsNoTracking()
            .Where(a => a.EmpresaId == empresaId && a.Ejercicio == ejercicio)
            .Select(a => a.Numero).OrderBy(n => n).ToListAsync(ct).ConfigureAwait(false);
}

internal sealed class RepositorioPresupuesto : IRepositorioPresupuesto
{
    private readonly ContabilidadDbContext _contexto;

    public RepositorioPresupuesto(ContabilidadDbContext contexto) => _contexto = contexto;

    public async Task<IReadOnlyList<PresupuestoCuenta>> ListarAsync(Guid empresaId, int ejercicio, CancellationToken ct = default) =>
        await _contexto.Presupuestos.AsNoTracking()
            .Where(p => p.EmpresaId == empresaId && p.Ejercicio == ejercicio)
            .ToListAsync(ct).ConfigureAwait(false);

    public Task<PresupuestoCuenta?> ObtenerAsync(Guid empresaId, int ejercicio, string cuentaCodigo, CancellationToken ct = default) =>
        _contexto.Presupuestos.FirstOrDefaultAsync(
            p => p.EmpresaId == empresaId && p.Ejercicio == ejercicio && p.CuentaCodigo == cuentaCodigo, ct);

    public void Agregar(PresupuestoCuenta presupuesto) => _contexto.Presupuestos.Add(presupuesto);

    public void Eliminar(PresupuestoCuenta presupuesto) => _contexto.Presupuestos.Remove(presupuesto);
}

internal sealed class RepositorioConfigContabilidad : IRepositorioConfigContabilidad
{
    private readonly ContabilidadDbContext _contexto;

    public RepositorioConfigContabilidad(ContabilidadDbContext contexto) => _contexto = contexto;

    public Task<ConfiguracionContabilidad?> ObtenerAsync(Guid empresaId, CancellationToken ct = default) =>
        _contexto.Configuraciones.SingleOrDefaultAsync(c => c.Id == empresaId, ct);

    public void Agregar(ConfiguracionContabilidad config) => _contexto.Configuraciones.Add(config);
}

/// <summary>Factoría en tiempo de diseño para migraciones.</summary>
public sealed class ContabilidadDbContextFactory : IDesignTimeDbContextFactory<ContabilidadDbContext>
{
    public ContabilidadDbContext CreateDbContext(string[] args)
    {
        var conexion = Environment.GetEnvironmentVariable("ALXOR_MIGRACIONES_CONEXION")
            ?? "Host=localhost;Port=5432;Database=alxor;Username=postgres;Password=postgres";
        var opciones = new DbContextOptionsBuilder<ContabilidadDbContext>().UseNpgsql(conexion).Options;
        return new ContabilidadDbContext(opciones, new PublicadorInactivo(), new ContextoVacio());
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
