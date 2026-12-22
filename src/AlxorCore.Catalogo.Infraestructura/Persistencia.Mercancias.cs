using AlxorCore.Catalogo.Aplicacion;
using AlxorCore.Catalogo.Dominio;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace AlxorCore.Catalogo.Infraestructura;

internal sealed class ConfiguracionCodigoMercancia : IEntityTypeConfiguration<CodigoMercancia>
{
    public void Configure(EntityTypeBuilder<CodigoMercancia> builder)
    {
        builder.ToTable("codigo_mercancia");
        builder.HasKey(c => c.Id);
        builder.Property(c => c.Id).HasColumnName("id").ValueGeneratedNever();
        builder.Property(c => c.GrupoId).HasColumnName("grupo_id").IsRequired();
        builder.Property(c => c.Codigo).HasColumnName("codigo").HasMaxLength(10).IsRequired();
        builder.Property(c => c.Descripcion).HasColumnName("descripcion").HasMaxLength(CodigoMercancia.LongitudMaximaDescripcion);
        builder.Property(c => c.UnidadSuplementaria).HasColumnName("unidad_suplementaria").HasMaxLength(CodigoMercancia.LongitudMaximaUnidad);
        builder.Property(c => c.VigenteHasta).HasColumnName("vigente_hasta");
        builder.Property(c => c.Observaciones).HasColumnName("observaciones").HasMaxLength(CodigoMercancia.LongitudMaximaObservaciones);
        builder.Property(c => c.Busqueda).HasColumnName("busqueda").HasMaxLength(CodigoMercancia.LongitudMaximaDescripcion + 20).IsRequired();
        builder.Property(c => c.CreadoEn).HasColumnName("creado_en").IsRequired();
        builder.Property(c => c.ActualizadoEn).HasColumnName("actualizado_en").IsRequired();
        builder.HasIndex(c => new { c.GrupoId, c.Codigo }).IsUnique().HasDatabaseName("ux_codigo_mercancia_grupo_codigo");
        builder.Ignore(c => c.EventosDominio);
    }
}

internal sealed class RepositorioMercancias : IRepositorioMercancias
{
    private readonly CatalogoDbContext _contexto;

    public RepositorioMercancias(CatalogoDbContext contexto) => _contexto = contexto;

    public async Task<(int Total, IReadOnlyList<CodigoMercancia> Codigos)> BuscarAsync(string? texto, bool soloEnUso, int maximo, CancellationToken ct = default)
    {
        IQueryable<CodigoMercancia> consulta = _contexto.CodigosMercancia;
        if (soloEnUso)
        {
            consulta = consulta.Where(c => _contexto.Productos.Any(p => p.CodigoIntrastat == c.Codigo) || _contexto.Familias.Any(f => f.CodigoIntrastat == c.Codigo));
        }

        // «2002 90» busca los que empiezan por 200290; un texto, los que tienen palabras que empiezan como todas las suyas.
        if (CodigoMercancia.Limpiar(texto) is { } cifras && cifras.All(char.IsAsciiDigit))
        {
            consulta = consulta.Where(c => c.Codigo.StartsWith(cifras));
        }
        else
        {
            foreach (var palabra in CodigoMercancia.PalabrasABuscar(texto).Select(p => " " + p))
            {
                consulta = consulta.Where(c => (" " + c.Busqueda).Contains(palabra));
            }
        }

        var total = await consulta.CountAsync(ct).ConfigureAwait(false);
        return (total, await consulta.OrderBy(c => c.Codigo).Take(maximo).ToListAsync(ct).ConfigureAwait(false));
    }

    public Task<int> ContarAsync(CancellationToken ct = default) => _contexto.CodigosMercancia.CountAsync(ct);

    public async Task<IReadOnlyList<CodigoMercancia>> ListarAsync(CancellationToken ct = default) => await _contexto.CodigosMercancia.ToListAsync(ct).ConfigureAwait(false);

    public async Task<IReadOnlyList<CodigoMercancia>> PorCodigosAsync(IReadOnlyCollection<string> codigos, CancellationToken ct = default) =>
        codigos.Count == 0 ? [] : await _contexto.CodigosMercancia.Where(c => codigos.Contains(c.Codigo)).ToListAsync(ct).ConfigureAwait(false);

    public Task<CodigoMercancia?> ObtenerAsync(Guid id, CancellationToken ct = default) => _contexto.CodigosMercancia.SingleOrDefaultAsync(c => c.Id == id, ct);

    public void Agregar(CodigoMercancia codigo) => _contexto.CodigosMercancia.Add(codigo);

