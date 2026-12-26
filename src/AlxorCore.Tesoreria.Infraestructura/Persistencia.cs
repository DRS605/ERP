using AlxorCore.Nucleo.Aplicacion;
using AlxorCore.Nucleo.Comun;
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
public sealed class TesoreriaDbContext : DbContextEmpresaBase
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

    public DbSet<RemesaAdeudos> Remesas => Set<RemesaAdeudos>();

    public DbSet<RemesaPago> RemesasPago => Set<RemesaPago>();

    public DbSet<Efecto> Efectos => Set<Efecto>();

    public DbSet<Caja> Cajas => Set<Caja>();

    public DbSet<TurnoCaja> TurnosCaja => Set<TurnoCaja>();

    public DbSet<OperacionTesoreria> Operaciones => Set<OperacionTesoreria>();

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
        builder.Property(m => m.Divisa).HasColumnName("divisa").HasMaxLength(3);
        builder.Property(m => m.ImporteDivisa).HasColumnName("importe_divisa").HasColumnType("numeric(18,2)");
        builder.Property(m => m.DiferenciaCambio).HasColumnName("diferencia_cambio").HasColumnType("numeric(14,2)").HasDefaultValue(0m).IsRequired();
        builder.Property(m => m.CreadoEn).HasColumnName("creado_en").IsRequired();
        builder.Property(m => m.CompensacionId).HasColumnName("compensacion_id");
        builder.Property(m => m.TurnoCajaId).HasColumnName("turno_caja_id");
        builder.Property(m => m.OperacionId).HasColumnName("operacion_id");
        builder.Property(m => m.NumeroVencimiento).HasColumnName("numero_vencimiento");
        builder.Ignore(m => m.CuentaPedida);
        builder.HasIndex(m => m.OperacionId).HasDatabaseName("ix_movimiento_operacion").HasFilter("operacion_id IS NOT NULL");

        builder.HasIndex(m => new { m.EmpresaId, m.TipoDocumento, m.DocumentoId }).HasDatabaseName("ix_movimiento_documento");
        builder.HasIndex(m => m.CompensacionId).HasDatabaseName("ix_movimiento_compensacion").HasFilter("compensacion_id IS NOT NULL");
        builder.HasOne<TurnoCaja>().WithMany().HasForeignKey(m => m.TurnoCajaId).OnDelete(DeleteBehavior.Restrict).HasConstraintName("fk_movimiento_turno_caja");
        builder.HasIndex(m => m.TurnoCajaId).HasDatabaseName("ix_movimiento_turno_caja").HasFilter("turno_caja_id IS NOT NULL");
        builder.Ignore(m => m.EventosDominio);
        builder.Ignore(m => m.ImporteBanco);
        builder.Ignore(m => m.ResultadoCambio);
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
        builder.Property(p => p.Origen).HasColumnName("origen").HasMaxLength(20).HasConversion<string>().IsRequired().HasDefaultValue(OrigenCartera.SaldoInicial).HasSentinel(OrigenCartera.SaldoInicial);

        builder.HasIndex(p => new { p.EmpresaId, p.Sentido, p.TerceroId }).HasDatabaseName("ix_cartera_inicial_tercero");
        builder.Ignore(p => p.SeContabiliza);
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
        builder.Property(c => c.Codigo).HasColumnName("codigo").HasMaxLength(CuentaBancaria.LongitudMaximaCodigo).IsRequired();
        builder.Property(c => c.Tipo).HasColumnName("tipo").HasMaxLength(20).HasConversion<string>().IsRequired().HasDefaultValue(TipoCuentaBancaria.Corriente).HasSentinel((TipoCuentaBancaria)0);
        builder.Property(c => c.Subcuenta).HasColumnName("subcuenta").HasMaxLength(CuentaBancaria.LongitudMaximaSubcuenta);
        builder.Property(c => c.IdentificadorAcreedor).HasColumnName("identificador_acreedor").HasMaxLength(CuentaBancaria.LongitudMaximaIdentificador);
        builder.Property(c => c.SufijoOrdenante).HasColumnName("sufijo_ordenante").HasMaxLength(CuentaBancaria.LongitudSufijo);
        builder.Property(c => c.VersionSepa).HasColumnName("version_sepa").HasMaxLength(10).HasConversion<string>().IsRequired();
        builder.Property(c => c.FormatoConfirming).HasColumnName("formato_confirming").HasMaxLength(15).HasConversion<string>().IsRequired();
        builder.Property(c => c.ContratoConfirming).HasColumnName("contrato_confirming").HasMaxLength(CuentaBancaria.LongitudMaximaContrato);
        builder.Property(c => c.AcreedorId).HasColumnName("acreedor_id");
        builder.Property(c => c.Oficina).HasColumnName("oficina").HasMaxLength(CuentaBancaria.LongitudMaximaTexto);
        builder.Property(c => c.Gestor).HasColumnName("gestor").HasMaxLength(CuentaBancaria.LongitudMaximaTexto);
        builder.Property(c => c.Telefono).HasColumnName("telefono").HasMaxLength(CuentaBancaria.LongitudMaximaTelefono);
        builder.Property(c => c.Email).HasColumnName("email").HasMaxLength(CorreoElectronico.LongitudMaxima);
        builder.Property(c => c.Observaciones).HasColumnName("observaciones").HasMaxLength(CuentaBancaria.LongitudMaximaObservaciones);
        builder.Property(c => c.Condiciones).HasColumnName("condiciones").HasColumnType("jsonb").IsRequired().HasDefaultValueSql("'{}'::jsonb")
            .HasConversion(ConversionJson.Objeto<CondicionesBancarias>()!);
        builder.Property(c => c.SaldoInicial).HasColumnName("saldo_inicial").HasColumnType("numeric(14,2)").IsRequired().HasDefaultValue(0m);
        builder.Property(c => c.FechaSaldoInicial).HasColumnName("fecha_saldo_inicial");
        builder.HasIndex(c => new { c.EmpresaId, c.Codigo }).IsUnique().HasDatabaseName("ux_cuenta_bancaria_codigo");
        builder.Ignore(c => c.EventosDominio);
        builder.Ignore(c => c.Raiz);
    }
}

