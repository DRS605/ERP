using AlxorCore.Contabilidad.Aplicacion.Plastico;
using AlxorCore.Contabilidad.Dominio.Plastico;
using AlxorCore.Persistencia;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace AlxorCore.Contabilidad.Infraestructura;

internal sealed class ConfiguracionConfiguracionPlastico : IEntityTypeConfiguration<ConfiguracionPlastico>
{
    public void Configure(EntityTypeBuilder<ConfiguracionPlastico> builder)
    {
        builder.ToTable("configuracion_plastico");
        builder.HasKey(c => c.Id);
        builder.Property(c => c.Id).HasColumnName("id").ValueGeneratedNever();
        builder.Property(c => c.EmpresaId).HasColumnName("empresa_id").IsRequired();
        builder.Property(c => c.CipFabricante).HasColumnName("cip_fabricante").HasMaxLength(13);
        builder.Property(c => c.CipAdquirente).HasColumnName("cip_adquirente").HasMaxLength(13);
        builder.Property(c => c.Mensual).HasColumnName("mensual").IsRequired();
        builder.Property(c => c.ContactoNombre).HasColumnName("contacto_nombre").HasMaxLength(ConfiguracionPlastico.LongitudMaximaContacto);
        builder.Property(c => c.ContactoTelefono).HasColumnName("contacto_telefono").HasMaxLength(30);
        builder.Property(c => c.ContactoEmail).HasColumnName("contacto_email").HasMaxLength(254);
        builder.HasIndex(c => c.EmpresaId).IsUnique().HasDatabaseName("ux_configuracion_plastico_empresa");
        builder.Ignore(c => c.EventosDominio);
    }
}

internal sealed class ConfiguracionApuntePlastico : IEntityTypeConfiguration<ApuntePlastico>
{
    public void Configure(EntityTypeBuilder<ApuntePlastico> builder)
    {
        builder.ToTable("apunte_plastico");
        builder.HasKey(a => a.Id);
        builder.Property(a => a.Id).HasColumnName("id").ValueGeneratedNever();
        builder.Property(a => a.EmpresaId).HasColumnName("empresa_id").IsRequired();
        builder.Property(a => a.Actividad).HasColumnName("actividad").HasMaxLength(15).HasConversion<string>().IsRequired();
        builder.Property(a => a.Concepto).HasColumnName("concepto").HasMaxLength(20).HasConversion<string>().IsRequired();
        builder.Property(a => a.Fecha).HasColumnName("fecha").IsRequired();
        builder.Property(a => a.Clave).HasColumnName("clave").HasMaxLength(15).HasConversion<string>().IsRequired();
        builder.Property(a => a.ProductoId).HasColumnName("producto_id");
        builder.Property(a => a.Articulo).HasColumnName("articulo").HasMaxLength(ApuntePlastico.LongitudMaximaArticulo).IsRequired();
        builder.Property(a => a.Kg).HasColumnName("kg").HasColumnType("numeric(14,3)").IsRequired();
        builder.Property(a => a.KgNoReciclado).HasColumnName("kg_no_reciclado").HasColumnType("numeric(14,3)").IsRequired();
        builder.Property(a => a.Regimen).HasColumnName("regimen").HasMaxLength(30).HasConversion<string>().IsRequired();
        builder.Property(a => a.Justificante).HasColumnName("justificante").HasMaxLength(ApuntePlastico.LongitudMaximaJustificante).IsRequired();
        builder.Property(a => a.Tercero).HasColumnName("tercero").HasMaxLength(ApuntePlastico.LongitudMaximaTercero);
        builder.Property(a => a.Nif).HasColumnName("nif").HasMaxLength(ApuntePlastico.LongitudMaximaNif);
        builder.Property(a => a.DocumentoId).HasColumnName("documento_id");
        builder.Property(a => a.Motivo).HasColumnName("motivo").HasMaxLength(1);
        builder.Property(a => a.CreadoEn).HasColumnName("creado_en").IsRequired();
        builder.HasIndex(a => new { a.EmpresaId, a.Actividad, a.Fecha }).HasDatabaseName("ix_apunte_plastico_fecha");

        // Sobre un documento se decide una vez por artículo.
        builder.HasIndex(a => new { a.EmpresaId, a.Actividad, a.DocumentoId, a.ProductoId }).IsUnique().HasFilter("documento_id IS NOT NULL").HasDatabaseName("ux_apunte_plastico_documento");
        builder.Ignore(a => a.EventosDominio);
    }
}

