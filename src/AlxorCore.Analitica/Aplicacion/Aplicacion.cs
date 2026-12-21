using AlxorCore.Analitica.Dominio;
using AlxorCore.Nucleo.Aplicacion;
using AlxorCore.Nucleo.Resultados;
using AlxorCore.Nucleo.Tiempo;

namespace AlxorCore.Analitica.Aplicacion;

/// <summary>Vista de un centro de coste.</summary>
public sealed record CentroCosteDto(Guid Id, string Codigo, string Nombre, bool Activo)
{
    public static CentroCosteDto Desde(CentroCoste c) => new(c.Id, c.Codigo, c.Nombre, c.Activo);
}

/// <summary>Unidad de trabajo del módulo Analítica.</summary>
public interface IUnidadDeTrabajoAnalitica : IUnidadDeTrabajo;

/// <summary>Repositorio de centros de coste.</summary>
public interface IRepositorioCentrosCoste
{
    Task<IReadOnlyList<CentroCoste>> ListarAsync(Guid empresaId, bool soloActivos, CancellationToken ct = default);

    Task<CentroCoste?> ObtenerAsync(Guid empresaId, Guid id, CancellationToken ct = default);

    Task<bool> ExisteCodigoAsync(Guid empresaId, string codigo, Guid? exceptoId, CancellationToken ct = default);

    void Agregar(CentroCoste centro);
}

/// <summary>Caso de uso: listar los centros de coste de la empresa.</summary>
public sealed class ListarCentrosCoste
{
    private readonly IRepositorioCentrosCoste _repositorio;

    public ListarCentrosCoste(IRepositorioCentrosCoste repositorio) => _repositorio = repositorio;

    public async Task<IReadOnlyList<CentroCosteDto>> EjecutarAsync(Guid empresaId, bool soloActivos, CancellationToken ct = default)
    {
        var centros = await _repositorio.ListarAsync(empresaId, soloActivos, ct).ConfigureAwait(false);
        return centros.OrderBy(c => c.Codigo).Select(CentroCosteDto.Desde).ToList();
    }
}

/// <summary>Datos para crear o editar un centro de coste.</summary>
public sealed record DatosCentroCoste(string Codigo, string Nombre, bool Activo);

/// <summary>Caso de uso: crear un centro de coste.</summary>
public sealed class CrearCentroCoste
{
    private readonly IRepositorioCentrosCoste _repositorio;
    private readonly IUnidadDeTrabajoAnalitica _unidad;
    private readonly IReloj _reloj;

    public CrearCentroCoste(IRepositorioCentrosCoste repositorio, IUnidadDeTrabajoAnalitica unidad, IReloj reloj)
    {
        _repositorio = repositorio;
        _unidad = unidad;
        _reloj = reloj;
    }

    public async Task<Resultado<CentroCosteDto>> EjecutarAsync(Guid empresaId, DatosCentroCoste datos, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(datos);

        var centro = CentroCoste.Crear(empresaId, datos.Codigo, datos.Nombre, _reloj);
        if (centro.EsFallo)
        {
            return Resultado.Fallo<CentroCosteDto>(centro.Error);
        }

        if (!datos.Activo)
        {
            centro.Valor.Actualizar(datos.Codigo, datos.Nombre, false, _reloj);
        }

        if (await _repositorio.ExisteCodigoAsync(empresaId, centro.Valor.Codigo, null, ct).ConfigureAwait(false))
        {
            return Resultado.Fallo<CentroCosteDto>(Error.Validacion("centro.codigo_duplicado", $"Ya existe un centro con el código «{centro.Valor.Codigo}»."));
        }

        _repositorio.Agregar(centro.Valor);
        await _unidad.GuardarCambiosAsync(ct).ConfigureAwait(false);
        return Resultado.Ok(CentroCosteDto.Desde(centro.Valor));
    }
}

/// <summary>Caso de uso: editar un centro de coste (código, nombre, activo).</summary>
public sealed class ActualizarCentroCoste
{
    private readonly IRepositorioCentrosCoste _repositorio;
    private readonly IUnidadDeTrabajoAnalitica _unidad;
    private readonly IReloj _reloj;