/// <summary>Las cuentas de la empresa activa (el filtro por empresa del contexto) para el maestro de entidades bancarias.</summary>
internal sealed class ConsultaCuentasPropias : AlxorCore.Nucleo.Aplicacion.IConsultaCuentasPropias
{
    private readonly TesoreriaDbContext _contexto;

    public ConsultaCuentasPropias(TesoreriaDbContext contexto) => _contexto = contexto;

    public async Task<IReadOnlyList<AlxorCore.Nucleo.Aplicacion.CuentaPropiaResumen>> ListarAsync(CancellationToken ct = default) =>
        await _contexto.CuentasBancarias.AsNoTracking()
            .OrderBy(c => c.Alias)
            .Select(c => new AlxorCore.Nucleo.Aplicacion.CuentaPropiaResumen(c.Id, c.Alias, c.Iban, c.Banco, c.Activa, c.Predeterminada, c.Bic))
            .ToListAsync(ct).ConfigureAwait(false);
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

internal sealed class ConfiguracionRemesa : IEntityTypeConfiguration<RemesaAdeudos>
{
    public void Configure(EntityTypeBuilder<RemesaAdeudos> b)
    {
        b.ToTable("remesa_adeudos");
        b.HasKey(r => r.Id);
        b.Property(r => r.Id).HasColumnName("id").ValueGeneratedNever();
        b.Property(r => r.EmpresaId).HasColumnName("empresa_id").IsRequired();
        b.Property(r => r.Numero).HasColumnName("numero").IsRequired();
        b.Property(r => r.Formato).HasColumnName("formato").HasMaxLength(20).HasConversion<string>().IsRequired();
        b.Property(r => r.Esquema).HasColumnName("esquema").HasMaxLength(4).IsRequired();
        b.Property(r => r.Secuencia).HasColumnName("secuencia").HasMaxLength(8).IsRequired();
        b.Property(r => r.Estado).HasColumnName("estado").HasMaxLength(12).HasConversion<string>().IsRequired();
        b.Property(r => r.NombreArchivo).HasColumnName("nombre_archivo").HasMaxLength(RemesaAdeudos.LongitudMaximaNombreArchivo).IsRequired();
        b.Property(r => r.Fichero).HasColumnName("fichero").HasColumnType("text").IsRequired();
        b.Property(r => r.CreadoEn).HasColumnName("creado_en").IsRequired();
        b.Property(r => r.FechaCobro).HasColumnName("fecha_cobro");
        b.Property(r => r.AnuladaEn).HasColumnName("anulada_en");
        b.Property(r => r.MotivoAnulacion).HasColumnName("motivo_anulacion").HasMaxLength(LineaRemesaAdeudo.LongitudMaximaMotivo);
        b.Property(r => r.CuentaBancariaId).HasColumnName("cuenta_bancaria_id");
        b.Property(r => r.IbanAbono).HasColumnName("iban_abono").HasMaxLength(34);
        b.Property(r => r.Modalidad).HasColumnName("modalidad").HasMaxLength(12).HasConversion<string>().IsRequired();
        b.Property(r => r.FechaPresentacion).HasColumnName("fecha_presentacion");
        b.Property(r => r.IdentificadorMensaje).HasColumnName("identificador_mensaje").HasMaxLength(35);
        b.Property(r => r.FechaAnticipo).HasColumnName("fecha_anticipo");
        b.Property(r => r.Liquidaciones).HasColumnName("liquidaciones").HasColumnType("jsonb").HasConversion(ConversionJson.Lista<LiquidacionRemesa>(), ConversionJson.ComparadorLista<LiquidacionRemesa>())
            .IsRequired().HasDefaultValueSql("'[]'::jsonb");
        b.Property(r => r.Facturas).HasColumnName("facturas").HasColumnType("jsonb").HasConversion(ConversionJson.Lista<FacturaEntidad>(), ConversionJson.ComparadorLista<FacturaEntidad>())
            .IsRequired().HasDefaultValueSql("'[]'::jsonb");
        b.Property(r => r.Notas).HasColumnName("notas").HasMaxLength(RemesaAdeudos.LongitudMaximaNotas);
        b.HasIndex(r => new { r.EmpresaId, r.Numero }).IsUnique().HasDatabaseName("ux_remesa_adeudos_numero");
        b.HasIndex(r => new { r.EmpresaId, r.IdentificadorMensaje }).HasDatabaseName("ix_remesa_adeudos_mensaje");
        b.Ignore(r => r.Anticipada);
        b.Ignore(r => r.PorCobrar);
        b.Ignore(r => r.RiesgoDescuento);
        b.Ignore(r => r.Total);
        b.Ignore(r => r.LineasIncluidas);
        b.Ignore(r => r.EventosDominio);

        b.OwnsMany(r => r.Lineas, l =>
        {
            l.ToTable("linea_remesa_adeudos");
            l.WithOwner().HasForeignKey(x => x.RemesaId);
            l.HasKey(x => x.Id);
            l.Property(x => x.Id).HasColumnName("id").ValueGeneratedNever();
            l.Property(x => x.RemesaId).HasColumnName("remesa_id").IsRequired();
            l.Property(x => x.TipoDocumento).HasColumnName("tipo_documento").HasMaxLength(20).HasConversion<string>().IsRequired();
            l.Property(x => x.DocumentoId).HasColumnName("documento_id").IsRequired();
            l.Property(x => x.NumeroVencimiento).HasColumnName("numero_vencimiento").IsRequired();
            l.Property(x => x.TotalVencimientos).HasColumnName("total_vencimientos").IsRequired();
            l.Property(x => x.Referencia).HasColumnName("referencia").HasMaxLength(LineaRemesaAdeudo.LongitudMaximaReferencia).IsRequired();
            l.Property(x => x.ClienteId).HasColumnName("cliente_id");
            l.Property(x => x.ClienteNombre).HasColumnName("cliente_nombre").HasMaxLength(LineaRemesaAdeudo.LongitudMaximaCliente).IsRequired();
            l.Property(x => x.FechaVencimiento).HasColumnName("fecha_vencimiento").IsRequired();
            l.Property(x => x.FechaCargo).HasColumnName("fecha_cargo").IsRequired();
            l.Property(x => x.Importe).HasColumnName("importe").HasColumnType("numeric(14,2)").IsRequired();
            l.Property(x => x.IdentificadorAdeudo).HasColumnName("identificador_adeudo").HasMaxLength(35).IsRequired();
            l.Property(x => x.MandatoId).HasColumnName("mandato_id");
            l.Property(x => x.MandatoReferencia).HasColumnName("mandato_referencia").HasMaxLength(35);
            l.Property(x => x.Iban).HasColumnName("iban").HasMaxLength(34);
            l.Property(x => x.Secuencia).HasColumnName("secuencia").HasMaxLength(4);
            l.Property(x => x.Estado).HasColumnName("estado").HasMaxLength(12).HasConversion<string>().IsRequired();
            l.Property(x => x.MovimientoId).HasColumnName("movimiento_id");
            l.Property(x => x.MotivoDevolucion).HasColumnName("motivo_devolucion").HasMaxLength(LineaRemesaAdeudo.LongitudMaximaMotivo);
            l.Property(x => x.DevueltaEn).HasColumnName("devuelta_en");
            l.Property(x => x.FechaDevolucion).HasColumnName("fecha_devolucion");
            l.Property(x => x.CodigoDevolucion).HasColumnName("codigo_devolucion").HasMaxLength(LineaRemesaAdeudo.LongitudMaximaCodigo);
            l.Property(x => x.GastosDevolucion).HasColumnName("gastos_devolucion").HasColumnType("numeric(14,2)").IsRequired();
            l.Property(x => x.OperacionDevolucionId).HasColumnName("operacion_devolucion_id");
            l.Property(x => x.MovimientoDevolucionId).HasColumnName("movimiento_devolucion_id");
            l.Property(x => x.CargoGastosId).HasColumnName("cargo_gastos_id");
            l.Ignore(x => x.Descripcion);
            l.Ignore(x => x.Cobrada);

            // Un vencimiento solo puede estar vivo en una remesa: la garantía última contra el cobro doble.
            l.HasIndex(x => new { x.TipoDocumento, x.DocumentoId, x.NumeroVencimiento })
                .IsUnique()
                .HasFilter("estado = 'Incluida'")
                .HasDatabaseName("ux_linea_remesa_vencimiento_vivo");
            l.HasIndex(x => x.DocumentoId).HasDatabaseName("ix_linea_remesa_documento");
            l.HasIndex(x => x.MovimientoId).HasDatabaseName("ix_linea_remesa_movimiento");
            l.HasIndex(x => x.MandatoId).HasDatabaseName("ix_linea_remesa_mandato");
        });
    }
}

internal sealed class RepositorioRemesas : IRepositorioRemesas, IConsultaUsoMandatos
{
    private readonly TesoreriaDbContext _contexto;

