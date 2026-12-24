using AlxorCore.Nucleo.Autorizacion;
using AlxorCore.Nucleo.Comun;
using AlxorCore.Nucleo.Multiempresa;
using AlxorCore.Nucleo.Resultados;
using AlxorCore.Nucleo.Tiempo;
using AlxorCore.Organizacion.Aplicacion.Modelos;
using AlxorCore.Organizacion.Aplicacion.Puertos;
using AlxorCore.Organizacion.Dominio;

namespace AlxorCore.Organizacion.Aplicacion.CasosDeUso;

/// <summary>Datos para dar de alta una empresa.</summary>
public sealed record CrearEmpresaComando(
    Guid UsuarioId,
    string Nif,
    string RazonSocial,
    string? Calle = null,
    string? CodigoPostal = null,
    string? Poblacion = null,
    string? Provincia = null,
    RegimenIva RegimenIva = RegimenIva.General,
    Guid? GrupoId = null);

/// <summary>
/// Caso de uso: crear una empresa. El usuario que la crea se convierte en <b>Propietario</b>.
/// Nace con una serie para cada documento, para que se pueda decir por qué número empieza antes de hacer el primero.
/// </summary>
public sealed class CrearEmpresa
{
    private readonly IRepositorioEmpresas _empresas;
    private readonly IRepositorioGrupos _grupos;
    private readonly IRepositorioMembresias _membresias;
    private readonly IRepositorioSeries _series;
    private readonly IUnidadDeTrabajoOrganizacion _unidadDeTrabajo;
    private readonly IContextoEmpresaMutable _contexto;
    private readonly IPermisosUsuario _permisos;
    private readonly IReloj _reloj;

    public CrearEmpresa(
        IRepositorioEmpresas empresas,
        IRepositorioGrupos grupos,
        IRepositorioMembresias membresias,
        IRepositorioSeries series,
        IUnidadDeTrabajoOrganizacion unidadDeTrabajo,
        IContextoEmpresaMutable contexto,
        IPermisosUsuario permisos,
        IReloj reloj)
    {
        _empresas = empresas;
        _grupos = grupos;
        _membresias = membresias;
        _series = series;
        _unidadDeTrabajo = unidadDeTrabajo;
        _contexto = contexto;
        _permisos = permisos;
        _reloj = reloj;
    }

    public async Task<Resultado<EmpresaDto>> EjecutarAsync(CrearEmpresaComando comando, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(comando);

        var nif = Nif.Crear(comando.Nif);
        if (nif.EsFallo)
        {
            return Resultado.Fallo<EmpresaDto>(nif.Error);
        }

        if (await _empresas.ExisteNifAsync(nif.Valor.Valor, ct).ConfigureAwait(false))
        {
            return Resultado.Fallo<EmpresaDto>(Error.Conflicto("empresa.nif_en_uso", "Ya existe una empresa con ese NIF."));
        }

        var direccion = Direccion.Crear(comando.Calle, comando.CodigoPostal, comando.Poblacion, comando.Provincia);

        // Entrar en un grupo da acceso a todos sus maestros: hay que estar ya dentro y poder administrar.
        if (comando.GrupoId is { } ajeno && (_contexto.GrupoId != ajeno || !_permisos.Tiene(Permisos.EmpresaAjustes)))
        {
            return Resultado.Fallo<EmpresaDto>(Error.Prohibido(
                "grupo.sin_acceso", "Para añadir una empresa a un grupo se requiere pertenecer a una de sus empresas y tener permiso para modificar sus ajustes."));
        }

        // El grupo (holding) es el tenant de los maestros compartidos: se une a uno existente o se
        // crea uno nuevo para esta empresa (comportamiento por defecto, sin compartir con otras).
        Guid grupoId;
        if (comando.GrupoId is { } indicado)
        {
            var grupo = await _grupos.ObtenerPorIdAsync(indicado, ct).ConfigureAwait(false);
            if (grupo is null)
            {
                return Resultado.Fallo<EmpresaDto>(Error.NoEncontrado("grupo.no_encontrado", "El grupo indicado no existe."));
            }

            grupoId = grupo.Id;
        }
        else
        {
            var grupo = Grupo.Crear(comando.RazonSocial, _reloj);
            if (grupo.EsFallo)
            {
                return Resultado.Fallo<EmpresaDto>(grupo.Error);
            }

            _grupos.Agregar(grupo.Valor);
            grupoId = grupo.Valor.Id;
        }

        var empresa = Empresa.Crear(grupoId, nif.Valor, comando.RazonSocial, direccion, comando.RegimenIva, _reloj);
        if (empresa.EsFallo)
        {
            return Resultado.Fallo<EmpresaDto>(empresa.Error);
        }

        var membresia = Membresia.CrearPropietario(comando.UsuarioId, empresa.Valor.Id, _reloj);

        _empresas.Agregar(empresa.Valor);
        foreach (var serie in SerieNumeracion.PorDefecto(empresa.Valor.Id, _reloj))
        {
            _series.Agregar(serie);
        }

        _membresias.Agregar(membresia);

        // La base de datos solo deja escribir en la empresa activa: a partir de aquí es la nueva.
        _contexto.Fijar(empresa.Valor.Id);
        _contexto.FijarGrupo(grupoId);
        _contexto.FijarZona(ZonaHoraria.De(direccion.Pais, direccion.CodigoPostal));
        await _unidadDeTrabajo.GuardarCambiosAsync(ct).ConfigureAwait(false);

        return Resultado.Ok(EmpresaDto.Desde(empresa.Valor));
    }
}
