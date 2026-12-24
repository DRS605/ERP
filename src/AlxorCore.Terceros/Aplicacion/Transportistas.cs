using AlxorCore.Nucleo.Aplicacion;
using AlxorCore.Nucleo.Comun;
using AlxorCore.Nucleo.Resultados;
using AlxorCore.Nucleo.Tiempo;
using AlxorCore.Terceros.Dominio;

namespace AlxorCore.Terceros.Aplicacion;

/// <summary>Vehículo de un transportista (la carga útil, calculada).</summary>
public sealed record VehiculoTransportistaDto(Guid Id, string Matricula, TipoVehiculo Tipo, string? MarcaModelo, int? TaraKg, int? MmaKg, int? CargaUtilKg, bool Refrigerado, bool EquipoAdr, bool Activo)
{
    public static VehiculoTransportistaDto Desde(VehiculoTransportista v) =>
        new(v.Id, v.Matricula, v.Tipo, v.MarcaModelo, v.TaraKg, v.MmaKg, v.CargaUtilKg, v.Refrigerado, v.EquipoAdr, v.Activo);
}

/// <summary>Conductor de un transportista.</summary>
public sealed record ConductorTransportistaDto(Guid Id, string Nombre, string? Documento, string? Telefono, string? Permiso, DateOnly? AdrHasta, bool Activo)
{
    public static ConductorTransportistaDto Desde(ConductorTransportista c) => new(c.Id, c.Nombre, c.Documento, c.Telefono, c.Permiso, c.AdrHasta, c.Activo);
}

/// <summary>Cuántas rutas cubre un transportista y de cuántos clientes y proveedores es el habitual.</summary>
public sealed record UsoMaestroTransportista(int Rutas, int Clientes, int Proveedores)
{
    public static readonly UsoMaestroTransportista Ninguno = new(0, 0, 0);
}

/// <summary>Vista de un transportista: ficha, vehículos, conductores, su acreedor de portes y lo que lo tiene asignado.</summary>
public sealed record TransportistaDto(
    Guid Id,
    string? Codigo,
    string Nombre,
    string? NifFiscal,
    Guid? SujetoId,
    TipoTransportista Tipo,
    string? Telefono,
    string? Email,
    string? Calle,
    string? CodigoPostal,
    string? Poblacion,
    string? Provincia,
    string Pais,
    string? Autorizacion,
    Guid? ProveedorId,
    string? Proveedor,
    string? Observaciones,
    bool Activo,
    DateTimeOffset? FechaBaja,
    DateTimeOffset CreadoEn,
    DateTimeOffset ActualizadoEn,
    IReadOnlyList<VehiculoTransportistaDto> Vehiculos,
    IReadOnlyList<ConductorTransportistaDto> Conductores,
    int Rutas,
    int Clientes,
    int Proveedores)
{
    public static TransportistaDto Desde(Transportista t, string? proveedor = null, UsoMaestroTransportista? uso = null)
    {
        var u = uso ?? UsoMaestroTransportista.Ninguno;
        return new(t.Id, t.Codigo, t.Nombre, t.NifFiscal, t.SujetoId, t.Tipo, t.Telefono, t.Email,
            Vacio(t.Direccion.Calle), Vacio(t.Direccion.CodigoPostal), Vacio(t.Direccion.Poblacion), Vacio(t.Direccion.Provincia), t.Direccion.Pais,
            t.Autorizacion, t.ProveedorId, proveedor, t.Observaciones, t.Activo, t.FechaBaja, t.CreadoEn, t.ActualizadoEn,
            t.Vehiculos.OrderByDescending(v => v.Activo).ThenBy(v => v.Matricula, StringComparer.Ordinal).Select(VehiculoTransportistaDto.Desde).ToList(),
            t.Conductores.OrderByDescending(c => c.Activo).ThenBy(c => c.Nombre, StringComparer.CurrentCultureIgnoreCase).Select(ConductorTransportistaDto.Desde).ToList(),
            u.Rutas, u.Clientes, u.Proveedores);
    }

    private static string? Vacio(string valor) => valor.Length == 0 ? null : valor;
}

