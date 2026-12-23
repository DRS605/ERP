using AlxorCore.Inventario.Dominio;
using AlxorCore.Nucleo.Aplicacion;
using AlxorCore.Nucleo.Comun;
using AlxorCore.Nucleo.Resultados;
using AlxorCore.Nucleo.Tiempo;

namespace AlxorCore.Inventario.Aplicacion;

// ---------------------------------------------------------------------------- DTOs
public sealed record AlmacenDto(Guid Id, string Codigo, string Nombre, bool Activo, bool EsCompartido)
{
    /// <summary>La empresa del grupo que lo dio de alta.</summary>
    public Guid EmpresaId { get; init; }

    public TipoAlmacen Tipo { get; init; } = TipoAlmacen.Propio;

    public Guid? ClienteId { get; init; }

    public Guid? ProveedorId { get; init; }

    /// <summary>Quién tiene la mercancía, en un depósito.</summary>
    public string? Depositario { get; init; }

    public string? Matricula { get; init; }

    public bool SirveVentas { get; init; } = true;

    public Direccion Direccion { get; init; } = Direccion.Vacia;

    public string? Responsable { get; init; }

    public string? Telefono { get; init; }

    public string? Email { get; init; }

    public string? Horario { get; init; }

    public Guid? UbicacionEntradaId { get; init; }

    public Guid? CentroCosteId { get; init; }

    public string? CuentaExistencias { get; init; }

    public string? Observaciones { get; init; }

    public bool Bloqueado { get; init; }

    public string? MotivoBloqueo { get; init; }

    public DateOnly? BloqueadoDesde { get; init; }

    /// <summary>Es el principal de la empresa: adonde va lo que no dice almacén.</summary>
    public bool EsPrincipal { get; init; }

    /// <summary>Es de la empresa activa, y no de otra del grupo que lo comparte.</summary>
    public bool EsPropio { get; init; }

    public int Ubicaciones { get; init; }

    /// <summary>De cuántos artículos tiene existencias la empresa en él.</summary>
    public int Articulos { get; init; }

    public static AlmacenDto Desde(Almacen a)
    {
        ArgumentNullException.ThrowIfNull(a);
        return new(a.Id, a.Codigo, a.Nombre, a.Activo, a.EsCompartido)
        {
            EmpresaId = a.EmpresaId, Tipo = a.Tipo, ClienteId = a.ClienteId, ProveedorId = a.ProveedorId, Matricula = a.Matricula, SirveVentas = a.SirveVentas, Direccion = a.Direccion,
            Responsable = a.Responsable, Telefono = a.Telefono, Email = a.Email, Horario = a.Horario, UbicacionEntradaId = a.UbicacionEntradaId, CentroCosteId = a.CentroCosteId,
            CuentaExistencias = a.CuentaExistencias,
            Observaciones = a.Observaciones, Bloqueado = a.Bloqueado, MotivoBloqueo = a.MotivoBloqueo, BloqueadoDesde = a.BloqueadoDesde,
        };
    }
}

public sealed record UbicacionDto(Guid Id, Guid AlmacenId, string Codigo, string Nombre)
{
    public TipoUbicacion Tipo { get; init; } = TipoUbicacion.Almacenaje;

    public string? Zona { get; init; }

    public string? Pasillo { get; init; }

    public string? Estanteria { get; init; }

    public string? Altura { get; init; }

    public string? Hueco { get; init; }

    public int? OrdenPicking { get; init; }

    public decimal? CargaMaximaKg { get; init; }

    public decimal? CapacidadPales { get; init; }

    public decimal? VolumenM3 { get; init; }

    public string? Observaciones { get; init; }

    public bool Activa { get; init; } = true;

    public bool Bloqueada { get; init; }

    public string? MotivoBloqueo { get; init; }

    public DateOnly? BloqueadaDesde { get; init; }

    public static UbicacionDto Desde(Ubicacion u)
    {
        ArgumentNullException.ThrowIfNull(u);
        return new(u.Id, u.AlmacenId, u.Codigo, u.Nombre)
        {
            Tipo = u.Tipo, Zona = u.Zona, Pasillo = u.Pasillo, Estanteria = u.Estanteria, Altura = u.Altura, Hueco = u.Hueco, OrdenPicking = u.OrdenPicking,
            CargaMaximaKg = u.CargaMaximaKg, CapacidadPales = u.CapacidadPales, VolumenM3 = u.VolumenM3, Observaciones = u.Observaciones,
            Activa = u.Activa, Bloqueada = u.Bloqueada, MotivoBloqueo = u.MotivoBloqueo, BloqueadaDesde = u.BloqueadaDesde,
        };
    }
}

/// <summary>Una ubicación con lo que hay en ella de la empresa.</summary>
/// <param name="Kilos">Lo que pesa, según la ficha de cada artículo. Los que no tienen peso no suman.</param>
/// <param name="Metros">Los metros cúbicos que ocupa. Los que no tienen volumen no suman.</param>
public sealed record UbicacionOcupadaDto(UbicacionDto Ubicacion, int Articulos, decimal Kilos, decimal Metros, bool Sobrecargada);

/// <summary>Lo que hay de un artículo en un sitio.</summary>
/// <param name="Retenido">Por qué no se sirve ni se reserva. Null si se sirve.</param>
public sealed record ContenidoAlmacenDto(Guid ProductoId, string? Referencia, string Articulo, string? Unidad, Guid? UbicacionId, string? Ubicacion, string? Lote, DateOnly? Caducidad,
    decimal Cantidad, string? Retenido, Guid? LoteId = null);

/// <summary>Las existencias que tiene en un sitio cada empresa del grupo.</summary>
public sealed record StockDeEmpresa(Guid EmpresaId, string Empresa, int Articulos);

/// <summary>Cuántas ubicaciones y artículos con existencias tiene un almacén.</summary>
public sealed record RecuentoAlmacen(int Ubicaciones, int Articulos);

