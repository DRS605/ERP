using AlxorCore.Aprobaciones.Dominio;
using AlxorCore.Nucleo.Aplicacion;
using AlxorCore.Nucleo.Autorizacion;
using AlxorCore.Nucleo.Resultados;
using AlxorCore.Nucleo.Tiempo;

namespace AlxorCore.Aprobaciones.Aplicacion;

/// <summary>Datos de una regla.</summary>
/// <param name="UmbralImporte">Solo cuenta si no se dicen los niveles: es el importe del primero, y los demás se quedan como estén.</param>
/// <param name="CentroCosteId">El centro al que se limita. Null = la regla general.</param>
public sealed record ConfigurarReglaComando(string? TipoDocumento, decimal UmbralImporte = 0m, bool Activa = true, Guid? CentroCosteId = null, IReadOnlyList<NivelAprobacion>? Niveles = null);

/// <summary>Las reglas de aprobación de la empresa.</summary>
public sealed class GestionReglas
{
    private readonly IRepositorioReglas _reglas;
    private readonly IConsultaCentrosCoste _centros;
    private readonly IUsuariosDeEmpresa _usuarios;
    private readonly IUnidadDeTrabajoAprobaciones _unidad;
    private readonly IReloj _reloj;

    public GestionReglas(IRepositorioReglas reglas, IConsultaCentrosCoste centros, IUsuariosDeEmpresa usuarios, IUnidadDeTrabajoAprobaciones unidad, IReloj reloj)
    {
        _reglas = reglas;
        _centros = centros;
        _usuarios = usuarios;
        _unidad = unidad;
        _reloj = reloj;
    }

    public async Task<IReadOnlyList<ReglaAprobacionDto>> ListarAsync(Guid empresaId, CancellationToken ct = default)
    {
        var reglas = await _reglas.ListarAsync(empresaId, ct).ConfigureAwait(false);
        var centros = await CentrosAsync(_centros, empresaId, reglas.Any(r => r.CentroCosteId is not null), ct).ConfigureAwait(false);
        return reglas.Select(r => ReglaAprobacionDto.Desde(r, centros)).ToList();
    }

    /// <summary>El código y el nombre de cada centro, si alguno hace falta.</summary>
    internal static async Task<Dictionary<Guid, string>> CentrosAsync(IConsultaCentrosCoste centros, Guid empresaId, bool hacenFalta, CancellationToken ct) =>
        hacenFalta ? (await centros.ListarAsync(empresaId, ct).ConfigureAwait(false)).ToDictionary(c => c.Id, c => c.Texto) : [];

    /// <summary>Crea o cambia la regla de un tipo de documento, en general o para un centro de coste.</summary>
    public async Task<Resultado<ReglaAprobacionDto>> ConfigurarAsync(Guid empresaId, ConfigurarReglaComando comando, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(comando);

        var centro = comando.CentroCosteId is { } c && c != Guid.Empty ? c : (Guid?)null;
        await _unidad.BloquearAsync(Turnos.De("reglas_aprobacion", empresaId), ct).ConfigureAwait(false);
        var actual = TiposAprobacion.Normalizar(comando.TipoDocumento) is { } tipo
            ? (await _reglas.DeTipoAsync(empresaId, tipo, ct).ConfigureAwait(false)).FirstOrDefault(r => r.CentroCosteId == centro) : null;
        if (actual is null && centro is { } nuevo && await _centros.ObtenerAsync(empresaId, nuevo, ct).ConfigureAwait(false) is not { Activo: true })
        {
            return Fallo(Error.Validacion("aprobacion.centro", "El centro de coste no existe o está inactivo."));
        }

        var niveles = comando.Niveles?.Select(n => n with { Aprobadores = n.Aprobadores ?? [] }).ToList()
            ?? [new NivelAprobacion(comando.UmbralImporte, actual?.Niveles[0].Aprobadores ?? []) { Nombre = actual?.Niveles[0].Nombre }, .. actual?.Niveles.Skip(1) ?? []];
        if (await SinPermisoAsync(empresaId, niveles, actual, ct).ConfigureAwait(false) is { } sinPermiso)
        {
            return Fallo(sinPermiso);
        }

        if (actual is not null)
        {
            if (actual.Actualizar(niveles, comando.Activa, _reloj) is { EsFallo: true, Error: var error })
            {
                return Fallo(error);
            }
        }
        else
        {
            var regla = ReglaAprobacion.Crear(empresaId, comando.TipoDocumento, centro, niveles, comando.Activa, _reloj);
            if (regla.EsFallo)
            {
                return Fallo(regla.Error);
            }

            _reglas.Agregar(actual = regla.Valor);
        }

        await _unidad.GuardarCambiosAsync(ct).ConfigureAwait(false);
        return Resultado.Ok(ReglaAprobacionDto.Desde(actual, await CentrosAsync(_centros, empresaId, centro is not null, ct).ConfigureAwait(false)));
    }

