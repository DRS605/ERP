using AlxorCore.Nucleo.Consultas;
using AlxorCore.Nucleo.Resultados;
using AlxorCore.Nucleo.Tiempo;
using AlxorCore.Terceros.Dominio;

namespace AlxorCore.Terceros.Aplicacion;

/// <summary>Vista de un sujeto (identidad fiscal) con los roles que desempeña.</summary>
public sealed record SujetoDto(
    Guid Id,
    TipoSujeto Tipo,
    TipoIdentificadorFiscal TipoIdentificador,
    string? Identificador,
    string Nombre,
    string? PrimerApellido,
    string? SegundoApellido,
    string PaisEmisor,
    string NombreCompleto,
    bool EsIntracomunitario,
    bool Activo,
    bool EsCliente = false,
    bool EsProveedor = false,
    string? Telefono = null,
    string? Movil = null,
    string? Fax = null,
    string? Web = null)
{
    public static SujetoDto Desde(Sujeto s, bool esCliente = false, bool esProveedor = false) => new(
        s.Id, s.Tipo, s.TipoIdentificador, s.Identificador, s.Nombre, s.PrimerApellido, s.SegundoApellido,
        s.PaisEmisor, s.NombreCompleto, s.EsIntracomunitario, s.Activo, esCliente, esProveedor,
        s.Telefono, s.Movil, s.Fax, s.Web);
}

/// <summary>Datos de un sujeto para crear o actualizar.</summary>
public sealed record DatosSujeto(
    TipoSujeto Tipo,
    TipoIdentificadorFiscal TipoIdentificador,
    string? Identificador,
    string Nombre,
    string? PrimerApellido = null,
    string? SegundoApellido = null,
    string? PaisEmisor = "ES");

/// <summary>Repositorio de sujetos (escritura y resolución por identificador).</summary>
public interface IRepositorioSujetos
{
    Task<Sujeto?> ObtenerPorIdAsync(Guid id, CancellationToken ct = default);

    /// <summary>Busca un sujeto por su identificador fiscal normalizado dentro del grupo (dedupe por NIF).</summary>
    Task<Sujeto?> ObtenerPorIdentificadorAsync(Guid grupoId, string identificadorNormalizado, CancellationToken ct = default);

    void Agregar(Sujeto sujeto);
}

/// <summary>Consultas de lectura de sujetos (las usan la API y otros módulos).</summary>
public interface IConsultaSujetos
{
    Task<SujetoDto?> ObtenerAsync(Guid sujetoId, CancellationToken ct = default);

    Task<PaginaResultado<SujetoDto>> BuscarAsync(Guid grupoId, string? texto, bool incluirInactivos, Paginacion paginacion, CancellationToken ct = default);
}

/// <summary>Caso de uso: crear un sujeto, controlando que el identificador fiscal no esté duplicado.</summary>
public sealed class CrearSujeto
{
    private readonly IRepositorioSujetos _sujetos;
    private readonly IUnidadDeTrabajoTerceros _unidadDeTrabajo;
    private readonly IReloj _reloj;

    public CrearSujeto(IRepositorioSujetos sujetos, IUnidadDeTrabajoTerceros unidadDeTrabajo, IReloj reloj)
    {
        _sujetos = sujetos;
        _unidadDeTrabajo = unidadDeTrabajo;
        _reloj = reloj;
    }

    public async Task<Resultado<SujetoDto>> EjecutarAsync(Guid grupoId, DatosSujeto datos, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(datos);

        var sujeto = Sujeto.Crear(grupoId, datos.Tipo, datos.TipoIdentificador, datos.Identificador, datos.Nombre, datos.PrimerApellido, datos.SegundoApellido, _reloj, datos.PaisEmisor);
        if (sujeto.EsFallo)
        {
            return Resultado.Fallo<SujetoDto>(sujeto.Error);
        }

        if (sujeto.Valor.Identificador is { } ident)
        {
            var existente = await _sujetos.ObtenerPorIdentificadorAsync(grupoId, ident, ct).ConfigureAwait(false);
            if (existente is not null)
            {
                return Resultado.Fallo<SujetoDto>(Error.Conflicto("sujeto.identificador_duplicado", $"Ya existe un sujeto con el identificador {ident}."));
            }
        }

        _sujetos.Agregar(sujeto.Valor);
        await _unidadDeTrabajo.GuardarCambiosAsync(ct).ConfigureAwait(false);
        return Resultado.Ok(SujetoDto.Desde(sujeto.Valor));
    }
}

