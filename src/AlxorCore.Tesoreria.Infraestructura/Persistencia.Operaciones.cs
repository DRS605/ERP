using AlxorCore.Nucleo.Aplicacion;
using AlxorCore.Nucleo.Comun;
using AlxorCore.Organizacion.Dominio;
using AlxorCore.Persistencia;
using AlxorCore.Tesoreria.Aplicacion;
using AlxorCore.Tesoreria.Dominio;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace AlxorCore.Tesoreria.Infraestructura;

internal sealed class ConfiguracionOperacion : IEntityTypeConfiguration<OperacionTesoreria>
{
    public void Configure(EntityTypeBuilder<OperacionTesoreria> builder)
    {
        builder.ToTable("operacion");
        builder.HasKey(o => o.Id);
        builder.Property(o => o.Id).HasColumnName("id").ValueGeneratedNever();
        builder.Property(o => o.EmpresaId).HasColumnName("empresa_id").IsRequired();
        builder.Property(o => o.Tipo).HasColumnName("tipo").HasMaxLength(20).HasConversion<string>().IsRequired();
        builder.Property(o => o.Serie).HasColumnName("serie").HasMaxLength(SerieNumeracion.LongitudMaximaPrefijo).IsRequired();
        builder.Property(o => o.Ejercicio).HasColumnName("ejercicio").IsRequired();
        builder.Property(o => o.Numero).HasColumnName("numero").IsRequired();
        builder.Property(o => o.NumeroCompleto).HasColumnName("numero_completo").HasMaxLength(40).IsRequired();
        builder.Property(o => o.Fecha).HasColumnName("fecha").IsRequired();
        builder.Property(o => o.CuentaBancariaId).HasColumnName("cuenta_bancaria_id");
        builder.Property(o => o.CajaId).HasColumnName("caja_id");
        builder.Property(o => o.TurnoCajaId).HasColumnName("turno_caja_id");
        builder.Property(o => o.DestinoCuentaId).HasColumnName("destino_cuenta_bancaria_id");
        builder.Property(o => o.DestinoCajaId).HasColumnName("destino_caja_id");
        builder.Property(o => o.DestinoTurnoId).HasColumnName("destino_turno_id");
        builder.Property(o => o.TerceroId).HasColumnName("tercero_id");
        builder.Property(o => o.Tercero).HasColumnName("tercero").HasMaxLength(200);
        builder.Property(o => o.Medio).HasColumnName("medio").HasMaxLength(OperacionTesoreria.LongitudMaximaMedio);
        builder.Property(o => o.Referencia).HasColumnName("referencia").HasMaxLength(OperacionTesoreria.LongitudMaximaReferencia);
        builder.Property(o => o.Notas).HasColumnName("notas").HasMaxLength(OperacionTesoreria.LongitudMaximaNotas);
        builder.Property(o => o.Importe).HasColumnName("importe").HasColumnType("numeric(14,2)").IsRequired();
        builder.Property(o => o.ImporteDestino).HasColumnName("importe_destino").HasColumnType("numeric(14,2)").IsRequired();
        builder.Property(o => o.Partidas).HasColumnName("partidas").HasColumnType("jsonb").HasConversion(ConversionJson.Lista<PartidaOperacion>(), ConversionJson.ComparadorLista<PartidaOperacion>()).IsRequired();
        builder.Property(o => o.Conceptos).HasColumnName("conceptos").HasColumnType("jsonb").HasConversion(ConversionJson.Lista<ConceptoAplicado>(), ConversionJson.ComparadorLista<ConceptoAplicado>()).IsRequired();
        builder.Property(o => o.Estado).HasColumnName("estado").HasMaxLength(20).HasConversion<string>().IsRequired();
        builder.Property(o => o.Origen).HasColumnName("origen").HasMaxLength(20).HasConversion<string>().IsRequired();
        builder.Property(o => o.OrigenId).HasColumnName("origen_id");
        builder.Property(o => o.ContableId).HasColumnName("contable_id").IsRequired();
        builder.Property(o => o.RegistradoPorId).HasColumnName("registrado_por_id");
        builder.Property(o => o.RegistradoPor).HasColumnName("registrado_por").HasMaxLength(Autor.LongitudMaximaNombre).IsRequired();
        builder.Property(o => o.CreadoEn).HasColumnName("creado_en").IsRequired();
        builder.Property(o => o.MotivoAnulacion).HasColumnName("motivo_anulacion").HasMaxLength(OperacionTesoreria.LongitudMaximaMotivo);
        builder.Property(o => o.AnuladaPor).HasColumnName("anulada_por").HasMaxLength(Autor.LongitudMaximaNombre);
        builder.Property(o => o.AnuladaEn).HasColumnName("anulada_en");

        builder.HasOne<CuentaBancaria>().WithMany().HasForeignKey(o => o.CuentaBancariaId).OnDelete(DeleteBehavior.Restrict).HasConstraintName("fk_operacion_cuenta_bancaria");
        builder.HasOne<CuentaBancaria>().WithMany().HasForeignKey(o => o.DestinoCuentaId).OnDelete(DeleteBehavior.Restrict).HasConstraintName("fk_operacion_destino_cuenta");
        builder.HasOne<Caja>().WithMany().HasForeignKey(o => o.CajaId).OnDelete(DeleteBehavior.Restrict).HasConstraintName("fk_operacion_caja");
        builder.HasOne<Caja>().WithMany().HasForeignKey(o => o.DestinoCajaId).OnDelete(DeleteBehavior.Restrict).HasConstraintName("fk_operacion_destino_caja");
        builder.HasOne<TurnoCaja>().WithMany().HasForeignKey(o => o.TurnoCajaId).OnDelete(DeleteBehavior.Restrict).HasConstraintName("fk_operacion_turno_caja");
        builder.HasOne<TurnoCaja>().WithMany().HasForeignKey(o => o.DestinoTurnoId).OnDelete(DeleteBehavior.Restrict).HasConstraintName("fk_operacion_destino_turno");
        builder.HasIndex(o => new { o.EmpresaId, o.Tipo, o.Serie, o.Ejercicio, o.Numero }).IsUnique().HasDatabaseName("ux_operacion_numero");
        builder.HasIndex(o => new { o.EmpresaId, o.Fecha }).HasDatabaseName("ix_operacion_fecha");
        builder.HasIndex(o => new { o.CuentaBancariaId, o.Fecha }).HasDatabaseName("ix_operacion_cuenta_bancaria");
        builder.HasIndex(o => o.DestinoCuentaId).HasDatabaseName("ix_operacion_destino_cuenta").HasFilter("destino_cuenta_bancaria_id IS NOT NULL");
        builder.HasIndex(o => o.TurnoCajaId).HasDatabaseName("ix_operacion_turno_caja").HasFilter("turno_caja_id IS NOT NULL");
        builder.HasIndex(o => o.DestinoTurnoId).HasDatabaseName("ix_operacion_destino_turno").HasFilter("destino_turno_id IS NOT NULL");
        builder.HasIndex(o => o.CajaId).HasDatabaseName("ix_operacion_caja").HasFilter("caja_id IS NOT NULL");
        builder.HasIndex(o => o.DestinoCajaId).HasDatabaseName("ix_operacion_destino_caja").HasFilter("destino_caja_id IS NOT NULL");
        builder.HasIndex(o => o.TerceroId).HasDatabaseName("ix_operacion_tercero").HasFilter("tercero_id IS NOT NULL");
        builder.Ignore(o => o.EventosDominio);
        builder.Ignore(o => o.Viva);
        builder.Ignore(o => o.EnSuCuenta);
    }
}

