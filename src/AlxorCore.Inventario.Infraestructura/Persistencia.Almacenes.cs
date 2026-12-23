using AlxorCore.Inventario.Aplicacion;
using AlxorCore.Inventario.Dominio;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace AlxorCore.Inventario.Infraestructura;

internal sealed class ConfiguracionAlmacen : IEntityTypeConfiguration<Almacen>
{
    public void Configure(EntityTypeBuilder<Almacen> b)
    {
        b.ToTable("almacen");
        b.HasKey(x => x.Id);
        b.Property(x => x.Id).HasColumnName("id").ValueGeneratedNever();
        b.Property(x => x.EmpresaId).HasColumnName("empresa_id").IsRequired();
        b.Property(x => x.GrupoId).HasColumnName("grupo_id").IsRequired();
        b.Property(x => x.EsCompartido).HasColumnName("es_compartido").IsRequired();
        b.Property(x => x.Codigo).HasColumnName("codigo").HasMaxLength(Almacen.LongitudMaximaCodigo).IsRequired();
        b.Property(x => x.Nombre).HasColumnName("nombre").HasMaxLength(Almacen.LongitudMaximaNombre).IsRequired();
        b.Property(x => x.Tipo).HasColumnName("tipo").HasMaxLength(20).HasConversion<string>().IsRequired().HasDefaultValue(TipoAlmacen.Propio).HasSentinel((TipoAlmacen)0);
        b.Property(x => x.ClienteId).HasColumnName("cliente_id");
        b.Property(x => x.ProveedorId).HasColumnName("proveedor_id");
        b.Property(x => x.Matricula).HasColumnName("matricula").HasMaxLength(Almacen.LongitudMaximaMatricula);
        b.Property(x => x.SirveVentas).HasColumnName("sirve_ventas").IsRequired().HasDefaultValue(true).HasSentinel(true);
        b.OwnsOne(x => x.Direccion, d =>
        {
            d.Property(p => p.Calle).HasColumnName("direccion_calle").HasMaxLength(200).IsRequired().HasDefaultValue(string.Empty);
            d.Property(p => p.CodigoPostal).HasColumnName("direccion_cp").HasMaxLength(10).IsRequired().HasDefaultValue(string.Empty);
            d.Property(p => p.Poblacion).HasColumnName("direccion_poblacion").HasMaxLength(120).IsRequired().HasDefaultValue(string.Empty);
            d.Property(p => p.Provincia).HasColumnName("direccion_provincia").HasMaxLength(120).IsRequired().HasDefaultValue(string.Empty);
            d.Property(p => p.Pais).HasColumnName("direccion_pais").HasMaxLength(2).IsRequired().HasDefaultValue("ES");
        });
        b.Navigation(x => x.Direccion).IsRequired();
        b.Property(x => x.Responsable).HasColumnName("responsable").HasMaxLength(Almacen.LongitudMaximaResponsable);
        b.Property(x => x.Telefono).HasColumnName("telefono").HasMaxLength(40);
        b.Property(x => x.Email).HasColumnName("email").HasMaxLength(254);
        b.Property(x => x.Horario).HasColumnName("horario").HasMaxLength(Almacen.LongitudMaximaHorario);
        b.Property(x => x.UbicacionEntradaId).HasColumnName("ubicacion_entrada_id");
        b.Property(x => x.CentroCosteId).HasColumnName("centro_coste_id");
        b.Property(x => x.CuentaExistencias).HasColumnName("cuenta_existencias").HasMaxLength(Almacen.LongitudMaximaCuenta);
        b.Property(x => x.Observaciones).HasColumnName("observaciones").HasMaxLength(Almacen.LongitudMaximaObservaciones);
        b.Property(x => x.Activo).HasColumnName("activo").IsRequired();
        b.Property(x => x.Bloqueado).HasColumnName("bloqueado").IsRequired().HasDefaultValue(false);
        b.Property(x => x.MotivoBloqueo).HasColumnName("motivo_bloqueo").HasMaxLength(Almacen.LongitudMaximaMotivo);
        b.Property(x => x.BloqueadoDesde).HasColumnName("bloqueado_desde");
        // Código único en todo el grupo (equivale a por-empresa en instalaciones de una sola empresa).
        b.HasIndex(x => new { x.GrupoId, x.Codigo }).IsUnique().HasDatabaseName("ux_almacen_grupo_codigo");
        b.Ignore(x => x.PuedeSerPrincipal);
        b.Ignore(x => x.ParaVentas);
        b.Ignore(x => x.EventosDominio);
    }
}

