using AlxorCore.Facturacion.Dominio;
using AlxorCore.Nucleo.Comun;
using AlxorCore.Organizacion.Dominio;
using AlxorCore.Persistencia;
using AlxorCore.Tesoreria.Aplicacion;
using AlxorCore.Tesoreria.Dominio;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace AlxorCore.Tesoreria.Infraestructura;

internal sealed class ConfiguracionCaja : IEntityTypeConfiguration<Caja>
{
    public void Configure(EntityTypeBuilder<Caja> builder)
    {
        builder.ToTable("caja");
        builder.HasKey(c => c.Id);
        builder.Property(c => c.Id).HasColumnName("id").ValueGeneratedNever();
        builder.Property(c => c.EmpresaId).HasColumnName("empresa_id").IsRequired();
        builder.Property(c => c.Codigo).HasColumnName("codigo").HasMaxLength(Caja.LongitudMaximaCodigo).IsRequired();
        builder.Property(c => c.Nombre).HasColumnName("nombre").HasMaxLength(Caja.LongitudMaximaNombre).IsRequired();
        builder.Property(c => c.AlmacenId).HasColumnName("almacen_id");
        builder.Property(c => c.CentroCosteId).HasColumnName("centro_coste_id");
        builder.Property(c => c.SerieTickets).HasColumnName("serie_tickets").HasMaxLength(SerieNumeracion.LongitudMaximaPrefijo);
        builder.Property(c => c.SerieFacturas).HasColumnName("serie_facturas").HasMaxLength(SerieNumeracion.LongitudMaximaPrefijo);
        builder.Property(c => c.FondoHabitual).HasColumnName("fondo_habitual").HasColumnType("numeric(14,2)").IsRequired();
        builder.Property(c => c.EfectivoMaximo).HasColumnName("efectivo_maximo").HasColumnType("numeric(14,2)");
        builder.Property(c => c.Metodos).HasColumnName("metodos").HasColumnType("jsonb").IsRequired().HasDefaultValueSql("'[]'::jsonb")
            .HasConversion(ConversionJson.Lista<string>(), ConversionJson.ComparadorLista<string>());
        builder.Property(c => c.ArqueoCiego).HasColumnName("arqueo_ciego").IsRequired();
        builder.Property(c => c.Observaciones).HasColumnName("observaciones").HasMaxLength(Caja.LongitudMaximaObservaciones);
        builder.Property(c => c.Subcuenta).HasColumnName("subcuenta").HasMaxLength(CuentaBancaria.LongitudMaximaSubcuenta);
        builder.Property(c => c.Activa).HasColumnName("activa").IsRequired();
        builder.Property(c => c.CreadoEn).HasColumnName("creado_en").IsRequired();
        builder.HasIndex(c => new { c.EmpresaId, c.Codigo }).IsUnique().HasDatabaseName("ux_caja_codigo");
        builder.Ignore(c => c.EventosDominio);
    }
}

