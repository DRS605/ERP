using AlxorCore.Catalogo.Aplicacion;
using AlxorCore.Catalogo.Dominio;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace AlxorCore.Catalogo.Infraestructura;

internal sealed class ConfiguracionCaracteristica : IEntityTypeConfiguration<Caracteristica>
{
    public void Configure(EntityTypeBuilder<Caracteristica> builder)
    {
        builder.ToTable("caracteristica");
        builder.HasKey(c => c.Id);
        builder.Property(c => c.Id).HasColumnName("id");
        builder.Property(c => c.GrupoId).HasColumnName("grupo_id").IsRequired();
        // Único en el grupo sin distinguir mayúsculas: índice ux_caracteristica_grupo_nombre sobre lower(nombre), creado en la migración.
        builder.Property(c => c.Nombre).HasColumnName("nombre").HasMaxLength(Caracteristica.LongitudMaximaNombre).IsRequired();
        builder.Property(c => c.Tipo).HasColumnName("tipo").HasMaxLength(10).HasConversion<string>().IsRequired();
        builder.PrimitiveCollection(c => c.Valores).HasColumnName("valores");
        builder.Property(c => c.AdmiteValoresNuevos).HasColumnName("admite_valores_nuevos").IsRequired();
        builder.Property(c => c.Unidad).HasColumnName("unidad").HasMaxLength(Caracteristica.LongitudMaximaUnidad);
        builder.Property(c => c.Decimales).HasColumnName("decimales").IsRequired();
        builder.Property(c => c.Minimo).HasColumnName("minimo").HasColumnType("numeric(20,6)");
        builder.Property(c => c.Maximo).HasColumnName("maximo").HasColumnType("numeric(20,6)");
        builder.Property(c => c.Observaciones).HasColumnName("observaciones").HasMaxLength(Caracteristica.LongitudMaximaObservaciones);
        builder.Property(c => c.Activa).HasColumnName("activa").IsRequired();
        builder.Property(c => c.CreadoEn).HasColumnName("creado_en").IsRequired();
        builder.Property(c => c.ActualizadoEn).HasColumnName("actualizado_en").IsRequired();
        builder.Ignore(c => c.EventosDominio);
    }
}

internal sealed class ConfiguracionCaracteristicaArticulo : IEntityTypeConfiguration<CaracteristicaArticulo>
{
    public void Configure(EntityTypeBuilder<CaracteristicaArticulo> builder)
    {
        builder.ToTable("caracteristica_articulo");
        builder.HasKey(c => c.Id);
        builder.Property(c => c.Id).HasColumnName("id").ValueGeneratedNever();
        builder.Property(c => c.GrupoId).HasColumnName("grupo_id").IsRequired();
        builder.Property(c => c.ProductoId).HasColumnName("producto_id").IsRequired();
        builder.Property(c => c.CaracteristicaId).HasColumnName("caracteristica_id").IsRequired();
        builder.Property(c => c.Desde).HasColumnName("desde").IsRequired();
        builder.Property(c => c.Valor).HasColumnName("valor").HasMaxLength(Caracteristica.LongitudMaximaTexto);
        builder.Property(c => c.Numero).HasColumnName("numero").HasColumnType("numeric(20,6)");
        builder.Property(c => c.CreadoEn).HasColumnName("creado_en").IsRequired();
        builder.HasOne<Producto>().WithMany().HasForeignKey(c => c.ProductoId).OnDelete(DeleteBehavior.Cascade);
        builder.HasOne<Caracteristica>().WithMany().HasForeignKey(c => c.CaracteristicaId).OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(c => new { c.ProductoId, c.CaracteristicaId, c.Desde }).IsUnique().HasDatabaseName("ux_caracteristica_articulo_desde");
        builder.HasIndex(c => new { c.CaracteristicaId, c.Valor }).HasDatabaseName("ix_caracteristica_articulo_valor");
        builder.Ignore(c => c.EventosDominio);
    }
}

internal static class ConsultasCaracteristicas
{
    /// <summary>El valor que vale ese día en cada artículo: el último que ha empezado. Los que lo quitaron no salen.</summary>
    public static IQueryable<CaracteristicaArticulo> Vigentes(this CatalogoDbContext contexto, Guid caracteristicaId, DateOnly dia) =>
        contexto.CaracteristicasArticulo.Where(v => v.CaracteristicaId == caracteristicaId && v.Desde <= dia && v.Valor != null &&
            !contexto.CaracteristicasArticulo.Any(o => o.ProductoId == v.ProductoId && o.CaracteristicaId == caracteristicaId && o.Desde > v.Desde && o.Desde <= dia));

