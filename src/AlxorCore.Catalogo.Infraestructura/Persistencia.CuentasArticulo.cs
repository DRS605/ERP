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

internal sealed class ConfiguracionCentroCosteArticulo : IEntityTypeConfiguration<CentroCosteArticulo>
{
    public void Configure(EntityTypeBuilder<CentroCosteArticulo> builder)
    {
        builder.ToTable("centro_coste_articulo", t => t.HasCheckConstraint("ck_centro_coste_articulo_dueno", "(producto_id IS NULL) <> (familia_id IS NULL)"));
        builder.HasKey(c => c.Id);
        builder.Property(c => c.Id).HasColumnName("id").ValueGeneratedNever();
        builder.Property(c => c.EmpresaId).HasColumnName("empresa_id").IsRequired();
        builder.Property(c => c.ProductoId).HasColumnName("producto_id");
        builder.Property(c => c.FamiliaId).HasColumnName("familia_id");
        builder.Property(c => c.CentroCosteId).HasColumnName("centro_coste_id").IsRequired();
        builder.HasOne<Producto>().WithMany().HasForeignKey(c => c.ProductoId).OnDelete(DeleteBehavior.Cascade);
        builder.HasOne<Familia>().WithMany().HasForeignKey(c => c.FamiliaId).OnDelete(DeleteBehavior.Cascade);
        builder.HasIndex(c => new { c.EmpresaId, c.ProductoId }).IsUnique()
            .HasFilter("producto_id IS NOT NULL").HasDatabaseName("ux_centro_coste_articulo_producto");
        builder.HasIndex(c => new { c.EmpresaId, c.FamiliaId }).IsUnique()
            .HasFilter("familia_id IS NOT NULL").HasDatabaseName("ux_centro_coste_articulo_familia");
        builder.Ignore(c => c.EventosDominio);
    }
}

/// <summary>
/// Cuentas contables y centros de coste de artículos y familias, y su herencia (los puertos que usan Contabilidad y los
/// módulos que imputan a centros).
/// </summary>
internal sealed class RepositorioCuentasArticulo : IRepositorioCuentasArticulo, ICuentasArticulo, ICentrosArticulo
{
    private readonly CatalogoDbContext _contexto;
    private readonly IConsultaCentrosCoste _centros;

    public RepositorioCuentasArticulo(CatalogoDbContext contexto, IConsultaCentrosCoste centros)
    {
        _contexto = contexto;
        _centros = centros;
    }

    public async Task<IReadOnlyList<CuentaArticulo>> DeArticuloAsync(Guid empresaId, Guid productoId, CancellationToken ct = default) =>
        await _contexto.CuentasArticulo.Where(c => c.EmpresaId == empresaId && c.ProductoId == productoId).ToListAsync(ct).ConfigureAwait(false);

    public async Task<IReadOnlyList<CuentaArticulo>> DeFamiliaAsync(Guid empresaId, Guid familiaId, CancellationToken ct = default) =>
        await _contexto.CuentasArticulo.Where(c => c.EmpresaId == empresaId && c.FamiliaId == familiaId).ToListAsync(ct).ConfigureAwait(false);

    public async Task<IReadOnlyList<CuentaArticulo>> DeFamiliasAsync(Guid empresaId, CancellationToken ct = default) =>
        await _contexto.CuentasArticulo.AsNoTracking().Where(c => c.EmpresaId == empresaId && c.FamiliaId != null).ToListAsync(ct).ConfigureAwait(false);

    public async Task<IReadOnlyList<CuentaArticulo>> DeArticulosAsync(Guid empresaId, CancellationToken ct = default) =>
        await _contexto.CuentasArticulo.Where(c => c.EmpresaId == empresaId && c.ProductoId != null).ToListAsync(ct).ConfigureAwait(false);

    public async Task<IReadOnlyList<CentroCosteArticulo>> CentrosDeArticulosAsync(Guid empresaId, CancellationToken ct = default) =>
        await _contexto.CentrosCosteArticulo.Where(c => c.EmpresaId == empresaId && c.ProductoId != null).ToListAsync(ct).ConfigureAwait(false);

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

    public Task<CentroCosteArticulo?> CentroAsync(Guid empresaId, Guid? productoId, Guid? familiaId, CancellationToken ct = default) =>
        _contexto.CentrosCosteArticulo.SingleOrDefaultAsync(c => c.EmpresaId == empresaId && c.ProductoId == productoId && c.FamiliaId == familiaId, ct);

    public void Agregar(CentroCosteArticulo centro) => _contexto.CentrosCosteArticulo.Add(centro);

    public void Eliminar(CentroCosteArticulo centro) => _contexto.CentrosCosteArticulo.Remove(centro);