// ---------------------------------------------------------------------------- Puerto
public interface IRepositorioAlmacenes
{
    void Agregar(Almacen almacen);
    Task<Almacen?> ObtenerAsync(Guid id, CancellationToken ct = default);

    /// <summary>Lista los almacenes visibles para el contexto (los propios de la empresa y los compartidos del grupo). El aislamiento lo garantiza el filtro global.</summary>
    Task<IReadOnlyList<AlmacenDto>> ListarAsync(CancellationToken ct = default);
    void AgregarUbicacion(Ubicacion ubicacion);
    Task<IReadOnlyList<UbicacionDto>> ListarUbicacionesAsync(Guid? almacenId = null, CancellationToken ct = default);

    /// <summary>Carga (con seguimiento) las ubicaciones de un almacén para actualizarlas, p. ej. al alternar el compartido.</summary>
    Task<IReadOnlyList<Ubicacion>> CargarUbicacionesAsync(Guid almacenId, CancellationToken ct = default);

    /// <summary>Las ubicaciones con esos identificadores, para cambiarlas o para saber si se puede usar cada una.</summary>
    Task<IReadOnlyList<Ubicacion>> UbicacionesAsync(IReadOnlyCollection<Guid> ids, CancellationToken ct = default);

    /// <summary>
    /// Almacén por defecto de la empresa: el que ha elegido como principal; si no hay o ya no puede serlo, el primero (por código)
    /// de los suyos en uso o, si no tiene, de los compartidos del grupo que ve. Null si no hay ninguno.
    /// </summary>
    Task<Almacen?> ObtenerPorDefectoAsync(Guid empresaId, CancellationToken ct = default);

    /// <summary>¿Hay otro almacén a la vista con ese código?</summary>
    Task<bool> ExisteCodigoAsync(string codigo, Guid? exceptoId, CancellationToken ct = default);

    /// <summary>De esos códigos, los que ya tiene otra ubicación del almacén.</summary>
    Task<IReadOnlyList<string>> CodigosOcupadosAsync(Guid almacenId, IReadOnlyCollection<string> codigos, Guid? exceptoId, CancellationToken ct = default);

    /// <summary>Ubicaciones y artículos con existencias de cada almacén.</summary>
    Task<IReadOnlyDictionary<Guid, RecuentoAlmacen>> RecuentosAsync(Guid empresaId, CancellationToken ct = default);

    /// <summary>Las empresas del grupo con existencias en el almacén o, si se indican, en alguna de esas ubicaciones.</summary>
    Task<IReadOnlyList<StockDeEmpresa>> StockEnAsync(Guid almacenId, IReadOnlyCollection<Guid>? ubicaciones = null, CancellationToken ct = default);

    Task<AlmacenPrincipal?> PrincipalAsync(Guid empresaId, CancellationToken ct = default);
    void Agregar(AlmacenPrincipal principal);
    void Eliminar(Almacen almacen);
    void Eliminar(IEnumerable<Ubicacion> ubicaciones);
}

// ---------------------------------------------------------------------------- Comandos
public sealed record CompartirAlmacenComando(bool Compartido);

/// <summary>Qué se hace con unas ubicaciones.</summary>
public enum AccionUbicaciones
{
    Bloquear = 1,
    Desbloquear = 2,
    Activar = 3,
    Desactivar = 4,
    Eliminar = 5,
}

/// <param name="Motivo">Al bloquear, por qué.</param>
public sealed record AccionUbicacionesComando(IReadOnlyList<Guid> Ubicaciones, AccionUbicaciones Accion, string? Motivo = null);

/// <param name="Comunes">El tipo, la capacidad y las observaciones que llevan todas. Los demás campos no se usan.</param>
/// <param name="OrdenDesde">El orden de preparación de la primera; las demás van detrás, de una en una. Null = sin orden.</param>
/// <param name="Previsualizar">No da de alta nada: dice qué ubicaciones saldrían.</param>
public sealed record SerieUbicacionesComando(PatronUbicaciones Patron, DatosUbicacion? Comunes = null, int? OrdenDesde = null, bool Previsualizar = false);

/// <param name="Nuevas">Los códigos que se dan (o se darían) de alta.</param>
/// <param name="Existentes">Los que ya estaban y se dejan como están.</param>
public sealed record SerieUbicacionesDto(IReadOnlyList<string> Nuevas, IReadOnlyList<string> Existentes, bool Aplicada);

// ---------------------------------------------------------------------------- Lo que se puede hacer en un sitio
/// <summary>Un almacén o una ubicación en la que hay existencias.</summary>
/// <param name="Retenido">Por qué no sale solo lo que hay: bloqueado, en cuarentena… Null si sale.</param>
/// <param name="FueraDeVentas">El almacén no sirve ventas (un taller): se gasta, pero no se sirve ni se reserva.</param>
/// <param name="Orden">En qué lugar del recorrido se coge.</param>
public sealed record LugarStock(string? UbicacionCodigo, int Orden, string? Retenido, bool FueraDeVentas)
{
    public static readonly LugarStock Libre = new(null, Ubicacion.SinOrden, null, false);
}

/// <summary>
/// Dice qué se puede hacer en cada almacén y ubicación: si admite que entre algo, y si lo que hay se sirve. Es el único sitio
/// que lo decide para entradas, salidas, reservas, preparación, recuentos y reposición.
/// </summary>
public sealed class LugaresStock
{
    private readonly IRepositorioAlmacenes _almacenes;
    private IReadOnlyDictionary<Guid, AlmacenDto>? _leidos;

    public LugaresStock(IRepositorioAlmacenes almacenes) => _almacenes = almacenes;