/// <summary>Vehículo tal como llega de la ficha (sin id: es nuevo).</summary>
public sealed record DatosVehiculoTransportista(Guid? Id, string? Matricula, TipoVehiculo Tipo = TipoVehiculo.Rigido, string? MarcaModelo = null,
    int? TaraKg = null, int? MmaKg = null, bool Refrigerado = false, bool Activo = true, bool EquipoAdr = false);

/// <summary>Conductor tal como llega de la ficha (sin id: es nuevo).</summary>
public sealed record DatosConductorTransportista(Guid? Id, string? Nombre, string? Documento = null, string? Telefono = null, string? Permiso = null, bool Activo = true, DateOnly? AdrHasta = null);

/// <summary>Datos para crear o editar un transportista (en la edición se fusionan sobre la ficha guardada).</summary>
public sealed record DatosTransportista(
    string Nombre,
    string? Codigo = null,
    string? NifFiscal = null,
    string? Telefono = null,
    string? Email = null,
    bool? Activo = null,
    TipoTransportista Tipo = TipoTransportista.Carretera,
    string? Calle = null,
    string? CodigoPostal = null,
    string? Poblacion = null,
    string? Provincia = null,
    string? Pais = null,
    string? Autorizacion = null,
    Guid? ProveedorId = null,
    string? Observaciones = null,
    IReadOnlyList<DatosVehiculoTransportista>? Vehiculos = null,
    IReadOnlyList<DatosConductorTransportista>? Conductores = null);

/// <summary>Ruta de reparto que cubre un transportista.</summary>
public sealed record RutaDeTransportistaDto(Guid Id, string? Codigo, string Nombre, string DiasTexto, bool Activa);

/// <summary>Cliente o proveedor que tiene al transportista como habitual.</summary>
public sealed record TerceroDeTransportistaDto(Guid Id, string? Codigo, string Nombre, string? Poblacion, bool Activo);

/// <summary>Lo que tiene asignado al transportista: rutas que cubre y clientes y proveedores de los que es el habitual.</summary>
public sealed record UsoTransportistaDto(
    IReadOnlyList<RutaDeTransportistaDto> Rutas,
    IReadOnlyList<TerceroDeTransportistaDto> Clientes,
    IReadOnlyList<TerceroDeTransportistaDto> Proveedores);

/// <summary>Resultado de pasar a otro transportista sus rutas y los clientes y proveedores que lo tienen como habitual.</summary>
public sealed record TraspasoTransportistaDto(int Rutas, int Clientes, int Proveedores, Guid? DestinoId, string? Destino);

/// <summary>Rutas, clientes y proveedores que tienen asignado un transportista (entidades para modificarse).</summary>
public sealed record AsignadosTransportista(IReadOnlyList<ZonaReparto> Rutas, IReadOnlyList<Cliente> Clientes, IReadOnlyList<Proveedor> Proveedores);

/// <summary>Repositorio de transportistas (maestro del grupo).</summary>
public interface IRepositorioTransportistas
{
    Task<IReadOnlyList<Transportista>> ListarAsync(Guid grupoId, bool soloActivos, CancellationToken ct = default);

    Task<Transportista?> ObtenerPorIdAsync(Guid id, CancellationToken ct = default);

    Task<bool> ExisteNombreAsync(Guid grupoId, string nombre, Guid? exceptoId, CancellationToken ct = default);

    Task<bool> ExisteCodigoAsync(Guid grupoId, string codigo, Guid? exceptoId, CancellationToken ct = default);

    Task<string> SiguienteCodigoAsync(Guid grupoId, CancellationToken ct = default);

