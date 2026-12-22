using AlxorCore.Catalogo.Aplicacion;
using AlxorCore.Catalogo.Dominio;
using AlxorCore.Nucleo.Comun;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace AlxorCore.Catalogo.Infraestructura;

internal sealed class ConfiguracionMarca : IEntityTypeConfiguration<Marca>
{
    public void Configure(EntityTypeBuilder<Marca> builder)
    {
        builder.ToTable("marca");
        builder.HasKey(m => m.Id);
        builder.Property(m => m.Id).HasColumnName("id").ValueGeneratedNever();
        builder.Property(m => m.GrupoId).HasColumnName("grupo_id").IsRequired();
        builder.Property(m => m.Nombre).HasColumnName("nombre").HasMaxLength(Marca.LongitudMaximaNombre).IsRequired();
        builder.Property(m => m.Clave).HasColumnName("clave").HasMaxLength(Marca.LongitudMaximaNombre).IsRequired();
        builder.Property(m => m.Sinonimos).HasColumnName("sinonimos").HasMaxLength(NombresConSinonimos.LongitudMaximaSinonimos);
        builder.Property(m => m.FabricanteId).HasColumnName("fabricante_id");
        builder.Property(m => m.Propia).HasColumnName("propia").IsRequired();
        builder.Property(m => m.Web).HasColumnName("web").HasMaxLength(PaginaWeb.LongitudMaxima);
        builder.Property(m => m.Observaciones).HasColumnName("observaciones").HasMaxLength(Marca.LongitudMaximaObservaciones);
        builder.Property(m => m.Activa).HasColumnName("activa").IsRequired();
        builder.Property(m => m.CreadoEn).HasColumnName("creado_en").IsRequired();
        builder.Property(m => m.ActualizadoEn).HasColumnName("actualizado_en").IsRequired();
        builder.HasIndex(m => new { m.GrupoId, m.Clave }).IsUnique().HasDatabaseName("ux_marca_grupo_clave");
        builder.HasOne<Fabricante>().WithMany().HasForeignKey(m => m.FabricanteId).OnDelete(DeleteBehavior.Restrict);
        builder.Ignore(m => m.EventosDominio);
    }
}

internal sealed class ConfiguracionFabricante : IEntityTypeConfiguration<Fabricante>
{
    public void Configure(EntityTypeBuilder<Fabricante> builder)
    {
        builder.ToTable("fabricante");
        builder.HasKey(f => f.Id);
        builder.Property(f => f.Id).HasColumnName("id").ValueGeneratedNever();
        builder.Property(f => f.GrupoId).HasColumnName("grupo_id").IsRequired();
        builder.Property(f => f.Nombre).HasColumnName("nombre").HasMaxLength(Fabricante.LongitudMaximaNombre).IsRequired();
        builder.Property(f => f.Clave).HasColumnName("clave").HasMaxLength(Fabricante.LongitudMaximaNombre).IsRequired();
        builder.Property(f => f.Sinonimos).HasColumnName("sinonimos").HasMaxLength(NombresConSinonimos.LongitudMaximaSinonimos);
        builder.Property(f => f.Nif).HasColumnName("nif").HasMaxLength(Fabricante.LongitudMaximaNif);
        builder.Property(f => f.Direccion).HasColumnName("direccion").HasMaxLength(Fabricante.LongitudMaximaDireccion);
        builder.Property(f => f.CodigoPostal).HasColumnName("codigo_postal").HasMaxLength(Fabricante.LongitudMaximaCodigoPostal);
        builder.Property(f => f.Poblacion).HasColumnName("poblacion").HasMaxLength(Fabricante.LongitudMaximaPoblacion);
        builder.Property(f => f.Provincia).HasColumnName("provincia").HasMaxLength(Fabricante.LongitudMaximaPoblacion);
        builder.Property(f => f.Pais).HasColumnName("pais").HasMaxLength(2);
        builder.Property(f => f.Telefono).HasColumnName("telefono").HasMaxLength(Telefono.LongitudMaxima);
        builder.Property(f => f.Email).HasColumnName("email").HasMaxLength(CorreoElectronico.LongitudMaxima);
        builder.Property(f => f.Web).HasColumnName("web").HasMaxLength(PaginaWeb.LongitudMaxima);
        builder.Property(f => f.ResponsableNombre).HasColumnName("responsable_nombre").HasMaxLength(Fabricante.LongitudMaximaNombre);
        builder.Property(f => f.ResponsableDireccion).HasColumnName("responsable_direccion").HasMaxLength(Fabricante.LongitudMaximaDireccion);
        builder.Property(f => f.ResponsableEmail).HasColumnName("responsable_email").HasMaxLength(CorreoElectronico.LongitudMaxima);
        builder.Property(f => f.Observaciones).HasColumnName("observaciones").HasMaxLength(Fabricante.LongitudMaximaObservaciones);
        builder.Property(f => f.Activo).HasColumnName("activo").IsRequired();
        builder.Property(f => f.CreadoEn).HasColumnName("creado_en").IsRequired();
        builder.Property(f => f.ActualizadoEn).HasColumnName("actualizado_en").IsRequired();
        builder.HasIndex(f => new { f.GrupoId, f.Clave }).IsUnique().HasDatabaseName("ux_fabricante_grupo_clave");
        builder.Ignore(f => f.DatosPendientes);
        builder.Ignore(f => f.FueraDeLaUe);
        builder.Ignore(f => f.EventosDominio);
    }
}

internal sealed class RepositorioMarcas : IRepositorioMarcas
{
    private readonly CatalogoDbContext _contexto;