internal sealed class ConfiguracionTurnoCaja : IEntityTypeConfiguration<TurnoCaja>
{
    public void Configure(EntityTypeBuilder<TurnoCaja> builder)
    {
        builder.ToTable("turno_caja");
        builder.HasKey(t => t.Id);
        builder.Property(t => t.Id).HasColumnName("id").ValueGeneratedNever();
        builder.Property(t => t.EmpresaId).HasColumnName("empresa_id").IsRequired();
        builder.Property(t => t.CajaId).HasColumnName("caja_id").IsRequired();
        builder.Property(t => t.CajaNombre).HasColumnName("caja_nombre").HasMaxLength(Caja.LongitudMaximaNombre).IsRequired();
        builder.Property(t => t.Numero).HasColumnName("numero").IsRequired();
        builder.Property(t => t.Dia).HasColumnName("dia").IsRequired();
        builder.Property(t => t.AbiertoEn).HasColumnName("abierto_en").IsRequired();
        builder.Property(t => t.AbiertoPorId).HasColumnName("abierto_por_id");
        builder.Property(t => t.AbiertoPor).HasColumnName("abierto_por").HasMaxLength(Autor.LongitudMaximaNombre).IsRequired();
        builder.Property(t => t.Fondo).HasColumnName("fondo").HasColumnType("numeric(14,2)").IsRequired();
        builder.Property(t => t.FondoAnterior).HasColumnName("fondo_anterior").HasColumnType("numeric(14,2)");
        builder.Property(t => t.CerradoEn).HasColumnName("cerrado_en");
        builder.Property(t => t.CerradoPorId).HasColumnName("cerrado_por_id");
        builder.Property(t => t.CerradoPor).HasColumnName("cerrado_por").HasMaxLength(Autor.LongitudMaximaNombre);
        builder.Property(t => t.Recuento).HasColumnName("recuento").HasColumnType("jsonb").IsRequired().HasDefaultValueSql("'[]'::jsonb")
            .HasConversion(ConversionJson.Lista<RecuentoCaja>(), ConversionJson.ComparadorLista<RecuentoCaja>());
        builder.Property(t => t.Desglose).HasColumnName("desglose").HasColumnType("jsonb").IsRequired().HasDefaultValueSql("'[]'::jsonb")
            .HasConversion(ConversionJson.Lista<PiezaContada>(), ConversionJson.ComparadorLista<PiezaContada>());
        builder.Property(t => t.Cobrado).HasColumnName("cobrado").HasColumnType("numeric(14,2)").IsRequired();
        builder.Property(t => t.Diferencia).HasColumnName("diferencia").HasColumnType("numeric(14,2)").IsRequired();
        builder.Property(t => t.FondoFinal).HasColumnName("fondo_final").HasColumnType("numeric(14,2)").IsRequired();
        builder.Property(t => t.Retirado).HasColumnName("retirado").HasColumnType("numeric(14,2)").IsRequired();
        builder.Property(t => t.Nota).HasColumnName("nota").HasMaxLength(TurnoCaja.LongitudMaximaNota);
        builder.Property(t => t.ContableId).HasColumnName("contable_id");
        builder.Property(t => t.Anotaciones).HasColumnName("anotaciones").HasColumnType("jsonb").IsRequired().HasDefaultValueSql("'[]'::jsonb")
            .HasConversion(ConversionJson.Lista<AnotacionCaja>(), ConversionJson.ComparadorLista<AnotacionCaja>());

        builder.OwnsMany(t => t.Apuntes, a =>
        {
            a.ToTable("apunte_caja");
            a.WithOwner().HasForeignKey("turno_caja_id");
            a.HasKey(x => x.Id);
            a.Property(x => x.Id).HasColumnName("id").ValueGeneratedNever();
            a.Property(x => x.Tipo).HasColumnName("tipo").HasMaxLength(20).HasConversion<string>().IsRequired();
            a.Property(x => x.Motivo).HasColumnName("motivo").HasMaxLength(20).HasConversion<string>().IsRequired();
            a.Property(x => x.Importe).HasColumnName("importe").HasColumnType("numeric(14,2)").IsRequired();
            a.Property(x => x.Concepto).HasColumnName("concepto").HasMaxLength(TurnoCaja.LongitudMaximaConcepto);
            a.Property(x => x.Quien).HasColumnName("quien").HasMaxLength(Autor.LongitudMaximaNombre).IsRequired();
            a.Property(x => x.En).HasColumnName("en").IsRequired();
            a.Property(x => x.OperacionId).HasColumnName("operacion_id");
            a.Ignore(x => x.ConSigno);
        });
        builder.Navigation(t => t.Apuntes).UsePropertyAccessMode(PropertyAccessMode.Field);

        builder.HasOne<Caja>().WithMany().HasForeignKey(t => t.CajaId).OnDelete(DeleteBehavior.Restrict).HasConstraintName("fk_turno_caja_caja");
        builder.HasIndex(t => new { t.CajaId, t.Numero }).IsUnique().HasDatabaseName("ux_turno_caja_numero");
        // Una caja no puede estar abierta dos veces.
        builder.HasIndex(t => t.CajaId).IsUnique().HasDatabaseName("ux_turno_caja_abierto").HasFilter("cerrado_en IS NULL");
        builder.HasIndex(t => new { t.EmpresaId, t.Dia }).HasDatabaseName("ix_turno_caja_dia");
        builder.Ignore(t => t.EventosDominio);
        builder.Ignore(t => t.Abierto);
        builder.Ignore(t => t.DiferenciaAlAbrir);
        builder.Ignore(t => t.EfectivoSinVentas);
    }
}

internal sealed class RepositorioCajas : IRepositorioCajas
{
    private readonly TesoreriaDbContext _contexto;

    public RepositorioCajas(TesoreriaDbContext contexto) => _contexto = contexto;

    public void Agregar(Caja caja) => _contexto.Cajas.Add(caja);

    public void Quitar(Caja caja) => _contexto.Cajas.Remove(caja);

    public Task<Caja?> ObtenerAsync(Guid empresaId, Guid id, CancellationToken ct = default) => _contexto.Cajas.FirstOrDefaultAsync(c => c.EmpresaId == empresaId && c.Id == id, ct);

    public async Task<IReadOnlyList<Caja>> ListarAsync(Guid empresaId, CancellationToken ct = default) =>
        await _contexto.Cajas.AsNoTracking().Where(c => c.EmpresaId == empresaId).OrderBy(c => c.Codigo).ToListAsync(ct).ConfigureAwait(false);

    public Task<bool> HayActivasAsync(Guid empresaId, CancellationToken ct = default) => _contexto.Cajas.AnyAsync(c => c.EmpresaId == empresaId && c.Activa, ct);

    public void Agregar(TurnoCaja turno) => _contexto.TurnosCaja.Add(turno);