    /// <summary>El código que se daría ahora, para enseñarlo en una ficha nueva: no espera turno ni lo guarda para nadie.</summary>
    Task<string> CodigoPropuestoAsync(Guid grupoId, CancellationToken ct = default);

    /// <summary>Rutas, clientes y proveedores que tienen asignado cada transportista (los que no tienen nada no aparecen).</summary>
    Task<IReadOnlyDictionary<Guid, UsoMaestroTransportista>> UsosAsync(CancellationToken ct = default);

    /// <summary>Nombre (comercial o razón social) de las fichas de acreedor indicadas.</summary>
    Task<IReadOnlyDictionary<Guid, string>> NombresAcreedoresAsync(IReadOnlyCollection<Guid> proveedorIds, CancellationToken ct = default);

    /// <summary>Rutas que cubre y clientes y proveedores que lo tienen como habitual.</summary>
    Task<UsoTransportistaDto> UsoAsync(Guid transportistaId, CancellationToken ct = default);

    /// <summary>Rutas, clientes y proveedores que lo tienen asignado, cargados para modificarse (traspaso).</summary>
    Task<AsignadosTransportista> AsignadosAsync(Guid transportistaId, CancellationToken ct = default);

    void Agregar(Transportista transportista);

    void Eliminar(Transportista transportista);
}

/// <summary>Caso de uso: listar los transportistas (con su acreedor de portes y lo que tienen asignado).</summary>
public sealed class ListarTransportistas
{
    private readonly IRepositorioTransportistas _repositorio;

    public ListarTransportistas(IRepositorioTransportistas repositorio) => _repositorio = repositorio;

    public async Task<IReadOnlyList<TransportistaDto>> EjecutarAsync(Guid grupoId, bool soloActivos, CancellationToken ct = default)
    {
        var transportistas = await _repositorio.ListarAsync(grupoId, soloActivos, ct).ConfigureAwait(false);
        var usos = await _repositorio.UsosAsync(ct).ConfigureAwait(false);
        var acreedores = await _repositorio.NombresAcreedoresAsync(
            transportistas.Where(t => t.ProveedorId is not null).Select(t => t.ProveedorId!.Value).Distinct().ToList(), ct).ConfigureAwait(false);
        return transportistas
            .OrderBy(t => t.Nombre, StringComparer.CurrentCultureIgnoreCase)
            .Select(t => TransportistaDto.Desde(t, t.ProveedorId is { } p ? acreedores.GetValueOrDefault(p) : null, usos.GetValueOrDefault(t.Id)))
            .ToList();
    }
}

/// <summary>Caso de uso: la ficha de un transportista.</summary>
public sealed class ObtenerTransportista
{
    private readonly IRepositorioTransportistas _repositorio;

    public ObtenerTransportista(IRepositorioTransportistas repositorio) => _repositorio = repositorio;

    public async Task<Resultado<TransportistaDto>> EjecutarAsync(Guid id, CancellationToken ct = default)
    {
        var t = await _repositorio.ObtenerPorIdAsync(id, ct).ConfigureAwait(false);
        return t is null ? Resultado.Fallo<TransportistaDto>(NoEncontrado()) : Resultado.Ok(await VistaAsync(t, ct).ConfigureAwait(false));
    }

    public async Task<TransportistaDto> VistaAsync(Transportista t, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(t);
        var acreedor = t.ProveedorId is { } p
            ? (await _repositorio.NombresAcreedoresAsync([p], ct).ConfigureAwait(false)).GetValueOrDefault(p)
            : null;
        var usos = await _repositorio.UsosAsync(ct).ConfigureAwait(false);
        return TransportistaDto.Desde(t, acreedor, usos.GetValueOrDefault(t.Id));
    }

    internal static Error NoEncontrado() => Error.NoEncontrado("transportista.no_encontrado", "No existe ese transportista.");
}

