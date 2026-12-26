using AlxorCore.Nucleo.Aplicacion;
using AlxorCore.Persistencia;
using AlxorCore.Tesoreria.Aplicacion;
using AlxorCore.Tesoreria.Dominio;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace AlxorCore.Tesoreria.Infraestructura;

internal sealed class ConfiguracionRemesaPago : IEntityTypeConfiguration<RemesaPago>
{
    public void Configure(EntityTypeBuilder<RemesaPago> b)
    {
        b.ToTable("remesa_pago");
        b.HasKey(r => r.Id);
        b.Property(r => r.Id).HasColumnName("id").ValueGeneratedNever();
        b.Property(r => r.EmpresaId).HasColumnName("empresa_id").IsRequired();
        b.Property(r => r.Numero).HasColumnName("numero").IsRequired();
        b.Property(r => r.Formato).HasColumnName("formato").HasMaxLength(20).HasConversion<string>().IsRequired();
        b.Property(r => r.Estado).HasColumnName("estado").HasMaxLength(20).HasConversion<string>().IsRequired();
        b.Property(r => r.CuentaBancariaId).HasColumnName("cuenta_bancaria_id");
        b.Property(r => r.IbanCargo).HasColumnName("iban_cargo").HasMaxLength(34).IsRequired();
        b.Property(r => r.FechaEjecucion).HasColumnName("fecha_ejecucion").IsRequired();
        b.Property(r => r.Agrupada).HasColumnName("agrupada").IsRequired();
        b.Property(r => r.CargoUnico).HasColumnName("cargo_unico").IsRequired();
        b.Property(r => r.Inmediata).HasColumnName("inmediata").IsRequired();
        b.Property(r => r.NombreArchivo).HasColumnName("nombre_archivo").HasMaxLength(RemesaPago.LongitudMaximaNombreArchivo).IsRequired();
        b.Property(r => r.Fichero).HasColumnName("fichero").HasColumnType("text").IsRequired();
        b.Property(r => r.IdentificadorMensaje).HasColumnName("identificador_mensaje").HasMaxLength(35);
        b.Property(r => r.FechaPresentacion).HasColumnName("fecha_presentacion");
        b.Property(r => r.FechaPago).HasColumnName("fecha_pago");
        b.Property(r => r.CreadoEn).HasColumnName("creado_en").IsRequired();
        b.Property(r => r.CreadoPorId).HasColumnName("creado_por_id");
        b.Property(r => r.CreadoPor).HasColumnName("creado_por").HasMaxLength(Nucleo.Comun.Autor.LongitudMaximaNombre).IsRequired();
        b.Property(r => r.AnuladaEn).HasColumnName("anulada_en");
        b.Property(r => r.MotivoAnulacion).HasColumnName("motivo_anulacion").HasMaxLength(LineaRemesaPago.LongitudMaximaMotivo);
        b.Property(r => r.Liquidaciones).HasColumnName("liquidaciones").HasColumnType("jsonb").HasConversion(ConversionJson.Lista<LiquidacionRemesa>(), ConversionJson.ComparadorLista<LiquidacionRemesa>())
            .IsRequired().HasDefaultValueSql("'[]'::jsonb");
        b.Property(r => r.Facturas).HasColumnName("facturas").HasColumnType("jsonb").HasConversion(ConversionJson.Lista<FacturaEntidad>(), ConversionJson.ComparadorLista<FacturaEntidad>())
            .IsRequired().HasDefaultValueSql("'[]'::jsonb");
        b.Property(r => r.Notas).HasColumnName("notas").HasMaxLength(RemesaPago.LongitudMaximaNotas);
        b.HasIndex(r => new { r.EmpresaId, r.Numero }).IsUnique().HasDatabaseName("ux_remesa_pago_numero");
        b.HasIndex(r => new { r.EmpresaId, r.IdentificadorMensaje }).HasDatabaseName("ix_remesa_pago_mensaje");
        b.Ignore(r => r.PorPagar);
        b.Ignore(r => r.Total);
        b.Ignore(r => r.Transferencias);
        b.Ignore(r => r.EventosDominio);

        b.OwnsMany(r => r.Lineas, l =>
        {
            l.ToTable("linea_remesa_pago");
            l.WithOwner().HasForeignKey(x => x.RemesaId);
            l.HasKey(x => x.Id);
            l.Property(x => x.Id).HasColumnName("id").ValueGeneratedNever();
            l.Property(x => x.RemesaId).HasColumnName("remesa_id").IsRequired();
            l.Property(x => x.TipoDocumento).HasColumnName("tipo_documento").HasMaxLength(20).HasConversion<string>().IsRequired();
            l.Property(x => x.DocumentoId).HasColumnName("documento_id").IsRequired();
            l.Property(x => x.NumeroVencimiento).HasColumnName("numero_vencimiento").IsRequired();
            l.Property(x => x.TotalVencimientos).HasColumnName("total_vencimientos").IsRequired();
            l.Property(x => x.Referencia).HasColumnName("referencia").HasMaxLength(LineaRemesaPago.LongitudMaximaReferencia).IsRequired();
            l.Property(x => x.Registro).HasColumnName("registro").HasMaxLength(LineaRemesaPago.LongitudMaximaReferencia);
            l.Property(x => x.ProveedorId).HasColumnName("proveedor_id");
            l.Property(x => x.ProveedorNombre).HasColumnName("proveedor_nombre").HasMaxLength(LineaRemesaPago.LongitudMaximaProveedor).IsRequired();
            l.Property(x => x.FechaDocumento).HasColumnName("fecha_documento").IsRequired();
            l.Property(x => x.FechaVencimiento).HasColumnName("fecha_vencimiento").IsRequired();
            l.Property(x => x.FechaCargo).HasColumnName("fecha_cargo").IsRequired();
            l.Property(x => x.Importe).HasColumnName("importe").HasColumnType("numeric(14,2)").IsRequired();
            l.Property(x => x.Transferencia).HasColumnName("transferencia").HasMaxLength(LineaRemesaPago.LongitudMaximaTransferencia).IsRequired();
            l.Property(x => x.Iban).HasColumnName("iban").HasMaxLength(34);
            l.Property(x => x.Bic).HasColumnName("bic").HasMaxLength(11);
            l.Property(x => x.Titular).HasColumnName("titular").HasMaxLength(LineaRemesaPago.LongitudMaximaProveedor);
            l.Property(x => x.Estado).HasColumnName("estado").HasMaxLength(12).HasConversion<string>().IsRequired();
            l.Property(x => x.MovimientoId).HasColumnName("movimiento_id");
            l.Property(x => x.FechaRechazo).HasColumnName("fecha_rechazo");
            l.Property(x => x.CodigoRechazo).HasColumnName("codigo_rechazo").HasMaxLength(LineaRemesaPago.LongitudMaximaCodigo);
            l.Property(x => x.MotivoRechazo).HasColumnName("motivo_rechazo").HasMaxLength(LineaRemesaPago.LongitudMaximaMotivo);
            l.Property(x => x.GastosRechazo).HasColumnName("gastos_rechazo").HasColumnType("numeric(14,2)").IsRequired();
            l.Property(x => x.OperacionRechazoId).HasColumnName("operacion_rechazo_id");
            l.Property(x => x.MovimientoRechazoId).HasColumnName("movimiento_rechazo_id");
            l.Property(x => x.AvisadoEn).HasColumnName("avisado_en");
            l.Ignore(x => x.Descripcion);
            l.Ignore(x => x.Pagada);
            l.Ignore(x => x.Beneficiario);

            // Un vencimiento sin pagar solo puede estar en una remesa: la garantía última contra el pago doble. Lo pagado a cuenta sí deja sitio para otra con el resto.
            l.HasIndex(x => new { x.TipoDocumento, x.DocumentoId, x.NumeroVencimiento }).IsUnique().HasFilter("estado = 'Incluida' AND movimiento_id IS NULL").HasDatabaseName("ux_linea_remesa_pago_vencimiento");
            l.HasIndex(x => x.DocumentoId).HasDatabaseName("ix_linea_remesa_pago_documento");
            l.HasIndex(x => x.MovimientoId).HasDatabaseName("ix_linea_remesa_pago_movimiento");
            l.HasIndex(x => x.ProveedorId).HasDatabaseName("ix_linea_remesa_pago_proveedor");
        });
    }
}