    /// <summary>Null si en ese sitio puede entrar mercancía.</summary>
    /// <param name="deFuera">Llega de una compra o una fabricación, y no de otro almacén: al de tránsito solo se traspasa.</param>
    public async Task<Error?> AdmiteEntradaAsync(Guid almacenId, Guid? ubicacionId = null, bool deFuera = true, CancellationToken ct = default)
    {
        if (await ExisteAsync(almacenId, ct: ct).ConfigureAwait(false) is { } error)
        {
            return error;
        }

        // Si se acaba de crear en esta misma operación (el almacén general) aún no está en la lista.
        if (_leidos!.GetValueOrDefault(almacenId) is { } almacen)
        {
            if (!almacen.Activo)
            {
                return Error.Validacion("almacen.inactivo", $"El almacén {almacen.Nombre} está de baja: no puede entrar nada en él.");
            }

            if (almacen.Bloqueado)
            {
                return Error.Validacion("almacen.bloqueado", $"El almacén {almacen.Nombre} está bloqueado ({almacen.MotivoBloqueo}): no puede entrar nada en él.");
            }

            if (deFuera && almacen.Tipo == TipoAlmacen.Transito)
            {
                return Error.Validacion("almacen.transito", $"El almacén {almacen.Nombre} es de tránsito: solo le llega lo que se traspasa de otro.");
            }
        }

        if (ubicacionId is not { } id)
        {
            return null;
        }

        return await UbicacionAsync(almacenId, id, ct).ConfigureAwait(false) switch
        {
            { EsFallo: true } fallo => fallo.Error,
            { Valor: { Activa: false } u } => Error.Validacion("ubicacion.inactiva", $"La ubicación {u.Codigo} está de baja: no se puede guardar nada en ella."),
            { Valor: { Bloqueada: true } u } => Error.Validacion("ubicacion.bloqueada", $"La ubicación {u.Codigo} está bloqueada ({u.MotivoBloqueo}): no se puede guardar nada en ella."),
            _ => null,
        };
    }

    /// <summary>Null si el almacén existe y la ubicación, si se indica, es suya. Para movimientos a mano, que valen también en lo bloqueado.</summary>
    public async Task<Error?> ExisteAsync(Guid almacenId, Guid? ubicacionId = null, CancellationToken ct = default)
    {
        var leidos = await LeerAsync(ct).ConfigureAwait(false);
        if (!leidos.ContainsKey(almacenId) && await _almacenes.ObtenerAsync(almacenId, ct).ConfigureAwait(false) is null)
        {
            return Error.NoEncontrado("almacen.no_encontrado", "No se encontró el almacén.");
        }

        return ubicacionId is { } id && await UbicacionAsync(almacenId, id, ct).ConfigureAwait(false) is { EsFallo: true } fallo ? fallo.Error : null;
    }

    /// <summary>De esas ubicaciones, en las que se puede guardar algo.</summary>
    public async Task<IReadOnlySet<Guid>> EnUsoAsync(IReadOnlyCollection<Guid> ubicaciones, CancellationToken ct = default) =>
        (await _almacenes.UbicacionesAsync(ubicaciones, ct).ConfigureAwait(false)).Where(u => u is { Activa: true, Bloqueada: false }).Select(u => u.Id).ToHashSet();

    /// <summary>La ubicación en la que se deja lo que entra en un almacén. Null si no tiene, o si ahora no se puede usar.</summary>
    public async Task<Guid?> EntradaDeAsync(Guid almacenId, CancellationToken ct = default) =>
        (await LeerAsync(ct).ConfigureAwait(false)).GetValueOrDefault(almacenId)?.UbicacionEntradaId is { } entrada && (await EnUsoAsync([entrada], ct).ConfigureAwait(false)).Count > 0 ? entrada : null;

    /// <summary>El centro de coste del almacén, para lo que se consume de él. Solo en la empresa del almacén: los centros son de cada una.</summary>
    public async Task<Guid?> CentroAsync(Guid empresaId, Guid almacenId, CancellationToken ct = default) =>
        (await LeerAsync(ct).ConfigureAwait(false)).GetValueOrDefault(almacenId) is { } almacen && almacen.EmpresaId == empresaId ? almacen.CentroCosteId : null;

    /// <summary>Lo que hay que saber de cada sitio con existencias para repartir una salida.</summary>
    public async Task<Func<Guid, Guid?, LugarStock>> DeAsync(IEnumerable<(Guid AlmacenId, Guid? UbicacionId)> sitios, CancellationToken ct = default)
    {
        var pedidos = sitios.Distinct().ToList();
        if (pedidos.Count == 0)
        {
            return (_, _) => LugarStock.Libre;
        }

        var almacenes = await LeerAsync(ct).ConfigureAwait(false);
        var ids = pedidos.Where(s => s.UbicacionId is not null).Select(s => s.UbicacionId!.Value).Distinct().ToList();
        var ubicaciones = ids.Count == 0 ? [] : (await _almacenes.UbicacionesAsync(ids, ct).ConfigureAwait(false)).ToDictionary(u => u.Id);
        return (almacenId, ubicacionId) =>
        {
            var almacen = almacenes.GetValueOrDefault(almacenId);
            var ubicacion = ubicacionId is { } id ? ubicaciones.GetValueOrDefault(id) : null;
            return new LugarStock(ubicacion?.Codigo, ubicacion?.Orden ?? Ubicacion.SinOrden,
                almacen is { Bloqueado: true } ? $"el almacén {almacen.Nombre} está bloqueado ({almacen.MotivoBloqueo})" : ubicacion?.Retiene,
                almacen is not null && !(almacen.SirveVentas && almacen.Tipo != TipoAlmacen.Transito));
        };
    }

    private async Task<Resultado<Ubicacion>> UbicacionAsync(Guid almacenId, Guid ubicacionId, CancellationToken ct)
    {
        if ((await _almacenes.UbicacionesAsync([ubicacionId], ct).ConfigureAwait(false)) is not [var ubicacion])
        {
            return Resultado.Fallo<Ubicacion>(Error.NoEncontrado("ubicacion.no_encontrada", "No se encontró la ubicación."));
        }

        return ubicacion.AlmacenId == almacenId ? Resultado.Ok(ubicacion)
            : Resultado.Fallo<Ubicacion>(Error.Validacion("ubicacion.otro_almacen", $"La ubicación {ubicacion.Codigo} es de otro almacén."));
    }