/// <summary>Casos de uso de la ficha: alta y modificación (código, identidad, acreedor de portes, vehículos y conductores).</summary>
public sealed class FichaTransportistas
{
    private readonly IRepositorioTransportistas _repositorio;
    private readonly IRepositorioProveedores _proveedores;
    private readonly IdentidadTerceros _identidad;
    private readonly IUnidadDeTrabajoTerceros _unidad;
    private readonly IReloj _reloj;
    private readonly ObtenerTransportista _vista;

    public FichaTransportistas(IRepositorioTransportistas repositorio, IRepositorioProveedores proveedores, IdentidadTerceros identidad,
        IUnidadDeTrabajoTerceros unidad, IReloj reloj, ObtenerTransportista vista)
    {
        _repositorio = repositorio;
        _proveedores = proveedores;
        _identidad = identidad;
        _unidad = unidad;
        _reloj = reloj;
        _vista = vista;
    }

    public async Task<Resultado<TransportistaDto>> CrearAsync(Guid grupoId, DatosTransportista datos, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(datos);
        var direccion = Domicilio(datos, null);
        if (direccion.EsFallo)
        {
            return Resultado.Fallo<TransportistaDto>(direccion.Error);
        }

        var creado = Transportista.Crear(grupoId, Ficha(datos, direccion.Valor), _reloj);
        if (creado.EsFallo)
        {
            return Resultado.Fallo<TransportistaDto>(creado.Error);
        }

        var t = creado.Valor;
        var codigo = Transportista.NormalizarCodigo(datos.Codigo) ?? await _repositorio.SiguienteCodigoAsync(grupoId, ct).ConfigureAwait(false);
        var r = await CompletarAsync(t, grupoId, codigo, datos, esAlta: true, null, ct).ConfigureAwait(false);
        if (r.EsFallo)
        {
            return Resultado.Fallo<TransportistaDto>(r.Error);
        }

        if (datos.Activo == false)
        {
            t.Desactivar(_reloj);
        }

        _repositorio.Agregar(t);
        await _unidad.GuardarCambiosAsync(ct).ConfigureAwait(false);
        return Resultado.Ok(await _vista.VistaAsync(t, ct).ConfigureAwait(false));
    }

    public async Task<Resultado<TransportistaDto>> ActualizarAsync(Guid grupoId, Guid id, DatosTransportista datos, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(datos);
        var t = await _repositorio.ObtenerPorIdAsync(id, ct).ConfigureAwait(false);
        if (t is null)
        {
            return Resultado.Fallo<TransportistaDto>(ObtenerTransportista.NoEncontrado());
        }

        var direccion = Domicilio(datos, t.Direccion);
        if (direccion.EsFallo)
        {
            return Resultado.Fallo<TransportistaDto>(direccion.Error);
        }

        var nifAnterior = t.NifFiscal;
        var sinSujeto = t.SujetoId is null;
        var cambio = t.Actualizar(Ficha(datos, direccion.Valor), _reloj);
        if (cambio.EsFallo)
        {
            return Resultado.Fallo<TransportistaDto>(cambio.Error);
        }

        var codigo = Transportista.NormalizarCodigo(datos.Codigo) ?? t.Codigo ?? await _repositorio.SiguienteCodigoAsync(grupoId, ct).ConfigureAwait(false);
        var r = await CompletarAsync(t, grupoId, codigo, datos, esAlta: sinSujeto, nifAnterior, ct).ConfigureAwait(false);
        if (r.EsFallo)
        {
            return Resultado.Fallo<TransportistaDto>(r.Error);
        }

        if (datos.Activo is { } activo && activo != t.Activo)
        {
            if (activo)
            {
                t.Reactivar(_reloj);
            }
            else
            {
                t.Desactivar(_reloj);
            }
        }

        await _unidad.GuardarCambiosAsync(ct).ConfigureAwait(false);
        return Resultado.Ok(await _vista.VistaAsync(t, ct).ConfigureAwait(false));
    }