internal sealed class ConfiguracionLiquidacionPlastico : IEntityTypeConfiguration<LiquidacionPlastico>
{
    public void Configure(EntityTypeBuilder<LiquidacionPlastico> builder)
    {
        builder.ToTable("liquidacion_plastico");
        builder.HasKey(l => l.Id);
        builder.Property(l => l.Id).HasColumnName("id").ValueGeneratedNever();
        builder.Property(l => l.EmpresaId).HasColumnName("empresa_id").IsRequired();
        builder.Property(l => l.Actividad).HasColumnName("actividad").HasMaxLength(15).HasConversion<string>().IsRequired();
        builder.Property(l => l.Ejercicio).HasColumnName("ejercicio").IsRequired();
        builder.Property(l => l.Periodo).HasColumnName("periodo").HasMaxLength(2).IsRequired();
        builder.Property(l => l.Desde).HasColumnName("desde").IsRequired();
        builder.Property(l => l.Hasta).HasColumnName("hasta").IsRequired();
        builder.Property(l => l.Cip).HasColumnName("cip").HasMaxLength(13).IsRequired();
        builder.Property(l => l.Kg).HasColumnName("kg").HasColumnType("numeric(14,3)").IsRequired();
        builder.Property(l => l.KgNoReciclado).HasColumnName("kg_no_reciclado").HasColumnType("numeric(14,3)").IsRequired();
        builder.Property(l => l.Tipo).HasColumnName("tipo").HasColumnType("numeric(6,4)").IsRequired();
        builder.Property(l => l.Cuota).HasColumnName("cuota").HasColumnType("numeric(14,2)").IsRequired();
        builder.Property(l => l.Deduccion).HasColumnName("deduccion").HasColumnType("numeric(14,2)").IsRequired();
        builder.Property(l => l.Compensacion).HasColumnName("compensacion").HasColumnType("numeric(14,2)").IsRequired();
        builder.Property(l => l.Resultado).HasColumnName("resultado").HasColumnType("numeric(14,2)").IsRequired();
        builder.Property(l => l.Destino).HasColumnName("destino").HasMaxLength(12).HasConversion<string>().IsRequired();
        builder.Property(l => l.Fecha).HasColumnName("fecha").IsRequired();
        builder.Property(l => l.Justificante).HasColumnName("justificante").HasMaxLength(LiquidacionPlastico.LongitudMaximaJustificante);
        builder.Property(l => l.Nrc).HasColumnName("nrc").HasMaxLength(LiquidacionPlastico.LongitudMaximaJustificante);
        builder.Property(l => l.Iban).HasColumnName("iban").HasMaxLength(34);
        builder.Property(l => l.Libro).HasColumnName("libro").HasColumnType("jsonb").IsRequired()
            .HasConversion(ConversionJson.Lista<AsientoPlastico>(), ConversionJson.ComparadorLista<AsientoPlastico>());
        builder.Property(l => l.Compensaciones).HasColumnName("compensaciones").HasColumnType("jsonb").IsRequired()
            .HasConversion(ConversionJson.Lista<CompensacionPlastico>(), ConversionJson.ComparadorLista<CompensacionPlastico>());
        builder.Property(l => l.Estado).HasColumnName("estado").HasMaxLength(12).HasConversion<string>().IsRequired();
        builder.Property(l => l.AsientoId).HasColumnName("asiento_id");
        builder.Property(l => l.AsientoNumero).HasColumnName("asiento_numero");
        builder.Property(l => l.FechaPago).HasColumnName("fecha_pago");
        builder.Property(l => l.PagoId).HasColumnName("pago_id");
        builder.Property(l => l.PagoNumero).HasColumnName("pago_numero");
        builder.Property(l => l.CreadoEn).HasColumnName("creado_en").IsRequired();

        // Una sola presentada por periodo: dos personas a la vez no pueden duplicarla ni su asiento.
        builder.HasIndex(l => new { l.EmpresaId, l.Actividad, l.Ejercicio, l.Periodo }).IsUnique().HasFilter("estado = 'Presentada'").HasDatabaseName("ux_liquidacion_plastico_periodo");
        builder.Ignore(l => l.SePaga);
        builder.Ignore(l => l.EventosDominio);
    }
}

