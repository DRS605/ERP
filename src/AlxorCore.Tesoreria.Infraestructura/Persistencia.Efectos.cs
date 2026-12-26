using AlxorCore.Nucleo.Aplicacion;
using AlxorCore.Persistencia;
using AlxorCore.Tesoreria.Aplicacion;
using AlxorCore.Tesoreria.Dominio;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace AlxorCore.Tesoreria.Infraestructura;

internal sealed class ConfiguracionEfecto : IEntityTypeConfiguration<Efecto>
{
    public void Configure(EntityTypeBuilder<Efecto> b)
    {
        b.ToTable("efecto");
        b.HasKey(e => e.Id);
        b.Property(e => e.Id).HasColumnName("id").ValueGeneratedNever();
        b.Property(e => e.EmpresaId).HasColumnName("empresa_id").IsRequired();
        b.Property(e => e.Sentido).HasColumnName("sentido").HasMaxLength(10).HasConversion<string>().IsRequired();
        b.Property(e => e.Clase).HasColumnName("clase").HasMaxLength(10).HasConversion<string>().IsRequired();
        b.Property(e => e.Registro).HasColumnName("registro").IsRequired();
        b.Property(e => e.Numero).HasColumnName("numero").HasMaxLength(Efecto.LongitudMaximaNumero).IsRequired();
        b.Property(e => e.TerceroId).HasColumnName("tercero_id");
        b.Property(e => e.Tercero).HasColumnName("tercero").HasMaxLength(Efecto.LongitudMaximaTercero).IsRequired();
        b.Property(e => e.Importe).HasColumnName("importe").HasColumnType("numeric(14,2)").IsRequired();
        b.Property(e => e.Fecha).HasColumnName("fecha").IsRequired();
        b.Property(e => e.Vencimiento).HasColumnName("vencimiento").IsRequired();
        b.Property(e => e.ALaOrden).HasColumnName("a_la_orden").IsRequired();
        b.Property(e => e.Cruzado).HasColumnName("cruzado").IsRequired();
        b.Property(e => e.Entidad).HasColumnName("entidad").HasMaxLength(Efecto.LongitudMaximaEntidad);
        b.Property(e => e.Iban).HasColumnName("iban").HasMaxLength(34);
        b.Property(e => e.CuentaBancariaId).HasColumnName("cuenta_bancaria_id");
        b.Property(e => e.Notas).HasColumnName("notas").HasMaxLength(Efecto.LongitudMaximaNotas);
        b.Property(e => e.Estado).HasColumnName("estado").HasMaxLength(12).HasConversion<string>().IsRequired();
        b.Property(e => e.FechaEntrega).HasColumnName("fecha_entrega");
        b.Property(e => e.FechaLiquidacion).HasColumnName("fecha_liquidacion");
        b.Property(e => e.OperacionId).HasColumnName("operacion_id");
        b.Property(e => e.FechaDevolucion).HasColumnName("fecha_devolucion");
        b.Property(e => e.MotivoDevolucion).HasColumnName("motivo_devolucion").HasMaxLength(Efecto.LongitudMaximaMotivo);
        b.Property(e => e.GastosDevolucion).HasColumnName("gastos_devolucion").HasColumnType("numeric(14,2)").IsRequired();
        b.Property(e => e.OperacionDevolucionId).HasColumnName("operacion_devolucion_id");
        b.Property(e => e.CargoGastosId).HasColumnName("cargo_gastos_id");
        b.Property(e => e.FechaRenovacion).HasColumnName("fecha_renovacion");
        b.Property(e => e.Renueva).HasColumnName("renueva").HasColumnType("jsonb").HasConversion(ConversionJson.Lista<EfectoRelacionado>(), ConversionJson.ComparadorLista<EfectoRelacionado>())
            .IsRequired().HasDefaultValueSql("'[]'::jsonb");
        b.Property(e => e.RenovadoPor).HasColumnName("renovado_por").HasColumnType("jsonb").HasConversion(ConversionJson.Lista<EfectoRelacionado>(), ConversionJson.ComparadorLista<EfectoRelacionado>())
            .IsRequired().HasDefaultValueSql("'[]'::jsonb");
        b.Property(e => e.ContableId).HasColumnName("contable_id");
        b.Property(e => e.FechaContable).HasColumnName("fecha_contable").IsRequired();
        b.Property(e => e.CreadoPorId).HasColumnName("creado_por_id");
        b.Property(e => e.CreadoPor).HasColumnName("creado_por").HasMaxLength(Nucleo.Comun.Autor.LongitudMaximaNombre).IsRequired();
        b.Property(e => e.CreadoEn).HasColumnName("creado_en").IsRequired();
        b.Property(e => e.AnuladoEn).HasColumnName("anulado_en");
        b.Property(e => e.MotivoAnulacion).HasColumnName("motivo_anulacion").HasMaxLength(Efecto.LongitudMaximaMotivo);
        b.HasIndex(e => new { e.EmpresaId, e.Sentido, e.Registro }).IsUnique().HasDatabaseName("ux_efecto_registro");
        b.HasIndex(e => new { e.EmpresaId, e.Sentido, e.Estado, e.Vencimiento }).HasDatabaseName("ix_efecto_vencimiento");
        b.HasIndex(e => e.TerceroId).HasDatabaseName("ix_efecto_tercero");
        b.HasIndex(e => e.OperacionId).HasDatabaseName("ix_efecto_operacion");
        b.HasIndex(e => e.OperacionDevolucionId).HasDatabaseName("ix_efecto_operacion_devolucion");
        b.Ignore(e => e.Nombre);
        b.Ignore(e => e.ConArticulo);
        b.Ignore(e => e.Vivo);
        b.Ignore(e => e.FinContable);
        b.Ignore(e => e.EventosDominio);

        b.OwnsMany(e => e.Partidas, p =>
        {
            p.ToTable("partida_efecto");
            p.WithOwner().HasForeignKey(x => x.EfectoId);
            p.HasKey(x => x.Id);
            p.Property(x => x.Id).HasColumnName("id").ValueGeneratedNever();
            p.Property(x => x.EfectoId).HasColumnName("efecto_id").IsRequired();
            p.Property(x => x.TipoDocumento).HasColumnName("tipo_documento").HasMaxLength(20).HasConversion<string>().IsRequired();
            p.Property(x => x.DocumentoId).HasColumnName("documento_id").IsRequired();
            p.Property(x => x.NumeroVencimiento).HasColumnName("numero_vencimiento").IsRequired();
            p.Property(x => x.TotalVencimientos).HasColumnName("total_vencimientos").IsRequired();
            p.Property(x => x.Referencia).HasColumnName("referencia").HasMaxLength(PartidaEfecto.LongitudMaximaReferencia).IsRequired();
            p.Property(x => x.Importe).HasColumnName("importe").HasColumnType("numeric(14,2)").IsRequired();
            p.Property(x => x.MovimientoId).HasColumnName("movimiento_id");
            p.Property(x => x.MovimientoDevolucionId).HasColumnName("movimiento_devolucion_id");
            p.Ignore(x => x.Descripcion);
            p.HasIndex(x => x.DocumentoId).HasDatabaseName("ix_partida_efecto_documento");
        });
    }
}

