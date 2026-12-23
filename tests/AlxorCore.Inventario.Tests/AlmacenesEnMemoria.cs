using AlxorCore.Inventario.Aplicacion;
using AlxorCore.Inventario.Dominio;

namespace AlxorCore.Inventario.Tests;

/// <summary>Los almacenes de una empresa, en memoria.</summary>
internal sealed class AlmacenesEnMemoria : IRepositorioAlmacenes
{
    private static readonly Guid Empresa = Guid.NewGuid();
    private readonly List<Almacen> _almacenes = [];
    private readonly List<Ubicacion> _ubicaciones = [];

    public Almacen Nuevo(string codigo, TipoAlmacen tipo = TipoAlmacen.Propio, bool sirveVentas = true)
    {
        var almacen = Almacen.Crear(Empresa, Guid.NewGuid(), new DatosAlmacen(codigo, codigo) { Tipo = tipo, SirveVentas = sirveVentas }).Valor;
        _almacenes.Add(almacen);
        return almacen;
    }

    public Ubicacion Ubicacion(Almacen almacen, string codigo, TipoUbicacion tipo = TipoUbicacion.Almacenaje, int? orden = null)
    {
        var ubicacion = Dominio.Ubicacion.Crear(Empresa, almacen.GrupoId, almacen.Id, new DatosUbicacion(codigo) { Tipo = tipo, OrdenPicking = orden }).Valor;
        _ubicaciones.Add(ubicacion);
        return ubicacion;
    }

    // Los cambios en los almacenes se ven al momento, como si se hubieran guardado.
    public Task<IReadOnlyList<AlmacenDto>> ListarAsync(CancellationToken ct = default) => Task.FromResult<IReadOnlyList<AlmacenDto>>(_almacenes.ConvertAll(AlmacenDto.Desde));

    public Task<Almacen?> ObtenerAsync(Guid id, CancellationToken ct = default) => Task.FromResult(_almacenes.Find(a => a.Id == id));

    public Task<IReadOnlyList<Ubicacion>> UbicacionesAsync(IReadOnlyCollection<Guid> ids, CancellationToken ct = default) =>
        Task.FromResult<IReadOnlyList<Ubicacion>>(_ubicaciones.Where(u => ids.Contains(u.Id)).ToList());

    public void Agregar(Almacen almacen) => _almacenes.Add(almacen);
    public void AgregarUbicacion(Ubicacion ubicacion) => _ubicaciones.Add(ubicacion);
    public Task<IReadOnlyList<UbicacionDto>> ListarUbicacionesAsync(Guid? almacenId = null, CancellationToken ct = default) => throw new NotSupportedException();
    public Task<IReadOnlyList<Ubicacion>> CargarUbicacionesAsync(Guid almacenId, CancellationToken ct = default) => throw new NotSupportedException();
    public Task<Almacen?> ObtenerPorDefectoAsync(Guid empresaId, CancellationToken ct = default) => throw new NotSupportedException();
    public Task<bool> ExisteCodigoAsync(string codigo, Guid? exceptoId, CancellationToken ct = default) => throw new NotSupportedException();
    public Task<IReadOnlyList<string>> CodigosOcupadosAsync(Guid almacenId, IReadOnlyCollection<string> codigos, Guid? exceptoId, CancellationToken ct = default) => throw new NotSupportedException();
    public Task<IReadOnlyDictionary<Guid, RecuentoAlmacen>> RecuentosAsync(Guid empresaId, CancellationToken ct = default) => throw new NotSupportedException();
    public Task<IReadOnlyList<StockDeEmpresa>> StockEnAsync(Guid almacenId, IReadOnlyCollection<Guid>? ubicaciones = null, CancellationToken ct = default) => throw new NotSupportedException();
    public Task<AlmacenPrincipal?> PrincipalAsync(Guid empresaId, CancellationToken ct = default) => throw new NotSupportedException();
    public void Agregar(AlmacenPrincipal principal) => throw new NotSupportedException();
    public void Eliminar(Almacen almacen) => throw new NotSupportedException();
    public void Eliminar(IEnumerable<Ubicacion> ubicaciones) => throw new NotSupportedException();
}