    private async Task<IReadOnlyDictionary<Guid, AlmacenDto>> LeerAsync(CancellationToken ct) =>
        _leidos ??= (await _almacenes.ListarAsync(ct).ConfigureAwait(false)).ToDictionary(a => a.Id);
}

// ---------------------------------------------------------------------------- Almacenes
/// <summary>Alta, ficha, bloqueo, baja y borrado de los almacenes, y cuál es el principal de la empresa.</summary>
public sealed class GestionAlmacenes
{
    private static readonly Error NoEncontrado = Error.NoEncontrado("almacen.no_encontrado", "No se encontró el almacén.");

    private readonly IRepositorioAlmacenes _repo;
    private readonly ImputacionCentros _centros;
    private readonly IComprobadorUso _uso;
    private readonly IUnidadDeTrabajoInventario _unidad;
    private readonly IReloj _reloj;

    public GestionAlmacenes(IRepositorioAlmacenes repo, ImputacionCentros centros, IComprobadorUso uso, IUnidadDeTrabajoInventario unidad, IReloj reloj)
    {
        _repo = repo;
        _centros = centros;
        _uso = uso;
        _unidad = unidad;
        _reloj = reloj;
    }

    public async Task<IReadOnlyList<AlmacenDto>> ListarAsync(Guid empresaId, CancellationToken ct = default)
    {
        var almacenes = await _repo.ListarAsync(ct).ConfigureAwait(false);
        if (almacenes.Count == 0)
        {
            return almacenes;
        }

        var principal = (await _repo.ObtenerPorDefectoAsync(empresaId, ct).ConfigureAwait(false))?.Id;
        var recuentos = await _repo.RecuentosAsync(empresaId, ct).ConfigureAwait(false);
        return almacenes.Select(a => Completo(a, empresaId, principal, recuentos)).ToList();
    }

    public async Task<Resultado<AlmacenDto>> ObtenerAsync(Guid empresaId, Guid id, CancellationToken ct = default) =>
        (await ListarAsync(empresaId, ct).ConfigureAwait(false)).FirstOrDefault(a => a.Id == id) is { } almacen ? Resultado.Ok(almacen) : Resultado.Fallo<AlmacenDto>(NoEncontrado);

    public async Task<Resultado<AlmacenDto>> CrearAsync(Guid empresaId, Guid grupoId, DatosAlmacen datos, bool esCompartido = false, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(datos);
        var almacen = Almacen.Crear(empresaId, grupoId, datos with { UbicacionEntradaId = null }, esCompartido);
        if (almacen.EsFallo)
        {
            return Resultado.Fallo<AlmacenDto>(almacen.Error);
        }

        if (await ComprobarAsync(empresaId, almacen.Valor, null, ct).ConfigureAwait(false) is { } error)
        {
            return Resultado.Fallo<AlmacenDto>(error);
        }

        _repo.Agregar(almacen.Valor);
        await _unidad.GuardarCambiosAsync(ct).ConfigureAwait(false);
        return await ObtenerAsync(empresaId, almacen.Valor.Id, ct).ConfigureAwait(false);
    }

    public async Task<Resultado<AlmacenDto>> ActualizarAsync(Guid empresaId, Guid id, DatosAlmacen datos, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(datos);
        if (await _repo.ObtenerAsync(id, ct).ConfigureAwait(false) is not { } almacen)
        {
            return Resultado.Fallo<AlmacenDto>(NoEncontrado);
        }

        if (datos.Tipo == TipoAlmacen.Transito && almacen.Tipo != TipoAlmacen.Transito && await EsPrincipalAsync(empresaId, id, ct).ConfigureAwait(false))
        {
            return Resultado.Fallo<AlmacenDto>(EsPrincipal(almacen, "ponerlo de tránsito"));
        }

        if (datos.UbicacionEntradaId is { } entrada && entrada != Guid.Empty && entrada != almacen.UbicacionEntradaId)
        {
            var ubicaciones = await _repo.UbicacionesAsync([entrada], ct).ConfigureAwait(false);
            if (ubicaciones.Count == 0 || ubicaciones[0].AlmacenId != id || ubicaciones[0] is not { Activa: true, Bloqueada: false })
            {
                return Resultado.Fallo<AlmacenDto>(Error.Validacion("almacen.ubicacion_entrada", "La ubicación de entrada no es de este almacén, o no está en uso."));
            }
        }

        var centro = almacen.CentroCosteId;
        var actualizado = almacen.Actualizar(datos);
        if (actualizado.EsFallo)
        {
            return Resultado.Fallo<AlmacenDto>(actualizado.Error);
        }

        if (await ComprobarAsync(empresaId, almacen, centro, ct).ConfigureAwait(false) is { } error)
        {
            return Resultado.Fallo<AlmacenDto>(error);
        }

        await _unidad.GuardarCambiosAsync(ct).ConfigureAwait(false);
        return await ObtenerAsync(empresaId, id, ct).ConfigureAwait(false);
    }

    /// <summary>Lo hace el principal de la empresa: ahí irá lo que no diga almacén.</summary>
    public async Task<Resultado<AlmacenDto>> HacerPrincipalAsync(Guid empresaId, Guid id, CancellationToken ct = default)
    {
        if (await _repo.ObtenerAsync(id, ct).ConfigureAwait(false) is not { } almacen)
        {
            return Resultado.Fallo<AlmacenDto>(NoEncontrado);
        }

        if (!almacen.PuedeSerPrincipal)
        {
            return Resultado.Fallo<AlmacenDto>(Error.Validacion("almacen.no_puede_ser_principal",
                $"{almacen.Nombre} no puede ser el principal porque {(almacen.Tipo == TipoAlmacen.Transito ? "es de tránsito" : almacen.Bloqueado ? "está bloqueado" : "está de baja")}."));
        }

        if (await _repo.PrincipalAsync(empresaId, ct).ConfigureAwait(false) is { } actual)
        {
            actual.Cambiar(id);
        }
        else
        {
            _repo.Agregar(new AlmacenPrincipal(empresaId, id));
        }

        await _unidad.GuardarCambiosAsync(ct).ConfigureAwait(false);
        return await ObtenerAsync(empresaId, id, ct).ConfigureAwait(false);
    }