    public RepositorioRemesas(TesoreriaDbContext contexto) => _contexto = contexto;

    public void Agregar(RemesaAdeudos remesa) => _contexto.Remesas.Add(remesa);

    public Task<RemesaAdeudos?> ObtenerAsync(Guid empresaId, Guid id, CancellationToken ct = default) =>
        _contexto.Remesas.SingleOrDefaultAsync(r => r.EmpresaId == empresaId && r.Id == id, ct);

    // Sin el fichero de cada una, que es lo que más ocupa.
    public async Task<IReadOnlyList<FilaRemesa>> ResumirAsync(Guid empresaId, FiltroRemesas filtro, DateTimeOffset? desde, DateTimeOffset? antesDe, int maximo, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(filtro);
        var consulta = _contexto.Remesas.AsNoTracking().Where(r => r.EmpresaId == empresaId);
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
            consulta = consulta.Where(r => r.Numero == numero || r.Lineas.Any(l => EF.Functions.ILike(l.ClienteNombre, patron, "\\") || EF.Functions.ILike(l.Referencia, patron, "\\")));
        }

        return await consulta.OrderByDescending(r => r.Numero).Take(maximo)
            .Select(r => new FilaRemesa(r.Id, r.Numero, r.Formato, r.Esquema, r.Secuencia, r.Estado, r.NombreArchivo, r.CreadoEn, r.Modalidad, r.FechaPresentacion, r.FechaAnticipo, r.FechaCobro, r.AnuladaEn, r.MotivoAnulacion,
                r.CuentaBancariaId, r.IbanAbono, r.Lineas.Min(l => (DateOnly?)l.FechaCargo), r.Lineas.Max(l => (DateOnly?)l.FechaCargo), r.Lineas.Count,
                r.Lineas.Count(l => l.Estado == EstadoLineaRemesa.Devuelta), r.Lineas.Count(l => l.Estado == EstadoLineaRemesa.Incluida && l.MovimientoId != null), r.Lineas.Sum(l => l.Importe),
                r.Lineas.Where(l => l.Estado == EstadoLineaRemesa.Devuelta).Sum(l => l.Importe), r.Lineas.Where(l => l.Estado == EstadoLineaRemesa.Incluida && l.MovimientoId == null).Sum(l => l.Importe)))
            .ToListAsync(ct).ConfigureAwait(false);
    }

