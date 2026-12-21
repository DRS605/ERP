using AlxorCore.Catalogo.Aplicacion;
using AlxorCore.Catalogo.Dominio;
using AlxorCore.Nucleo.Aplicacion;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace AlxorCore.Catalogo.Infraestructura;

internal sealed class ConfiguracionCuentaArticulo : IEntityTypeConfiguration<CuentaArticulo>
{
    public void Configure(EntityTypeBuilder<CuentaArticulo> builder)
    {
        builder.ToTable("cuenta_articulo", t => t.HasCheckConstraint("ck_cuenta_articulo_dueno", "(producto_id IS NULL) <> (familia_id IS NULL)"));
        builder.HasKey(c => c.Id);
        builder.Property(c => c.Id).HasColumnName("id").ValueGeneratedNever();
        builder.Property(c => c.EmpresaId).HasColumnName("empresa_id").IsRequired();
        builder.Property(c => c.ProductoId).HasColumnName("producto_id");
        builder.Property(c => c.FamiliaId).HasColumnName("familia_id");
        builder.Property(c => c.Uso).HasColumnName("uso").HasMaxLength(25).HasConversion<string>().IsRequired();
        // Vacío (no NULL) = para todos: así el índice único también impide dos cuentas generales del mismo uso.
        builder.Property(c => c.TipoTercero).HasColumnName("tipo_tercero").HasMaxLength(CuentaArticulo.LongitudMaximaTipo).IsRequired().HasDefaultValue("");
        builder.Property(c => c.Cuenta).HasColumnName("cuenta").HasMaxLength(CuentaArticulo.LongitudMaximaCuenta).IsRequired();
        builder.HasOne<Producto>().WithMany().HasForeignKey(c => c.ProductoId).OnDelete(DeleteBehavior.Cascade);
        builder.HasOne<Familia>().WithMany().HasForeignKey(c => c.FamiliaId).OnDelete(DeleteBehavior.Cascade);
        builder.HasIndex(c => new { c.EmpresaId, c.ProductoId, c.Uso, c.TipoTercero }).IsUnique()
            .HasFilter("producto_id IS NOT NULL").HasDatabaseName("ux_cuenta_articulo_producto");
        builder.HasIndex(c => new { c.EmpresaId, c.FamiliaId, c.Uso, c.TipoTercero }).IsUnique()
            .HasFilter("familia_id IS NOT NULL").HasDatabaseName("ux_cuenta_articulo_familia");
        builder.Ignore(c => c.EventosDominio);
    }
}

/// <summary>Cuentas contables de artículos y familias, y su herencia (el puerto que usa Contabilidad).</summary>
internal sealed class RepositorioCuentasArticulo : IRepositorioCuentasArticulo, ICuentasArticulo
{
    private readonly CatalogoDbContext _contexto;

    public RepositorioCuentasArticulo(CatalogoDbContext contexto) => _contexto = contexto;

    public async Task<IReadOnlyList<CuentaArticulo>> DeArticuloAsync(Guid empresaId, Guid productoId, CancellationToken ct = default) =>
        await _contexto.CuentasArticulo.Where(c => c.EmpresaId == empresaId && c.ProductoId == productoId).ToListAsync(ct).ConfigureAwait(false);

    public async Task<IReadOnlyList<CuentaArticulo>> DeFamiliaAsync(Guid empresaId, Guid familiaId, CancellationToken ct = default) =>
        await _contexto.CuentasArticulo.Where(c => c.EmpresaId == empresaId && c.FamiliaId == familiaId).ToListAsync(ct).ConfigureAwait(false);

    public async Task<IReadOnlyList<CuentaArticulo>> DeFamiliasAsync(Guid empresaId, CancellationToken ct = default) =>
        await _contexto.CuentasArticulo.AsNoTracking().Where(c => c.EmpresaId == empresaId && c.FamiliaId != null).ToListAsync(ct).ConfigureAwait(false);

    public void Agregar(CuentaArticulo cuenta) => _contexto.CuentasArticulo.Add(cuenta);

    public void Eliminar(CuentaArticulo cuenta) => _contexto.CuentasArticulo.Remove(cuenta);