    public async Task<Resultado<AlmacenDto>> BloquearAsync(Guid empresaId, Guid id, string? motivo, CancellationToken ct = default)
    {
        if (await _repo.ObtenerAsync(id, ct).ConfigureAwait(false) is not { } almacen)
        {
            return Resultado.Fallo<AlmacenDto>(NoEncontrado);
        }

        if (!almacen.Bloqueado && await EsPrincipalAsync(empresaId, id, ct).ConfigureAwait(false))
        {
            return Resultado.Fallo<AlmacenDto>(EsPrincipal(almacen, "bloquearlo"));
        }

        var bloqueado = almacen.Bloquear(motivo, _reloj.Hoy);
        if (bloqueado.EsFallo)
        {
            return Resultado.Fallo<AlmacenDto>(bloqueado.Error);
        }

        await _unidad.GuardarCambiosAsync(ct).ConfigureAwait(false);
        return await ObtenerAsync(empresaId, id, ct).ConfigureAwait(false);
    }

    public async Task<Resultado<AlmacenDto>> DesbloquearAsync(Guid empresaId, Guid id, CancellationToken ct = default)
    {
        if (await _repo.ObtenerAsync(id, ct).ConfigureAwait(false) is not { } almacen)
        {
            return Resultado.Fallo<AlmacenDto>(NoEncontrado);
        }

        almacen.Desbloquear();
        await _unidad.GuardarCambiosAsync(ct).ConfigureAwait(false);
        return await ObtenerAsync(empresaId, id, ct).ConfigureAwait(false);
    }

    /// <summary>Lo da de baja o lo reactiva. Con existencias, de la empresa o de otra del grupo, no se puede dar de baja.</summary>
    public async Task<Resultado<AlmacenDto>> CambiarEstadoAsync(Guid empresaId, Guid id, bool activo, CancellationToken ct = default)
    {
        if (await _repo.ObtenerAsync(id, ct).ConfigureAwait(false) is not { } almacen)
        {
            return Resultado.Fallo<AlmacenDto>(NoEncontrado);
        }

        if (activo)
        {
            almacen.Activar();
        }
        else
        {
            if (almacen.Activo && await EsPrincipalAsync(empresaId, id, ct).ConfigureAwait(false))
            {
                return Resultado.Fallo<AlmacenDto>(EsPrincipal(almacen, "darlo de baja"));
            }

            if (await _repo.StockEnAsync(id, null, ct).ConfigureAwait(false) is { Count: > 0 } stock)
            {
                return Resultado.Fallo<AlmacenDto>(Error.Conflicto("almacen.con_existencias",
                    $"En {almacen.Nombre} hay existencias o reservas de {Textos.Articulos(stock, empresaId)}: traspásalas o dales salida antes de darlo de baja."));
            }

            almacen.Desactivar();
        }

        await _unidad.GuardarCambiosAsync(ct).ConfigureAwait(false);
        return await ObtenerAsync(empresaId, id, ct).ConfigureAwait(false);
    }

    /// <summary>Lo elimina con sus ubicaciones, si no se ha usado nunca.</summary>
    public async Task<Resultado<BajaDto>> EliminarAsync(Guid empresaId, Guid id, CancellationToken ct = default)
    {
        if (await _repo.ObtenerAsync(id, ct).ConfigureAwait(false) is not { } almacen)
        {
            return Resultado.Fallo<BajaDto>(NoEncontrado);
        }

        if (await _uso.BuscarUsoAsync(TiposRegistro.Almacen, id, ct).ConfigureAwait(false) is { } uso)
        {
            return Resultado.Fallo<BajaDto>(Bajas.EnUso("almacen", $"el almacén {almacen.Nombre}", uso));
        }

        _repo.Eliminar(await _repo.CargarUbicacionesAsync(id, ct).ConfigureAwait(false));
        _repo.Eliminar(almacen);
        await _unidad.GuardarCambiosAsync(ct).ConfigureAwait(false);
        return Resultado.Ok(new BajaDto(id, true, false));
    }

    /// <summary>
    /// Comparte o deja de compartir un almacén con el grupo; alinea sus ubicaciones con el mismo ámbito. Solo deja de compartirlo
    /// la empresa que lo dio de alta, y si las demás no tienen nada en él: dejarían de ver sus existencias.
    /// </summary>
    public async Task<Resultado<AlmacenDto>> FijarCompartidoAsync(Guid empresaId, Guid almacenId, bool compartido, CancellationToken ct = default)
    {
        if (await _repo.ObtenerAsync(almacenId, ct).ConfigureAwait(false) is not { } almacen)
        {
            return Resultado.Fallo<AlmacenDto>(NoEncontrado);
        }

        if (compartido)
        {
            almacen.Compartir();
        }
        else
        {
            if (almacen.EmpresaId != empresaId)
            {
                return Resultado.Fallo<AlmacenDto>(Error.Validacion("almacen.de_otra_empresa", "Este almacén lo comparte otra empresa del grupo: solo ella puede dejar de compartirlo."));
            }

            var otras = (await _repo.StockEnAsync(almacenId, null, ct).ConfigureAwait(false)).Where(s => s.EmpresaId != empresaId).ToList();
            if (otras.Count > 0)
            {
                return Resultado.Fallo<AlmacenDto>(Error.Conflicto("almacen.con_existencias_de_otras",
                    $"En {almacen.Nombre} hay existencias o reservas de {Textos.Articulos(otras, empresaId)}: si se deja de compartir, dejarían de verlas."));
            }

            almacen.DejarDeCompartir();
        }

        foreach (var u in await _repo.CargarUbicacionesAsync(almacenId, ct).ConfigureAwait(false))
        {
            u.FijarCompartido(compartido);
        }

        await _unidad.GuardarCambiosAsync(ct).ConfigureAwait(false);
        return await ObtenerAsync(empresaId, almacenId, ct).ConfigureAwait(false);
    }

