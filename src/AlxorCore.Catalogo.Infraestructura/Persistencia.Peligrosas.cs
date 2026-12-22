using AlxorCore.Catalogo.Aplicacion;
using AlxorCore.Catalogo.Dominio;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace AlxorCore.Catalogo.Infraestructura;

internal sealed class ConfiguracionMercanciaPeligrosa : IEntityTypeConfiguration<MercanciaPeligrosa>
{
    public void Configure(EntityTypeBuilder<MercanciaPeligrosa> builder)
    {
        builder.ToTable("mercancia_peligrosa");
        builder.HasKey(m => m.Id);
        builder.Property(m => m.Id).HasColumnName("id").ValueGeneratedNever();
        builder.Property(m => m.GrupoId).HasColumnName("grupo_id").IsRequired();
        builder.Property(m => m.NumeroOnu).HasColumnName("numero_onu").HasMaxLength(4).IsRequired();
        builder.Property(m => m.Designacion).HasColumnName("designacion").HasMaxLength(MercanciaPeligrosa.LongitudMaximaDesignacion).IsRequired();
        builder.Property(m => m.Clase).HasColumnName("clase").HasMaxLength(5).IsRequired();
        builder.Property(m => m.CodigoClasificacion).HasColumnName("codigo_clasificacion").HasMaxLength(MercanciaPeligrosa.LongitudMaximaCorta);
        builder.Property(m => m.GrupoEmbalaje).HasColumnName("grupo_embalaje").HasMaxLength(3).HasConversion<string>();
        builder.Property(m => m.Etiquetas).HasColumnName("etiquetas").HasMaxLength(MercanciaPeligrosa.LongitudMaximaCorta).IsRequired();
        builder.Property(m => m.CategoriaTransporte).HasColumnName("categoria_transporte");
        builder.Property(m => m.CodigoTunel).HasColumnName("codigo_tunel").HasMaxLength(10);
        builder.Property(m => m.CantidadLimitada).HasColumnName("cantidad_limitada").HasMaxLength(MercanciaPeligrosa.LongitudMaximaCorta);
        builder.Property(m => m.DisposicionesEspeciales).HasColumnName("disposiciones_especiales").HasMaxLength(MercanciaPeligrosa.LongitudMaximaDisposiciones);
        builder.Property(m => m.NumeroPeligro).HasColumnName("numero_peligro").HasMaxLength(5);
        builder.Property(m => m.Medida).HasColumnName("medida").HasMaxLength(10).HasConversion<string>().IsRequired();
        builder.Property(m => m.Observaciones).HasColumnName("observaciones").HasMaxLength(MercanciaPeligrosa.LongitudMaximaObservaciones);
        builder.Property(m => m.Activa).HasColumnName("activa").IsRequired();
        builder.Property(m => m.Busqueda).HasColumnName("busqueda").HasMaxLength(MercanciaPeligrosa.LongitudMaximaBusqueda).IsRequired();
        builder.Property(m => m.CreadoEn).HasColumnName("creado_en").IsRequired();
        builder.Property(m => m.ActualizadoEn).HasColumnName("actualizado_en").IsRequired();
        builder.HasIndex(m => new { m.GrupoId, m.Busqueda }).IsUnique().HasDatabaseName("ux_mercancia_peligrosa_grupo_busqueda");
        builder.Ignore(m => m.EventosDominio);
    }
}

internal sealed class RepositorioPeligrosas : IRepositorioPeligrosas
{
    private readonly CatalogoDbContext _contexto;

    public RepositorioPeligrosas(CatalogoDbContext contexto) => _contexto = contexto;