    public ActualizarCentroCoste(IRepositorioCentrosCoste repositorio, IUnidadDeTrabajoAnalitica unidad, IReloj reloj)
    {
        _repositorio = repositorio;
        _unidad = unidad;
        _reloj = reloj;
    }

    public async Task<Resultado<CentroCosteDto>> EjecutarAsync(Guid empresaId, Guid id, DatosCentroCoste datos, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(datos);

        var centro = await _repositorio.ObtenerAsync(empresaId, id, ct).ConfigureAwait(false);
        if (centro is null)
        {
            return Resultado.Fallo<CentroCosteDto>(Error.NoEncontrado("centro.no_encontrado", "No existe ese centro de coste."));
        }

        var codigo = datos.Codigo?.Trim().ToUpperInvariant();
        if (!string.IsNullOrWhiteSpace(codigo) && await _repositorio.ExisteCodigoAsync(empresaId, codigo, id, ct).ConfigureAwait(false))
        {
            return Resultado.Fallo<CentroCosteDto>(Error.Validacion("centro.codigo_duplicado", $"Ya existe un centro con el código «{codigo}»."));
        }

        var act = centro.Actualizar(datos.Codigo, datos.Nombre, datos.Activo, _reloj);
        if (act.EsFallo)
        {
            return Resultado.Fallo<CentroCosteDto>(act.Error);
        }

        await _unidad.GuardarCambiosAsync(ct).ConfigureAwait(false);
        return Resultado.Ok(CentroCosteDto.Desde(centro));
    }
}

// ---------------------------------------------------------------------------
//  Objetivos de venta (planificación comercial): cifra a batir por mes y, si
//  se quiere, por comercial. El cumplimiento (objetivo vs real) se compone en
//  el endpoint cruzando estos objetivos con las ventas de Facturación.
// ---------------------------------------------------------------------------

/// <summary>Vista de un objetivo de venta.</summary>
public sealed record ObjetivoVentaDto(Guid Id, int Ejercicio, int Mes, Guid? ComercialId, decimal Importe)
{
    public static ObjetivoVentaDto Desde(ObjetivoVenta o) => new(o.Id, o.Ejercicio, o.Mes, o.ComercialId, o.Importe);
}

/// <summary>Repositorio de objetivos de venta.</summary>
public interface IRepositorioObjetivosVenta
{
    Task<IReadOnlyList<ObjetivoVenta>> ListarAsync(Guid empresaId, int ejercicio, CancellationToken ct = default);

    Task<ObjetivoVenta?> ObtenerAsync(Guid empresaId, int ejercicio, int mes, Guid? comercialId, CancellationToken ct = default);

    Task<ObjetivoVenta?> ObtenerPorIdAsync(Guid empresaId, Guid id, CancellationToken ct = default);

    void Agregar(ObjetivoVenta objetivo);

    void Eliminar(ObjetivoVenta objetivo);
}

/// <summary>Caso de uso: listar los objetivos de venta de un ejercicio.</summary>
public sealed class ListarObjetivosVenta
{
    private readonly IRepositorioObjetivosVenta _repositorio;

    public ListarObjetivosVenta(IRepositorioObjetivosVenta repositorio) => _repositorio = repositorio;

    public async Task<IReadOnlyList<ObjetivoVentaDto>> EjecutarAsync(Guid empresaId, int ejercicio, CancellationToken ct = default)
    {
        var objetivos = await _repositorio.ListarAsync(empresaId, ejercicio, ct).ConfigureAwait(false);
        return objetivos.OrderBy(o => o.Mes).Select(ObjetivoVentaDto.Desde).ToList();
    }
}

/// <summary>Datos para fijar un objetivo de venta (upsert por ejercicio/mes/comercial).</summary>
public sealed record DatosObjetivoVenta(int Ejercicio, int Mes, Guid? ComercialId, decimal Importe);

/// <summary>
/// Caso de uso: fija el objetivo de venta de un (ejercicio, mes, comercial). Si ya existe lo actualiza;
/// si el importe es 0 y existía, lo elimina (equivale a «sin objetivo»). Un comercial nulo es el
/// objetivo global de la empresa.
/// </summary>
public sealed class GuardarObjetivoVenta
{
    private readonly IRepositorioObjetivosVenta _repositorio;
    private readonly IUnidadDeTrabajoAnalitica _unidad;