/// <summary>Caso de uso: actualizar un sujeto, respetando la unicidad del identificador fiscal.</summary>
public sealed class ActualizarSujeto
{
    private readonly IRepositorioSujetos _sujetos;
    private readonly IdentidadTerceros _identidad;
    private readonly IUnidadDeTrabajoTerceros _unidadDeTrabajo;
    private readonly IReloj _reloj;

    public ActualizarSujeto(IRepositorioSujetos sujetos, IdentidadTerceros identidad, IUnidadDeTrabajoTerceros unidadDeTrabajo, IReloj reloj)
    {
        _sujetos = sujetos;
        _identidad = identidad;
        _unidadDeTrabajo = unidadDeTrabajo;
        _reloj = reloj;
    }

    public async Task<Resultado<SujetoDto>> EjecutarAsync(Guid sujetoId, DatosSujeto datos, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(datos);

        var sujeto = await _sujetos.ObtenerPorIdAsync(sujetoId, ct).ConfigureAwait(false);
        if (sujeto is null)
        {
            return Resultado.Fallo<SujetoDto>(Error.NoEncontrado("sujeto.no_encontrado", "El sujeto no existe."));
        }

        var actualizado = sujeto.Actualizar(datos.Tipo, datos.TipoIdentificador, datos.Identificador, datos.Nombre, datos.PrimerApellido, datos.SegundoApellido, _reloj, datos.PaisEmisor);
        if (actualizado.EsFallo)
        {
            return Resultado.Fallo<SujetoDto>(actualizado.Error);
        }

        if (sujeto.Identificador is { } ident)
        {
            var otro = await _sujetos.ObtenerPorIdentificadorAsync(sujeto.GrupoId, ident, ct).ConfigureAwait(false);
            if (otro is not null && otro.Id != sujeto.Id)
            {
                return Resultado.Fallo<SujetoDto>(Error.Conflicto("sujeto.identificador_duplicado", $"Ya existe otro sujeto con el identificador {ident}."));
            }
        }

        // La razón social y el NIF son de la identidad: se copian a sus fichas de cliente, proveedor…
        await _identidad.PropagarDesdeSujetoAsync(sujeto, ct).ConfigureAwait(false);
        await _unidadDeTrabajo.GuardarCambiosAsync(ct).ConfigureAwait(false);
        return Resultado.Ok(SujetoDto.Desde(sujeto));
    }
}

/// <summary>
/// Caso de uso: <b>resolver o crear</b> un sujeto por su identificador fiscal. Es la pieza que evita
/// duplicar identidades: al dar de alta un cliente o un proveedor con NIF, se reutiliza el sujeto que
/// ya exista con ese identificador (devolviendo su id) o se crea uno nuevo si no hay ninguno.
/// </summary>
public sealed class ResolverOCrearSujeto
{
    private readonly IRepositorioSujetos _sujetos;
    private readonly IUnidadDeTrabajoTerceros _unidadDeTrabajo;
    private readonly IReloj _reloj;

    public ResolverOCrearSujeto(IRepositorioSujetos sujetos, IUnidadDeTrabajoTerceros unidadDeTrabajo, IReloj reloj)
    {
        _sujetos = sujetos;
        _unidadDeTrabajo = unidadDeTrabajo;
        _reloj = reloj;
    }

    /// <summary>Devuelve (sujeto, creado): creado=true si hubo que darlo de alta; false si ya existía.</summary>
    public async Task<Resultado<(SujetoDto Sujeto, bool Creado)>> EjecutarAsync(Guid grupoId, DatosSujeto datos, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(datos);

        var borrador = Sujeto.Crear(grupoId, datos.Tipo, datos.TipoIdentificador, datos.Identificador, datos.Nombre, datos.PrimerApellido, datos.SegundoApellido, _reloj, datos.PaisEmisor);
        if (borrador.EsFallo)
        {
            return Resultado.Fallo<(SujetoDto, bool)>(borrador.Error);
        }

        if (borrador.Valor.Identificador is { } ident)
        {
            var existente = await _sujetos.ObtenerPorIdentificadorAsync(grupoId, ident, ct).ConfigureAwait(false);
            if (existente is not null)
            {
                return Resultado.Ok((SujetoDto.Desde(existente), false));
            }
        }

        _sujetos.Agregar(borrador.Valor);
        await _unidadDeTrabajo.GuardarCambiosAsync(ct).ConfigureAwait(false);
        return Resultado.Ok((SujetoDto.Desde(borrador.Valor), true));
    }
}

/// <summary>Caso de uso: buscar sujetos (paginado, por nombre o identificador).</summary>
public sealed class BuscarSujetos
{
    private readonly IConsultaSujetos _consulta;

    public BuscarSujetos(IConsultaSujetos consulta) => _consulta = consulta;

