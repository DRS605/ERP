using AlxorCore.Nucleo.Resultados;
using AlxorCore.Nucleo.Tiempo;
using AlxorCore.Organizacion.Aplicacion.Puertos;
using AlxorCore.Organizacion.Dominio;

namespace AlxorCore.Organizacion.Aplicacion.CasosDeUso;

/// <summary>Estado de un módulo para una empresa: base del plan y activación efectiva.</summary>
public sealed record ModuloEstadoDto(
    string Clave, string Nombre, string Grupo, int PlanMinimo, bool Nucleo,
    bool IncluidoEnPlan, bool Activo, bool Personalizado);

/// <summary>Caso de uso: listar todos los módulos con su estado efectivo para la empresa activa.</summary>
public sealed class ListarModulos
{
    private readonly IRepositorioEmpresas _empresas;
    private readonly IRepositorioModulos _modulos;

    public ListarModulos(IRepositorioEmpresas empresas, IRepositorioModulos modulos)
    {
        _empresas = empresas;
        _modulos = modulos;
    }

    public async Task<Resultado<IReadOnlyList<ModuloEstadoDto>>> EjecutarAsync(Guid empresaId, CancellationToken ct = default)
    {
        var empresa = await _empresas.ObtenerPorIdAsync(empresaId, ct).ConfigureAwait(false);
        if (empresa is null)
        {
            return Resultado.Fallo<IReadOnlyList<ModuloEstadoDto>>(Error.NoEncontrado("empresa.no_encontrada", "La empresa no existe."));
        }

        var nivel = (int)empresa.Plan;
        var overrides = (await _modulos.ListarPorEmpresaAsync(empresaId, ct).ConfigureAwait(false))
            .GroupBy(m => m.Clave).ToDictionary(g => g.Key, g => g.First().Activo, StringComparer.OrdinalIgnoreCase);

        var lista = CatalogoModulos.Todos.Select(m =>
        {
            var incluido = m.PlanMinimo <= nivel;
            var personalizado = overrides.TryGetValue(m.Clave, out var ov);
            var activo = m.Nucleo || (personalizado ? ov : incluido);
            return new ModuloEstadoDto(m.Clave, m.Nombre, m.Grupo, m.PlanMinimo, m.Nucleo, incluido, activo, personalizado);
        }).ToList();

        return Resultado.Ok<IReadOnlyList<ModuloEstadoDto>>(lista);
    }
}

/// <summary>Caso de uso: claves de los módulos activos de la empresa (para pintar el menú).</summary>
public sealed class ModulosActivos
{
    private readonly ListarModulos _listar;

    public ModulosActivos(ListarModulos listar) => _listar = listar;

    public async Task<Resultado<IReadOnlyList<string>>> EjecutarAsync(Guid empresaId, CancellationToken ct = default)
    {
        var r = await _listar.EjecutarAsync(empresaId, ct).ConfigureAwait(false);
        return r.EsFallo
            ? Resultado.Fallo<IReadOnlyList<string>>(r.Error)
            : Resultado.Ok<IReadOnlyList<string>>(r.Valor.Where(m => m.Activo).Select(m => m.Clave).ToList());
    }
}

/// <summary>Parámetro: estado deseado de un módulo. <c>Activo = null</c> vuelve al comportamiento del plan.</summary>
public sealed record EstablecerModuloComando(bool? Activo);

/// <summary>Caso de uso: activar, desactivar o restaurar al plan un módulo para la empresa activa.</summary>
public sealed class EstablecerModulo
{
    private readonly IRepositorioModulos _modulos;
    private readonly IUnidadDeTrabajoOrganizacion _unidadDeTrabajo;
    private readonly IReloj _reloj;

    public EstablecerModulo(IRepositorioModulos modulos, IUnidadDeTrabajoOrganizacion unidadDeTrabajo, IReloj reloj)
    {
        _modulos = modulos;
        _unidadDeTrabajo = unidadDeTrabajo;
        _reloj = reloj;
    }

    public async Task<Resultado> EjecutarAsync(Guid empresaId, string clave, EstablecerModuloComando comando, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(comando);

        var info = CatalogoModulos.Buscar(clave);
        if (info is null)
        {
            return Resultado.Fallo(Error.NoEncontrado("modulo.desconocido", "Ese módulo no existe en el catálogo."));
        }

        var existente = await _modulos.ObtenerAsync(empresaId, info.Clave, ct).ConfigureAwait(false);

        // Sin valor: se quita el override y el módulo vuelve a depender del plan.
        if (comando.Activo is null)
        {
            if (existente is not null)
            {
                _modulos.Eliminar(existente);
                await _unidadDeTrabajo.GuardarCambiosAsync(ct).ConfigureAwait(false);
            }

            return Resultado.Ok();
        }

        var activo = comando.Activo.Value;
        if (existente is not null)
        {
            var r = existente.Establecer(activo, _reloj);
            if (r.EsFallo)
            {
                return r;
            }
        }
        else
        {
            var creado = ModuloEmpresa.Crear(empresaId, info.Clave, activo, _reloj);
            if (creado.EsFallo)
            {
                return Resultado.Fallo(creado.Error);
            }

            _modulos.Agregar(creado.Valor);
        }

        await _unidadDeTrabajo.GuardarCambiosAsync(ct).ConfigureAwait(false);
        return Resultado.Ok();
    }
}