internal sealed class RepositorioRemesasPago : IRepositorioRemesasPago
{
    private readonly TesoreriaDbContext _contexto;

    public RepositorioRemesasPago(TesoreriaDbContext contexto) => _contexto = contexto;

    public void Agregar(RemesaPago remesa) => _contexto.RemesasPago.Add(remesa);

    public Task<RemesaPago?> ObtenerAsync(Guid empresaId, Guid id, CancellationToken ct = default) => _contexto.RemesasPago.SingleOrDefaultAsync(r => r.EmpresaId == empresaId && r.Id == id, ct);

    // Sin el fichero de cada una, que es lo que más ocupa.
    public async Task<IReadOnlyList<FilaRemesaPago>> ResumirAsync(Guid empresaId, FiltroRemesas filtro, DateTimeOffset? desde, DateTimeOffset? antesDe, int maximo, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(filtro);
        var consulta = _contexto.RemesasPago.AsNoTracking().Where(r => r.EmpresaId == empresaId);
        if (desde is { } d)
        {
            consulta = consulta.Where(r => r.CreadoEn >= d);
        }

        if (antesDe is { } h)
        {
            consulta = consulta.Where(r => r.CreadoEn < h);
        }

        if (filtro.Cuenta is { } cuenta)
        {
            consulta = consulta.Where(r => r.CuentaBancariaId == cuenta);
        }

        if (!string.IsNullOrWhiteSpace(filtro.Texto))
        {
            var texto = filtro.Texto.Trim();
            var patron = $"%{texto.Replace("\\", "\\\\", StringComparison.Ordinal).Replace("%", "\\%", StringComparison.Ordinal).Replace("_", "\\_", StringComparison.Ordinal)}%";
            int? numero = int.TryParse(texto, System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var n) ? n : null;
            consulta = consulta.Where(r => r.Numero == numero || r.Lineas.Any(l => EF.Functions.ILike(l.ProveedorNombre, patron, "\\") || EF.Functions.ILike(l.Referencia, patron, "\\") || EF.Functions.ILike(l.Registro!, patron, "\\")));
        }

        return await consulta.OrderByDescending(r => r.Numero).Take(maximo)
            .Select(r => new FilaRemesaPago(r.Id, r.Numero, r.Formato, r.Estado, r.NombreArchivo, r.CreadoEn, r.CreadoPor, r.FechaEjecucion, r.FechaPresentacion, r.FechaPago, r.AnuladaEn, r.MotivoAnulacion, r.CuentaBancariaId, r.IbanCargo,
                r.Lineas.Min(l => (DateOnly?)l.FechaCargo), r.Lineas.Max(l => (DateOnly?)l.FechaCargo), r.Lineas.Count, r.Lineas.Select(l => l.Transferencia).Distinct().Count(),
                r.Lineas.Count(l => l.Estado == EstadoLineaPago.Rechazada), r.Lineas.Count(l => l.Estado == EstadoLineaPago.Incluida && l.MovimientoId != null), r.Lineas.Sum(l => l.Importe),
                r.Lineas.Where(l => l.Estado == EstadoLineaPago.Rechazada).Sum(l => l.Importe), r.Lineas.Where(l => l.Estado == EstadoLineaPago.Incluida && l.MovimientoId == null).Sum(l => l.Importe)))
            .ToListAsync(ct).ConfigureAwait(false);
    }