    private static DatosFichaTransportista Ficha(DatosTransportista d, Direccion direccion) =>
        new(d.Nombre, d.NifFiscal, d.Tipo, d.Telefono, d.Email, direccion, d.Autorizacion, d.ProveedorId, d.Observaciones);

    // El código postal se valida al darlo de alta o al cambiarlo (los datos antiguos sin tocar no se rechazan).
    private static Resultado<Direccion> Domicilio(DatosTransportista d, Direccion? anterior)
    {
        var direccion = Direccion.Crear(d.Calle, d.CodigoPostal, d.Poblacion, d.Provincia, d.Pais);
        return direccion.Completar(direccion.CambiaCodigoPostal(anterior));
    }

    private async Task<Resultado> CompletarAsync(Transportista t, Guid grupoId, string codigo, DatosTransportista datos, bool esAlta, string? nifAnterior, CancellationToken ct)
    {
        if (codigo.Length > Transportista.LongitudMaximaCodigo)
        {
            return Resultado.Fallo(Error.Validacion("transportista.codigo_largo", $"El código del transportista no puede pasar de {Transportista.LongitudMaximaCodigo} caracteres."));
        }

        if (await _repositorio.ExisteCodigoAsync(grupoId, codigo, t.Id, ct).ConfigureAwait(false))
        {
            return Resultado.Fallo(Error.Conflicto("transportista.codigo_repetido", $"Ya hay un transportista con el código «{codigo}»."));
        }

        if (await _repositorio.ExisteNombreAsync(grupoId, t.Nombre, t.Id, ct).ConfigureAwait(false))
        {
            return Resultado.Fallo(Error.Validacion("transportista.duplicado", $"Ya existe un transportista «{t.Nombre}»."));
        }

        t.EstablecerCodigo(codigo);

        if (t.ProveedorId is { } prov)
        {
            var acreedor = await _proveedores.ObtenerPorIdAsync(prov, ct).ConfigureAwait(false);
            if (acreedor is null)
            {
                return Resultado.Fallo(Error.Validacion("transportista.acreedor_no_existe", "La ficha de acreedor indicada no existe."));
            }

            if (!acreedor.EsAcreedor)
            {
                return Resultado.Fallo(Error.Validacion("transportista.no_es_acreedor",
                    $"«{acreedor.NombreComercial ?? acreedor.Nombre}» es un proveedor de mercancía, no un acreedor: los portes los factura un acreedor (tipo transportista)."));
            }
        }

        if (datos.Vehiculos is not null || esAlta)
        {
            var vehiculos = t.EstablecerVehiculos(
                datos.Vehiculos?.Select(v => new DatosVehiculo(v.Id, v.Matricula, v.Tipo, v.MarcaModelo, v.TaraKg, v.MmaKg, v.Refrigerado, v.Activo, v.EquipoAdr)).ToList(), _reloj);
            if (vehiculos.EsFallo)
            {
                return vehiculos;
            }
        }

        if (datos.Conductores is not null || esAlta)
        {
            var conductores = t.EstablecerConductores(
                datos.Conductores?.Select(c => new DatosConductor(c.Id, c.Nombre, c.Documento, c.Telefono, c.Permiso, c.Activo, c.AdrHasta)).ToList(), _reloj);
            if (conductores.EsFallo)
            {
                return conductores;
            }
        }

        return await _identidad.AsignarAsync(t, esAlta, nifAnterior, null, t.Direccion.Pais, ct).ConfigureAwait(false);
    }
}

/// <summary>Caso de uso: dar de baja, reactivar o eliminar un transportista (solo se elimina si no se ha usado).</summary>
public sealed class BajasTransportistas
{
    private readonly IRepositorioTransportistas _repositorio;
    private readonly IComprobadorUso _uso;
    private readonly IUnidadDeTrabajoTerceros _unidad;
    private readonly IReloj _reloj;