    public Task<PaginaResultado<SujetoDto>> EjecutarAsync(Guid grupoId, string? texto, bool incluirInactivos, Paginacion paginacion, CancellationToken ct = default) =>
        _consulta.BuscarAsync(grupoId, texto, incluirInactivos, paginacion, ct);
}

/// <summary>Caso de uso: vincular un cliente a un sujeto (o desvincularlo con sujetoId nulo).</summary>
public sealed class VincularSujetoACliente
{
    private readonly IRepositorioClientes _clientes;
    private readonly IRepositorioSujetos _sujetos;
    private readonly IUnidadDeTrabajoTerceros _unidadDeTrabajo;

    public VincularSujetoACliente(IRepositorioClientes clientes, IRepositorioSujetos sujetos, IUnidadDeTrabajoTerceros unidadDeTrabajo)
    {
        _clientes = clientes;
        _sujetos = sujetos;
        _unidadDeTrabajo = unidadDeTrabajo;
    }

    public async Task<Resultado> EjecutarAsync(Guid clienteId, Guid? sujetoId, CancellationToken ct = default)
    {
        var cliente = await _clientes.ObtenerPorIdAsync(clienteId, ct).ConfigureAwait(false);
        if (cliente is null)
        {
            return Resultado.Fallo(Error.NoEncontrado("cliente.no_encontrado", "El cliente no existe."));
        }

        if (sujetoId is { } s && s != Guid.Empty)
        {
            var sujeto = await _sujetos.ObtenerPorIdAsync(s, ct).ConfigureAwait(false);
            if (sujeto is null)
            {
                return Resultado.Fallo(Error.NoEncontrado("sujeto.no_encontrado", "El sujeto no existe."));
            }
        }

        cliente.VincularSujeto(sujetoId);
        await _unidadDeTrabajo.GuardarCambiosAsync(ct).ConfigureAwait(false);
        return Resultado.Ok();
    }
}

/// <summary>Caso de uso: vincular un proveedor a un sujeto (o desvincularlo con sujetoId nulo).</summary>
public sealed class VincularSujetoAProveedor
{
    private readonly IRepositorioProveedores _proveedores;
    private readonly IRepositorioSujetos _sujetos;
    private readonly IUnidadDeTrabajoTerceros _unidadDeTrabajo;

    public VincularSujetoAProveedor(IRepositorioProveedores proveedores, IRepositorioSujetos sujetos, IUnidadDeTrabajoTerceros unidadDeTrabajo)
    {
        _proveedores = proveedores;
        _sujetos = sujetos;
        _unidadDeTrabajo = unidadDeTrabajo;
    }

    public async Task<Resultado> EjecutarAsync(Guid proveedorId, Guid? sujetoId, CancellationToken ct = default)
    {
        var proveedor = await _proveedores.ObtenerPorIdAsync(proveedorId, ct).ConfigureAwait(false);
        if (proveedor is null)
        {
            return Resultado.Fallo(Error.NoEncontrado("proveedor.no_encontrado", "El proveedor no existe."));
        }

        if (sujetoId is { } s && s != Guid.Empty)
        {
            var sujeto = await _sujetos.ObtenerPorIdAsync(s, ct).ConfigureAwait(false);
            if (sujeto is null)
            {
                return Resultado.Fallo(Error.NoEncontrado("sujeto.no_encontrado", "El sujeto no existe."));
            }
        }

        proveedor.VincularSujeto(sujetoId);
        await _unidadDeTrabajo.GuardarCambiosAsync(ct).ConfigureAwait(false);
        return Resultado.Ok();
    }
}

/// <summary>Caso de uso: obtener un sujeto por su identificador.</summary>
public sealed class ObtenerSujeto
{
    private readonly IConsultaSujetos _consulta;

    public ObtenerSujeto(IConsultaSujetos consulta) => _consulta = consulta;

    public async Task<Resultado<SujetoDto>> EjecutarAsync(Guid sujetoId, CancellationToken ct = default)
    {
        var sujeto = await _consulta.ObtenerAsync(sujetoId, ct).ConfigureAwait(false);
        return sujeto is null
            ? Resultado.Fallo<SujetoDto>(Error.NoEncontrado("sujeto.no_encontrado", "El sujeto no existe."))
            : Resultado.Ok(sujeto);
    }
}

/// <summary>Caso de uso: las fichas (cliente, proveedor, agricultor) de un sujeto.</summary>
public sealed class ListarRolesSujeto
{
    private readonly IRolesSujeto _roles;

    public ListarRolesSujeto(IRolesSujeto roles) => _roles = roles;

    public Task<IReadOnlyList<RolSujetoDto>> EjecutarAsync(Guid sujetoId, CancellationToken ct = default) =>
        _roles.VistaAsync(sujetoId, ct);
}