    public async Task<Resultado> EliminarAsync(Guid empresaId, Guid id, CancellationToken ct = default)
    {
        if (await _reglas.ObtenerAsync(empresaId, id, ct).ConfigureAwait(false) is not { } regla)
        {
            return Resultado.Fallo(Error.NoEncontrado("aprobacion.regla_no_encontrada", "La regla no existe."));
        }

        _reglas.Eliminar(regla);
        await _unidad.GuardarCambiosAsync(ct).ConfigureAwait(false);
        return Resultado.Ok();
    }

    /// <summary>Un usuario sin permiso no se puede designar. Quien ya estaba y lo ha perdido se queda: su firma la dan los demás hasta que se le quite.</summary>
    private async Task<Error?> SinPermisoAsync(Guid empresaId, IReadOnlyList<NivelAprobacion> niveles, ReglaAprobacion? actual, CancellationToken ct)
    {
        var nuevos = niveles.SelectMany(n => n.Aprobadores).Except(actual?.Niveles.SelectMany(n => n.Aprobadores) ?? []).Where(a => a != Guid.Empty).ToList();
        if (nuevos.Count == 0)
        {
            return null;
        }

        var con = (await _usuarios.ConPermisoAsync(empresaId, Permisos.AprobacionAprobar, ct).ConfigureAwait(false)).Select(a => a.Id!.Value).ToHashSet();
        if (nuevos.FirstOrDefault(n => !con.Contains(n)) is var quien && quien == Guid.Empty)
        {
            return null;
        }

        var nombre = (await _usuarios.NombresAsync([quien], ct).ConfigureAwait(false)).GetValueOrDefault(quien);
        return Error.Validacion("aprobacion.aprobador_sin_permiso", nombre is null ? "El aprobador no es usuario de la empresa." : $"{nombre} no tiene permiso para aprobar documentos.");
    }

    private static Resultado<ReglaAprobacionDto> Fallo(Error error) => Resultado.Fallo<ReglaAprobacionDto>(error);
}

/// <summary>Qué regla se aplica a un documento, y quién puede firmar.</summary>
public sealed class ReglasDeDocumento
{
    private readonly IRepositorioReglas _reglas;
    private readonly IRepositorioSustituciones _sustituciones;
    private readonly IUsuariosDeEmpresa _usuarios;
    private readonly IReloj _reloj;

    public ReglasDeDocumento(IRepositorioReglas reglas, IRepositorioSustituciones sustituciones, IUsuariosDeEmpresa usuarios, IReloj reloj)
    {
        _reglas = reglas;
        _sustituciones = sustituciones;
        _usuarios = usuarios;
        _reloj = reloj;
    }

    /// <summary>La regla activa del centro del documento o, si no tiene la suya, la general. Null si no hay ninguna.</summary>
    public async Task<ReglaAprobacion?> AplicableAsync(Guid empresaId, DocumentoPorAprobar documento, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(documento);
        if (TiposAprobacion.Normalizar(documento.Tipo) is not { } tipo)
        {
            return null;
        }

        var suyas = (await _reglas.DeTipoAsync(empresaId, tipo, ct).ConfigureAwait(false)).Where(r => r.Activa).ToList();
        return (documento.CentroCosteId is { } centro ? suyas.FirstOrDefault(r => r.CentroCosteId == centro) : null) ?? suyas.FirstOrDefault(r => r.CentroCosteId is null);
    }

    public async Task<bool> RequiereAsync(Guid empresaId, DocumentoPorAprobar documento, CancellationToken ct = default) =>
        await AplicableAsync(empresaId, documento, ct).ConfigureAwait(false) is { } regla && regla.Requiere(documento.Importe);

    /// <summary>Quién puede firmar hoy.</summary>
    public async Task<PlantillaAprobadores> PlantillaAsync(Guid empresaId, CancellationToken ct = default)
    {
        var hoy = _reloj.Hoy;
        var con = await _usuarios.ConPermisoAsync(empresaId, Permisos.AprobacionAprobar, ct).ConfigureAwait(false);
        var sustituciones = await _sustituciones.DesdeAsync(empresaId, hoy, ct).ConfigureAwait(false);
        return new PlantillaAprobadores(con.Select(a => a.Id!.Value).ToHashSet(), sustituciones.Where(s => s.Vigente(hoy)).Select(s => (s.UsuarioId, s.SustitutoId)).ToList());
    }
}
