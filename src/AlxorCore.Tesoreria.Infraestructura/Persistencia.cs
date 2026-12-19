using AlxorCore.Nucleo.Aplicacion;
using AlxorCore.Nucleo.Dominio;
using AlxorCore.Nucleo.Multiempresa;
using AlxorCore.Persistencia;
using AlxorCore.Tesoreria.Aplicacion;
using AlxorCore.Tesoreria.Dominio;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace AlxorCore.Tesoreria.Infraestructura;

/// <summary>Contexto de persistencia del módulo Tesorería.</summary>
public sealed class TesoreriaDbContext : DbContextEmpresaBase, IUnidadDeTrabajoTesoreria
{
    public TesoreriaDbContext(DbContextOptions<TesoreriaDbContext> opciones, IPublicadorEventos publicador, IContextoEmpresa contexto)
        : base(opciones, publicador, contexto)
    {
    }

    public const string Esquema = "tesoreria";

    public DbSet<Movimiento> Movimientos => Set<Movimiento>();

    public DbSet<PrevisionTesoreria> Previsiones => Set<PrevisionTesoreria>();

    public DbSet<PartidaCarteraInicial> CarteraInicial => Set<PartidaCarteraInicial>();

    public DbSet<Financiacion> Financiaciones => Set<Financiacion>();

    public DbSet<CuentaBancaria> CuentasBancarias => Set<CuentaBancaria>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.HasDefaultSchema(Esquema);
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(TesoreriaDbContext).Assembly);
        AplicarFiltroMultiempresa(modelBuilder);
    }
}

internal sealed class ConfiguracionMovimiento : IEntityTypeConfiguration<Movimiento>
{
    public void Configure(EntityTypeBuilder<Movimiento> builder)
    {
        builder.ToTable("movimiento");
        builder.HasKey(m => m.Id);
        builder.Property(m => m.Id).HasColumnName("id");
        builder.Property(m => m.EmpresaId).HasColumnName("empresa_id").IsRequired();
        builder.Property(m => m.TipoDocumento).HasColumnName("tipo_documento").HasMaxLength(20).HasConversion<string>().IsRequired();
        builder.Property(m => m.DocumentoId).HasColumnName("documento_id").IsRequired();
        builder.Property(m => m.Sentido).HasColumnName("sentido").HasMaxLength(20).HasConversion<string>().IsRequired();
        builder.Property(m => m.Importe).HasColumnName("importe").HasColumnType("numeric(14,2)").IsRequired();
        builder.Property(m => m.Fecha).HasColumnName("fecha").IsRequired();
        builder.Property(m => m.Metodo).HasColumnName("metodo").HasMaxLength(40);
        builder.Property(m => m.CreadoEn).HasColumnName("creado_en").IsRequired();

        builder.HasIndex(m => new { m.EmpresaId, m.TipoDocumento, m.DocumentoId }).HasDatabaseName("ix_movimiento_documento");
        builder.Ignore(m => m.EventosDominio);
    }
}

internal sealed class ConfiguracionPrevision : IEntityTypeConfiguration<PrevisionTesoreria>
{
    public void Configure(EntityTypeBuilder<PrevisionTesoreria> builder)
    {
        builder.ToTable("prevision");
        builder.HasKey(p => p.Id);
        builder.Property(p => p.Id).HasColumnName("id").ValueGeneratedNever();
        builder.Property(p => p.EmpresaId).HasColumnName("empresa_id").IsRequired();
        builder.Property(p => p.Sentido).HasColumnName("sentido").HasMaxLength(20).HasConversion<string>().IsRequired();
        builder.Property(p => p.Concepto).HasColumnName("concepto").HasMaxLength(PrevisionTesoreria.LongitudMaximaConcepto).IsRequired();
        builder.Property(p => p.Importe).HasColumnName("importe").HasColumnType("numeric(14,2)").IsRequired();
        builder.Property(p => p.Fecha).HasColumnName("fecha").IsRequired();
        builder.Property(p => p.CreadoEn).HasColumnName("creado_en").IsRequired();
        builder.HasIndex(p => new { p.EmpresaId, p.Fecha }).HasDatabaseName("ix_prevision_empresa_fecha");
        builder.Ignore(p => p.EventosDominio);
    }
}

internal sealed class RepositorioPrevisiones : IRepositorioPrevisiones
{
    private readonly TesoreriaDbContext _contexto;
    public RepositorioPrevisiones(TesoreriaDbContext contexto) => _contexto = contexto;