    public async Task<IReadOnlyList<RemesaAdeudos>> PorMensajeAsync(Guid empresaId, IReadOnlyCollection<string> mensajes, CancellationToken ct = default) =>
        mensajes.Count == 0 ? [] : await _contexto.Remesas.AsNoTracking().Where(r => r.EmpresaId == empresaId && r.IdentificadorMensaje != null && mensajes.Contains(r.IdentificadorMensaje)).ToListAsync(ct).ConfigureAwait(false);

    public async Task<IReadOnlyList<Guid>> DeLineasAsync(Guid empresaId, IReadOnlyCollection<Guid> lineaIds, CancellationToken ct = default) =>
        await _contexto.Remesas.AsNoTracking().Where(r => r.EmpresaId == empresaId && r.Lineas.Any(l => lineaIds.Contains(l.Id))).Select(r => r.Id).ToListAsync(ct).ConfigureAwait(false);

    public async Task<IReadOnlyList<RemesaAdeudos>> DeCobrosAsync(Guid empresaId, IReadOnlyCollection<Guid> movimientoIds, CancellationToken ct = default) =>
        movimientoIds.Count == 0 ? []
            : await _contexto.Remesas.Where(r => r.EmpresaId == empresaId && r.Lineas.Any(l => (l.MovimientoId != null && movimientoIds.Contains(l.MovimientoId.Value))
                || (l.MovimientoDevolucionId != null && movimientoIds.Contains(l.MovimientoDevolucionId.Value)))).ToListAsync(ct).ConfigureAwait(false);