    private async Task<Error?> ComprobarAsync(Guid empresaId, Almacen almacen, Guid? centroActual, CancellationToken ct)
    {
        if (await _repo.ExisteCodigoAsync(almacen.Codigo, almacen.Id, ct).ConfigureAwait(false))
        {
            return Error.Conflicto("almacen.codigo_repetido", $"Ya hay un almacén con el código «{almacen.Codigo}».");
        }

        return await _centros.ComprobarAsync(empresaId, almacen.CentroCosteId, centroActual, ct).ConfigureAwait(false);
    }

    private async Task<bool> EsPrincipalAsync(Guid empresaId, Guid id, CancellationToken ct) =>
        (await _repo.ObtenerPorDefectoAsync(empresaId, ct).ConfigureAwait(false))?.Id == id;

    private static Error EsPrincipal(Almacen almacen, string que) =>
        Error.Conflicto("almacen.es_principal", $"{almacen.Nombre} es el almacén principal de la empresa, al que va lo que no dice almacén. Antes de {que}, elige otro como principal.");

    private static AlmacenDto Completo(AlmacenDto a, Guid empresaId, Guid? principal, IReadOnlyDictionary<Guid, RecuentoAlmacen> recuentos)
    {
        var suyo = recuentos.GetValueOrDefault(a.Id);
        return a with { EsPrincipal = a.Id == principal, EsPropio = a.EmpresaId == empresaId, Ubicaciones = suyo?.Ubicaciones ?? 0, Articulos = suyo?.Articulos ?? 0 };
    }
}

// ---------------------------------------------------------------------------- Ubicaciones
/// <summary>Alta (de una en una o en serie), ficha, bloqueo, baja y borrado de las ubicaciones de un almacén, y lo que hay en ellas.</summary>
public sealed class GestionUbicaciones
{
    private static readonly Error NoEncontrada = Error.NoEncontrado("ubicacion.no_encontrada", "No se encontró la ubicación.");

    private readonly IRepositorioAlmacenes _repo;
    private readonly IRepositorioExistencias _existencias;
    private readonly IRepositorioLotes _lotes;
    private readonly IConsultaArticulosInventario _articulos;
    private readonly LugaresStock _lugares;
    private readonly IComprobadorUso _uso;
    private readonly IUnidadDeTrabajoInventario _unidad;
    private readonly IReloj _reloj;

    public GestionUbicaciones(IRepositorioAlmacenes repo, IRepositorioExistencias existencias, IRepositorioLotes lotes, IConsultaArticulosInventario articulos, LugaresStock lugares,
        IComprobadorUso uso, IUnidadDeTrabajoInventario unidad, IReloj reloj)
    {
        _repo = repo;
        _existencias = existencias;
        _lotes = lotes;
        _articulos = articulos;
        _lugares = lugares;
        _uso = uso;
        _unidad = unidad;
        _reloj = reloj;
    }

    public Task<IReadOnlyList<UbicacionDto>> ListarAsync(Guid? almacenId, CancellationToken ct = default) => _repo.ListarUbicacionesAsync(almacenId, ct);

    public async Task<Resultado<UbicacionDto>> ObtenerAsync(Guid id, CancellationToken ct = default) =>
        (await _repo.UbicacionesAsync([id], ct).ConfigureAwait(false)) is [var u] ? Resultado.Ok(UbicacionDto.Desde(u)) : Resultado.Fallo<UbicacionDto>(NoEncontrada);

    /// <summary>Las ubicaciones de un almacén con lo que hay en cada una y si pasa de lo que aguanta.</summary>
    public async Task<Resultado<IReadOnlyList<UbicacionOcupadaDto>>> OcupacionAsync(Guid empresaId, Guid almacenId, CancellationToken ct = default)
    {
        if (await _repo.ObtenerAsync(almacenId, ct).ConfigureAwait(false) is null)
        {
            return Resultado.Fallo<IReadOnlyList<UbicacionOcupadaDto>>(Error.NoEncontrado("almacen.no_encontrado", "No se encontró el almacén."));
        }

        var ubicaciones = await _repo.ListarUbicacionesAsync(almacenId, ct).ConfigureAwait(false);
        var existencias = (await _existencias.ListarPorAlmacenAsync(empresaId, almacenId, ct).ConfigureAwait(false)).Where(e => e.UbicacionId is not null && e.Cantidad > 0m).ToList();
        var articulos = await _articulos.PorIdsAsync(existencias.Select(e => e.ProductoId).Distinct().ToList(), ct).ConfigureAwait(false);
        var porUbicacion = existencias.ToLookup(e => e.UbicacionId!.Value);
        return Resultado.Ok<IReadOnlyList<UbicacionOcupadaDto>>(ubicaciones.Select(u =>
        {
            var suyas = porUbicacion[u.Id].ToList();
            var kilos = Math.Round(suyas.Sum(e => e.Cantidad * (articulos.GetValueOrDefault(e.ProductoId)?.Kilos ?? 0m)), 3, MidpointRounding.AwayFromZero);
            var metros = Math.Round(suyas.Sum(e => e.Cantidad * (articulos.GetValueOrDefault(e.ProductoId)?.Metros ?? 0m)), 3, MidpointRounding.AwayFromZero);
            return new UbicacionOcupadaDto(u, suyas.Select(e => e.ProductoId).Distinct().Count(), kilos, metros, kilos > (u.CargaMaximaKg ?? decimal.MaxValue) || metros > (u.VolumenM3 ?? decimal.MaxValue));
        }).ToList());
    }