    public static IQueryable<Producto> ConCaracteristica(this IQueryable<Producto> productos, CatalogoDbContext contexto, FiltroCaracteristica filtro)
    {
        var id = filtro.CaracteristicaId;
        var vigentes = contexto.Vigentes(id, filtro.Dia);
        if (filtro.Valor is { } valor)
        {
            vigentes = vigentes.Where(v => v.Valor == valor);
            return productos.Where(p => vigentes.Any(v => v.ProductoId == p.Id) || p.Atributos.Any(a => a.CaracteristicaId == id && a.Valor == valor));
        }

        if (filtro.Contiene is { } contiene)
        {
            var patron = $"%{contiene}%";
            vigentes = vigentes.Where(v => EF.Functions.ILike(v.Valor!, patron));
        }

        if (filtro.Minimo is { } minimo)
        {
            vigentes = vigentes.Where(v => v.Numero >= minimo);
        }

        if (filtro.Maximo is { } maximo)
        {
            vigentes = vigentes.Where(v => v.Numero <= maximo);
        }

        // Las fechas se guardan como AAAA-MM-DD: en ese formato, el orden del texto es el del calendario.
        if (filtro.ValorMinimo is { } desde)
        {
            vigentes = vigentes.Where(v => string.Compare(v.Valor, desde) >= 0);
        }

        if (filtro.ValorMaximo is { } hasta)
        {
            vigentes = vigentes.Where(v => string.Compare(v.Valor, hasta) <= 0);
        }

        // Sin condiciones, vale tener cualquier valor; las variantes, el que las distingue. Los atributos solo son de listas.
        return filtro is { Contiene: null, Minimo: null, Maximo: null, ValorMinimo: null, ValorMaximo: null }
            ? productos.Where(p => vigentes.Any(v => v.ProductoId == p.Id) || p.Atributos.Any(a => a.CaracteristicaId == id))
            : productos.Where(p => vigentes.Any(v => v.ProductoId == p.Id));
    }
}

internal sealed class RepositorioCaracteristicas : IRepositorioCaracteristicas
{
    private readonly CatalogoDbContext _contexto;

    public RepositorioCaracteristicas(CatalogoDbContext contexto) => _contexto = contexto;

    public Task<Caracteristica?> ObtenerPorIdAsync(Guid id, CancellationToken ct = default) =>
        _contexto.Caracteristicas.SingleOrDefaultAsync(c => c.Id == id, ct);

    public async Task<IReadOnlyList<Caracteristica>> ListarAsync(Guid grupoId, CancellationToken ct = default) =>
        await _contexto.Caracteristicas.OrderBy(c => c.Nombre).ToListAsync(ct).ConfigureAwait(false);

    public void Agregar(Caracteristica c) => _contexto.Caracteristicas.Add(c);

    public void Eliminar(Caracteristica c) => _contexto.Caracteristicas.Remove(c);

    public async Task<IReadOnlyDictionary<Guid, int>> ArticulosPorCaracteristicaAsync(CancellationToken ct = default)
    {
        var propios = _contexto.CaracteristicasArticulo.Where(v => v.Valor != null).Select(v => new { v.CaracteristicaId, v.ProductoId });
        var deVariante = _contexto.Productos.SelectMany(p => p.Atributos.Where(a => a.CaracteristicaId != null).Select(a => new { CaracteristicaId = a.CaracteristicaId!.Value, ProductoId = p.Id }));
        return await propios.Union(deVariante).GroupBy(x => x.CaracteristicaId).Select(g => new { g.Key, Cuantos = g.Count() })
            .ToDictionaryAsync(g => g.Key, g => g.Cuantos, ct).ConfigureAwait(false);
    }

