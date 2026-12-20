using AlxorCore.Nucleo.Comun;
using AlxorCore.Nucleo.Consultas;
using AlxorCore.Nucleo.Resultados;
using AlxorCore.Nucleo.Tiempo;
using AlxorCore.Terceros.Dominio;

namespace AlxorCore.Terceros.Aplicacion;

/// <summary>Vista de un agricultor/socio.</summary>
public sealed record AgricultorDto(
    Guid Id, string Nombre, string? Codigo, string? NifFiscal, string? Email,
    string Calle, string CodigoPostal, string Poblacion, string Provincia, string Pais,
    decimal PorcentajeIrpfDefecto, string? Iban, bool EsSocio, string? NumeroSocio, DateOnly? FechaAlta,
    Guid? ActividadNegocioId, bool Activo, Guid? SujetoId = null, string? NombreComercial = null,
    DateTimeOffset? CreadoEn = null, DateTimeOffset? ActualizadoEn = null)
{
    /// <summary>Vista del agricultor; <paramref name="iban"/> es el de su cuenta predeterminada para pagos (está en el sujeto).</summary>
    public static AgricultorDto Desde(Agricultor a, string? iban = null) => new(
        a.Id, a.Nombre, a.Codigo, a.NifFiscal, a.Email,
        a.Direccion.Calle, a.Direccion.CodigoPostal, a.Direccion.Poblacion, a.Direccion.Provincia, a.Direccion.Pais,
        a.PorcentajeIrpfDefecto, iban, a.EsSocio, a.NumeroSocio, a.FechaAlta, a.ActividadNegocioId, a.Activo,
        a.SujetoId, a.NombreComercial, a.CreadoEn, a.ActualizadoEn);
}

/// <summary>Repositorio de agricultores (escritura).</summary>
public interface IRepositorioAgricultores
{
    Task<Agricultor?> ObtenerPorIdAsync(Guid id, CancellationToken ct = default);

    void Agregar(Agricultor agricultor);

    void Eliminar(Agricultor agricultor);

    /// <summary>Siguiente código de agricultor libre del grupo (máximo numérico + 1; «1» si no hay ninguno).</summary>
    Task<string> SiguienteCodigoAsync(Guid grupoId, CancellationToken ct = default);

    /// <summary>¿Ya existe ese código de agricultor en el grupo (excluyendo opcionalmente uno)?</summary>
    Task<bool> ExisteCodigoAsync(Guid grupoId, string codigo, Guid? exceptoId, CancellationToken ct = default);
}

/// <summary>Consultas de lectura de agricultores (las usa la API y, más adelante, Recepción/Liquidaciones).</summary>
public interface IConsultaAgricultores
{
    Task<AgricultorDto?> ObtenerAsync(Guid agricultorId, CancellationToken ct = default);

    Task<IReadOnlyList<AgricultorDto>> ListarAsync(Guid grupoId, bool incluirInactivos = false, IReadOnlyCollection<Guid>? actividadesPermitidas = null, CancellationToken ct = default);

    /// <summary>Búsqueda paginada y filtrada de agricultores (el filtrado ocurre en la base de datos).</summary>
    Task<PaginaResultado<AgricultorDto>> BuscarAsync(Guid grupoId, FiltroTerceros filtro, Paginacion paginacion, CancellationToken ct = default);
}

/// <summary>Datos de un agricultor para crear o actualizar.</summary>
public sealed record DatosAgricultor(
    string Nombre,
    string? NifFiscal = null,
    string? Email = null,
    string? Calle = null,
    string? CodigoPostal = null,
    string? Poblacion = null,
    string? Provincia = null,
    string? Pais = null,
    decimal PorcentajeIrpfDefecto = 0m,
    string? Iban = null,
    bool EsSocio = false,
    string? NumeroSocio = null,
    DateOnly? FechaAlta = null,
    Guid? ActividadNegocioId = null,
    string? Codigo = null,
    bool Activo = true,
    string? NombreComercial = null);

/// <summary>Caso de uso: crear un agricultor.</summary>
public sealed class CrearAgricultor
{
    private readonly IRepositorioAgricultores _agricultores;
    private readonly IdentidadTerceros _identidad;
    private readonly CuentasBancariasSujeto _cuentas;
    private readonly IUnidadDeTrabajoTerceros _unidadDeTrabajo;
    private readonly IReloj _reloj;

    public CrearAgricultor(IRepositorioAgricultores agricultores, IdentidadTerceros identidad, CuentasBancariasSujeto cuentas, IUnidadDeTrabajoTerceros unidadDeTrabajo, IReloj reloj)
    {
        _agricultores = agricultores;
        _identidad = identidad;
        _cuentas = cuentas;
        _unidadDeTrabajo = unidadDeTrabajo;
        _reloj = reloj;
    }