    /// <summary>Lo que tiene la empresa en un almacén, o en una de sus ubicaciones.</summary>
    public async Task<Resultado<IReadOnlyList<ContenidoAlmacenDto>>> ContenidoAsync(Guid empresaId, Guid almacenId, Guid? ubicacionId = null, CancellationToken ct = default)
    {
        if (await _lugares.ExisteAsync(almacenId, ubicacionId, ct).ConfigureAwait(false) is { } error)
        {
            return Resultado.Fallo<IReadOnlyList<ContenidoAlmacenDto>>(error);
        }

        var existencias = (await _existencias.ListarPorAlmacenAsync(empresaId, almacenId, ct).ConfigureAwait(false))
            .Where(e => e.Cantidad != 0m && (ubicacionId is null || e.UbicacionId == ubicacionId)).ToList();
        var articulos = await _articulos.PorIdsAsync(existencias.Select(e => e.ProductoId).Distinct().ToList(), ct).ConfigureAwait(false);
        var lugar = await _lugares.DeAsync(existencias.Select(e => (e.AlmacenId, e.UbicacionId)), ct).ConfigureAwait(false);
        var lotes = (await _lotes.ListarConStockAsync(empresaId, null, almacenId, null, _reloj.Hoy, ct).ConfigureAwait(false))
            .GroupBy(l => (l.ProductoId, l.Lote)).ToDictionary(g => g.Key, g => g.First());
        return Resultado.Ok<IReadOnlyList<ContenidoAlmacenDto>>(existencias.Select(e =>
            {
                var articulo = articulos.GetValueOrDefault(e.ProductoId);
                var lote = e.Lote is { } l ? lotes.GetValueOrDefault((e.ProductoId, l)) : null;
                return new ContenidoAlmacenDto(e.ProductoId, articulo?.Referencia, articulo?.Nombre ?? "(artículo)", articulo?.Unidad, e.UbicacionId, e.UbicacionCodigo, e.Lote,
                    lote?.Caducidad, e.Cantidad, lugar(e.AlmacenId, e.UbicacionId).Retenido ?? lote?.Retenido, lote?.LoteId);
            })
            .OrderBy(c => c.Ubicacion ?? string.Empty, StringComparer.OrdinalIgnoreCase).ThenBy(c => c.Articulo, StringComparer.OrdinalIgnoreCase).ThenBy(c => c.Caducidad ?? DateOnly.MaxValue)
            .ToList());
    }

    public async Task<Resultado<UbicacionDto>> CrearAsync(Guid empresaId, Guid almacenId, DatosUbicacion datos, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(datos);
        if (await _repo.ObtenerAsync(almacenId, ct).ConfigureAwait(false) is not { } almacen)
        {
            return Resultado.Fallo<UbicacionDto>(Error.NoEncontrado("almacen.no_encontrado", "No se encontró el almacén."));
        }

        var ubicacion = Nueva(empresaId, almacen, datos);
        if (ubicacion.EsFallo)
        {
            return Resultado.Fallo<UbicacionDto>(ubicacion.Error);
        }

        if (await RepetidaAsync(almacenId, ubicacion.Valor.Codigo, null, ct).ConfigureAwait(false) is { } error)
        {
            return Resultado.Fallo<UbicacionDto>(error);
        }

        _repo.AgregarUbicacion(ubicacion.Valor);
        await _unidad.GuardarCambiosAsync(ct).ConfigureAwait(false);
        return Resultado.Ok(UbicacionDto.Desde(ubicacion.Valor));
    }

    /// <summary>Da de alta todas las de un pasillo o una zona. Las que ya están se dejan como están.</summary>
    public async Task<Resultado<SerieUbicacionesDto>> CrearSerieAsync(Guid empresaId, Guid almacenId, SerieUbicacionesComando c, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(c);
        if (await _repo.ObtenerAsync(almacenId, ct).ConfigureAwait(false) is not { } almacen)
        {
            return Resultado.Fallo<SerieUbicacionesDto>(Error.NoEncontrado("almacen.no_encontrado", "No se encontró el almacén."));
        }

        var serie = SerieUbicaciones.Generar(c.Patron ?? new PatronUbicaciones());
        if (serie.EsFallo)
        {
            return Resultado.Fallo<SerieUbicacionesDto>(serie.Error);
        }

        var ocupados = (await _repo.CodigosOcupadosAsync(almacenId, serie.Valor.Select(u => u.Codigo!).ToList(), null, ct).ConfigureAwait(false)).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var comunes = c.Comunes ?? new DatosUbicacion(null);
        var nuevas = new List<Ubicacion>();
        foreach (var (datos, i) in serie.Valor.Select((u, i) => (u, i)).Where(x => !ocupados.Contains(x.u.Codigo!)))
        {
            var ubicacion = Nueva(empresaId, almacen, datos with
            {
                Tipo = comunes.Tipo, CargaMaximaKg = comunes.CargaMaximaKg, CapacidadPales = comunes.CapacidadPales, VolumenM3 = comunes.VolumenM3, Observaciones = comunes.Observaciones,
                OrdenPicking = c.OrdenDesde + i,
            });
            if (ubicacion.EsFallo)
            {
                return Resultado.Fallo<SerieUbicacionesDto>(ubicacion.Error);
            }

            nuevas.Add(ubicacion.Valor);
        }

        if (!c.Previsualizar && nuevas.Count > 0)
        {
            nuevas.ForEach(_repo.AgregarUbicacion);
            await _unidad.GuardarCambiosAsync(ct).ConfigureAwait(false);
        }

        return Resultado.Ok(new SerieUbicacionesDto(nuevas.ConvertAll(u => u.Codigo), serie.Valor.Select(u => u.Codigo!).Where(ocupados.Contains).ToList(), !c.Previsualizar));
    }