    public async Task<IReadOnlyDictionary<Guid, decimal>> RiesgoDescuentoAsync(Guid empresaId, CancellationToken ct = default) =>
        await _contexto.Remesas.AsNoTracking()
            .Where(r => r.EmpresaId == empresaId && r.FechaAnticipo != null && r.Estado == EstadoRemesa.Generada && r.CuentaBancariaId != null)
            .Select(r => new { Cuenta = r.CuentaBancariaId!.Value, Importe = r.Lineas.Where(l => l.Estado == EstadoLineaRemesa.Incluida && l.MovimientoId == null).Sum(l => l.Importe) })
            .GroupBy(x => x.Cuenta).Select(g => new { g.Key, Importe = g.Sum(x => x.Importe) }).ToDictionaryAsync(x => x.Key, x => x.Importe, ct).ConfigureAwait(false);

    public async Task<IReadOnlyList<DevolucionAnterior>> DevolucionesAsync(Guid empresaId, IReadOnlyCollection<Guid> documentoIds, CancellationToken ct = default)
    {
        if (documentoIds.Count == 0)
        {
            return [];
        }

        var adeudos = await _contexto.Remesas.AsNoTracking()
            .Where(r => r.EmpresaId == empresaId)
            .SelectMany(r => r.Lineas.Where(l => l.Estado == EstadoLineaRemesa.Devuelta && documentoIds.Contains(l.DocumentoId))
                .Select(l => new DevolucionAnterior(l.DocumentoId, l.NumeroVencimiento, r.Numero, l.FechaDevolucion, l.CodigoDevolucion, l.MotivoDevolucion)))
            .ToListAsync(ct).ConfigureAwait(false);
        var pagos = await _contexto.RemesasPago.AsNoTracking()
            .Where(r => r.EmpresaId == empresaId)
            .SelectMany(r => r.Lineas.Where(l => l.Estado == EstadoLineaPago.Rechazada && documentoIds.Contains(l.DocumentoId))
                .Select(l => new DevolucionAnterior(l.DocumentoId, l.NumeroVencimiento, r.Numero, l.FechaRechazo, l.CodigoRechazo, l.MotivoRechazo)))
            .ToListAsync(ct).ConfigureAwait(false);
        var efectos = await _contexto.Efectos.AsNoTracking()
            .Where(e => e.EmpresaId == empresaId && e.FechaDevolucion != null)
            .SelectMany(e => e.Partidas.Where(p => documentoIds.Contains(p.DocumentoId)).Select(p => new { p.DocumentoId, p.NumeroVencimiento, e.Clase, e.Numero, e.Registro, e.FechaDevolucion, e.MotivoDevolucion }))
            .ToListAsync(ct).ConfigureAwait(false);
        return [.. adeudos, .. pagos, .. efectos.Select(e => new DevolucionAnterior(e.DocumentoId, e.NumeroVencimiento, e.Registro, e.FechaDevolucion, Efecto.NombreDe(e.Clase, e.Numero), e.MotivoDevolucion))];
    }

    public async Task<int> SiguienteNumeroAsync(Guid empresaId, CancellationToken ct = default)
    {
        await _contexto.BloquearAsync(Turnos.Remesas(empresaId), ct).ConfigureAwait(false);
        var ultimo = await _contexto.Remesas.Where(r => r.EmpresaId == empresaId).MaxAsync(r => (int?)r.Numero, ct).ConfigureAwait(false);
        return (ultimo ?? 0) + 1;
    }