    public void Agregar(PrevisionTesoreria prevision) => _contexto.Previsiones.Add(prevision);
    public Task<PrevisionTesoreria?> ObtenerAsync(Guid id, CancellationToken ct = default) =>
        _contexto.Previsiones.SingleOrDefaultAsync(p => p.Id == id, ct);
    public void Eliminar(PrevisionTesoreria prevision) => _contexto.Previsiones.Remove(prevision);

    public async Task<IReadOnlyList<PrevisionDto>> ListarAsync(Guid empresaId, CancellationToken ct = default)
    {
        var lista = await _contexto.Previsiones.AsNoTracking().Where(p => p.EmpresaId == empresaId)
            .OrderBy(p => p.Fecha).ToListAsync(ct).ConfigureAwait(false);
        return lista.Select(PrevisionDto.Desde).ToList();
    }
}

internal sealed class ConfiguracionPartidaCartera : IEntityTypeConfiguration<PartidaCarteraInicial>
{
    public void Configure(EntityTypeBuilder<PartidaCarteraInicial> builder)
    {
        builder.ToTable("cartera_inicial");
        builder.HasKey(p => p.Id);
        builder.Property(p => p.Id).HasColumnName("id").ValueGeneratedNever();
        builder.Property(p => p.EmpresaId).HasColumnName("empresa_id").IsRequired();
        builder.Property(p => p.Sentido).HasColumnName("sentido").HasMaxLength(20).HasConversion<string>().IsRequired();
        builder.Property(p => p.TerceroId).HasColumnName("tercero_id");
        builder.Property(p => p.TerceroNombre).HasColumnName("tercero_nombre").HasMaxLength(PartidaCarteraInicial.LongitudMaximaTercero).IsRequired();
        builder.Property(p => p.Referencia).HasColumnName("referencia").HasMaxLength(PartidaCarteraInicial.LongitudMaximaReferencia);
        builder.Property(p => p.Importe).HasColumnName("importe").HasColumnType("numeric(14,2)").IsRequired();
        builder.Property(p => p.FechaEmision).HasColumnName("fecha_emision").IsRequired();
        builder.Property(p => p.Vencimiento).HasColumnName("vencimiento").IsRequired();
        builder.Property(p => p.CreadoEn).HasColumnName("creado_en").IsRequired();

        builder.HasIndex(p => new { p.EmpresaId, p.Sentido, p.TerceroId }).HasDatabaseName("ix_cartera_inicial_tercero");
        builder.Ignore(p => p.EventosDominio);
    }
}

internal sealed class RepositorioCarteraInicial : IRepositorioCarteraInicial
{
    private readonly TesoreriaDbContext _contexto;

    public RepositorioCarteraInicial(TesoreriaDbContext contexto) => _contexto = contexto;

    public void Agregar(PartidaCarteraInicial partida) => _contexto.CarteraInicial.Add(partida);

    public void Eliminar(PartidaCarteraInicial partida) => _contexto.CarteraInicial.Remove(partida);

    public Task<PartidaCarteraInicial?> ObtenerAsync(Guid empresaId, Guid id, CancellationToken ct = default) =>
        _contexto.CarteraInicial.SingleOrDefaultAsync(p => p.EmpresaId == empresaId && p.Id == id, ct);

    public async Task<IReadOnlyList<PartidaCarteraInicial>> ListarAsync(Guid empresaId, SentidoMovimiento? sentido, CancellationToken ct = default) =>
        await _contexto.CarteraInicial.AsNoTracking()
            .Where(p => p.EmpresaId == empresaId && (sentido == null || p.Sentido == sentido))
            .OrderBy(p => p.Vencimiento).ThenBy(p => p.TerceroNombre)
            .ToListAsync(ct).ConfigureAwait(false);

    public async Task<IReadOnlyList<PartidaCarteraInicial>> ListarPorTerceroAsync(Guid empresaId, SentidoMovimiento sentido, Guid terceroId, CancellationToken ct = default) =>
        await _contexto.CarteraInicial.AsNoTracking()
            .Where(p => p.EmpresaId == empresaId && p.Sentido == sentido && p.TerceroId == terceroId)
            .ToListAsync(ct).ConfigureAwait(false);
}

