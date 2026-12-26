using AlxorCore.Compras.Aplicacion;
using AlxorCore.Compras.Dominio;
using AlxorCore.Nucleo.Comun;
using AlxorCore.Persistencia;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace AlxorCore.Compras.Infraestructura;

internal sealed class ConfiguracionConceptoPorDefecto : IEntityTypeConfiguration<ConceptoPorDefecto>
{
    public void Configure(EntityTypeBuilder<ConceptoPorDefecto> builder)
    {
        builder.ToTable("concepto_defecto");
        builder.HasKey(c => c.Id);
        builder.Property(c => c.Id).HasColumnName("id").ValueGeneratedNever();
        builder.Property(c => c.EmpresaId).HasColumnName("empresa_id").IsRequired();
        builder.Property(c => c.Concepto).HasColumnName("concepto").HasMaxLength(DatosCargo.LongitudConcepto).IsRequired();
        builder.Property(c => c.ConceptoEnIdiomas).HasColumnName("concepto_idiomas").HasColumnType("jsonb").IsRequired().HasDefaultValueSql("'{}'::jsonb")
            .HasConversion(ConversionJson.Textos(), ConversionJson.ComparadorTextos());
        builder.Property(c => c.Valor).HasColumnName("valor").HasColumnType("numeric(14,4)").IsRequired();
        builder.Property(c => c.CodigoIva).HasColumnName("codigo_iva").HasMaxLength(Impuesto.LongitudMaximaCodigo);
        builder.Property(c => c.Calculo).HasColumnName("calculo").HasMaxLength(20).HasConversion<string>().IsRequired();
        builder.Property(c => c.EsAbono).HasColumnName("es_abono").IsRequired();
        builder.Property(c => c.Destino).HasColumnName("destino").HasMaxLength(20).HasConversion<string>().IsRequired();
        builder.Property(c => c.Reparto).HasColumnName("reparto").HasMaxLength(20).HasConversion<string>().IsRequired();
        builder.Property(c => c.Base).HasColumnName("base").HasMaxLength(20).HasConversion<string>().IsRequired();
        builder.Property(c => c.CuentaContable).HasColumnName("cuenta_contable").HasMaxLength(DetalleCargo.LongitudMaximaCuenta);
        builder.Property(c => c.AcreedorId).HasColumnName("acreedor_id");
        builder.Property(c => c.AcreedorNombre).HasColumnName("acreedor_nombre").HasMaxLength(AcreedorCargo.LongitudMaximaNombre);
        builder.Property(c => c.EnCoste).HasColumnName("en_coste").IsRequired();
        builder.Property(c => c.Activo).HasColumnName("activo").IsRequired();
        builder.Property(c => c.Orden).HasColumnName("orden").IsRequired();
        builder.Property(c => c.Ambito).HasColumnName("ambito").HasMaxLength(20).HasConversion<string>().IsRequired();
        builder.Property(c => c.TipoProveedorDestino).HasColumnName("tipo_proveedor_destino").HasMaxLength(AlcanceConceptoCompra.LongitudTipo);
        builder.Property(c => c.ProveedorDestinoId).HasColumnName("proveedor_destino_id");
        builder.Property(c => c.ProductoId).HasColumnName("producto_id");
        builder.Property(c => c.FamiliaId).HasColumnName("familia_id");
        builder.Ignore(c => c.Articulos);
        builder.Property(c => c.CreadoEn).HasColumnName("creado_en").IsRequired();
        builder.Property(c => c.ActualizadoEn).HasColumnName("actualizado_en").IsRequired();
        builder.HasIndex(c => new { c.EmpresaId, c.Orden }).HasDatabaseName("ix_concepto_defecto_empresa");
        builder.Ignore(c => c.EventosDominio);
    }
}

internal sealed class RepositorioConceptosPorDefecto : IRepositorioConceptosPorDefecto
{
    private readonly ComprasDbContext _contexto;

    public RepositorioConceptosPorDefecto(ComprasDbContext contexto) => _contexto = contexto;

    public void Agregar(ConceptoPorDefecto concepto) => _contexto.ConceptosPorDefecto.Add(concepto);

    public void Eliminar(ConceptoPorDefecto concepto) => _contexto.ConceptosPorDefecto.Remove(concepto);

    public Task<ConceptoPorDefecto?> ObtenerAsync(Guid empresaId, Guid id, CancellationToken ct = default) =>
        _contexto.ConceptosPorDefecto.SingleOrDefaultAsync(c => c.Id == id && c.EmpresaId == empresaId, ct);

    public async Task<IReadOnlyList<ConceptoPorDefecto>> ListarAsync(Guid empresaId, CancellationToken ct = default) =>
        await _contexto.ConceptosPorDefecto.AsNoTracking().Where(c => c.EmpresaId == empresaId).OrderBy(c => c.Orden).ThenBy(c => c.Concepto).ToListAsync(ct).ConfigureAwait(false);
}

/// <summary>Lo que los conceptos de los pedidos y los albaranes de compra le dejan a pagar a otro proveedor, por cada albarán.</summary>
internal sealed class ConsultaConceptosDeTerceros : IConsultaConceptosDeTerceros
{
    private readonly ComprasDbContext _contexto;

    public ConsultaConceptosDeTerceros(ComprasDbContext contexto) => _contexto = contexto;

    public async Task<IReadOnlyList<ConceptoDeTercero>> ListarAsync(Guid empresaId, DateOnly desde, DateOnly hasta, Guid? acreedorId, CancellationToken ct = default)
    {
        var pedidos = await _contexto.Pedidos.AsNoTracking().AsSplitQuery()
            .Where(p => p.EmpresaId == empresaId && p.Conceptos.Any(c => c.AcreedorId != null && (acreedorId == null || c.AcreedorId == acreedorId))
                && _contexto.Albaranes.Any(a => a.Fecha >= desde && a.Fecha <= hasta && a.Lineas.Any(l => l.PedidoId == p.Id)))
            .ToListAsync(ct).ConfigureAwait(false);

        // Todas las recepciones de esos pedidos, también las de otros días: el importe se reparte entre ellas al céntimo.
        var ids = pedidos.ConvertAll(p => p.Id);
        var recepciones = pedidos.Count == 0 ? []
            : await _contexto.Albaranes.AsNoTracking().AsSplitQuery().Where(a => a.EmpresaId == empresaId && a.Lineas.Any(l => l.PedidoId != null && ids.Contains(l.PedidoId.Value))).ToListAsync(ct).ConfigureAwait(false);
        var conLosSuyos = await _contexto.Albaranes.AsNoTracking().AsSplitQuery()
            .Where(a => a.EmpresaId == empresaId && a.Fecha >= desde && a.Fecha <= hasta && a.Conceptos.Any(c => c.AcreedorId != null && (acreedorId == null || c.AcreedorId == acreedorId)))
            .ToListAsync(ct).ConfigureAwait(false);
        return pedidos.SelectMany(p => ConceptosDeTerceros.De(p, recepciones.Where(a => a.PedidoIds.Contains(p.Id)))).Concat(conLosSuyos.SelectMany(ConceptosDeTerceros.De)).Where(c => c.Fecha >= desde && c.Fecha <= hasta && (acreedorId is null || c.Acreedor.Id == acreedorId)).ToList();
    }
}
