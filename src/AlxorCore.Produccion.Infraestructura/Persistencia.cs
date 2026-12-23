using AlxorCore.Catalogo.Aplicacion;
using AlxorCore.Inventario.Aplicacion;
using AlxorCore.Nucleo.Aplicacion;
using AlxorCore.Nucleo.Dominio;
using AlxorCore.Nucleo.Multiempresa;
using AlxorCore.Nucleo.Resultados;
using AlxorCore.Persistencia;
using AlxorCore.Produccion.Aplicacion;
using AlxorCore.Produccion.Dominio;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace AlxorCore.Produccion.Infraestructura;

/// <summary>Contexto de persistencia del módulo Producción.</summary>
public sealed class ProduccionDbContext : DbContextEmpresaBase, IUnidadDeTrabajoProduccion
{
    public ProduccionDbContext(DbContextOptions<ProduccionDbContext> opciones, IPublicadorEventos publicador, IContextoEmpresa contexto)
        : base(opciones, publicador, contexto)
    {
    }

    public const string Esquema = "produccion";

    public DbSet<OrdenFabricacion> Ordenes => Set<OrdenFabricacion>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.HasDefaultSchema(Esquema);
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(ProduccionDbContext).Assembly);
        AplicarFiltroMultiempresa(modelBuilder);
    }
}

internal sealed class ConfiguracionOrden : IEntityTypeConfiguration<OrdenFabricacion>
{
    public void Configure(EntityTypeBuilder<OrdenFabricacion> b)
    {
        b.ToTable("orden_fabricacion");
        b.HasKey(o => o.Id);
        b.Property(o => o.Id).HasColumnName("id").ValueGeneratedNever();
        b.Property(o => o.EmpresaId).HasColumnName("empresa_id").IsRequired();
        b.Property(o => o.Ejercicio).HasColumnName("ejercicio").IsRequired();
        b.Property(o => o.Numero).HasColumnName("numero").IsRequired();
        b.Property(o => o.ProductoId).HasColumnName("producto_id").IsRequired();
        b.Property(o => o.ProductoNombre).HasColumnName("producto_nombre").HasMaxLength(OrdenFabricacion.LongitudMaximaTexto).IsRequired();
        b.Property(o => o.Cantidad).HasColumnName("cantidad").HasColumnType("numeric(14,3)").IsRequired();
        b.Property(o => o.AlmacenId).HasColumnName("almacen_id").IsRequired();
        b.Property(o => o.Fecha).HasColumnName("fecha").IsRequired();
        b.Property(o => o.Estado).HasColumnName("estado").HasMaxLength(20).HasConversion<string>().IsRequired();
        b.Property(o => o.CreadoEn).HasColumnName("creado_en").IsRequired();
        b.Property(o => o.TerminadaEn).HasColumnName("terminada_en");
        b.Property(o => o.CosteComponentes).HasColumnName("coste_componentes").HasColumnType("numeric(14,2)");
        b.Property(o => o.OtrosCostes).HasColumnName("otros_costes").HasColumnType("numeric(14,2)");
        b.Property(o => o.Lotes).HasColumnName("lotes").HasColumnType("jsonb").IsRequired().HasDefaultValueSql("'[]'::jsonb")
            .HasConversion(ConversionJson.Lista<LoteFabricado>(), ConversionJson.ComparadorLista<LoteFabricado>());
        b.Ignore(o => o.NumeroCompleto);
        b.Ignore(o => o.CosteUnitario);
        b.OwnsMany(o => o.Componentes, c =>
        {
            c.ToTable("componente_plan");
            c.WithOwner().HasForeignKey("orden_id");
            c.HasKey(x => x.Id);
            c.Property(x => x.Id).HasColumnName("id").ValueGeneratedNever();
            c.Property(x => x.Orden).HasColumnName("orden").IsRequired();
            c.Property(x => x.ComponenteId).HasColumnName("componente_id").IsRequired();
            c.Property(x => x.Nombre).HasColumnName("nombre").HasMaxLength(OrdenFabricacion.LongitudMaximaTexto).IsRequired();
            c.Property(x => x.CantidadUnitaria).HasColumnName("cantidad_unitaria").HasColumnType("numeric(18,6)").IsRequired();
            c.Property(x => x.CantidadTotal).HasColumnName("cantidad_total").HasColumnType("numeric(14,3)").IsRequired();
        });
        b.HasIndex(o => new { o.EmpresaId, o.Ejercicio, o.Numero }).IsUnique().HasDatabaseName("ux_orden_serie");
        b.Ignore(o => o.EventosDominio);
    }
}

