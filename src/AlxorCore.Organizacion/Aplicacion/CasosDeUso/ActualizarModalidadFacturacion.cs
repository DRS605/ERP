using AlxorCore.Nucleo.Resultados;
using AlxorCore.Nucleo.Tiempo;
using AlxorCore.Organizacion.Aplicacion.Modelos;
using AlxorCore.Organizacion.Aplicacion.Puertos;
using AlxorCore.Organizacion.Dominio;

namespace AlxorCore.Organizacion.Aplicacion.CasosDeUso;

/// <summary>Parámetro: modalidad del sistema de facturación de la empresa (no VERI*FACTU, VERI*FACTU o SII).</summary>
public sealed record ModalidadFacturacionComando(ModalidadFacturacion ModalidadFacturacion);

/// <summary>Lo que hace falta para pasar de una modalidad de facturación a otra. Lo sabe quien remite los registros a la AEAT.</summary>
public interface IReglasModalidadFacturacion
{
    /// <summary>Por qué no se puede cambiar. Null si se puede.</summary>
    Task<Error?> ImpideAsync(EmpresaDto empresa, ModalidadFacturacion nueva, CancellationToken ct = default);
}

/// <summary>Caso de uso: fijar la modalidad del sistema de facturación de la empresa activa.</summary>
public sealed class ActualizarModalidadFacturacion
{
    private readonly IRepositorioEmpresas _empresas;
    private readonly IUnidadDeTrabajoOrganizacion _unidadDeTrabajo;
    private readonly IReglasModalidadFacturacion _reglas;
    private readonly IReloj _reloj;

    public ActualizarModalidadFacturacion(IRepositorioEmpresas empresas, IReglasModalidadFacturacion reglas, IUnidadDeTrabajoOrganizacion unidadDeTrabajo, IReloj reloj)
    {
        _empresas = empresas;
        _reglas = reglas;
        _unidadDeTrabajo = unidadDeTrabajo;
        _reloj = reloj;
    }

    public async Task<Resultado<EmpresaDto>> EjecutarAsync(Guid empresaId, ModalidadFacturacionComando comando, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(comando);

        var empresa = await _empresas.ObtenerPorIdAsync(empresaId, ct).ConfigureAwait(false);
        if (empresa is null)
        {
            return Resultado.Fallo<EmpresaDto>(Error.NoEncontrado("empresa.no_encontrada", "La empresa no existe."));
        }

        if (comando.ModalidadFacturacion != empresa.ModalidadFacturacion
            && await _reglas.ImpideAsync(EmpresaDto.Desde(empresa), comando.ModalidadFacturacion, ct).ConfigureAwait(false) is { } impide)
        {
            return Resultado.Fallo<EmpresaDto>(impide);
        }

        var r = empresa.EstablecerModalidadFacturacion(comando.ModalidadFacturacion, _reloj);
        if (r.EsFallo)
        {
            return Resultado.Fallo<EmpresaDto>(r.Error);
        }

        await _unidadDeTrabajo.GuardarCambiosAsync(ct).ConfigureAwait(false);
        return Resultado.Ok(EmpresaDto.Desde(empresa));
    }
}