    public async Task<IReadOnlyList<NivelCentroArticulo>> NivelesCentroAsync(Guid empresaId, Guid? productoId, Guid? familiaId, CancellationToken ct = default)
    {
        if (productoId is { } id)
        {
            return (await NivelesCentroAsync(empresaId, [id], ct).ConfigureAwait(false)).GetValueOrDefault(id) ?? [];
        }

        var (porId, _, deFamilias) = await CentrosAsync(empresaId, [], ct).ConfigureAwait(false);
        return ArbolFamilias.Rama(familiaId is { } f ? porId.GetValueOrDefault(f) : null, porId).Select(x => DeFamilia(x, deFamilias)).ToList();
    }

    public async Task<IReadOnlyDictionary<Guid, Guid>> DeArticulosAsync(Guid empresaId, IReadOnlyCollection<Guid> productos, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(productos);
        // Lo normal es que la empresa no use centros por defecto: con una consulta se sabe.
        if (productos.Count == 0 || !await _contexto.CentrosCosteArticulo.AnyAsync(c => c.EmpresaId == empresaId, ct).ConfigureAwait(false))
        {
            return new Dictionary<Guid, Guid>();
        }

        var activos = (await _centros.ListarAsync(empresaId, ct).ConfigureAwait(false)).Where(c => c.Activo).Select(c => c.Id).ToHashSet();
        var niveles = await NivelesCentroAsync(empresaId, productos.Distinct().ToList(), ct).ConfigureAwait(false);
        return niveles
            .Select(n => (Producto: n.Key, Centro: n.Value.Select(x => x.CentroCosteId).FirstOrDefault(c => c is { } id && activos.Contains(id))))
            .Where(x => x.Centro is not null)
            .ToDictionary(x => x.Producto, x => x.Centro!.Value);
    }

    /// <summary>Los niveles de cada artículo: él, la plantilla de la que es variante y las familias de su rama, con el centro que pone cada uno.</summary>
    private async Task<Dictionary<Guid, List<NivelCentroArticulo>>> NivelesCentroAsync(Guid empresaId, List<Guid> ids, CancellationToken ct)
    {
        var fichas = await FichasAsync(ids, ct).ConfigureAwait(false);
        var plantillas = fichas.Where(a => a.PadreId is not null).Select(a => a.PadreId!.Value).Distinct().Except(ids).ToList();
        if (plantillas.Count > 0)
        {
            fichas.AddRange(await FichasAsync(plantillas, ct).ConfigureAwait(false));
        }

        var porId = fichas.ToDictionary(f => f.Id);
        var (familias, deArticulos, deFamilias) = await CentrosAsync(empresaId, fichas.Select(f => f.Id).ToList(), ct).ConfigureAwait(false);
        var arbol = new Arbol(familias, Enumerable.Empty<CuentaArticulo>().ToLookup(c => c.Id));
        NivelCentroArticulo DeFicha(Ficha f) => new(f.Nombre, f.Id, null, deArticulos.TryGetValue(f.Id, out var c) ? c : null);

        var resultado = new Dictionary<Guid, List<NivelCentroArticulo>>();
        foreach (var id in ids)
        {
            if (!porId.TryGetValue(id, out var articulo))
            {
                continue;
            }

            var plantilla = articulo.PadreId is { } padreId ? porId.GetValueOrDefault(padreId) : null;
            var familia = arbol.Buscar(articulo.FamiliaId, articulo.Familia) ?? arbol.Buscar(plantilla?.FamiliaId, plantilla?.Familia);
            resultado[id] =
            [
                DeFicha(articulo),
                .. plantilla is null ? Array.Empty<NivelCentroArticulo>() : [DeFicha(plantilla)],
                .. ArbolFamilias.Rama(familia, familias).Select(f => DeFamilia(f, deFamilias)),
            ];
        }

        return resultado;
    }

    private static NivelCentroArticulo DeFamilia(Familia f, Dictionary<Guid, Guid> centros) => new(f.Nombre, null, f.Id, centros.TryGetValue(f.Id, out var c) ? c : null);

    private async Task<(Dictionary<Guid, Familia> Familias, Dictionary<Guid, Guid> DeArticulos, Dictionary<Guid, Guid> DeFamilias)> CentrosAsync(
        Guid empresaId, List<Guid> articulos, CancellationToken ct)
    {
        var familias = await _contexto.Familias.AsNoTracking().ToListAsync(ct).ConfigureAwait(false);
        var centros = await _contexto.CentrosCosteArticulo.AsNoTracking()
            .Where(c => c.EmpresaId == empresaId && (c.FamiliaId != null || articulos.Contains(c.ProductoId!.Value))).ToListAsync(ct).ConfigureAwait(false);
        return (familias.ToDictionary(f => f.Id),
            centros.Where(c => c.ProductoId is not null).ToDictionary(c => c.ProductoId!.Value, c => c.CentroCosteId),
            centros.Where(c => c.FamiliaId is not null).ToDictionary(c => c.FamiliaId!.Value, c => c.CentroCosteId));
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