internal sealed class ConfiguracionAlmacenPrincipal : IEntityTypeConfiguration<AlmacenPrincipal>
{
    public void Configure(EntityTypeBuilder<AlmacenPrincipal> b)
    {
        b.ToTable("almacen_principal");
        b.HasKey(x => x.Id);
        b.Property(x => x.Id).HasColumnName("id").ValueGeneratedNever();
        b.Property(x => x.EmpresaId).HasColumnName("empresa_id").IsRequired();
        b.Property(x => x.AlmacenId).HasColumnName("almacen_id").IsRequired();
        b.HasIndex(x => x.EmpresaId).IsUnique().HasDatabaseName("ux_almacen_principal_empresa");
        b.Ignore(x => x.EventosDominio);
    }
}

internal sealed class ConfiguracionUbicacion : IEntityTypeConfiguration<Ubicacion>
{
    public void Configure(EntityTypeBuilder<Ubicacion> b)
    {
        b.ToTable("ubicacion");
        b.HasKey(x => x.Id);
        b.Property(x => x.Id).HasColumnName("id").ValueGeneratedNever();
        b.Property(x => x.EmpresaId).HasColumnName("empresa_id").IsRequired();
        b.Property(x => x.GrupoId).HasColumnName("grupo_id").IsRequired();
        b.Property(x => x.EsCompartido).HasColumnName("es_compartido").IsRequired();
        b.Property(x => x.AlmacenId).HasColumnName("almacen_id").IsRequired();
        b.Property(x => x.Codigo).HasColumnName("codigo").HasMaxLength(Ubicacion.LongitudMaximaCodigo).IsRequired();
        b.Property(x => x.Nombre).HasColumnName("nombre").HasMaxLength(Ubicacion.LongitudMaximaNombre).IsRequired();
        b.Property(x => x.Tipo).HasColumnName("tipo").HasMaxLength(20).HasConversion<string>().IsRequired().HasDefaultValue(TipoUbicacion.Almacenaje).HasSentinel((TipoUbicacion)0);
        b.Property(x => x.Zona).HasColumnName("zona").HasMaxLength(Ubicacion.LongitudMaximaTramo);
        b.Property(x => x.Pasillo).HasColumnName("pasillo").HasMaxLength(Ubicacion.LongitudMaximaTramo);
        b.Property(x => x.Estanteria).HasColumnName("estanteria").HasMaxLength(Ubicacion.LongitudMaximaTramo);
        b.Property(x => x.Altura).HasColumnName("altura").HasMaxLength(Ubicacion.LongitudMaximaTramo);
        b.Property(x => x.Hueco).HasColumnName("hueco").HasMaxLength(Ubicacion.LongitudMaximaTramo);
        b.Property(x => x.OrdenPicking).HasColumnName("orden_picking");
        b.Property(x => x.CargaMaximaKg).HasColumnName("carga_maxima_kg").HasPrecision(12, 3);
        b.Property(x => x.CapacidadPales).HasColumnName("capacidad_pales").HasPrecision(12, 3);
        b.Property(x => x.VolumenM3).HasColumnName("volumen_m3").HasPrecision(12, 3);
        b.Property(x => x.Observaciones).HasColumnName("observaciones").HasMaxLength(Ubicacion.LongitudMaximaObservaciones);
        b.Property(x => x.Activa).HasColumnName("activa").IsRequired().HasDefaultValue(true).HasSentinel(true);
        b.Property(x => x.Bloqueada).HasColumnName("bloqueada").IsRequired().HasDefaultValue(false);
        b.Property(x => x.MotivoBloqueo).HasColumnName("motivo_bloqueo").HasMaxLength(Ubicacion.LongitudMaximaMotivo);
        b.Property(x => x.BloqueadaDesde).HasColumnName("bloqueada_desde");
        // El almacén ya es único en el grupo, así que (almacén, código) basta para unicidad de ubicación.
        b.HasIndex(x => new { x.AlmacenId, x.Codigo }).IsUnique().HasDatabaseName("ux_ubicacion_almacen_codigo");
        b.Ignore(x => x.Orden);
        b.Ignore(x => x.Retiene);
        b.Ignore(x => x.EventosDominio);
    }
}