    public Task<TurnoCaja?> TurnoAsync(Guid empresaId, Guid id, CancellationToken ct = default) => _contexto.TurnosCaja.FirstOrDefaultAsync(t => t.EmpresaId == empresaId && t.Id == id, ct);

    public async Task<Guid?> CajaDelTurnoAsync(Guid empresaId, Guid id, CancellationToken ct = default) =>
        await _contexto.TurnosCaja.Where(t => t.EmpresaId == empresaId && t.Id == id).Select(t => (Guid?)t.CajaId).FirstOrDefaultAsync(ct).ConfigureAwait(false);

    public Task<TurnoCaja?> TurnoAbiertoAsync(Guid empresaId, Guid cajaId, CancellationToken ct = default) =>
        _contexto.TurnosCaja.FirstOrDefaultAsync(t => t.EmpresaId == empresaId && t.CajaId == cajaId && t.CerradoEn == null, ct);

    public Task<TurnoCaja?> UltimoTurnoAsync(Guid empresaId, Guid cajaId, CancellationToken ct = default) =>
        _contexto.TurnosCaja.Where(t => t.EmpresaId == empresaId && t.CajaId == cajaId).OrderByDescending(t => t.Numero).FirstOrDefaultAsync(ct);

    public async Task<IReadOnlyDictionary<Guid, (TurnoCaja Ultimo, int Cierres, DateTimeOffset? UltimoCierre)>> SituacionAsync(Guid empresaId, CancellationToken ct = default)
    {
        var cuentas = await _contexto.TurnosCaja.AsNoTracking().Where(t => t.EmpresaId == empresaId)
            .GroupBy(t => t.CajaId)
            .Select(g => new { Caja = g.Key, Ultimo = g.Max(t => t.Numero), Cierres = g.Count(t => t.CerradoEn != null), Cierre = g.Max(t => t.CerradoEn) })
            .ToListAsync(ct).ConfigureAwait(false);
        if (cuentas.Count == 0)
        {
            return new Dictionary<Guid, (TurnoCaja, int, DateTimeOffset?)>();
        }

        var ultimos = await _contexto.TurnosCaja.AsNoTracking()
            .Where(t => t.EmpresaId == empresaId && !_contexto.TurnosCaja.Any(otro => otro.CajaId == t.CajaId && otro.Numero > t.Numero))
            .ToListAsync(ct).ConfigureAwait(false);
        var porCaja = cuentas.ToDictionary(c => c.Caja);
        return ultimos.Where(t => porCaja.ContainsKey(t.CajaId)).ToDictionary(t => t.CajaId, t => (t, porCaja[t.CajaId].Cierres, porCaja[t.CajaId].Cierre));
    }

    public async Task<IReadOnlyList<TurnoCaja>> TurnosAsync(Guid empresaId, FiltroTurnosCaja filtro, int maximo, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(filtro);
        return await _contexto.TurnosCaja.AsNoTracking()
            .Where(t => t.EmpresaId == empresaId && (filtro.CajaId == null || t.CajaId == filtro.CajaId) && (filtro.Desde == null || t.Dia >= filtro.Desde) && (filtro.Hasta == null || t.Dia <= filtro.Hasta)
                && (!filtro.SoloConDiferencia || (t.CerradoEn != null && t.Diferencia != 0m) || (t.FondoAnterior != null && t.FondoAnterior != t.Fondo)))
            .OrderByDescending(t => t.AbiertoEn).ThenByDescending(t => t.Numero)
            .Take(maximo).ToListAsync(ct).ConfigureAwait(false);
    }

    public async Task<IReadOnlyList<Movimiento>> MovimientosAsync(Guid turnoId, CancellationToken ct = default) =>
        await _contexto.Movimientos.AsNoTracking().Where(m => m.TurnoCajaId == turnoId).OrderBy(m => m.CreadoEn).ThenBy(m => m.Id).ToListAsync(ct).ConfigureAwait(false);

    public async Task<IReadOnlyDictionary<Guid, decimal>> EfectivoCobradoAsync(IReadOnlyCollection<Guid> turnos, CancellationToken ct = default) =>
        turnos is { Count: > 0 }
            ? await _contexto.Movimientos.Where(m => m.TurnoCajaId != null && turnos.Contains(m.TurnoCajaId.Value) && (m.Metodo == null || EF.Functions.ILike(m.Metodo, TurnoCaja.Efectivo)))
                .GroupBy(m => m.TurnoCajaId!.Value)
                .Select(g => new { g.Key, Suma = g.Sum(m => m.Sentido == SentidoMovimiento.Cobro ? m.Importe + m.DiferenciaCambio : -(m.Importe + m.DiferenciaCambio)) })
                .ToDictionaryAsync(x => x.Key, x => x.Suma, ct).ConfigureAwait(false)
            : new Dictionary<Guid, decimal>();
}
