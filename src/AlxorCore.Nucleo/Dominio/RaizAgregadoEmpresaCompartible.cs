using AlxorCore.Nucleo.Multiempresa;

namespace AlxorCore.Nucleo.Dominio;

/// <summary>
/// Raíz de agregado que pertenece a una <b>empresa</b> pero que puede marcarse como <b>compartida con
/// el grupo</b> (holding). Por defecto se comporta como <see cref="RaizAgregadoEmpresa{TId}"/> (aislada
/// por empresa); al compartirla (<see cref="EsCompartido"/>) pasa a ser visible para todas las empresas
/// del mismo <see cref="GrupoId"/>. La persistencia aplica un filtro y una RLS mixtos (empresa o grupo
/// según la fila). Útil para maestros que unas instalaciones quieren privados y otras comunes al grupo,
/// como los almacenes.
/// </summary>
/// <typeparam name="TId">Tipo del identificador.</typeparam>
public abstract class RaizAgregadoEmpresaCompartible<TId> : RaizAgregado<TId>, IEntidadCompartibleGrupo
    where TId : notnull
{
    protected RaizAgregadoEmpresaCompartible(TId id, Guid empresaId, Guid grupoId, bool esCompartido)
        : base(id)
    {
        EmpresaId = empresaId;
        GrupoId = grupoId;
        EsCompartido = esCompartido;
    }

    /// <summary>Empresa propietaria del agregado.</summary>
    public Guid EmpresaId { get; protected init; }

    /// <summary>Grupo (holding) de la empresa propietaria; ámbito de visibilidad cuando se comparte.</summary>
    public Guid GrupoId { get; protected init; }

    /// <summary>Si está compartida con todo el grupo o es privada de su empresa.</summary>
    public bool EsCompartido { get; protected set; }
}