    public async Task<IReadOnlyDictionary<Guid, IReadOnlyList<NivelCuentasArticulo>>> NivelesAsync(Guid empresaId, IReadOnlyCollection<Guid> productos, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(productos);
        var ids = productos.Distinct().ToList();
        if (ids.Count == 0)
        {
            return new Dictionary<Guid, IReadOnlyList<NivelCuentasArticulo>>();
        }

        var articulos = await FichasAsync(ids, ct).ConfigureAwait(false);

        // Una variante sin cuentas propias usa las de su plantilla.
        var plantillas = articulos.Where(a => a.PadreId is not null).Select(a => a.PadreId!.Value).Distinct().Except(ids).ToList();
        if (plantillas.Count > 0)
        {
            articulos.AddRange(await FichasAsync(plantillas, ct).ConfigureAwait(false));
        }

        var porId = articulos.ToDictionary(a => a.Id);
        var claves = articulos.Select(a => (Guid?)a.Id).ToList();
        var deArticulos = (await _contexto.CuentasArticulo.AsNoTracking()
                .Where(c => c.EmpresaId == empresaId && claves.Contains(c.ProductoId)).ToListAsync(ct).ConfigureAwait(false))
            .ToLookup(c => c.ProductoId!.Value);
        var arbol = await ArbolAsync(empresaId, ct).ConfigureAwait(false);

        var resultado = new Dictionary<Guid, IReadOnlyList<NivelCuentasArticulo>>();
        foreach (var id in ids)
        {
            if (!porId.TryGetValue(id, out var articulo))
            {
                continue;
            }

            var niveles = new List<NivelCuentasArticulo> { new(articulo.Nombre, true, Cuentas(deArticulos[id]), CuentaArticulo.DeExistenciasPorClase(articulo.Clase)) };
            var plantilla = articulo.PadreId is { } padreId && porId.TryGetValue(padreId, out var p) ? p : null;
            if (plantilla is not null)
            {
                niveles.Add(new NivelCuentasArticulo(plantilla.Nombre, true, Cuentas(deArticulos[plantilla.Id])));
            }

            var familias = arbol.Niveles(arbol.Buscar(articulo.FamiliaId, articulo.Familia) ?? arbol.Buscar(plantilla?.FamiliaId, plantilla?.Familia));
            niveles.AddRange(familias);
            if (familias.Count == 0 && (articulo.Familia ?? plantilla?.Familia) is { Length: > 0 } escrita)
            {
                // Una familia escrita que no está en el maestro no tiene cuentas, pero puede tener reglas de contabilización.
                niveles.Add(new NivelCuentasArticulo(escrita, false, []));
            }

            resultado[id] = niveles;
        }

        return resultado;
    }

    public async Task<IReadOnlyList<NivelCuentasArticulo>> NivelesDeFamiliaAsync(Guid empresaId, string familia, CancellationToken ct = default)
    {
        var arbol = await ArbolAsync(empresaId, ct).ConfigureAwait(false);
        return arbol.Niveles(arbol.Buscar(null, familia));
    }

    public async Task<IReadOnlyList<NivelCuentasArticulo>> NivelesDeFamiliaAsync(Guid empresaId, Guid familiaId, CancellationToken ct = default)
    {
        var arbol = await ArbolAsync(empresaId, ct).ConfigureAwait(false);
        return arbol.Niveles(arbol.Buscar(familiaId, null));
    }

    private sealed record Ficha(Guid Id, string Nombre, Guid? FamiliaId, string? Familia, Guid? PadreId, ClaseArticulo Clase);

    private Task<List<Ficha>> FichasAsync(List<Guid> ids, CancellationToken ct) =>
        _contexto.Productos.AsNoTracking().Where(p => ids.Contains(p.Id))
            .Select(p => new Ficha(p.Id, p.Nombre, p.FamiliaId, p.Familia, p.ProductoPadreId, p.Clase)).ToListAsync(ct);

    private async Task<Arbol> ArbolAsync(Guid empresaId, CancellationToken ct)
    {
        var familias = await _contexto.Familias.AsNoTracking().ToListAsync(ct).ConfigureAwait(false);
        var cuentas = await _contexto.CuentasArticulo.AsNoTracking()
            .Where(c => c.EmpresaId == empresaId && c.FamiliaId != null).ToListAsync(ct).ConfigureAwait(false);
        return new Arbol(familias.ToDictionary(f => f.Id), cuentas.ToLookup(c => c.FamiliaId!.Value));
    }

    private static List<CuentaDeNivel> Cuentas(IEnumerable<CuentaArticulo> cuentas) =>
        cuentas.Select(c => new CuentaDeNivel(c.Uso, c.TipoTercero.Length == 0 ? null : c.TipoTercero, c.Cuenta)).ToList();

    /// <summary>Las familias del grupo con sus cuentas en la empresa.</summary>
    private sealed class Arbol(Dictionary<Guid, Familia> porId, ILookup<Guid, CuentaArticulo> cuentas)
    {
        /// <summary>La familia por su id o, si el artículo solo la tiene escrita (importaciones antiguas), por su nombre.</summary>
        public Familia? Buscar(Guid? id, string? nombre) =>
            id is { } g && porId.TryGetValue(g, out var f) ? f
            : string.IsNullOrWhiteSpace(nombre) ? null
            : porId.Values.Where(x => string.Equals(x.Nombre, nombre.Trim(), StringComparison.OrdinalIgnoreCase))
                .OrderByDescending(x => x.Activo).ThenBy(x => x.CreadoEn).FirstOrDefault();

        public List<NivelCuentasArticulo> Niveles(Familia? familia) =>
            ArbolFamilias.Rama(familia, porId).Select(f => new NivelCuentasArticulo(f.Nombre, false, Cuentas(cuentas[f.Id]))).ToList();
    }
}