internal sealed class RepositorioEfectos : IRepositorioEfectos
{
    private readonly TesoreriaDbContext _contexto;

    public RepositorioEfectos(TesoreriaDbContext contexto) => _contexto = contexto;

    public void Agregar(Efecto efecto) => _contexto.Efectos.Add(efecto);

    public Task<Efecto?> ObtenerAsync(Guid empresaId, Guid id, CancellationToken ct = default) => _contexto.Efectos.SingleOrDefaultAsync(e => e.EmpresaId == empresaId && e.Id == id, ct);

    public async Task<IReadOnlyList<Efecto>> VariosAsync(Guid empresaId, IReadOnlyCollection<Guid> ids, CancellationToken ct = default) =>
        await _contexto.Efectos.Where(e => e.EmpresaId == empresaId && ids.Contains(e.Id)).ToListAsync(ct).ConfigureAwait(false);

    public async Task<IReadOnlyList<Efecto>> DeOperacionAsync(Guid empresaId, Guid operacionId, CancellationToken ct = default) =>
        await _contexto.Efectos.Where(e => e.EmpresaId == empresaId && (e.OperacionId == operacionId || e.OperacionDevolucionId == operacionId)).ToListAsync(ct).ConfigureAwait(false);

    public async Task<IReadOnlyList<Efecto>> ListarAsync(Guid empresaId, FiltroEfectos filtro, int maximo, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(filtro);
        var consulta = _contexto.Efectos.AsNoTracking().Where(e => e.EmpresaId == empresaId);
        consulta = filtro.Sentido is { } sentido ? consulta.Where(e => e.Sentido == sentido) : consulta;
        consulta = filtro.Estado is { } estado ? consulta.Where(e => e.Estado == estado) : consulta;
        consulta = filtro.Vivos ? consulta.Where(e => e.Estado == EstadoEfecto.EnCartera || e.Estado == EstadoEfecto.EnRemesa) : consulta;
        consulta = filtro.Desde is { } desde ? consulta.Where(e => e.Vencimiento >= desde) : consulta;
        consulta = filtro.Hasta is { } hasta ? consulta.Where(e => e.Vencimiento <= hasta) : consulta;
        consulta = filtro.Cuenta is { } cuenta ? consulta.Where(e => e.CuentaBancariaId == cuenta) : consulta;
        consulta = filtro.Tercero is { } tercero ? consulta.Where(e => e.TerceroId == tercero) : consulta;
        if (!string.IsNullOrWhiteSpace(filtro.Texto))
        {
            var patron = $"%{filtro.Texto.Trim().Replace("\\", "\\\\", StringComparison.Ordinal).Replace("%", "\\%", StringComparison.Ordinal).Replace("_", "\\_", StringComparison.Ordinal)}%";
            consulta = consulta.Where(e => EF.Functions.ILike(e.Numero, patron, "\\") || EF.Functions.ILike(e.Tercero, patron, "\\") || (e.Entidad != null && EF.Functions.ILike(e.Entidad, patron, "\\"))
                || e.Partidas.Any(p => EF.Functions.ILike(p.Referencia, patron, "\\")));
        }

        return await consulta.OrderBy(e => e.Vencimiento).ThenBy(e => e.Registro).Take(maximo).ToListAsync(ct).ConfigureAwait(false);
    }

    public Task<bool> RepetidoAsync(Guid empresaId, SentidoMovimiento sentido, ClaseEfecto clase, string numero, Guid? terceroId, string tercero, IReadOnlyCollection<Guid> salvo, CancellationToken ct = default) =>
        _contexto.Efectos.AsNoTracking().AnyAsync(e => e.EmpresaId == empresaId && e.Sentido == sentido && e.Clase == clase && e.Numero == numero && !salvo.Contains(e.Id)
            && (terceroId == null ? e.TerceroId == null && e.Tercero == tercero : e.TerceroId == terceroId)
            && (e.Estado == EstadoEfecto.EnCartera || e.Estado == EstadoEfecto.EnRemesa || e.Estado == EstadoEfecto.Liquidado), ct);

    public async Task<int> SiguienteRegistroAsync(Guid empresaId, SentidoMovimiento sentido, CancellationToken ct = default)
    {
        await _contexto.BloquearAsync(Turnos.De("efectos", empresaId), ct).ConfigureAwait(false);
        return (await _contexto.Efectos.Where(e => e.EmpresaId == empresaId && e.Sentido == sentido).MaxAsync(e => (int?)e.Registro, ct).ConfigureAwait(false) ?? 0) + 1;
    }
}