    public async Task<Resultado<UbicacionDto>> ActualizarAsync(Guid id, DatosUbicacion datos, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(datos);
        if ((await _repo.UbicacionesAsync([id], ct).ConfigureAwait(false)) is not [var ubicacion])
        {
            return Resultado.Fallo<UbicacionDto>(NoEncontrada);
        }

        var actualizada = ubicacion.Actualizar(datos);
        if (actualizada.EsFallo)
        {
            return Resultado.Fallo<UbicacionDto>(actualizada.Error);
        }

        if (await RepetidaAsync(ubicacion.AlmacenId, ubicacion.Codigo, id, ct).ConfigureAwait(false) is { } error)
        {
            return Resultado.Fallo<UbicacionDto>(error);
        }

        await _unidad.GuardarCambiosAsync(ct).ConfigureAwait(false);
        return Resultado.Ok(UbicacionDto.Desde(ubicacion));
    }

    /// <summary>Bloquea, desbloquea, da de baja, reactiva o elimina varias a la vez: o todas o ninguna.</summary>
    /// <returns>Cuántas eran.</returns>
    public async Task<Resultado<int>> AplicarAsync(Guid empresaId, AccionUbicacionesComando c, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(c);
        var ids = (c.Ubicaciones ?? []).Distinct().ToList();
        if (ids.Count == 0 || !Enum.IsDefined(c.Accion))
        {
            return Resultado.Fallo<int>(Error.Validacion("ubicacion.sin_elegir", "Elige qué ubicaciones y qué hacer con ellas."));
        }

        var ubicaciones = await _repo.UbicacionesAsync(ids, ct).ConfigureAwait(false);
        if (ubicaciones.Count != ids.Count)
        {
            return Resultado.Fallo<int>(NoEncontrada);
        }

        if (await ComprobarAsync(empresaId, c, ubicaciones, ct).ConfigureAwait(false) is { } error)
        {
            return Resultado.Fallo<int>(error);
        }

        foreach (var u in ubicaciones)
        {
            var hecho = Aplicar(u, c);
            if (hecho.EsFallo)
            {
                return Resultado.Fallo<int>(hecho.Error);
            }
        }

        if (c.Accion == AccionUbicaciones.Eliminar)
        {
            _repo.Eliminar(ubicaciones);
        }

        // La que deja de estar en uso deja también de ser donde se deja lo que entra.
        if (c.Accion is AccionUbicaciones.Eliminar or AccionUbicaciones.Desactivar)
        {
            foreach (var almacenId in ubicaciones.Select(u => u.AlmacenId).Distinct())
            {
                if (await _repo.ObtenerAsync(almacenId, ct).ConfigureAwait(false) is { UbicacionEntradaId: { } entrada } almacen && ids.Contains(entrada))
                {
                    almacen.QuitarUbicacionEntrada();
                }
            }
        }

        await _unidad.GuardarCambiosAsync(ct).ConfigureAwait(false);
        return Resultado.Ok(ubicaciones.Count);
    }

    private async Task<Error?> ComprobarAsync(Guid empresaId, AccionUbicacionesComando c, IReadOnlyList<Ubicacion> ubicaciones, CancellationToken ct)
    {
        if (c.Accion == AccionUbicaciones.Desactivar)
        {
            foreach (var grupo in ubicaciones.GroupBy(u => u.AlmacenId))
            {
                var suyas = grupo.Select(u => u.Id).ToList();
                if (await _repo.StockEnAsync(grupo.Key, suyas, ct).ConfigureAwait(false) is { Count: > 0 } stock)
                {
                    return Error.Conflicto("ubicacion.con_existencias",
                        $"En {(suyas.Count == 1 ? $"la ubicación {grupo.First().Codigo}" : "alguna de esas ubicaciones")} hay existencias o reservas de {Textos.Articulos(stock, empresaId)}: cámbialas de sitio antes.");
                }
            }
        }

        if (c.Accion == AccionUbicaciones.Eliminar)
        {
            foreach (var u in ubicaciones)
            {
                if (await _uso.BuscarUsoAsync(TiposRegistro.Ubicacion, u.Id, ct).ConfigureAwait(false) is { } uso)
                {
                    return Bajas.EnUso("ubicacion", $"la ubicación {u.Codigo}", uso);
                }
            }
        }

        return null;
    }

    private Resultado Aplicar(Ubicacion u, AccionUbicacionesComando c)
    {
        switch (c.Accion)
        {
            case AccionUbicaciones.Bloquear:
                return u.Bloquear(c.Motivo, _reloj.Hoy);
            case AccionUbicaciones.Desbloquear:
                u.Desbloquear();
                break;
            case AccionUbicaciones.Activar:
                u.Activar();
                break;
            case AccionUbicaciones.Desactivar:
                u.Desactivar();
                break;
        }

        return Resultado.Ok();
    }

    /// <summary>La ubicación hereda el ámbito de su almacén: si es común al grupo, ella también.</summary>
    private static Resultado<Ubicacion> Nueva(Guid empresaId, Almacen almacen, DatosUbicacion datos) =>
        Ubicacion.Crear(almacen.EsCompartido ? almacen.EmpresaId : empresaId, almacen.GrupoId, almacen.Id, datos, almacen.EsCompartido);

    private async Task<Error?> RepetidaAsync(Guid almacenId, string codigo, Guid? exceptoId, CancellationToken ct) =>
        (await _repo.CodigosOcupadosAsync(almacenId, [codigo], exceptoId, ct).ConfigureAwait(false)).Count > 0
            ? Error.Conflicto("ubicacion.codigo_repetido", $"El almacén ya tiene una ubicación con el código «{codigo}».") : null;
}

internal static class Textos
{
    /// <summary>«3 artículos y 2 de Otra Empresa»: los de la empresa activa, sin decir de quién son.</summary>
    public static string Articulos(IReadOnlyList<StockDeEmpresa> stock, Guid empresaId) =>
        string.Join(" y ", stock.OrderBy(s => s.EmpresaId == empresaId ? 0 : 1)
            .Select(s => $"{s.Articulos} {(s.Articulos == 1 ? "artículo" : "artículos")}{(s.EmpresaId == empresaId ? string.Empty : $" de {s.Empresa}")}"));
}