    public async Task<Resultado<AgricultorDto>> EjecutarAsync(Guid grupoId, DatosAgricultor datos, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(datos);

        var direccion = Direccion.Crear(datos.Calle, datos.CodigoPostal, datos.Poblacion, datos.Provincia, datos.Pais);
        var agricultor = Agricultor.Crear(grupoId, datos.Nombre, datos.NifFiscal, datos.Email, direccion, datos.PorcentajeIrpfDefecto, _reloj);
        if (agricultor.EsFallo)
        {
            return Resultado.Fallo<AgricultorDto>(agricultor.Error);
        }

        agricultor.Valor.EstablecerSocio(datos.EsSocio, datos.NumeroSocio);
        agricultor.Valor.EstablecerFechaAlta(datos.FechaAlta);
        agricultor.Valor.EstablecerActividad(datos.ActividadNegocioId);
        agricultor.Valor.EstablecerNombreComercial(datos.NombreComercial);

        var identidad = await _identidad.AsignarAsync(agricultor.Valor, esAlta: true, null, null, agricultor.Valor.Direccion.Pais, ct).ConfigureAwait(false);
        if (identidad.EsFallo)
        {
            return Resultado.Fallo<AgricultorDto>(identidad.Error);
        }

        var iban = await _cuentas.AplicarIbanDeFichaAsync(grupoId, agricultor.Valor.SujetoId ?? Guid.Empty, datos.Iban, UsoCuentaBancaria.Pagos, ct).ConfigureAwait(false);
        if (iban.EsFallo)
        {
            return Resultado.Fallo<AgricultorDto>(iban.Error);
        }

        var codigo = Cliente.NormalizarCodigo(datos.Codigo) ?? await _agricultores.SiguienteCodigoAsync(grupoId, ct).ConfigureAwait(false);
        if (await _agricultores.ExisteCodigoAsync(grupoId, codigo, null, ct).ConfigureAwait(false))
        {
            return Resultado.Fallo<AgricultorDto>(Error.Validacion("agricultor.codigo_duplicado", $"Ya existe un agricultor con el código «{codigo}»."));
        }

        agricultor.Valor.EstablecerCodigoExacto(codigo);
        _agricultores.Agregar(agricultor.Valor);
        await _unidadDeTrabajo.GuardarCambiosAsync(ct).ConfigureAwait(false);
        return Resultado.Ok(AgricultorDto.Desde(agricultor.Valor, iban.Valor));
    }
}

/// <summary>Caso de uso: actualizar un agricultor.</summary>
public sealed class ActualizarAgricultor
{
    private readonly IRepositorioAgricultores _agricultores;
    private readonly IdentidadTerceros _identidad;
    private readonly CuentasBancariasSujeto _cuentas;
    private readonly IUnidadDeTrabajoTerceros _unidadDeTrabajo;
    private readonly IReloj _reloj;

    public ActualizarAgricultor(IRepositorioAgricultores agricultores, IdentidadTerceros identidad, CuentasBancariasSujeto cuentas, IUnidadDeTrabajoTerceros unidadDeTrabajo, IReloj reloj)
    {
        _agricultores = agricultores;
        _identidad = identidad;
        _cuentas = cuentas;
        _unidadDeTrabajo = unidadDeTrabajo;
        _reloj = reloj;
    }