    public BajasTransportistas(IRepositorioTransportistas repositorio, IComprobadorUso uso, IUnidadDeTrabajoTerceros unidad, IReloj reloj)
    {
        _repositorio = repositorio;
        _uso = uso;
        _unidad = unidad;
        _reloj = reloj;
    }

    public async Task<Resultado<BajaDto>> CambiarEstadoAsync(Guid id, bool activo, CancellationToken ct = default)
    {
        var t = await _repositorio.ObtenerPorIdAsync(id, ct).ConfigureAwait(false);
        if (t is null)
        {
            return Resultado.Fallo<BajaDto>(ObtenerTransportista.NoEncontrado());
        }

        if (activo)
        {
            t.Reactivar(_reloj);
        }
        else
        {
            t.Desactivar(_reloj);
        }

        await _unidad.GuardarCambiosAsync(ct).ConfigureAwait(false);
        return Resultado.Ok(new BajaDto(id, false, t.Activo));
    }

    public async Task<Resultado<BajaDto>> EliminarAsync(Guid id, CancellationToken ct = default)
    {
        var t = await _repositorio.ObtenerPorIdAsync(id, ct).ConfigureAwait(false);
        if (t is null)
        {
            return Resultado.Fallo<BajaDto>(ObtenerTransportista.NoEncontrado());
        }

        var uso = await _uso.BuscarUsoAsync(TiposRegistro.Transportista, id, ct).ConfigureAwait(false);
        if (uso is not null)
        {
            return Resultado.Fallo<BajaDto>(Bajas.EnUso("transportista", "el transportista", uso));
        }

        _repositorio.Eliminar(t);
        await _unidad.GuardarCambiosAsync(ct).ConfigureAwait(false);
        return Resultado.Ok(new BajaDto(id, true, false));
    }
}

/// <summary>Casos de uso: lo que tiene asignado un transportista y su traspaso a otro.</summary>
public sealed class UsoTransportistas
{
    private readonly IRepositorioTransportistas _repositorio;
    private readonly IUnidadDeTrabajoTerceros _unidad;
    private readonly IReloj _reloj;

    public UsoTransportistas(IRepositorioTransportistas repositorio, IUnidadDeTrabajoTerceros unidad, IReloj reloj)
    {
        _repositorio = repositorio;
        _unidad = unidad;
        _reloj = reloj;
    }

    public async Task<Resultado<UsoTransportistaDto>> ListarAsync(Guid id, CancellationToken ct = default) =>
        await _repositorio.ObtenerPorIdAsync(id, ct).ConfigureAwait(false) is null
            ? Resultado.Fallo<UsoTransportistaDto>(ObtenerTransportista.NoEncontrado())
            : Resultado.Ok(await _repositorio.UsoAsync(id, ct).ConfigureAwait(false));

    /// <summary>
    /// Pasa a otro transportista de alta (o a ninguno) sus rutas y los clientes y proveedores que lo tienen como habitual.
    /// Los documentos ya hechos no cambian.
    /// </summary>
    public async Task<Resultado<TraspasoTransportistaDto>> TraspasarAsync(Guid id, Guid? destinoId, CancellationToken ct = default)
    {
        if (await _repositorio.ObtenerPorIdAsync(id, ct).ConfigureAwait(false) is null)
        {
            return Resultado.Fallo<TraspasoTransportistaDto>(ObtenerTransportista.NoEncontrado());
        }

        var destino = destinoId is { } d && d != Guid.Empty ? d : (Guid?)null;
        string? nombreDestino = null;
        if (destino is { } dest)
        {
            if (dest == id)
            {
                return Resultado.Fallo<TraspasoTransportistaDto>(Error.Validacion("transportista.traspaso_mismo", "Selecciona otro transportista: es el mismo."));
            }

            var otro = await _repositorio.ObtenerPorIdAsync(dest, ct).ConfigureAwait(false);
            if (otro is null)
            {
                return Resultado.Fallo<TraspasoTransportistaDto>(Error.NoEncontrado("transportista.traspaso_destino", "El transportista de destino no existe."));
            }

            if (!otro.Activo)
            {
                return Resultado.Fallo<TraspasoTransportistaDto>(Error.Validacion("transportista.traspaso_de_baja", $"«{otro.Nombre}» está de baja: selecciona uno de alta."));
            }

            nombreDestino = otro.Nombre;
        }

        var asignados = await _repositorio.AsignadosAsync(id, ct).ConfigureAwait(false);
        foreach (var ruta in asignados.Rutas)
        {
            ruta.CambiarTransportista(destino, _reloj);
        }

        foreach (var cliente in asignados.Clientes)
        {
            cliente.EstablecerTransportistaHabitual(destino);
        }

        foreach (var proveedor in asignados.Proveedores)
        {
            proveedor.EstablecerTransportistaHabitual(destino);
        }

        await _unidad.GuardarCambiosAsync(ct).ConfigureAwait(false);
        return Resultado.Ok(new TraspasoTransportistaDto(asignados.Rutas.Count, asignados.Clientes.Count, asignados.Proveedores.Count, destino, nombreDestino));
    }
}