internal sealed class RepositorioAlmacenes : IRepositorioAlmacenes
{
    private readonly InventarioDbContext _ctx;
    public RepositorioAlmacenes(InventarioDbContext ctx) => _ctx = ctx;

    public void Agregar(Almacen almacen) => _ctx.Almacenes.Add(almacen);

    public void Agregar(AlmacenPrincipal principal) => _ctx.AlmacenesPrincipales.Add(principal);

    public void AgregarUbicacion(Ubicacion ubicacion) => _ctx.Ubicaciones.Add(ubicacion);

    public void Eliminar(Almacen almacen) => _ctx.Almacenes.Remove(almacen);

    public void Eliminar(IEnumerable<Ubicacion> ubicaciones) => _ctx.Ubicaciones.RemoveRange(ubicaciones);

    /// <summary>Primero el que ya lleva esta unidad de trabajo: el almacén general se crea con el primer movimiento, sin guardarlo aparte.</summary>
    public async Task<Almacen?> ObtenerAsync(Guid id, CancellationToken ct = default) =>
        _ctx.Almacenes.Local.FirstOrDefault(a => a.Id == id) ?? await _ctx.Almacenes.SingleOrDefaultAsync(a => a.Id == id, ct).ConfigureAwait(false);

    public async Task<IReadOnlyList<AlmacenDto>> ListarAsync(CancellationToken ct = default)
    {
        // El filtro global (compartible) ya restringe a los propios de la empresa y los compartidos del grupo.
        var lista = await _ctx.Almacenes.AsNoTracking().OrderBy(a => a.Codigo).ToListAsync(ct).ConfigureAwait(false);
        return lista.Select(AlmacenDto.Desde).ToList();
    }

    public async Task<IReadOnlyList<UbicacionDto>> ListarUbicacionesAsync(Guid? almacenId = null, CancellationToken ct = default)
    {
        var q = _ctx.Ubicaciones.AsNoTracking().AsQueryable();
        if (almacenId is { } aid)
        {
            q = q.Where(u => u.AlmacenId == aid);
        }

        var lista = await q.OrderBy(u => u.Codigo).ToListAsync(ct).ConfigureAwait(false);
        return lista.Select(UbicacionDto.Desde).ToList();
    }

    public async Task<IReadOnlyList<Ubicacion>> CargarUbicacionesAsync(Guid almacenId, CancellationToken ct = default) =>
        await _ctx.Ubicaciones.Where(u => u.AlmacenId == almacenId).ToListAsync(ct).ConfigureAwait(false);

    public async Task<IReadOnlyList<Ubicacion>> UbicacionesAsync(IReadOnlyCollection<Guid> ids, CancellationToken ct = default) =>
        ids.Count == 0 ? [] : await _ctx.Ubicaciones.Where(u => ids.Contains(u.Id)).ToListAsync(ct).ConfigureAwait(false);