    public async Task<(int Total, IReadOnlyList<MercanciaPeligrosa> Mercancias)> BuscarAsync(string? texto, bool soloEnUso, bool soloActivas, int maximo, CancellationToken ct = default)
    {
        IQueryable<MercanciaPeligrosa> consulta = _contexto.MercanciasPeligrosas;
        if (soloEnUso)
        {
            consulta = consulta.Where(m => _contexto.Productos.Any(p => p.MercanciaPeligrosaId == m.Id));
        }

        if (soloActivas)
        {
            consulta = consulta.Where(m => m.Activa);
        }

        // «UN 1263 II» busca lo mismo que «1263 II»; las palabras, al principio de las de la designación.
        foreach (var palabra in CodigoMercancia.PalabrasABuscar(texto).Where(p => p is not ("un" or "onu" or "ge")).Select(p => " " + p))
        {
            consulta = consulta.Where(m => (" " + m.Busqueda).Contains(palabra));
        }

        var total = await consulta.CountAsync(ct).ConfigureAwait(false);
        return (total, await consulta.OrderBy(m => m.NumeroOnu).ThenBy(m => m.GrupoEmbalaje).ThenBy(m => m.Busqueda).Take(maximo).ToListAsync(ct).ConfigureAwait(false));
    }

    public Task<int> ContarAsync(CancellationToken ct = default) => _contexto.MercanciasPeligrosas.CountAsync(ct);

    public async Task<IReadOnlyList<MercanciaPeligrosa>> ListarAsync(CancellationToken ct = default) => await _contexto.MercanciasPeligrosas.ToListAsync(ct).ConfigureAwait(false);

    public async Task<IReadOnlyList<MercanciaPeligrosa>> PorIdsAsync(IReadOnlyCollection<Guid> ids, CancellationToken ct = default) =>
        ids.Count == 0 ? [] : await _contexto.MercanciasPeligrosas.Where(m => ids.Contains(m.Id)).ToListAsync(ct).ConfigureAwait(false);

    public async Task<IReadOnlyList<MercanciaPeligrosa>> PorOnuAsync(string numeroOnu, CancellationToken ct = default) =>
        await _contexto.MercanciasPeligrosas.Where(m => m.NumeroOnu == numeroOnu && m.Activa).ToListAsync(ct).ConfigureAwait(false);

    public Task<MercanciaPeligrosa?> ObtenerAsync(Guid id, CancellationToken ct = default) => _contexto.MercanciasPeligrosas.SingleOrDefaultAsync(m => m.Id == id, ct);

    public Task<bool> ExisteAsync(string busqueda, Guid salvo, CancellationToken ct = default) => _contexto.MercanciasPeligrosas.AnyAsync(m => m.Busqueda == busqueda && m.Id != salvo, ct);

    public void Agregar(MercanciaPeligrosa mercancia) => _contexto.MercanciasPeligrosas.Add(mercancia);

    public void Eliminar(MercanciaPeligrosa mercancia) => _contexto.MercanciasPeligrosas.Remove(mercancia);

    public async Task<IReadOnlyDictionary<Guid, int>> UsosAsync(CancellationToken ct = default) =>
        await _contexto.Productos.Where(p => p.MercanciaPeligrosaId != null).GroupBy(p => p.MercanciaPeligrosaId!.Value)
            .Select(g => new { g.Key, Cuantos = g.Count() }).ToDictionaryAsync(g => g.Key, g => g.Cuantos, ct).ConfigureAwait(false);

    // Una plantilla no se transporta: lo hacen sus variantes.
    public async Task<IReadOnlyList<FilaArticuloPeligroso>> ArticulosAsync(Guid? mercanciaId, CancellationToken ct = default) =>
        await _contexto.Productos.Where(p => mercanciaId == null ? p.MercanciaPeligrosaId != null && p.Activo && !p.EsPlantilla : p.MercanciaPeligrosaId == mercanciaId)
            .OrderBy(p => p.Nombre).ThenBy(p => p.Id)
            .Select(p => new FilaArticuloPeligroso(p.Id, p.Referencia, p.Nombre, p.Familia, p.Activo, p.MercanciaPeligrosaId!.Value, p.AdrNombreTecnico, p.AdrRegimen, p.AdrCantidad, p.AdrContaminante, p.Unidad, p.PesoNeto))
            .ToListAsync(ct).ConfigureAwait(false);
}