    public void Eliminar(CodigoMercancia codigo) => _contexto.CodigosMercancia.Remove(codigo);

    public async Task InsertarSiFaltaAsync(CodigoMercancia codigo, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(codigo);
        await _contexto.AbrirTransaccionAsync(ct).ConfigureAwait(false);
        await _contexto.Database.ExecuteSqlAsync($"""
            INSERT INTO catalogo.codigo_mercancia (id, grupo_id, codigo, descripcion, unidad_suplementaria, busqueda, creado_en, actualizado_en)
            VALUES ({codigo.Id}, {codigo.GrupoId}, {codigo.Codigo}, {codigo.Descripcion}, {codigo.UnidadSuplementaria}, {codigo.Busqueda}, {codigo.CreadoEn}, {codigo.ActualizadoEn})
            ON CONFLICT DO NOTHING
            """, ct).ConfigureAwait(false);
    }

    public async Task<IReadOnlyDictionary<string, (int Articulos, int Familias)>> UsosAsync(CancellationToken ct = default)
    {
        var articulos = await _contexto.Productos.Where(p => p.CodigoIntrastat != null).GroupBy(p => p.CodigoIntrastat!)
            .Select(g => new { g.Key, Cuantos = g.Count() }).ToListAsync(ct).ConfigureAwait(false);
        var usos = articulos.ToDictionary(g => g.Key, g => (Articulos: g.Cuantos, Familias: 0), StringComparer.Ordinal);
        foreach (var codigo in await _contexto.Familias.Where(f => f.CodigoIntrastat != null).Select(f => f.CodigoIntrastat!).ToListAsync(ct).ConfigureAwait(false))
        {
            var (deArticulos, deFamilias) = usos.GetValueOrDefault(codigo);
            usos[codigo] = (deArticulos, deFamilias + 1);
        }

        return usos;
    }

    public Task<IReadOnlyList<FilaArticuloMercancia>> ArticulosAsync(string codigo, CancellationToken ct = default) =>
        FilasAsync(_contexto.Productos.Where(p => p.CodigoIntrastat == codigo), ct);

    public Task<IReadOnlyList<FilaArticuloMercancia>> MercanciasAsync(CancellationToken ct = default) =>
        FilasAsync(_contexto.Productos.Where(p => p.Activo && p.Tipo == TipoProducto.Bien && (p.SeVende || p.SeCompra) && !p.EsPlantilla), ct);

    public async Task<IReadOnlyList<FamiliaMercanciaDto>> FamiliasAsync(string codigo, CancellationToken ct = default) =>
        await _contexto.Familias.Where(f => f.CodigoIntrastat == codigo).OrderBy(f => f.Nombre).Select(f => new FamiliaMercanciaDto(f.Id, f.Codigo, f.Nombre)).ToListAsync(ct).ConfigureAwait(false);

    public async Task PasarAsync(string origen, string destino, bool quitarFactor, CancellationToken ct = default)
    {
        await _contexto.AbrirTransaccionAsync(ct).ConfigureAwait(false);
        await _contexto.Productos.Where(p => p.CodigoIntrastat == origen)
            .ExecuteUpdateAsync(u => u.SetProperty(p => p.CodigoIntrastat, destino).SetProperty(p => p.FactorSuplementario, p => quitarFactor ? null : p.FactorSuplementario), ct).ConfigureAwait(false);
        await _contexto.Familias.Where(f => f.CodigoIntrastat == origen).ExecuteUpdateAsync(u => u.SetProperty(f => f.CodigoIntrastat, destino), ct).ConfigureAwait(false);
    }

    public async Task QuitarFactorAsync(IReadOnlyCollection<string> codigos, CancellationToken ct = default)
    {
        await _contexto.AbrirTransaccionAsync(ct).ConfigureAwait(false);
        await _contexto.Productos.Where(p => p.CodigoIntrastat != null && p.FactorSuplementario != null && codigos.Contains(p.CodigoIntrastat))
            .ExecuteUpdateAsync(u => u.SetProperty(p => p.FactorSuplementario, (decimal?)null), ct).ConfigureAwait(false);
    }

    private static async Task<IReadOnlyList<FilaArticuloMercancia>> FilasAsync(IQueryable<Producto> articulos, CancellationToken ct) =>
        await articulos.OrderBy(p => p.Nombre).ThenBy(p => p.Id)
            .Select(p => new FilaArticuloMercancia(p.Id, p.Referencia, p.Nombre, p.Familia, p.Activo, p.CodigoIntrastat, p.PesoNeto, p.PaisOrigen, p.Unidad, p.FactorSuplementario))
            .ToListAsync(ct).ConfigureAwait(false);
}