internal sealed class RepositorioOrdenes : IRepositorioOrdenes
{
    private readonly ProduccionDbContext _ctx;
    public RepositorioOrdenes(ProduccionDbContext ctx) => _ctx = ctx;

    public void Agregar(OrdenFabricacion orden) => _ctx.Ordenes.Add(orden);

    public Task<OrdenFabricacion?> ObtenerPorIdAsync(Guid id, CancellationToken ct = default) =>
        _ctx.Ordenes.SingleOrDefaultAsync(o => o.Id == id, ct);

    public async Task<IReadOnlyList<OrdenFabricacionDto>> ListarAsync(Guid empresaId, CancellationToken ct = default)
    {
        var lista = await _ctx.Ordenes.AsNoTracking().Where(o => o.EmpresaId == empresaId)
            .OrderByDescending(o => o.CreadoEn).ToListAsync(ct).ConfigureAwait(false);
        return lista.Select(OrdenFabricacionDto.Desde).ToList();
    }

    public async Task<OrdenFabricacionDto?> ObtenerDtoAsync(Guid id, CancellationToken ct = default)
    {
        var o = await _ctx.Ordenes.AsNoTracking().SingleOrDefaultAsync(x => x.Id == id, ct).ConfigureAwait(false);
        return o is null ? null : OrdenFabricacionDto.Desde(o);
    }

    public async Task<int> SiguienteNumeroAsync(Guid empresaId, int ejercicio, CancellationToken ct = default)
    {
        await _ctx.BloquearAsync(Turnos.De("orden_fabricacion", empresaId), ct).ConfigureAwait(false);
        var max = await _ctx.Ordenes.AsNoTracking()
            .Where(o => o.EmpresaId == empresaId && o.Ejercicio == ejercicio)
            .MaxAsync(o => (int?)o.Numero, ct).ConfigureAwait(false);
        return (max ?? 0) + 1;
    }
}

/// <summary>Adaptador de <see cref="IConsultaListaMateriales"/> sobre el módulo Catálogo.</summary>
internal sealed class ConsultaListaMaterialesCatalogo : IConsultaListaMateriales
{
    private readonly ObtenerComposicion _composicion;
    private readonly ObtenerProducto _producto;

    public ConsultaListaMaterialesCatalogo(ObtenerComposicion composicion, ObtenerProducto producto)
    {
        _composicion = composicion; _producto = producto;
    }

    public async Task<(string Nombre, IReadOnlyList<(Guid ComponenteId, string Nombre, decimal Cantidad)> Componentes)?> ObtenerAsync(Guid productoId, CancellationToken ct = default)
    {
        var comp = await _composicion.EjecutarAsync(productoId, ct).ConfigureAwait(false);
        if (comp.EsFallo || comp.Valor.Tipo != AlxorCore.Catalogo.Dominio.TipoComposicion.Fabricacion || comp.Valor.Componentes.Count == 0)
        {
            return null;
        }

        var prod = await _producto.EjecutarAsync(productoId, ct).ConfigureAwait(false);
        var nombre = prod.EsCorrecto ? prod.Valor.Nombre : "Artículo";
        var componentes = comp.Valor.Componentes.Select(c => (c.ComponenteId, c.Nombre, c.Cantidad * (1m + (c.Merma / 100m)))).ToList();
        return (nombre, componentes);
    }
}

/// <summary>Adaptador de <see cref="IMontajeProduccion"/> sobre el montaje de Inventario.</summary>
internal sealed class MontajeProduccionInventario : IMontajeProduccion
{
    private readonly MontajeArticulo _montaje;
    private readonly EntradasStock _entradas;
    private readonly StockPorLotes _stock;
    private readonly IConsultaArticulosInventario _articulos;
    private readonly LugaresStock _lugares;