    public async Task<IReadOnlyList<RemesaPago>> PorMensajeAsync(Guid empresaId, IReadOnlyCollection<string> mensajes, CancellationToken ct = default) =>
        mensajes.Count == 0 ? [] : await _contexto.RemesasPago.AsNoTracking().Where(r => r.EmpresaId == empresaId && r.IdentificadorMensaje != null && mensajes.Contains(r.IdentificadorMensaje)).ToListAsync(ct).ConfigureAwait(false);

    public async Task<IReadOnlyList<Guid>> DeLineasAsync(Guid empresaId, IReadOnlyCollection<Guid> lineaIds, CancellationToken ct = default) =>
        await _contexto.RemesasPago.AsNoTracking().Where(r => r.EmpresaId == empresaId && r.Lineas.Any(l => lineaIds.Contains(l.Id))).Select(r => r.Id).ToListAsync(ct).ConfigureAwait(false);

    public async Task<int> SiguienteNumeroAsync(Guid empresaId, CancellationToken ct = default)
    {
        await _contexto.BloquearAsync(Turnos.Remesas(empresaId), ct).ConfigureAwait(false);
        return (await _contexto.RemesasPago.Where(r => r.EmpresaId == empresaId).MaxAsync(r => (int?)r.Numero, ct).ConfigureAwait(false) ?? 0) + 1;
    }
}