/// <summary>Caso de uso: el código que se daría a un transportista nuevo.</summary>
public sealed class SiguienteCodigoTransportista
{
    private readonly IRepositorioTransportistas _repositorio;

    public SiguienteCodigoTransportista(IRepositorioTransportistas repositorio) => _repositorio = repositorio;

    public Task<string> EjecutarAsync(Guid grupoId, CancellationToken ct = default) => _repositorio.CodigoPropuestoAsync(grupoId, ct);
}

/// <summary>
/// Qué transportista proponer en un documento de venta cuando no se indica ninguno: el habitual del
/// cliente; si no tiene, el que cubre la ruta de su zona (la de su ficha o, si la ficha no la lleva, la de
/// su dirección de envío predeterminada). Los transportistas de baja y las zonas desactivadas se saltan.
/// </summary>
public sealed class PropuestaTransportista
{
    private readonly IRepositorioTransportistas _transportistas;
    private readonly IRepositorioZonasReparto _zonas;
    private readonly IRepositorioContactabilidad _contactabilidad;

    public PropuestaTransportista(IRepositorioTransportistas transportistas, IRepositorioZonasReparto zonas, IRepositorioContactabilidad contactabilidad)
    {
        _transportistas = transportistas;
        _zonas = zonas;
        _contactabilidad = contactabilidad;
    }

    public async Task<Transportista?> ParaClienteAsync(ClienteDto cliente, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(cliente);

        var habitual = await DeAltaAsync(cliente.TransportistaHabitualId, ct).ConfigureAwait(false);
        if (habitual is not null)
        {
            return habitual;
        }

        var zonaId = cliente.ZonaRepartoId;
        if (zonaId is null && cliente.SujetoId is { } sujetoId)
        {
            var envio = (await _contactabilidad.DireccionesAsync(sujetoId, ct).ConfigureAwait(false))
                .Where(d => d.Uso == UsoDireccion.Envio && d.ZonaRepartoId is not null)
                .OrderByDescending(d => d.Predeterminada)
                .FirstOrDefault();
            zonaId = envio?.ZonaRepartoId;
        }

        if (zonaId is not { } z)
        {
            return null;
        }

        var zona = await _zonas.ObtenerPorIdAsync(z, ct).ConfigureAwait(false);
        return zona is { Activa: true } ? await DeAltaAsync(zona.TransportistaId, ct).ConfigureAwait(false) : null;
    }

    private async Task<Transportista?> DeAltaAsync(Guid? id, CancellationToken ct)
    {
        if (id is not { } t)
        {
            return null;
        }

        var transportista = await _transportistas.ObtenerPorIdAsync(t, ct).ConfigureAwait(false);
        return transportista is { Activo: true } ? transportista : null;
    }
}