    public async Task<IReadOnlyList<LineaRemesaViva>> LineasVivasAsync(Guid empresaId, IReadOnlyCollection<Guid> documentoIds, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(documentoIds);
        if (documentoIds.Count == 0)
        {
            return [];
        }

        var adeudos = await _contexto.Remesas.AsNoTracking()
            .Where(r => r.EmpresaId == empresaId)
            .SelectMany(r => r.Lineas
                .Where(l => l.Estado == EstadoLineaRemesa.Incluida && documentoIds.Contains(l.DocumentoId))
                .Select(l => new LineaRemesaViva(l.TipoDocumento, l.DocumentoId, l.NumeroVencimiento, l.Importe, l.MovimientoId, r.Id, r.Numero, r.Estado) { Anticipada = r.FechaAnticipo != null }))
            .ToListAsync(ct).ConfigureAwait(false);
        var pagos = await _contexto.RemesasPago.AsNoTracking()
            .Where(r => r.EmpresaId == empresaId)
            .SelectMany(r => r.Lineas.Where(l => l.Estado == EstadoLineaPago.Incluida && documentoIds.Contains(l.DocumentoId)).Select(l => new { Linea = l, r.Id, r.Numero, r.Estado }))
            .ToListAsync(ct).ConfigureAwait(false);
        var efectos = await _contexto.Efectos.AsNoTracking()
            .Where(e => e.EmpresaId == empresaId && e.Estado == EstadoEfecto.EnCartera)
            .SelectMany(e => e.Partidas.Where(p => documentoIds.Contains(p.DocumentoId))
                .Select(p => new { p.TipoDocumento, p.DocumentoId, p.NumeroVencimiento, p.Importe, e.Id, e.Clase, e.Numero, e.Registro, e.Vencimiento, e.Sentido }))
            .ToListAsync(ct).ConfigureAwait(false);
        return
        [
            .. adeudos, .. pagos.Select(p => DePago(p.Linea, p.Id, p.Numero, p.Estado)),
            .. efectos.Select(e => new LineaRemesaViva(e.TipoDocumento, e.DocumentoId, e.NumeroVencimiento, e.Importe, null, e.Id, e.Registro, EstadoRemesa.Generada)
            {
                DePago = e.Sentido == SentidoMovimiento.Pago, Efecto = new EfectoDeVencimiento(e.Id, e.Clase, e.Numero, e.Vencimiento, e.Importe),
            }),
        ];
    }

    private static LineaRemesaViva DePago(LineaRemesaPago l, Guid remesaId, int numero, EstadoRemesaPago estado) =>
        new(l.TipoDocumento, l.DocumentoId, l.NumeroVencimiento, l.Importe, l.MovimientoId, remesaId, numero,
            estado switch { EstadoRemesaPago.Pagada => EstadoRemesa.Cobrada, EstadoRemesaPago.Anulada => EstadoRemesa.Anulada, _ => EstadoRemesa.Generada }) { DePago = true };

    // Adeudos de cada mandato en las remesas no anuladas (sin los adeudos anulados): cuántos se cobraron (no
    // devueltos), la fecha del último presentado y con qué referencia y cuenta se presentó.
    public async Task<IReadOnlyDictionary<Guid, UsoMandato>> UsoAsync(Guid empresaId, IReadOnlyCollection<Guid> mandatoIds, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(mandatoIds);
        if (mandatoIds.Count == 0)
        {
            return new Dictionary<Guid, UsoMandato>();
        }

        var lineas = await _contexto.Remesas.AsNoTracking()
            .Where(r => r.EmpresaId == empresaId && r.Estado != EstadoRemesa.Anulada)
            .SelectMany(r => r.Lineas
                .Where(l => l.MandatoId != null && mandatoIds.Contains(l.MandatoId.Value) && l.Estado != EstadoLineaRemesa.Anulada)
                .Select(l => new { MandatoId = l.MandatoId!.Value, l.Estado, l.FechaCargo, l.MandatoReferencia, l.Iban, r.CreadoEn, r.Numero }))
            .ToListAsync(ct).ConfigureAwait(false);
        return lineas.GroupBy(l => l.MandatoId).ToDictionary(g => g.Key, g =>
        {
            var ultima = g.OrderByDescending(l => l.CreadoEn).ThenByDescending(l => l.Numero).ThenByDescending(l => l.FechaCargo).First();
            return new UsoMandato(g.Count(l => l.Estado != EstadoLineaRemesa.Devuelta), g.Max(l => l.FechaCargo), ultima.MandatoReferencia, ultima.Iban);
        });
    }