    public RepositorioMarcas(CatalogoDbContext contexto) => _contexto = contexto;

    public async Task<IReadOnlyList<Marca>> MarcasAsync(CancellationToken ct = default) => await _contexto.Marcas.ToListAsync(ct).ConfigureAwait(false);

    public Task<Marca?> MarcaAsync(Guid id, CancellationToken ct = default) => _contexto.Marcas.SingleOrDefaultAsync(m => m.Id == id, ct);

    public void Agregar(Marca marca) => _contexto.Marcas.Add(marca);

    public void Eliminar(Marca marca) => _contexto.Marcas.Remove(marca);

    public async Task<IReadOnlyList<Fabricante>> FabricantesAsync(CancellationToken ct = default) => await _contexto.Fabricantes.ToListAsync(ct).ConfigureAwait(false);

    public Task<Fabricante?> FabricanteAsync(Guid id, CancellationToken ct = default) => _contexto.Fabricantes.SingleOrDefaultAsync(f => f.Id == id, ct);

    public void Agregar(Fabricante fabricante) => _contexto.Fabricantes.Add(fabricante);

    public void Eliminar(Fabricante fabricante) => _contexto.Fabricantes.Remove(fabricante);

    public async Task<Guid> InsertarSiFaltaAsync(Marca marca, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(marca);
        await _contexto.AbrirTransaccionAsync(ct).ConfigureAwait(false);
        await _contexto.Database.ExecuteSqlAsync($"""
            INSERT INTO catalogo.marca (id, grupo_id, nombre, clave, propia, activa, creado_en, actualizado_en)
            VALUES ({marca.Id}, {marca.GrupoId}, {marca.Nombre}, {marca.Clave}, {marca.Propia}, {marca.Activa}, {marca.CreadoEn}, {marca.ActualizadoEn})
            ON CONFLICT DO NOTHING
            """, ct).ConfigureAwait(false);
        return await _contexto.Marcas.Where(m => m.Clave == marca.Clave).Select(m => m.Id).SingleAsync(ct).ConfigureAwait(false);
    }

    public async Task<Guid> InsertarSiFaltaAsync(Fabricante fabricante, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(fabricante);
        await _contexto.AbrirTransaccionAsync(ct).ConfigureAwait(false);
        await _contexto.Database.ExecuteSqlAsync($"""
            INSERT INTO catalogo.fabricante (id, grupo_id, nombre, clave, activo, creado_en, actualizado_en)
            VALUES ({fabricante.Id}, {fabricante.GrupoId}, {fabricante.Nombre}, {fabricante.Clave}, {fabricante.Activo}, {fabricante.CreadoEn}, {fabricante.ActualizadoEn})
            ON CONFLICT DO NOTHING
            """, ct).ConfigureAwait(false);
        return await _contexto.Fabricantes.Where(f => f.Clave == fabricante.Clave).Select(f => f.Id).SingleAsync(ct).ConfigureAwait(false);
    }

    public async Task<IReadOnlyDictionary<Guid, int>> ArticulosPorMarcaAsync(CancellationToken ct = default) =>
        await _contexto.Productos.Where(p => p.MarcaId != null).GroupBy(p => p.MarcaId!.Value)
            .Select(g => new { g.Key, Articulos = g.Count() }).ToDictionaryAsync(g => g.Key, g => g.Articulos, ct).ConfigureAwait(false);

    public async Task<IReadOnlyDictionary<Guid, int>> ArticulosPorFabricanteAsync(CancellationToken ct = default) =>
        await _contexto.Productos.Where(p => p.FabricanteId != null).GroupBy(p => p.FabricanteId!.Value)
            .Select(g => new { g.Key, Articulos = g.Count() }).ToDictionaryAsync(g => g.Key, g => g.Articulos, ct).ConfigureAwait(false);

    public async Task<UsoMarcaDto> UsoAsync(Guid? marcaId, Guid? fabricanteId, int maximo, CancellationToken ct = default)
    {
        var suyos = _contexto.Productos.Where(p => marcaId != null ? p.MarcaId == marcaId : p.FabricanteId == fabricanteId);
        var total = await suyos.CountAsync(ct).ConfigureAwait(false);
        var articulos = await suyos.OrderBy(p => p.Nombre).ThenBy(p => p.Id).Take(maximo)
            .Select(p => new ArticuloDeMarcaDto(p.Id, p.Referencia, p.Nombre, p.Familia, p.Marca, p.Fabricante, p.Activo)).ToListAsync(ct).ConfigureAwait(false);
        return new UsoMarcaDto(total, articulos);
    }

    public async Task PasarMarcaAsync(Guid origen, Guid destino, string nombre, CancellationToken ct = default)
    {
        await _contexto.AbrirTransaccionAsync(ct).ConfigureAwait(false);
        await _contexto.Productos.Where(p => p.MarcaId == origen)
            .ExecuteUpdateAsync(u => u.SetProperty(p => p.MarcaId, destino).SetProperty(p => p.Marca, nombre), ct).ConfigureAwait(false);
    }

    public async Task PasarFabricanteAsync(Guid origen, Guid destino, string nombre, CancellationToken ct = default)
    {
        await _contexto.AbrirTransaccionAsync(ct).ConfigureAwait(false);
        await _contexto.Productos.Where(p => p.FabricanteId == origen)
            .ExecuteUpdateAsync(u => u.SetProperty(p => p.FabricanteId, destino).SetProperty(p => p.Fabricante, nombre), ct).ConfigureAwait(false);
    }
}