internal sealed class RepositorioPlastico : IRepositorioPlastico
{
    // Lo que queda a favor se puede usar en los cuatro años siguientes al periodo (art. 80.3 de la Ley 7/2022).
    private const int AniosParaCompensar = 4;

    private readonly ContabilidadDbContext _contexto;

    public RepositorioPlastico(ContabilidadDbContext contexto) => _contexto = contexto;

    public Task<ConfiguracionPlastico?> ConfiguracionAsync(Guid empresaId, CancellationToken ct = default) =>
        _contexto.ConfiguracionesPlastico.SingleOrDefaultAsync(c => c.EmpresaId == empresaId, ct);

    public void Agregar(ConfiguracionPlastico configuracion) => _contexto.ConfiguracionesPlastico.Add(configuracion);

    public async Task<IReadOnlyList<ApuntePlastico>> ApuntesAsync(Guid empresaId, ActividadPlastico actividad, DateOnly hasta, CancellationToken ct = default) =>
        await _contexto.ApuntesPlastico.AsNoTracking().Where(a => a.EmpresaId == empresaId && a.Actividad == actividad && a.Fecha <= hasta)
            .OrderBy(a => a.Fecha).ThenBy(a => a.CreadoEn).ToListAsync(ct).ConfigureAwait(false);

    public Task<ApuntePlastico?> ApunteAsync(Guid empresaId, Guid id, CancellationToken ct = default) =>
        _contexto.ApuntesPlastico.SingleOrDefaultAsync(a => a.EmpresaId == empresaId && a.Id == id, ct);

    public void Agregar(ApuntePlastico apunte) => _contexto.ApuntesPlastico.Add(apunte);

    public void Quitar(ApuntePlastico apunte) => _contexto.ApuntesPlastico.Remove(apunte);

    public void Agregar(LiquidacionPlastico liquidacion) => _contexto.LiquidacionesPlastico.Add(liquidacion);

    public Task<LiquidacionPlastico?> LiquidacionAsync(Guid empresaId, Guid id, CancellationToken ct = default) =>
        _contexto.LiquidacionesPlastico.SingleOrDefaultAsync(l => l.EmpresaId == empresaId && l.Id == id, ct);

    public async Task<IReadOnlyList<LiquidacionPlasticoDto>> LiquidacionesAsync(Guid empresaId, ActividadPlastico actividad, bool conAnuladas = false, CancellationToken ct = default)
    {
        // Sin el libro, que puede ser largo y aquí no se usa.
        var filas = await _contexto.LiquidacionesPlastico.AsNoTracking().Where(l => l.EmpresaId == empresaId && l.Actividad == actividad)
            .Where(l => conAnuladas || l.Estado == EstadoLiquidacionPlastico.Presentada)
            .OrderBy(l => l.Desde).ThenBy(l => l.CreadoEn)
            .Select(l => new LiquidacionPlasticoDto(l.Id, l.Actividad, l.Ejercicio, l.Periodo, l.Desde, l.Hasta, l.Cip, l.Fecha, l.Kg, l.KgNoReciclado, l.Tipo, l.Cuota, l.Deduccion,
                l.Compensacion, l.Resultado, l.Destino, l.Justificante, l.Nrc, l.Iban, l.Estado, l.AsientoId, l.AsientoNumero, l.FechaPago, l.PagoNumero, 0m, null, l.Compensaciones))
            .ToListAsync(ct).ConfigureAwait(false);
        var usado = filas.Where(l => l.Estado == EstadoLiquidacionPlastico.Presentada).SelectMany(l => l.Compensaciones).GroupBy(c => c.LiquidacionId)
            .ToDictionary(g => g.Key, g => g.Sum(c => c.Importe));
        return filas.ConvertAll(l => l is { Estado: EstadoLiquidacionPlastico.Presentada, Destino: DestinoPlastico.Compensar }
            ? l with { AFavor = -l.Resultado - usado.GetValueOrDefault(l.Id), Caduca = l.Hasta.AddYears(AniosParaCompensar) }
            : l);
    }
}