    public async Task<LineaRemesaViva?> LineaDelCobroAsync(Guid empresaId, Guid movimientoId, CancellationToken ct = default)
    {
        var adeudo = await _contexto.Remesas.AsNoTracking()
            .Where(r => r.EmpresaId == empresaId)
            .SelectMany(r => r.Lineas
                .Where(l => l.MovimientoId == movimientoId || l.MovimientoDevolucionId == movimientoId)
                .Select(l => new LineaRemesaViva(l.TipoDocumento, l.DocumentoId, l.NumeroVencimiento, l.Importe, l.MovimientoId, r.Id, r.Numero, r.Estado)))
            .FirstOrDefaultAsync(ct).ConfigureAwait(false);
        if (adeudo is not null)
        {
            return adeudo;
        }

        var pago = await _contexto.RemesasPago.AsNoTracking()
            .Where(r => r.EmpresaId == empresaId)
            .SelectMany(r => r.Lineas.Where(l => l.MovimientoId == movimientoId || l.MovimientoRechazoId == movimientoId).Select(l => new { Linea = l, r.Id, r.Numero, r.Estado }))
            .FirstOrDefaultAsync(ct).ConfigureAwait(false);
        return pago is null ? null : DePago(pago.Linea, pago.Id, pago.Numero, pago.Estado);
    }

    public async Task<IReadOnlyDictionary<Guid, RemesaDeMovimiento>> DeMovimientosAsync(Guid empresaId, IReadOnlyCollection<Guid> movimientoIds, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(movimientoIds);
        if (movimientoIds.Count == 0)
        {
            return new Dictionary<Guid, RemesaDeMovimiento>();
        }

        var ids = movimientoIds.Select(m => (Guid?)m).ToList();
        var adeudos = await _contexto.Remesas.AsNoTracking()
            .Where(r => r.EmpresaId == empresaId)
            .SelectMany(r => r.Lineas.Where(l => ids.Contains(l.MovimientoId) || ids.Contains(l.MovimientoDevolucionId)).Select(l => new { l.MovimientoId, Vuelta = l.MovimientoDevolucionId, r.Id, r.Numero }))
            .ToListAsync(ct).ConfigureAwait(false);
        var pagos = await _contexto.RemesasPago.AsNoTracking()
            .Where(r => r.EmpresaId == empresaId)
            .SelectMany(r => r.Lineas.Where(l => ids.Contains(l.MovimientoId) || ids.Contains(l.MovimientoRechazoId)).Select(l => new { l.MovimientoId, Vuelta = l.MovimientoRechazoId, r.Id, r.Numero }))
            .ToListAsync(ct).ConfigureAwait(false);
        var suyas = new Dictionary<Guid, RemesaDeMovimiento>();
        foreach (var l in adeudos.Concat(pagos))
        {
            foreach (var movimiento in new[] { l.MovimientoId, l.Vuelta }.OfType<Guid>())
            {
                suyas[movimiento] = new RemesaDeMovimiento(l.Id, l.Numero);
            }
        }

        return suyas;
    }
}

internal sealed class RepositorioMovimientos : IRepositorioMovimientos, IConsultaTesoreria
{
    private readonly TesoreriaDbContext _contexto;

    public RepositorioMovimientos(TesoreriaDbContext contexto) => _contexto = contexto;

    public void Agregar(Movimiento movimiento) => _contexto.Movimientos.Add(movimiento);

    public Task<Movimiento?> ObtenerAsync(Guid id, CancellationToken ct = default) =>
        _contexto.Movimientos.FirstOrDefaultAsync(m => m.Id == id, ct);

    public async Task<IReadOnlyList<Movimiento>> DeCompensacionesAsync(IReadOnlyCollection<Guid> compensaciones, CancellationToken ct = default) =>
        await _contexto.Movimientos.Where(m => m.CompensacionId != null && compensaciones.Contains(m.CompensacionId.Value)).ToListAsync(ct).ConfigureAwait(false);

    public void Eliminar(Movimiento movimiento) => _contexto.Movimientos.Remove(movimiento);

    public async Task<decimal> SumaAsync(TipoDocumentoTesoreria tipo, Guid documentoId, CancellationToken ct = default)
    {
        var suma = await _contexto.Movimientos
            .Where(m => m.TipoDocumento == tipo && m.DocumentoId == documentoId)
            .SumAsync(m => (decimal?)m.Importe, ct).ConfigureAwait(false);
        return suma ?? 0m;
    }

    public async Task<decimal> SumaDivisaAsync(TipoDocumentoTesoreria tipo, Guid documentoId, CancellationToken ct = default) =>
        await _contexto.Movimientos
            .Where(m => m.TipoDocumento == tipo && m.DocumentoId == documentoId)
            .SumAsync(m => m.ImporteDivisa, ct).ConfigureAwait(false) ?? 0m;

