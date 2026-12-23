using AlxorCore.Facturacion.Aplicacion;
using AlxorCore.Facturacion.Dominio;
using AlxorCore.Nucleo.Aplicacion;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace AlxorCore.Facturacion.Infraestructura;

/// <summary>Mapeo EF Core de la liquidación de comisiones y sus líneas (una por factura).</summary>
internal sealed class ConfiguracionLiquidacionComisiones : IEntityTypeConfiguration<LiquidacionComisiones>
{
    public void Configure(EntityTypeBuilder<LiquidacionComisiones> builder)
    {
        builder.ToTable("liquidacion_comisiones");
        builder.HasKey(l => l.Id);
        builder.Property(l => l.Id).HasColumnName("id").ValueGeneratedNever();
        builder.Property(l => l.EmpresaId).HasColumnName("empresa_id").IsRequired();
        builder.Property(l => l.ComercialId).HasColumnName("comercial_id").IsRequired();
        builder.Property(l => l.ComercialNombre).HasColumnName("comercial_nombre").HasMaxLength(200).IsRequired();
        builder.Property(l => l.ComercialCodigo).HasColumnName("comercial_codigo").HasMaxLength(20);
        builder.Property(l => l.Agente).HasColumnName("agente").IsRequired();
        builder.Property(l => l.AlCobrar).HasColumnName("al_cobrar").IsRequired();
        builder.Property(l => l.Ejercicio).HasColumnName("ejercicio").IsRequired();
        builder.Property(l => l.Numero).HasColumnName("numero").IsRequired();
        builder.Property(l => l.Fecha).HasColumnName("fecha").IsRequired();
        builder.Property(l => l.Desde).HasColumnName("desde").IsRequired();
        builder.Property(l => l.Hasta).HasColumnName("hasta").IsRequired();
        builder.Property(l => l.Estado).HasColumnName("estado").HasMaxLength(12).HasConversion<string>().IsRequired();
        builder.Property(l => l.Observaciones).HasColumnName("observaciones").HasMaxLength(LiquidacionComisiones.LongitudMaximaObservaciones);
        builder.Property(l => l.GastoId).HasColumnName("gasto_id");
        builder.Property(l => l.NumeroFacturaAgente).HasColumnName("numero_factura_agente").HasMaxLength(LiquidacionComisiones.LongitudMaximaNumeroFactura);
        builder.Property(l => l.MotivoAnulacion).HasColumnName("motivo_anulacion").HasMaxLength(LiquidacionComisiones.LongitudMaximaMotivo);
        builder.Property(l => l.AnuladaEn).HasColumnName("anulada_en");
        builder.Property(l => l.CreadoEn).HasColumnName("creado_en").IsRequired();

        builder.OwnsMany(l => l.Lineas, linea =>
        {
            linea.ToTable("linea_liquidacion_comisiones");
            linea.WithOwner().HasForeignKey("liquidacion_id");
            linea.HasKey(x => x.Id);
            linea.Property(x => x.Id).HasColumnName("id").ValueGeneratedNever();
            linea.Property(x => x.Orden).HasColumnName("orden").IsRequired();
            linea.Property(x => x.FacturaId).HasColumnName("factura_id").IsRequired();
            linea.Property(x => x.FacturaNumero).HasColumnName("factura_numero").HasMaxLength(30).IsRequired();
            linea.Property(x => x.FechaFactura).HasColumnName("fecha_factura").IsRequired();
            linea.Property(x => x.Cliente).HasColumnName("cliente").HasMaxLength(200);
            linea.Property(x => x.BaseVenta).HasColumnName("base_venta").HasColumnType("numeric(14,2)").IsRequired();
            linea.Property(x => x.ComisionFactura).HasColumnName("comision_factura").HasColumnType("numeric(14,2)").IsRequired();
            linea.Property(x => x.PorcentajeDevengado).HasColumnName("porcentaje_devengado").HasColumnType("numeric(7,2)").IsRequired();
            linea.Property(x => x.YaLiquidado).HasColumnName("ya_liquidado").HasColumnType("numeric(14,2)").IsRequired();
            linea.Property(x => x.Importe).HasColumnName("importe").HasColumnType("numeric(14,2)").IsRequired();
            linea.HasIndex(x => x.FacturaId).HasDatabaseName("ix_linea_liquidacion_comisiones_factura");
        });
        builder.Navigation(l => l.Lineas).HasField("_lineas").UsePropertyAccessMode(PropertyAccessMode.Field);

        builder.HasIndex(l => new { l.EmpresaId, l.Ejercicio, l.Numero })
            .IsUnique().HasDatabaseName("ux_liquidacion_comisiones_empresa_ejercicio_numero");
        builder.HasIndex(l => new { l.EmpresaId, l.ComercialId }).HasDatabaseName("ix_liquidacion_comisiones_comercial");
        builder.HasIndex(l => l.GastoId).HasDatabaseName("ix_liquidacion_comisiones_gasto");
        builder.Ignore(l => l.EventosDominio);
        builder.Ignore(l => l.NumeroCompleto);
        builder.Ignore(l => l.BaseVenta);
        builder.Ignore(l => l.Importe);
    }
}