    public async Task<Resultado<AgricultorDto>> EjecutarAsync(Guid agricultorId, DatosAgricultor datos, bool activo, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(datos);

        var agricultor = await _agricultores.ObtenerPorIdAsync(agricultorId, ct).ConfigureAwait(false);
        if (agricultor is null)
        {
            return Resultado.Fallo<AgricultorDto>(Error.NoEncontrado("agricultor.no_encontrado", "El agricultor no existe."));
        }

        var nifAnterior = agricultor.NifFiscal;
        var direccion = Direccion.Crear(datos.Calle, datos.CodigoPostal, datos.Poblacion, datos.Provincia, datos.Pais);
        var r = agricultor.Actualizar(datos.Nombre, datos.NifFiscal, datos.Email, direccion, datos.PorcentajeIrpfDefecto, _reloj);
        if (r.EsFallo)
        {
            return Resultado.Fallo<AgricultorDto>(r.Error);
        }

        agricultor.EstablecerSocio(datos.EsSocio, datos.NumeroSocio);
        agricultor.EstablecerFechaAlta(datos.FechaAlta);
        agricultor.EstablecerActividad(datos.ActividadNegocioId);
        agricultor.EstablecerNombreComercial(datos.NombreComercial);

        var identidad = await _identidad.AsignarAsync(agricultor, esAlta: false, nifAnterior, null, agricultor.Direccion.Pais, ct).ConfigureAwait(false);
        if (identidad.EsFallo)
        {
            return Resultado.Fallo<AgricultorDto>(identidad.Error);
        }

        var iban = await _cuentas.AplicarIbanDeFichaAsync(agricultor.GrupoId, agricultor.SujetoId ?? Guid.Empty, datos.Iban, UsoCuentaBancaria.Pagos, ct).ConfigureAwait(false);
        if (iban.EsFallo)
        {
            return Resultado.Fallo<AgricultorDto>(iban.Error);
        }

        if (!activo)
        {
            agricultor.Desactivar(_reloj);
        }

        var codigo = Cliente.NormalizarCodigo(datos.Codigo) ?? agricultor.Codigo ?? await _agricultores.SiguienteCodigoAsync(agricultor.GrupoId, ct).ConfigureAwait(false);
        if (codigo != agricultor.Codigo && await _agricultores.ExisteCodigoAsync(agricultor.GrupoId, codigo, agricultorId, ct).ConfigureAwait(false))
        {
            return Resultado.Fallo<AgricultorDto>(Error.Validacion("agricultor.codigo_duplicado", $"Ya existe un agricultor con el código «{codigo}»."));
        }

        agricultor.EstablecerCodigoExacto(codigo);
        await _unidadDeTrabajo.GuardarCambiosAsync(ct).ConfigureAwait(false);
        return Resultado.Ok(AgricultorDto.Desde(agricultor, iban.Valor));
    }
}

/// <summary>Caso de uso: listar los agricultores del grupo.</summary>
public sealed class ListarAgricultores
{
    private readonly IConsultaAgricultores _consulta;

    public ListarAgricultores(IConsultaAgricultores consulta) => _consulta = consulta;

    public Task<IReadOnlyList<AgricultorDto>> EjecutarAsync(Guid grupoId, IReadOnlyCollection<Guid>? actividadesPermitidas = null, CancellationToken ct = default) =>
        _consulta.ListarAsync(grupoId, false, actividadesPermitidas, ct);
}

/// <summary>Caso de uso: buscar agricultores con filtros y paginación (en servidor).</summary>
public sealed class BuscarAgricultores
{
    private readonly IConsultaAgricultores _consulta;

    public BuscarAgricultores(IConsultaAgricultores consulta) => _consulta = consulta;

    public Task<PaginaResultado<AgricultorDto>> EjecutarAsync(Guid grupoId, FiltroTerceros filtro, Paginacion paginacion, CancellationToken ct = default) =>
        _consulta.BuscarAsync(grupoId, filtro, paginacion, ct);
}

/// <summary>Caso de uso: obtener un agricultor por su identificador.</summary>
public sealed class ObtenerAgricultor
{
    private readonly IConsultaAgricultores _consulta;

    public ObtenerAgricultor(IConsultaAgricultores consulta) => _consulta = consulta;

    public async Task<Resultado<AgricultorDto>> EjecutarAsync(Guid agricultorId, CancellationToken ct = default)
    {
        var agricultor = await _consulta.ObtenerAsync(agricultorId, ct).ConfigureAwait(false);
        return agricultor is null
            ? Resultado.Fallo<AgricultorDto>(Error.NoEncontrado("agricultor.no_encontrado", "El agricultor no existe."))
            : Resultado.Ok(agricultor);
    }
}

/// <summary>Caso de uso: eliminar un agricultor.</summary>
public sealed class EliminarAgricultor
{
    private readonly IRepositorioAgricultores _agricultores;
    private readonly IUnidadDeTrabajoTerceros _unidadDeTrabajo;

    public EliminarAgricultor(IRepositorioAgricultores agricultores, IUnidadDeTrabajoTerceros unidadDeTrabajo)
    {
        _agricultores = agricultores;
        _unidadDeTrabajo = unidadDeTrabajo;
    }

    public async Task<Resultado> EjecutarAsync(Guid agricultorId, CancellationToken ct = default)
    {
        var agricultor = await _agricultores.ObtenerPorIdAsync(agricultorId, ct).ConfigureAwait(false);
        if (agricultor is null)
        {
            return Resultado.Fallo(Error.NoEncontrado("agricultor.no_encontrado", "El agricultor no existe."));
        }

        _agricultores.Eliminar(agricultor);
        await _unidadDeTrabajo.GuardarCambiosAsync(ct).ConfigureAwait(false);
        return Resultado.Ok();
    }
}