    public MontajeProduccionInventario(MontajeArticulo montaje, EntradasStock entradas, StockPorLotes stock, IConsultaArticulosInventario articulos, LugaresStock lugares)
    {
        _lugares = lugares;
        _montaje = montaje; _entradas = entradas; _stock = stock; _articulos = articulos;
    }

    public async Task<Resultado<Fabricado>> MontarAsync(Guid empresaId, Fabricacion fabricacion, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(fabricacion);
        var articulo = await _articulos.ObtenerAsync(fabricacion.ProductoId, ct).ConfigureAwait(false);
        var indicados = fabricacion.Lotes.Where(l => !string.IsNullOrWhiteSpace(l.Codigo)).ToList();
        if (indicados.Count == 0 && articulo.Lotes.Trazabilidad == TrazabilidadArticulo.Lote)
        {
            indicados.Add(new LoteAFabricar(fabricacion.Numero));
        }

        var entrada = indicados.ConvertAll(l => new LoteEntrada(l.Codigo, l.Cantidad, l.Caducidad, fabricacion.Fecha));
        var preparados = await _entradas.PrepararAsync(empresaId, fabricacion.ProductoId, fabricacion.Cantidad, fabricacion.Fecha, entrada, ct: ct).ConfigureAwait(false);
        if (preparados.EsFallo)
        {
            return Resultado.Fallo<Fabricado>(preparados.Error);
        }

        var montaje = await _montaje.EjecutarAsync(empresaId, new MontajeComando(fabricacion.ProductoId, fabricacion.Cantidad, fabricacion.AlmacenId,
            Fecha: fabricacion.Fecha, Lotes: entrada, Referencia: fabricacion.Numero, OtrosCostes: fabricacion.OtrosCostes)
        {
            Documento = fabricacion.OrdenId is { } orden ? new DocumentoOrigen(OrigenesMovimiento.OrdenFabricacion, orden) : null,
        }, ct).ConfigureAwait(false);
        return montaje.EsFallo
            ? Resultado.Fallo<Fabricado>(montaje.Error)
            : Resultado.Ok(new Fabricado(preparados.Valor.Where(l => l.Codigo is not null).Select(l => new LoteFabricado(l.Codigo!, l.Cantidad, l.Caducidad)).ToList(), _montaje.CosteComponentes));
    }

    public Task<Error?> AdmiteAsync(Guid almacenId, CancellationToken ct = default) => _lugares.AdmiteEntradaAsync(almacenId, ct: ct);

    public async Task<IReadOnlyDictionary<Guid, decimal>> UtilizableAsync(Guid empresaId, Guid almacenId, IReadOnlyCollection<Guid> componentes, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(componentes);
        var resultado = new Dictionary<Guid, decimal>();
        foreach (var id in componentes)
        {
            var stock = await _stock.ObtenerAsync(empresaId, id, ct).ConfigureAwait(false);
            resultado[id] = ReglaReparto.Redondear(stock.Huecos.Where(h => h.AlmacenId == almacenId && !stock.ParaServir.Caducado(h)).Sum(h => h.Cantidad));
        }

        return resultado;
    }

    public async Task<ReglasFabricado> ReglasAsync(Guid productoId, CancellationToken ct = default)
    {
        var reglas = (await _articulos.ObtenerAsync(productoId, ct).ConfigureAwait(false)).Lotes;
        return new ReglasFabricado(reglas.Trazabilidad.ToString(), reglas.VidaUtilDias);
    }
}

/// <summary>Factoría en tiempo de diseño para migraciones.</summary>
public sealed class ProduccionDbContextFactory : IDesignTimeDbContextFactory<ProduccionDbContext>
{
    public ProduccionDbContext CreateDbContext(string[] args)
    {
        var conexion = Environment.GetEnvironmentVariable("ALXOR_MIGRACIONES_CONEXION")
            ?? "Host=localhost;Port=5432;Database=alxor;Username=postgres;Password=postgres";
        var opciones = new DbContextOptionsBuilder<ProduccionDbContext>().UseNpgsql(conexion).Options;
        return new ProduccionDbContext(opciones, new PublicadorInactivo(), new ContextoVacio());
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