internal sealed class RepositorioLiquidacionesComisiones : IRepositorioLiquidacionesComisiones
{
    private readonly FacturacionDbContext _contexto;

    public RepositorioLiquidacionesComisiones(FacturacionDbContext contexto) => _contexto = contexto;

    public void Agregar(LiquidacionComisiones liquidacion) => _contexto.LiquidacionesComisiones.Add(liquidacion);

    public Task<LiquidacionComisiones?> ObtenerAsync(Guid id, CancellationToken ct = default) =>
        _contexto.LiquidacionesComisiones.Include(l => l.Lineas).SingleOrDefaultAsync(l => l.Id == id, ct);

    public async Task<IReadOnlyList<LiquidacionComisiones>> ListarAsync(Guid empresaId, Guid? comercialId, CancellationToken ct = default)
    {
        var consulta = _contexto.LiquidacionesComisiones.AsNoTracking().Include(l => l.Lineas).Where(l => l.EmpresaId == empresaId);
        if (comercialId is { } id)
        {
            consulta = consulta.Where(l => l.ComercialId == id);
        }

        return await consulta.OrderByDescending(l => l.Fecha).ThenByDescending(l => l.Ejercicio).ThenByDescending(l => l.Numero)
            .AsSplitQuery().ToListAsync(ct).ConfigureAwait(false);
    }

    public async Task<IReadOnlyList<LiquidacionComisiones>> PorGastoAsync(Guid gastoId, CancellationToken ct = default) =>
        await _contexto.LiquidacionesComisiones.Include(l => l.Lineas).Where(l => l.GastoId == gastoId).ToListAsync(ct).ConfigureAwait(false);

    public async Task<int> SiguienteNumeroAsync(Guid empresaId, int ejercicio, CancellationToken ct = default)
    {
        await _contexto.BloquearAsync(Turnos.Comisiones(empresaId), ct).ConfigureAwait(false);
        var max = await _contexto.LiquidacionesComisiones.Where(l => l.EmpresaId == empresaId && l.Ejercicio == ejercicio)
            .Select(l => (int?)l.Numero).MaxAsync(ct).ConfigureAwait(false);
        return (max ?? 0) + 1;
    }

    public async Task<IReadOnlyList<ImporteLiquidadoFactura>> LiquidadoPorFacturaAsync(Guid empresaId, CancellationToken ct = default)
    {
        var filas = await _contexto.LiquidacionesComisiones.AsNoTracking()
            .Where(l => l.EmpresaId == empresaId && l.Estado == EstadoLiquidacionComisiones.Emitida)
            .SelectMany(l => l.Lineas.Select(x => new { x.FacturaId, l.ComercialId, x.Importe }))
            .ToListAsync(ct).ConfigureAwait(false);
        return filas.GroupBy(f => (f.FacturaId, f.ComercialId))
            .Select(g => new ImporteLiquidadoFactura(g.Key.FacturaId, g.Key.ComercialId, g.Sum(x => x.Importe)))
            .ToList();
    }
}

/// <summary>
/// Implementación de <see cref="IOrigenGasto"/> para la liquidación de comisiones: si la factura del agente se anula
/// desde gastos, la liquidación sigue emitida pero sin factura (se le puede registrar otra).
/// </summary>
internal sealed class OrigenGastoComisiones : IOrigenGasto
{
    private readonly IRepositorioLiquidacionesComisiones _liquidaciones;
    private readonly IUnidadDeTrabajoFacturacion _unidad;

    public OrigenGastoComisiones(IRepositorioLiquidacionesComisiones liquidaciones, IUnidadDeTrabajoFacturacion unidad)
    {
        _liquidaciones = liquidaciones;
        _unidad = unidad;
    }

    public async Task LiberarGastoAsync(Guid empresaId, Guid gastoId, CancellationToken ct = default)
    {
        var liquidaciones = await _liquidaciones.PorGastoAsync(gastoId, ct).ConfigureAwait(false);
        var liberadas = liquidaciones.Where(l => l.EmpresaId == empresaId).Count(l => l.QuitarFacturaAgente(gastoId));
        if (liberadas > 0)
        {
            await _unidad.GuardarCambiosAsync(ct).ConfigureAwait(false);
        }
    }
}