internal sealed class ConfiguracionCuentaBancaria : IEntityTypeConfiguration<CuentaBancaria>
{
    public void Configure(EntityTypeBuilder<CuentaBancaria> builder)
    {
        builder.ToTable("cuenta_bancaria");
        builder.HasKey(c => c.Id);
        builder.Property(c => c.Id).HasColumnName("id").ValueGeneratedNever();
        builder.Property(c => c.EmpresaId).HasColumnName("empresa_id").IsRequired();
        builder.Property(c => c.Alias).HasColumnName("alias").HasMaxLength(CuentaBancaria.LongitudMaximaAlias).IsRequired();
        builder.Property(c => c.Iban).HasColumnName("iban").HasMaxLength(34).IsRequired();
        builder.Property(c => c.Bic).HasColumnName("bic").HasMaxLength(20);
        builder.Property(c => c.Banco).HasColumnName("banco").HasMaxLength(CuentaBancaria.LongitudMaximaBanco);
        builder.Property(c => c.Predeterminada).HasColumnName("predeterminada").IsRequired();
        builder.Property(c => c.Activa).HasColumnName("activa").IsRequired();
        builder.Property(c => c.SaldoActual).HasColumnName("saldo_actual").HasColumnType("numeric(14,2)").IsRequired().HasDefaultValue(0m);
        builder.Property(c => c.SaldoActualizadoEn).HasColumnName("saldo_actualizado_en");
        builder.Property(c => c.CreadoEn).HasColumnName("creado_en").IsRequired();
        builder.HasIndex(c => c.EmpresaId).HasDatabaseName("ix_cuenta_bancaria_empresa");
        builder.Ignore(c => c.EventosDominio);
    }
}

internal sealed class RepositorioCuentasBancarias : IRepositorioCuentasBancarias
{
    private readonly TesoreriaDbContext _contexto;

    public RepositorioCuentasBancarias(TesoreriaDbContext contexto) => _contexto = contexto;

    public void Agregar(CuentaBancaria cuenta) => _contexto.CuentasBancarias.Add(cuenta);

    public void Eliminar(CuentaBancaria cuenta) => _contexto.CuentasBancarias.Remove(cuenta);

    public Task<CuentaBancaria?> ObtenerAsync(Guid empresaId, Guid id, CancellationToken ct = default) =>
        _contexto.CuentasBancarias.SingleOrDefaultAsync(c => c.EmpresaId == empresaId && c.Id == id, ct);

    // Rastreadas: los casos de uso cambian la cuenta predeterminada sobre estas entidades.
    public async Task<IReadOnlyList<CuentaBancaria>> ListarAsync(Guid empresaId, CancellationToken ct = default) =>
        await _contexto.CuentasBancarias
            .Where(c => c.EmpresaId == empresaId)
            .OrderByDescending(c => c.Predeterminada).ThenBy(c => c.Alias)
            .ToListAsync(ct).ConfigureAwait(false);
}

internal sealed class ConfiguracionFinanciacion : IEntityTypeConfiguration<Financiacion>
{
    public void Configure(EntityTypeBuilder<Financiacion> builder)
    {
        builder.ToTable("financiacion");
        builder.HasKey(f => f.Id);
        builder.Property(f => f.Id).HasColumnName("id").ValueGeneratedNever();
        builder.Property(f => f.EmpresaId).HasColumnName("empresa_id").IsRequired();
        builder.Property(f => f.Tipo).HasColumnName("tipo").HasMaxLength(20).HasConversion<string>().IsRequired();
        builder.Property(f => f.Descripcion).HasColumnName("descripcion").HasMaxLength(Financiacion.LongitudMaximaDescripcion).IsRequired();
        builder.Property(f => f.Entidad).HasColumnName("entidad").HasMaxLength(Financiacion.LongitudMaximaEntidad);
        builder.Property(f => f.Capital).HasColumnName("capital").HasColumnType("numeric(14,2)").IsRequired();
        builder.Property(f => f.TipoInteresAnual).HasColumnName("tipo_interes_anual").HasColumnType("numeric(7,4)").IsRequired();
        builder.Property(f => f.NumeroCuotas).HasColumnName("numero_cuotas").IsRequired();
        builder.Property(f => f.PeriodicidadMeses).HasColumnName("periodicidad_meses").IsRequired();
        builder.Property(f => f.FechaPrimeraCuota).HasColumnName("fecha_primera_cuota").IsRequired();
        builder.Property(f => f.ValorResidual).HasColumnName("valor_residual").HasColumnType("numeric(14,2)").IsRequired();
        builder.Property(f => f.CuotasPagadas).HasColumnName("cuotas_pagadas").IsRequired();
        builder.Property(f => f.Estado).HasColumnName("estado").HasMaxLength(20).HasConversion<string>().IsRequired();
        builder.Property(f => f.CreadoEn).HasColumnName("creado_en").IsRequired();

        builder.HasIndex(f => new { f.EmpresaId, f.Estado }).HasDatabaseName("ix_financiacion_empresa_estado");
        builder.Ignore(f => f.EventosDominio);
    }
}

internal sealed class RepositorioFinanciacion : IRepositorioFinanciacion
{
    private readonly TesoreriaDbContext _contexto;

    public RepositorioFinanciacion(TesoreriaDbContext contexto) => _contexto = contexto;