    public async Task<IReadOnlyList<Movimiento>> ConDiferenciaCambioAsync(Guid empresaId, DateOnly? desde, DateOnly? hasta, CancellationToken ct = default) =>
        await _contexto.Movimientos.AsNoTracking()
            .Where(m => m.EmpresaId == empresaId && m.DiferenciaCambio != 0m && (desde == null || m.Fecha >= desde) && (hasta == null || m.Fecha <= hasta))
            .OrderByDescending(m => m.Fecha).ThenByDescending(m => m.CreadoEn)
            .ToListAsync(ct).ConfigureAwait(false);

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

    public async Task<decimal> TotalEnBancoAsync(TipoDocumentoTesoreria tipo, CancellationToken ct = default) =>
        await _contexto.Movimientos.Where(m => m.TipoDocumento == tipo && m.CompensacionId == null).SumAsync(m => (decimal?)(m.Importe + m.DiferenciaCambio), ct).ConfigureAwait(false) ?? 0m;

    public async Task<IReadOnlyList<MovimientoDto>> ListarPorPeriodoAsync(Guid empresaId, DateOnly desde, DateOnly hasta, CancellationToken ct = default)
    {
        var movimientos = await _contexto.Movimientos
            .Where(m => m.EmpresaId == empresaId && m.Fecha >= desde && m.Fecha <= hasta)
            .OrderBy(m => m.Fecha)
            .ToListAsync(ct).ConfigureAwait(false);
        return movimientos.Select(MovimientoDto.Desde).ToList();
    }

    public Task<IReadOnlyDictionary<Guid, decimal>> LiquidadoPorDocumentosAsync(TipoDocumentoTesoreria tipo, IReadOnlyCollection<Guid> documentoIds, CancellationToken ct = default) =>
        LiquidadoAsync(tipo, documentoIds, null, ct);

    public Task<IReadOnlyDictionary<Guid, decimal>> LiquidadoPorDocumentosAsync(TipoDocumentoTesoreria tipo, IReadOnlyCollection<Guid> documentoIds, DateOnly hasta, CancellationToken ct = default) =>
        LiquidadoAsync(tipo, documentoIds, hasta, ct);

    public async Task<IReadOnlyDictionary<Guid, decimal>> LiquidadoDivisaPorDocumentosAsync(TipoDocumentoTesoreria tipo, IReadOnlyCollection<Guid> documentoIds, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(documentoIds);
        return documentoIds.Count == 0 ? [] : await _contexto.Movimientos
            .Where(m => m.TipoDocumento == tipo && m.ImporteDivisa != null && documentoIds.Contains(m.DocumentoId))
            .GroupBy(m => m.DocumentoId)
            .Select(g => new { g.Key, Suma = g.Sum(m => m.ImporteDivisa!.Value) })
            .ToDictionaryAsync(f => f.Key, f => f.Suma, ct).ConfigureAwait(false);
    }

    public async Task<IReadOnlyDictionary<Guid, PagadoPorPlazo>> AsignadoPorVencimientoAsync(TipoDocumentoTesoreria tipo, IReadOnlyCollection<Guid> documentoIds, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(documentoIds);
        if (documentoIds.Count == 0)
        {
            return new Dictionary<Guid, PagadoPorPlazo>();
        }

        var filas = await _contexto.Movimientos.Where(m => m.TipoDocumento == tipo && m.NumeroVencimiento != null && documentoIds.Contains(m.DocumentoId))
            .GroupBy(m => new { m.DocumentoId, Numero = m.NumeroVencimiento!.Value })
            .Select(g => new { g.Key.DocumentoId, g.Key.Numero, Euros = g.Sum(m => m.Importe), EnDivisa = g.Sum(m => m.ImporteDivisa) ?? 0m })
            .ToListAsync(ct).ConfigureAwait(false);
        return filas.GroupBy(f => f.DocumentoId).ToDictionary(g => g.Key, g => new PagadoPorPlazo(g.ToDictionary(f => f.Numero, f => f.Euros), g.ToDictionary(f => f.Numero, f => f.EnDivisa)));
    }

    private async Task<IReadOnlyDictionary<Guid, decimal>> LiquidadoAsync(TipoDocumentoTesoreria tipo, IReadOnlyCollection<Guid> documentoIds, DateOnly? hasta, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(documentoIds);
        if (documentoIds.Count == 0)
        {
            return new Dictionary<Guid, decimal>();
        }

        var consulta = _contexto.Movimientos.Where(m => m.TipoDocumento == tipo && documentoIds.Contains(m.DocumentoId));
        if (hasta is { } h)
        {
            consulta = consulta.Where(m => m.Fecha <= h);
        }

        var filas = await consulta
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