internal sealed class RepositorioOperaciones : IRepositorioOperaciones
{
    private readonly TesoreriaDbContext _contexto;

    public RepositorioOperaciones(TesoreriaDbContext contexto) => _contexto = contexto;

    public void Agregar(OperacionTesoreria operacion) => _contexto.Operaciones.Add(operacion);

    public Task<OperacionTesoreria?> ObtenerAsync(Guid empresaId, Guid id, CancellationToken ct = default) =>
        _contexto.Operaciones.FirstOrDefaultAsync(o => o.EmpresaId == empresaId && o.Id == id, ct);

    public async Task<IReadOnlyList<OperacionTesoreria>> PorIdAsync(IReadOnlyCollection<Guid> ids, CancellationToken ct = default) =>
        ids.Count == 0 ? [] : await _contexto.Operaciones.Where(o => ids.Contains(o.Id)).ToListAsync(ct).ConfigureAwait(false);

    public async Task<int> SiguienteNumeroAsync(TipoOperacion tipo, Guid empresaId, NumeracionSerie serie, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(serie);
        var suyos = NumerosDeTesoreria.DeSuContador(tipo);
        return NumeracionDocumentos.EnEntero(await _contexto.SiguienteNumeroAsync<OperacionTesoreria>($"operacion_{suyos[0]}", empresaId, serie,
            o => o.EmpresaId == empresaId && o.Serie == serie.Prefijo && suyos.Contains(o.Tipo), o => o.Ejercicio, o => o.Numero, ct).ConfigureAwait(false));
    }