    public async Task<Almacen?> ObtenerPorDefectoAsync(Guid empresaId, CancellationToken ct = default)
    {
        // El filtro global ya deja solo los propios y los compartidos del grupo.
        if (await PrincipalAsync(empresaId, ct).ConfigureAwait(false) is { } principal
            && await ObtenerAsync(principal.AlmacenId, ct).ConfigureAwait(false) is { PuedeSerPrincipal: true } elegido)
        {
            return elegido;
        }

        // Sin elegir: primero los propios y, de ellos, un local del que se sirva antes que un depósito, un camión o un taller.
        return await _ctx.Almacenes.Where(a => a.Activo && !a.Bloqueado && a.Tipo != TipoAlmacen.Transito)
            .OrderByDescending(a => a.EmpresaId == empresaId)
            .ThenByDescending(a => a.Tipo == TipoAlmacen.Propio && a.SirveVentas)
            .ThenBy(a => a.Codigo)
            .FirstOrDefaultAsync(ct).ConfigureAwait(false);
    }

    /// <summary>El código es único en el grupo, y los almacenes privados de las demás empresas no se ven: lo mira la base de datos.</summary>
    public Task<bool> ExisteCodigoAsync(string codigo, Guid? exceptoId, CancellationToken ct = default) =>
        _ctx.Database.SqlQuery<bool>($"SELECT public.alxor_codigo_de_almacen({codigo}, {exceptoId}) AS \"Value\"").SingleAsync(ct);

    public async Task<IReadOnlyList<string>> CodigosOcupadosAsync(Guid almacenId, IReadOnlyCollection<string> codigos, Guid? exceptoId, CancellationToken ct = default)
    {
        var buscados = codigos.Select(c => c.ToUpperInvariant()).ToList();
        return await _ctx.Ubicaciones.AsNoTracking()
#pragma warning disable CA1304, CA1311 // Se traduce a upper() en la base de datos.
            .Where(u => u.AlmacenId == almacenId && (exceptoId == null || u.Id != exceptoId) && buscados.Contains(u.Codigo.ToUpper()))
#pragma warning restore CA1304, CA1311
            .Select(u => u.Codigo).ToListAsync(ct).ConfigureAwait(false);
    }

    public async Task<IReadOnlyDictionary<Guid, RecuentoAlmacen>> RecuentosAsync(Guid empresaId, CancellationToken ct = default)
    {
        var ubicaciones = await _ctx.Ubicaciones.AsNoTracking().GroupBy(u => u.AlmacenId).Select(g => new { g.Key, Cuantas = g.Count() })
            .ToDictionaryAsync(x => x.Key, x => x.Cuantas, ct).ConfigureAwait(false);
        var articulos = await _ctx.Existencias.AsNoTracking().Where(e => e.EmpresaId == empresaId && e.Cantidad != 0m)
            .GroupBy(e => e.AlmacenId).Select(g => new { g.Key, Cuantos = g.Select(e => e.ProductoId).Distinct().Count() })
            .ToDictionaryAsync(x => x.Key, x => x.Cuantos, ct).ConfigureAwait(false);
        return ubicaciones.Keys.Union(articulos.Keys).ToDictionary(id => id, id => new RecuentoAlmacen(ubicaciones.GetValueOrDefault(id), articulos.GetValueOrDefault(id)));
    }

    public async Task<IReadOnlyList<StockDeEmpresa>> StockEnAsync(Guid almacenId, IReadOnlyCollection<Guid>? ubicaciones = null, CancellationToken ct = default)
    {
        var sitios = ubicaciones?.ToArray();
        return await _ctx.Database.SqlQuery<StockDeEmpresa>(
            $"""SELECT o_empresa_id AS "EmpresaId", o_empresa AS "Empresa", o_articulos AS "Articulos" FROM public.alxor_stock_en_almacen({almacenId}, {sitios})""")
            .ToListAsync(ct).ConfigureAwait(false);
    }

    public Task<AlmacenPrincipal?> PrincipalAsync(Guid empresaId, CancellationToken ct = default) =>
        _ctx.AlmacenesPrincipales.FirstOrDefaultAsync(p => p.EmpresaId == empresaId, ct);
}
