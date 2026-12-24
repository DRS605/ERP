using AlxorCore.Nucleo.Aplicacion;
using AlxorCore.Nucleo.Autorizacion;
using AlxorCore.Nucleo.Resultados;
using AlxorCore.Nucleo.Tiempo;
using AlxorCore.Organizacion.Aplicacion.Puertos;
using AlxorCore.Organizacion.Dominio;

namespace AlxorCore.Organizacion.Aplicacion.CasosDeUso;

/// <summary>Hasta cuándo está cerrado el periodo de un tipo de documento.</summary>
/// <param name="Nombre">«Albaranes de venta».</param>
/// <param name="Fecha">El último día cerrado. Null = abierto.</param>
/// <param name="CambiadoPor">Quién lo cerró o lo abrió la última vez, y cuándo.</param>
public sealed record BloqueoDocumentoDto(string Tipo, string Nombre, DateOnly? Fecha, string? CambiadoPor, DateTimeOffset? CambiadoEn);

/// <summary>Un cambio en el cierre de un tipo de documento. Sin fecha, se abre.</summary>
public sealed record CerrarPeriodoComando(TipoDocumento Tipo, DateOnly? Fecha);

public interface IRepositorioBloqueosDocumento
{
    void Agregar(BloqueoDocumento bloqueo);

    Task<IReadOnlyList<BloqueoDocumento>> ListarAsync(Guid empresaId, CancellationToken ct = default);
}

/// <summary>Los periodos cerrados de la empresa: hasta qué día, por documento.</summary>
public sealed class GestionBloqueosDocumento
{
    private readonly IRepositorioBloqueosDocumento _repositorio;
    private readonly IUnidadDeTrabajoOrganizacion _unidad;
    private readonly IEnumerable<IPendientesDePeriodo> _pendientes;
    private readonly IPermisosUsuario _usuario;
    private readonly IReloj _reloj;

    public GestionBloqueosDocumento(IRepositorioBloqueosDocumento repositorio, IUnidadDeTrabajoOrganizacion unidad, IEnumerable<IPendientesDePeriodo> pendientes, IPermisosUsuario usuario,
        IReloj reloj)
    {
        _pendientes = pendientes;
        _repositorio = repositorio;
        _unidad = unidad;
        _usuario = usuario;
        _reloj = reloj;
    }

    /// <summary>Todos los que se pueden cerrar, estén cerrados o no.</summary>
    public async Task<IReadOnlyList<BloqueoDocumentoDto>> ListarAsync(Guid empresaId, CancellationToken ct = default)
    {
        var cierres = (await _repositorio.ListarAsync(empresaId, ct).ConfigureAwait(false)).ToDictionary(b => b.Tipo);
        return BloqueoDocumento.TiposBloqueables.Select(t =>
        {
            var suyo = cierres.GetValueOrDefault(t);
            return new BloqueoDocumentoDto(t.ToString(), DocumentosDeSerie.De(t).NombreSerie, suyo?.FechaBloqueo, suyo?.CambiadoPor, suyo?.ActualizadoEn);
        }).ToList();
    }

    /// <summary>Lo que queda a medias con fecha de ese día o anterior: conviene terminarlo antes de cerrarlo.</summary>
    public async Task<IReadOnlyList<PendienteDePeriodo>> AntesDeCerrarAsync(Guid empresaId, DateOnly hasta, CancellationToken ct = default)
    {
        var todo = new List<PendienteDePeriodo>();
        foreach (var modulo in _pendientes)
        {
            todo.AddRange((await modulo.HastaAsync(empresaId, hasta, ct).ConfigureAwait(false)).Where(p => p.Cuantos > 0));
        }

        return todo;
    }

    /// <summary>Cierra o abre varios a la vez: todos o ninguno.</summary>
    public async Task<Resultado> GuardarAsync(Guid empresaId, IReadOnlyList<CerrarPeriodoComando> cambios, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(cambios);
        var cierres = (await _repositorio.ListarAsync(empresaId, ct).ConfigureAwait(false)).ToDictionary(b => b.Tipo);
        foreach (var (tipo, fecha) in cambios)
        {
            if (fecha > _reloj.Hoy)
            {
                return Resultado.Fallo(Error.Validacion("bloqueo.fecha_futura", "Un periodo se cierra cuando ha terminado: la fecha no puede ser posterior a hoy."));
            }

            if (cierres.TryGetValue(tipo, out var suyo))
            {
                // Guardar lo mismo no es cambiarlo: sigue diciendo quién lo cerró.
                if (suyo.FechaBloqueo != fecha)
                {
                    suyo.Cambiar(fecha, _usuario.NombreUsuario, _reloj);
                }

                continue;
            }

            var nuevo = BloqueoDocumento.Crear(empresaId, tipo, fecha ?? _reloj.Hoy, _usuario.NombreUsuario, _reloj);
            if (nuevo.EsFallo)
            {
                return Resultado.Fallo(nuevo.Error);
            }

            if (fecha is not null)
            {
                _repositorio.Agregar(nuevo.Valor);
                cierres[tipo] = nuevo.Valor;
            }
        }

        await _unidad.GuardarCambiosAsync(ct).ConfigureAwait(false);
        return Resultado.Ok();
    }
}