    public async Task<IReadOnlyList<Movimiento>> MovimientosAsync(Guid operacionId, CancellationToken ct = default) =>
        await _contexto.Movimientos.Where(m => m.OperacionId == operacionId).ToListAsync(ct).ConfigureAwait(false);

    public async Task<IReadOnlyList<OperacionTesoreria>> DeTurnoAsync(Guid turnoId, CancellationToken ct = default) =>
        await _contexto.Operaciones.Where(o => o.TurnoCajaId == turnoId || o.DestinoTurnoId == turnoId).OrderBy(o => o.CreadoEn).ToListAsync(ct).ConfigureAwait(false);

    public async Task<IReadOnlyList<OperacionTesoreria>> ListarAsync(Guid empresaId, FiltroOperaciones filtro, int maximo, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(filtro);
        var (tipo, desde, hasta, cuenta, caja, tercero, texto, estado, origen) = filtro;
        var consulta = _contexto.Operaciones.AsNoTracking().Where(o => o.EmpresaId == empresaId
            && (tipo == null || o.Tipo == tipo) && (estado == null || o.Estado == estado) && (origen == null || o.Origen == origen)
            && (desde == null || o.Fecha >= desde) && (hasta == null || o.Fecha <= hasta)
            && (cuenta == null || o.CuentaBancariaId == cuenta || o.DestinoCuentaId == cuenta) && (caja == null || o.CajaId == caja || o.DestinoCajaId == caja));
        if (tercero is { } suyo)
        {
            var deEse = _contexto.Database.SqlQuery<Guid>($"""
                SELECT o.id AS "Value" FROM tesoreria.operacion o WHERE o.empresa_id = {empresaId} AND EXISTS (SELECT 1 FROM jsonb_array_elements(o.partidas) p WHERE p->>'terceroId' = {suyo.ToString()})
                """);
            consulta = consulta.Where(o => o.TerceroId == suyo || deEse.Contains(o.Id));
        }

        if (!string.IsNullOrWhiteSpace(texto))
        {
            var patron = $"%{texto.Trim().Replace("\\", "\\\\", StringComparison.Ordinal).Replace("%", "\\%", StringComparison.Ordinal).Replace("_", "\\_", StringComparison.Ordinal)}%";
            var dentro = _contexto.Database.SqlQuery<Guid>($"""
                SELECT o.id AS "Value" FROM tesoreria.operacion o WHERE o.empresa_id = {empresaId}
                  AND (EXISTS (SELECT 1 FROM jsonb_array_elements(o.partidas) p WHERE p->>'numero' ILIKE {patron} OR p->>'tercero' ILIKE {patron})
                    OR EXISTS (SELECT 1 FROM jsonb_array_elements(o.conceptos) c WHERE c->>'descripcion' ILIKE {patron}))
                """);
            consulta = consulta.Where(o => EF.Functions.ILike(o.NumeroCompleto, patron, "\\") || (o.Referencia != null && EF.Functions.ILike(o.Referencia, patron, "\\"))
                || (o.Tercero != null && EF.Functions.ILike(o.Tercero, patron, "\\")) || dentro.Contains(o.Id));
        }

        return await consulta.OrderByDescending(o => o.Fecha).ThenByDescending(o => o.CreadoEn).ThenByDescending(o => o.Numero).Take(maximo).ToListAsync(ct).ConfigureAwait(false);
    }