    public GuardarObjetivoVenta(IRepositorioObjetivosVenta repositorio, IUnidadDeTrabajoAnalitica unidad)
    {
        _repositorio = repositorio;
        _unidad = unidad;
    }

    public async Task<Resultado<ObjetivoVentaDto?>> EjecutarAsync(Guid empresaId, DatosObjetivoVenta datos, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(datos);

        var existente = await _repositorio.ObtenerAsync(empresaId, datos.Ejercicio, datos.Mes, datos.ComercialId, ct).ConfigureAwait(false);

        // Importe 0 = sin objetivo: elimina el existente (o no hace nada si no había).
        if (datos.Importe <= 0m)
        {
            if (existente is not null)
            {
                _repositorio.Eliminar(existente);
                await _unidad.GuardarCambiosAsync(ct).ConfigureAwait(false);
            }

            return Resultado.Ok<ObjetivoVentaDto?>(null);
        }

        if (existente is not null)
        {
            var r = existente.EstablecerImporte(datos.Importe);
            if (r.EsFallo)
            {
                return Resultado.Fallo<ObjetivoVentaDto?>(r.Error);
            }

            await _unidad.GuardarCambiosAsync(ct).ConfigureAwait(false);
            return Resultado.Ok<ObjetivoVentaDto?>(ObjetivoVentaDto.Desde(existente));
        }

        var creado = ObjetivoVenta.Crear(empresaId, datos.Ejercicio, datos.Mes, datos.ComercialId, datos.Importe);
        if (creado.EsFallo)
        {
            return Resultado.Fallo<ObjetivoVentaDto?>(creado.Error);
        }

        _repositorio.Agregar(creado.Valor);
        await _unidad.GuardarCambiosAsync(ct).ConfigureAwait(false);
        return Resultado.Ok<ObjetivoVentaDto?>(ObjetivoVentaDto.Desde(creado.Valor));
    }
}

/// <summary>Caso de uso: eliminar un objetivo de venta por su id.</summary>
public sealed class EliminarObjetivoVenta
{
    private readonly IRepositorioObjetivosVenta _repositorio;
    private readonly IUnidadDeTrabajoAnalitica _unidad;

    public EliminarObjetivoVenta(IRepositorioObjetivosVenta repositorio, IUnidadDeTrabajoAnalitica unidad)
    {
        _repositorio = repositorio;
        _unidad = unidad;
    }

    public async Task<Resultado> EjecutarAsync(Guid empresaId, Guid id, CancellationToken ct = default)
    {
        var objetivo = await _repositorio.ObtenerPorIdAsync(empresaId, id, ct).ConfigureAwait(false);
        if (objetivo is null)
        {
            return Resultado.Fallo(Error.NoEncontrado("objetivo.no_encontrado", "No existe ese objetivo de venta."));
        }

        _repositorio.Eliminar(objetivo);
        await _unidad.GuardarCambiosAsync(ct).ConfigureAwait(false);
        return Resultado.Ok();
    }
}

// ============================================================================ Presupuesto por centro de coste
/// <summary>Vista de un presupuesto de centro de coste.</summary>
public sealed record PresupuestoCentroDto(Guid Id, Guid CentroCosteId, int Ejercicio, int Mes, decimal Importe)
{
    public static PresupuestoCentroDto Desde(PresupuestoCentro p) => new(p.Id, p.CentroCosteId, p.Ejercicio, p.Mes, p.Importe);
}

/// <summary>Repositorio de presupuestos por centro de coste.</summary>
public interface IRepositorioPresupuestosCentro
{
    Task<IReadOnlyList<PresupuestoCentro>> ListarAsync(Guid empresaId, int ejercicio, CancellationToken ct = default);
    Task<PresupuestoCentro?> ObtenerAsync(Guid empresaId, Guid centroCosteId, int ejercicio, int mes, CancellationToken ct = default);
    Task<PresupuestoCentro?> ObtenerPorIdAsync(Guid empresaId, Guid id, CancellationToken ct = default);
    void Agregar(PresupuestoCentro presupuesto);
    void Eliminar(PresupuestoCentro presupuesto);
}