    public void Agregar(Financiacion financiacion) => _contexto.Financiaciones.Add(financiacion);

    public void Eliminar(Financiacion financiacion) => _contexto.Financiaciones.Remove(financiacion);

    public Task<Financiacion?> ObtenerAsync(Guid empresaId, Guid id, CancellationToken ct = default) =>
        _contexto.Financiaciones.SingleOrDefaultAsync(f => f.EmpresaId == empresaId && f.Id == id, ct);

    public async Task<IReadOnlyList<Financiacion>> ListarAsync(Guid empresaId, CancellationToken ct = default) =>
        await _contexto.Financiaciones.AsNoTracking()
            .Where(f => f.EmpresaId == empresaId)
            .OrderByDescending(f => f.CreadoEn)
            .ToListAsync(ct).ConfigureAwait(false);
}

internal sealed class RepositorioMovimientos : IRepositorioMovimientos, IConsultaTesoreria
{
    private readonly TesoreriaDbContext _contexto;

    public RepositorioMovimientos(TesoreriaDbContext contexto) => _contexto = contexto;

    public void Agregar(Movimiento movimiento) => _contexto.Movimientos.Add(movimiento);

    public Task<Movimiento?> ObtenerAsync(Guid id, CancellationToken ct = default) =>
        _contexto.Movimientos.FirstOrDefaultAsync(m => m.Id == id, ct);

    public void Eliminar(Movimiento movimiento) => _contexto.Movimientos.Remove(movimiento);

    public async Task<decimal> SumaAsync(TipoDocumentoTesoreria tipo, Guid documentoId, CancellationToken ct = default)
    {
        var suma = await _contexto.Movimientos
            .Where(m => m.TipoDocumento == tipo && m.DocumentoId == documentoId)
            .SumAsync(m => (decimal?)m.Importe, ct).ConfigureAwait(false);
        return suma ?? 0m;
    }

    public async Task<IReadOnlyList<Movimiento>> ListarAsync(TipoDocumentoTesoreria tipo, Guid documentoId, CancellationToken ct = default) =>
        await _contexto.Movimientos
            .Where(m => m.TipoDocumento == tipo && m.DocumentoId == documentoId)
            .OrderBy(m => m.Fecha)
            .ToListAsync(ct).ConfigureAwait(false);

    public async Task<decimal> TotalLiquidadoAsync(TipoDocumentoTesoreria tipo, CancellationToken ct = default)
    {
        var suma = await _contexto.Movimientos
            .Where(m => m.TipoDocumento == tipo)
            .SumAsync(m => (decimal?)m.Importe, ct).ConfigureAwait(false);
        return suma ?? 0m;
    }

    public async Task<IReadOnlyList<MovimientoDto>> ListarPorPeriodoAsync(Guid empresaId, DateOnly desde, DateOnly hasta, CancellationToken ct = default)
    {
        var movimientos = await _contexto.Movimientos
            .Where(m => m.EmpresaId == empresaId && m.Fecha >= desde && m.Fecha <= hasta)
            .OrderBy(m => m.Fecha)
            .ToListAsync(ct).ConfigureAwait(false);
        return movimientos.Select(MovimientoDto.Desde).ToList();
    }

    public async Task<IReadOnlyDictionary<Guid, decimal>> LiquidadoPorDocumentosAsync(TipoDocumentoTesoreria tipo, IReadOnlyCollection<Guid> documentoIds, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(documentoIds);
        if (documentoIds.Count == 0)
        {
            return new Dictionary<Guid, decimal>();
        }

        var filas = await _contexto.Movimientos
            .Where(m => m.TipoDocumento == tipo && documentoIds.Contains(m.DocumentoId))
            .GroupBy(m => m.DocumentoId)
            .Select(g => new { g.Key, Suma = g.Sum(m => m.Importe) })
            .ToListAsync(ct).ConfigureAwait(false);
        return filas.ToDictionary(f => f.Key, f => f.Suma);
    }
}

/// <summary>Factoría en tiempo de diseño para migraciones.</summary>
public sealed class TesoreriaDbContextFactory : IDesignTimeDbContextFactory<TesoreriaDbContext>
{
    public TesoreriaDbContext CreateDbContext(string[] args)
    {
        var conexion = Environment.GetEnvironmentVariable("ALXOR_MIGRACIONES_CONEXION")
            ?? "Host=localhost;Port=5432;Database=alxor;Username=postgres;Password=postgres";
        var opciones = new DbContextOptionsBuilder<TesoreriaDbContext>().UseNpgsql(conexion).Options;
        return new TesoreriaDbContext(opciones, new PublicadorInactivo(), new ContextoVacio());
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