    public async Task<IReadOnlyDictionary<Guid, string>> NumerosAsync(IReadOnlyCollection<Guid> ids, CancellationToken ct = default) =>
        ids.Count == 0 ? new Dictionary<Guid, string>()
            : await _contexto.Operaciones.Where(o => ids.Contains(o.Id)).Select(o => new { o.Id, o.NumeroCompleto }).ToDictionaryAsync(o => o.Id, o => o.NumeroCompleto, ct).ConfigureAwait(false);

    public async Task<IReadOnlyDictionary<Guid, decimal>> VariacionPorCuentaAsync(Guid empresaId, DateOnly? antesDe = null, CancellationToken ct = default)
    {
        var vivas = _contexto.Operaciones.Where(o => o.EmpresaId == empresaId && o.Estado == EstadoOperacion.Registrada && (antesDe == null || o.Fecha < antesDe));
        var suyas = await vivas.Join(_contexto.CuentasBancarias, o => o.CuentaBancariaId, c => c.Id, (o, c) => new { o, c.Id, c.FechaSaldoInicial })
            .Where(x => x.FechaSaldoInicial == null || x.o.Fecha > x.FechaSaldoInicial)
            .GroupBy(x => x.Id).Select(g => new { g.Key, Suma = g.Sum(x => x.o.Tipo == TipoOperacion.Pago || x.o.Tipo == TipoOperacion.Traspaso ? -x.o.Importe : x.o.Importe) })
            .ToDictionaryAsync(g => g.Key, g => g.Suma, ct).ConfigureAwait(false);
        var recibidas = await vivas.Join(_contexto.CuentasBancarias, o => o.DestinoCuentaId, c => c.Id, (o, c) => new { o, c.Id, c.FechaSaldoInicial })
            .Where(x => x.FechaSaldoInicial == null || x.o.Fecha > x.FechaSaldoInicial)
            .GroupBy(x => x.Id).Select(g => new { g.Key, Suma = g.Sum(x => x.o.ImporteDestino) }).ToListAsync(ct).ConfigureAwait(false);
        foreach (var r in recibidas)
        {
            suyas[r.Key] = suyas.GetValueOrDefault(r.Key) + r.Suma;
        }

        return suyas;
    }

    public async Task<IReadOnlyList<OperacionTesoreria>> DeCuentaAsync(Guid empresaId, Guid cuentaId, DateOnly desde, DateOnly hasta, CancellationToken ct = default) =>
        await _contexto.Operaciones.AsNoTracking()
            .Where(o => o.EmpresaId == empresaId && o.Estado == EstadoOperacion.Registrada && (o.CuentaBancariaId == cuentaId || o.DestinoCuentaId == cuentaId) && o.Fecha >= desde && o.Fecha <= hasta)
            .OrderBy(o => o.Fecha).ThenBy(o => o.CreadoEn).ToListAsync(ct).ConfigureAwait(false);
}