/// <summary>Caso de uso: listar los presupuestos por centro de un ejercicio.</summary>
public sealed class ListarPresupuestosCentro
{
    private readonly IRepositorioPresupuestosCentro _repositorio;

    public ListarPresupuestosCentro(IRepositorioPresupuestosCentro repositorio) => _repositorio = repositorio;

    public async Task<IReadOnlyList<PresupuestoCentroDto>> EjecutarAsync(Guid empresaId, int ejercicio, CancellationToken ct = default)
    {
        var presupuestos = await _repositorio.ListarAsync(empresaId, ejercicio, ct).ConfigureAwait(false);
        return presupuestos.OrderBy(p => p.Mes).Select(PresupuestoCentroDto.Desde).ToList();
    }
}

/// <summary>Datos para fijar un presupuesto de centro (upsert por centro/ejercicio/mes).</summary>
public sealed record DatosPresupuestoCentro(Guid CentroCosteId, int Ejercicio, int Mes, decimal Importe);

/// <summary>
/// Caso de uso: fija el presupuesto de un (centro, ejercicio, mes). Si ya existe lo actualiza; si el
/// importe es 0 y existía, lo elimina (equivale a «sin presupuesto»).
/// </summary>
public sealed class GuardarPresupuestoCentro
{
    private readonly IRepositorioPresupuestosCentro _repositorio;
    private readonly IUnidadDeTrabajoAnalitica _unidad;

    public GuardarPresupuestoCentro(IRepositorioPresupuestosCentro repositorio, IUnidadDeTrabajoAnalitica unidad)
    {
        _repositorio = repositorio;
        _unidad = unidad;
    }

    public async Task<Resultado<PresupuestoCentroDto?>> EjecutarAsync(Guid empresaId, DatosPresupuestoCentro datos, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(datos);

        var existente = await _repositorio.ObtenerAsync(empresaId, datos.CentroCosteId, datos.Ejercicio, datos.Mes, ct).ConfigureAwait(false);

        if (datos.Importe <= 0m)
        {
            if (existente is not null)
            {
                _repositorio.Eliminar(existente);
                await _unidad.GuardarCambiosAsync(ct).ConfigureAwait(false);
            }

            return Resultado.Ok<PresupuestoCentroDto?>(null);
        }

        if (existente is not null)
        {
            var r = existente.EstablecerImporte(datos.Importe);
            if (r.EsFallo)
            {
                return Resultado.Fallo<PresupuestoCentroDto?>(r.Error);
            }

            await _unidad.GuardarCambiosAsync(ct).ConfigureAwait(false);
            return Resultado.Ok<PresupuestoCentroDto?>(PresupuestoCentroDto.Desde(existente));
        }

        var creado = PresupuestoCentro.Crear(empresaId, datos.CentroCosteId, datos.Ejercicio, datos.Mes, datos.Importe);
        if (creado.EsFallo)
        {
            return Resultado.Fallo<PresupuestoCentroDto?>(creado.Error);
        }

        _repositorio.Agregar(creado.Valor);
        await _unidad.GuardarCambiosAsync(ct).ConfigureAwait(false);
        return Resultado.Ok<PresupuestoCentroDto?>(PresupuestoCentroDto.Desde(creado.Valor));
    }
}

/// <summary>Caso de uso: eliminar un presupuesto de centro por id.</summary>
public sealed class EliminarPresupuestoCentro
{
    private readonly IRepositorioPresupuestosCentro _repositorio;
    private readonly IUnidadDeTrabajoAnalitica _unidad;

    public EliminarPresupuestoCentro(IRepositorioPresupuestosCentro repositorio, IUnidadDeTrabajoAnalitica unidad)
    {
        _repositorio = repositorio;
        _unidad = unidad;
    }

    public async Task<Resultado> EjecutarAsync(Guid empresaId, Guid id, CancellationToken ct = default)
    {
        var presupuesto = await _repositorio.ObtenerPorIdAsync(empresaId, id, ct).ConfigureAwait(false);
        if (presupuesto is null)
        {
            return Resultado.Fallo(Error.NoEncontrado("presupuesto.no_encontrado", "No existe ese presupuesto."));
        }

        _repositorio.Eliminar(presupuesto);
        await _unidad.GuardarCambiosAsync(ct).ConfigureAwait(false);
        return Resultado.Ok();
    }
}
