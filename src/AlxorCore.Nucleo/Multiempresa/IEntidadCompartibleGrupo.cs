namespace AlxorCore.Nucleo.Multiempresa;

/// <summary>
/// Marca una entidad que <b>pertenece a una empresa</b> pero que puede <b>compartirse con todo el
/// grupo</b> (holding). Es un modelo híbrido por fila: si <see cref="EsCompartido"/> es <c>false</c>
/// la entidad se aísla por <see cref="IEntidadEmpresa.EmpresaId"/> (como cualquier dato de empresa);
/// si es <c>true</c>, pasa a ser visible y usable por todas las empresas del mismo
/// <see cref="GrupoId"/>. Lo usa, por ejemplo, un almacén que puede ser privado de una empresa o
/// común a todo el grupo. La infraestructura aplica el filtro global y la Row-Level Security mixtos.
/// </summary>
public interface IEntidadCompartibleGrupo : IEntidadEmpresa
{
    /// <summary>Grupo (holding) al que pertenece la empresa propietaria; ámbito de visibilidad cuando se comparte.</summary>
    Guid GrupoId { get; }

    /// <summary>Si está compartida con todo el grupo (<c>true</c>) o es privada de su empresa (<c>false</c>).</summary>
    bool EsCompartido { get; }
}