    public async Task<IReadOnlyList<UsoValorDto>> UsoDeValoresAsync(Guid caracteristicaId, CancellationToken ct = default)
    {
        var propios = _contexto.CaracteristicasArticulo.Where(v => v.CaracteristicaId == caracteristicaId && v.Valor != null).Select(v => new { Valor = v.Valor!, v.ProductoId });
        var deVariante = _contexto.Productos.SelectMany(p => p.Atributos.Where(a => a.CaracteristicaId == caracteristicaId).Select(a => new { a.Valor, ProductoId = p.Id }));
        var usos = await propios.Union(deVariante).GroupBy(x => x.Valor).Select(g => new { g.Key, Cuantos = g.Count() }).ToListAsync(ct).ConfigureAwait(false);
        return usos.OrderByDescending(u => u.Cuantos).ThenBy(u => u.Key, StringComparer.OrdinalIgnoreCase).Select(u => new UsoValorDto(u.Key, u.Cuantos)).ToList();
    }

    public async Task<IReadOnlyList<ArticuloConCaracteristicaDto>> ArticulosConValorAsync(Guid caracteristicaId, DateOnly dia, CancellationToken ct = default)
    {
        var propios = await _contexto.Vigentes(caracteristicaId, dia)
            .Join(_contexto.Productos, v => v.ProductoId, p => p.Id, (v, p) => new ArticuloConCaracteristicaDto(p.Id, p.Referencia, p.Nombre, p.Activo, v.Valor!, v.Valor!, v.Numero, v.Desde))
            .ToListAsync(ct).ConfigureAwait(false);
        var variantes = await _contexto.Productos
            .SelectMany(p => p.Atributos.Where(a => a.CaracteristicaId == caracteristicaId)
                .Select(a => new ArticuloConCaracteristicaDto(p.Id, p.Referencia, p.Nombre, p.Activo, a.Valor, a.Valor, null, null)))
            .ToListAsync(ct).ConfigureAwait(false);
        return propios.Concat(variantes).OrderBy(a => a.Nombre, StringComparer.OrdinalIgnoreCase).ThenBy(a => a.Referencia, StringComparer.OrdinalIgnoreCase).ToList();
    }

    public async Task<IReadOnlyList<Producto>> VariantesConValorAsync(Guid caracteristicaId, string valor, CancellationToken ct = default)
    {
        var plantillas = _contexto.Productos.Where(p => p.ProductoPadreId != null && p.Atributos.Any(a => a.CaracteristicaId == caracteristicaId && a.Valor == valor))
            .Select(p => p.ProductoPadreId);
        return await _contexto.Productos.Where(p => p.ProductoPadreId != null && plantillas.Contains(p.ProductoPadreId))
            .OrderBy(p => p.Id).AsSplitQuery().ToListAsync(ct).ConfigureAwait(false);
    }

    public async Task RenombrarEnVariantesAsync(Guid caracteristicaId, string nombre, CancellationToken ct = default)
    {
        await _contexto.AbrirTransaccionAsync(ct).ConfigureAwait(false);
        await _contexto.Database.ExecuteSqlAsync($"""
            UPDATE catalogo.atributo_variante a SET nombre = {nombre}
              FROM catalogo.producto p
             WHERE p.id = a.producto_id AND a.caracteristica_id = {caracteristicaId}
            """, ct).ConfigureAwait(false);
    }

    public async Task CambiarValorEnArticulosAsync(Guid caracteristicaId, string de, string a, CancellationToken ct = default)
    {
        await _contexto.AbrirTransaccionAsync(ct).ConfigureAwait(false);
        await _contexto.CaracteristicasArticulo.Where(v => v.CaracteristicaId == caracteristicaId && v.Valor == de)
            .ExecuteUpdateAsync(u => u.SetProperty(v => v.Valor, a), ct).ConfigureAwait(false);
    }

    public async Task<IReadOnlyList<CaracteristicaArticulo>> ValoresDeArticuloAsync(Guid productoId, CancellationToken ct = default) =>
        await _contexto.CaracteristicasArticulo.Where(v => v.ProductoId == productoId).OrderBy(v => v.Desde).ToListAsync(ct).ConfigureAwait(false);

    public async Task<IReadOnlyList<CaracteristicaArticulo>> TodosLosValoresAsync(CancellationToken ct = default) =>
        await _contexto.CaracteristicasArticulo.ToListAsync(ct).ConfigureAwait(false);

    public void AgregarValor(CaracteristicaArticulo valor) => _contexto.CaracteristicasArticulo.Add(valor);

    public void QuitarValor(CaracteristicaArticulo valor) => _contexto.CaracteristicasArticulo.Remove(valor);
}
