using System.Globalization;
using AlxorCore.Nucleo.Aplicacion;
using AlxorCore.Nucleo.Resultados;
using AlxorCore.Nucleo.Tiempo;
using AlxorCore.Personalizacion.Dominio;

namespace AlxorCore.Personalizacion.Aplicacion;

/// <summary>Vista de una entidad que admite campos personalizados.</summary>
public sealed record EntidadPersonalizableDto(string Clave, string Nombre);

/// <summary>Definición de un campo personalizado.</summary>
public sealed record CampoDto(
    Guid Id, string Entidad, string Clave, string Etiqueta, TipoCampo Tipo,
    bool Obligatorio, int Orden, IReadOnlyList<string> Opciones, bool Activo)
{
    public static CampoDto Desde(CampoPersonalizado c) =>
        new(c.Id, c.Entidad, c.Clave, c.Etiqueta, c.Tipo, c.Obligatorio, c.Orden, c.ListaOpciones, c.Activo);
}

/// <summary>Definición de un campo junto al valor actual para una instancia concreta.</summary>
public sealed record CampoConValorDto(
    Guid Id, string Clave, string Etiqueta, TipoCampo Tipo, bool Obligatorio, int Orden,
    IReadOnlyList<string> Opciones, string? Valor);

/// <summary>Unidad de trabajo del módulo Personalización.</summary>
public interface IUnidadDeTrabajoPersonalizacion : IUnidadDeTrabajo;

/// <summary>Repositorio de campos personalizados (definiciones y valores).</summary>
public interface IRepositorioPersonalizacion
{
    Task<IReadOnlyList<CampoPersonalizado>> ListarCamposAsync(Guid empresaId, string? entidad, bool soloActivos, CancellationToken ct = default);

    Task<CampoPersonalizado?> ObtenerCampoAsync(Guid empresaId, Guid id, CancellationToken ct = default);

    Task<bool> ExisteClaveAsync(Guid empresaId, string entidad, string clave, Guid? exceptoId, CancellationToken ct = default);

    void AgregarCampo(CampoPersonalizado campo);

    void EliminarCampo(CampoPersonalizado campo);

    Task<IReadOnlyList<ValorCampoPersonalizado>> ListarValoresAsync(Guid empresaId, Guid entidadId, CancellationToken ct = default);

    /// <summary>Los de varias fichas de una vez.</summary>
    Task<IReadOnlyList<ValorCampoPersonalizado>> ListarValoresAsync(Guid empresaId, IReadOnlyCollection<Guid> entidades, CancellationToken ct = default);

    void AgregarValor(ValorCampoPersonalizado valor);

    Task<IReadOnlyList<ReglaCampoEstandar>> ListarReglasEstandarAsync(Guid empresaId, string? entidad, CancellationToken ct = default);

    Task<ReglaCampoEstandar?> ObtenerReglaEstandarAsync(Guid empresaId, string entidad, string clave, CancellationToken ct = default);

    void AgregarReglaEstandar(ReglaCampoEstandar regla);
}

/// <summary>Caso de uso: listar las entidades que admiten campos personalizados.</summary>
public static class ListarEntidadesPersonalizables
{
    public static IReadOnlyList<EntidadPersonalizableDto> Ejecutar() =>
        EntidadesPersonalizables.Todas.Select(e => new EntidadPersonalizableDto(e.Clave, e.Nombre)).ToList();
}

/// <summary>Caso de uso: listar las definiciones de campos de una entidad.</summary>
public sealed class ListarCampos
{
    private readonly IRepositorioPersonalizacion _repositorio;

    public ListarCampos(IRepositorioPersonalizacion repositorio) => _repositorio = repositorio;

    public async Task<IReadOnlyList<CampoDto>> EjecutarAsync(Guid empresaId, string? entidad, bool soloActivos, CancellationToken ct = default)
    {
        var ent = EntidadesPersonalizables.Normalizar(entidad);
        var campos = await _repositorio.ListarCamposAsync(empresaId, ent, soloActivos, ct).ConfigureAwait(false);
        return campos.OrderBy(c => c.Entidad).ThenBy(c => c.Orden).ThenBy(c => c.Etiqueta).Select(CampoDto.Desde).ToList();
    }
}

/// <summary>Datos para crear o editar una definición de campo.</summary>
public sealed record DatosCampo(string Entidad, string? Clave, string Etiqueta, TipoCampo Tipo, bool Obligatorio, int Orden, string? Opciones);

/// <summary>Caso de uso: crear una definición de campo personalizado.</summary>
public sealed class CrearCampo
{
    private readonly IRepositorioPersonalizacion _repositorio;
    private readonly IUnidadDeTrabajoPersonalizacion _unidad;
    private readonly IReloj _reloj;

    public CrearCampo(IRepositorioPersonalizacion repositorio, IUnidadDeTrabajoPersonalizacion unidad, IReloj reloj)
    {
        _repositorio = repositorio;
        _unidad = unidad;
        _reloj = reloj;
    }

    public async Task<Resultado<CampoDto>> EjecutarAsync(Guid empresaId, DatosCampo datos, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(datos);

        var campo = CampoPersonalizado.Crear(empresaId, datos.Entidad, datos.Clave, datos.Etiqueta, datos.Tipo, datos.Obligatorio, datos.Orden, datos.Opciones, _reloj);
        if (campo.EsFallo)
        {
            return Resultado.Fallo<CampoDto>(campo.Error);
        }

        if (await _repositorio.ExisteClaveAsync(empresaId, campo.Valor.Entidad, campo.Valor.Clave, null, ct).ConfigureAwait(false))
        {
            return Resultado.Fallo<CampoDto>(Error.Validacion("campo.clave_duplicada", $"Ya existe un campo «{campo.Valor.Clave}» en esa entidad."));
        }

        _repositorio.AgregarCampo(campo.Valor);
        await _unidad.GuardarCambiosAsync(ct).ConfigureAwait(false);
        return Resultado.Ok(CampoDto.Desde(campo.Valor));
    }
}

/// <summary>Caso de uso: editar una definición de campo.</summary>
public sealed class ActualizarCampo
{
    private readonly IRepositorioPersonalizacion _repositorio;
    private readonly IUnidadDeTrabajoPersonalizacion _unidad;
    private readonly IReloj _reloj;

    public ActualizarCampo(IRepositorioPersonalizacion repositorio, IUnidadDeTrabajoPersonalizacion unidad, IReloj reloj)
    {
        _repositorio = repositorio;
        _unidad = unidad;
        _reloj = reloj;
    }

    public async Task<Resultado<CampoDto>> EjecutarAsync(Guid empresaId, Guid id, DatosCampo datos, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(datos);

        var campo = await _repositorio.ObtenerCampoAsync(empresaId, id, ct).ConfigureAwait(false);
        if (campo is null)
        {
            return Resultado.Fallo<CampoDto>(Error.NoEncontrado("campo.no_encontrado", "No existe ese campo."));
        }

        var act = campo.Actualizar(datos.Etiqueta, datos.Tipo, datos.Obligatorio, datos.Orden, datos.Opciones, campo.Activo, _reloj);
        if (act.EsFallo)
        {
            return Resultado.Fallo<CampoDto>(act.Error);
        }

        await _unidad.GuardarCambiosAsync(ct).ConfigureAwait(false);
        return Resultado.Ok(CampoDto.Desde(campo));
    }
}

/// <summary>Caso de uso: activar o desactivar un campo (sin perder los valores guardados).</summary>
public sealed class CambiarEstadoCampo
{
    private readonly IRepositorioPersonalizacion _repositorio;
    private readonly IUnidadDeTrabajoPersonalizacion _unidad;
    private readonly IReloj _reloj;

    public CambiarEstadoCampo(IRepositorioPersonalizacion repositorio, IUnidadDeTrabajoPersonalizacion unidad, IReloj reloj)
    {
        _repositorio = repositorio;
        _unidad = unidad;
        _reloj = reloj;
    }

    public async Task<Resultado<CampoDto>> EjecutarAsync(Guid empresaId, Guid id, bool activo, CancellationToken ct = default)
    {
        var campo = await _repositorio.ObtenerCampoAsync(empresaId, id, ct).ConfigureAwait(false);
        if (campo is null)
        {
            return Resultado.Fallo<CampoDto>(Error.NoEncontrado("campo.no_encontrado", "No existe ese campo."));
        }

        var act = campo.Actualizar(campo.Etiqueta, campo.Tipo, campo.Obligatorio, campo.Orden, campo.Opciones, activo, _reloj);
        if (act.EsFallo)
        {
            return Resultado.Fallo<CampoDto>(act.Error);
        }

        await _unidad.GuardarCambiosAsync(ct).ConfigureAwait(false);
        return Resultado.Ok(CampoDto.Desde(campo));
    }
}

/// <summary>Caso de uso: eliminar un campo y todos sus valores.</summary>
public sealed class EliminarCampo
{
    private readonly IRepositorioPersonalizacion _repositorio;
    private readonly IUnidadDeTrabajoPersonalizacion _unidad;

    public EliminarCampo(IRepositorioPersonalizacion repositorio, IUnidadDeTrabajoPersonalizacion unidad)
    {
        _repositorio = repositorio;
        _unidad = unidad;
    }

    public async Task<Resultado> EjecutarAsync(Guid empresaId, Guid id, CancellationToken ct = default)
    {
        var campo = await _repositorio.ObtenerCampoAsync(empresaId, id, ct).ConfigureAwait(false);
        if (campo is null)
        {
            return Resultado.Fallo(Error.NoEncontrado("campo.no_encontrado", "No existe ese campo."));
        }

        _repositorio.EliminarCampo(campo);
        await _unidad.GuardarCambiosAsync(ct).ConfigureAwait(false);
        return Resultado.Ok();
    }
}

/// <summary>Caso de uso: obtener los campos de una instancia de entidad con sus valores actuales.</summary>
public sealed class ObtenerValores
{
    private readonly IRepositorioPersonalizacion _repositorio;

    public ObtenerValores(IRepositorioPersonalizacion repositorio) => _repositorio = repositorio;

    public async Task<IReadOnlyList<CampoConValorDto>> EjecutarAsync(Guid empresaId, string? entidad, Guid entidadId, CancellationToken ct = default)
    {
        var ent = EntidadesPersonalizables.Normalizar(entidad);
        if (ent is null)
        {
            return Array.Empty<CampoConValorDto>();
        }

        var campos = await _repositorio.ListarCamposAsync(empresaId, ent, soloActivos: true, ct).ConfigureAwait(false);
        var valores = await _repositorio.ListarValoresAsync(empresaId, entidadId, ct).ConfigureAwait(false);
        var porCampo = valores.GroupBy(v => v.CampoId).ToDictionary(g => g.Key, g => g.First().Valor);

        return campos
            .OrderBy(c => c.Orden).ThenBy(c => c.Etiqueta)
            .Select(c => new CampoConValorDto(
                c.Id, c.Clave, c.Etiqueta, c.Tipo, c.Obligatorio, c.Orden, c.ListaOpciones,
                porCampo.TryGetValue(c.Id, out var v) ? v : null))
            .ToList();
    }
}

/// <summary>Caso de uso: guardar los valores de los campos personalizados de una instancia de entidad.</summary>
public sealed class GuardarValores
{
    private readonly IRepositorioPersonalizacion _repositorio;
    private readonly IUnidadDeTrabajoPersonalizacion _unidad;
    private readonly IReloj _reloj;

    public GuardarValores(IRepositorioPersonalizacion repositorio, IUnidadDeTrabajoPersonalizacion unidad, IReloj reloj)
    {
        _repositorio = repositorio;
        _unidad = unidad;
        _reloj = reloj;
    }

    public async Task<Resultado> EjecutarAsync(Guid empresaId, string? entidad, Guid entidadId, IReadOnlyDictionary<string, string?> valores, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(valores);

        var ent = EntidadesPersonalizables.Normalizar(entidad);
        if (ent is null)
        {
            return Resultado.Fallo(Error.Validacion("campo.entidad_invalida", "La entidad no admite campos personalizados."));
        }

        var campos = await _repositorio.ListarCamposAsync(empresaId, ent, soloActivos: true, ct).ConfigureAwait(false);
        var existentes = (await _repositorio.ListarValoresAsync(empresaId, entidadId, ct).ConfigureAwait(false))
            .GroupBy(v => v.CampoId).ToDictionary(g => g.Key, g => g.First());

        foreach (var campo in campos)
        {
            valores.TryGetValue(campo.Clave, out var crudo);
            var validacion = ValidarYNormalizar(campo, crudo);
            if (validacion.EsFallo)
            {
                return Resultado.Fallo(validacion.Error);
            }

            var limpio = validacion.Valor;
            if (existentes.TryGetValue(campo.Id, out var actual))
            {
                actual.Establecer(limpio, _reloj);
            }
            else if (!string.IsNullOrEmpty(limpio))
            {
                _repositorio.AgregarValor(ValorCampoPersonalizado.Crear(empresaId, campo.Id, entidadId, limpio, _reloj));
            }
        }

        await _unidad.GuardarCambiosAsync(ct).ConfigureAwait(false);
        return Resultado.Ok();
    }

    /// <summary>Valida un valor crudo contra el tipo del campo y lo devuelve normalizado en texto.</summary>
    private static Resultado<string?> ValidarYNormalizar(CampoPersonalizado campo, string? crudo)
    {
        var v = crudo?.Trim();
        if (string.IsNullOrEmpty(v))
        {
            return campo.Obligatorio
                ? Resultado.Fallo<string?>(Error.Validacion("campo.obligatorio", $"El campo «{campo.Etiqueta}» es obligatorio."))
                : Resultado.Ok<string?>(null);
        }

        switch (campo.Tipo)
        {
            case TipoCampo.Numero:
                if (!decimal.TryParse(v.Replace(',', '.'), NumberStyles.Number, CultureInfo.InvariantCulture, out var numero))
                {
                    return Resultado.Fallo<string?>(Error.Validacion("campo.numero_invalido", $"El campo «{campo.Etiqueta}» debe ser un número."));
                }

                return Resultado.Ok<string?>(numero.ToString(CultureInfo.InvariantCulture));

            case TipoCampo.Fecha:
                // Con InvariantGlobalization sólo existe la cultura invariante; se aceptan formatos
                // explícitos (ISO y el habitual español día/mes/año) para no depender de es-ES.
                string[] formatos = ["yyyy-MM-dd", "dd/MM/yyyy", "d/M/yyyy", "dd-MM-yyyy"];
                if (!DateOnly.TryParseExact(v, formatos, CultureInfo.InvariantCulture, DateTimeStyles.None, out var fecha))
                {
                    return Resultado.Fallo<string?>(Error.Validacion("campo.fecha_invalida", $"El campo «{campo.Etiqueta}» debe ser una fecha (aaaa-mm-dd o dd/mm/aaaa)."));
                }

                return Resultado.Ok<string?>(fecha.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture));

            case TipoCampo.Booleano:
                var si = v is "true" or "1" or "sí" or "si" or "True";
                var no = v is "false" or "0" or "no" or "False";
                if (!si && !no)
                {
                    return Resultado.Fallo<string?>(Error.Validacion("campo.booleano_invalido", $"El campo «{campo.Etiqueta}» debe ser sí o no."));
                }

                return Resultado.Ok<string?>(si ? "true" : "false");

            case TipoCampo.Lista:
                var opciones = campo.ListaOpciones;
                if (!opciones.Any(o => string.Equals(o, v, StringComparison.OrdinalIgnoreCase)))
                {
                    return Resultado.Fallo<string?>(Error.Validacion("campo.opcion_invalida", $"«{v}» no es una opción válida de «{campo.Etiqueta}»."));
                }

                return Resultado.Ok<string?>(opciones.First(o => string.Equals(o, v, StringComparison.OrdinalIgnoreCase)));

            case TipoCampo.Texto:
            case TipoCampo.TextoLargo:
            default:
                return Resultado.Ok<string?>(v);
        }
    }
}

/// <summary>Un campo de serie de una entidad con su estado de obligatoriedad en la empresa.</summary>
public sealed record CampoEstandarDto(string Clave, string Etiqueta, bool Obligatorio);

/// <summary>Caso de uso: listar los campos de serie configurables de una entidad con su obligatoriedad actual.</summary>
public sealed class ListarCamposEstandar
{
    private readonly IRepositorioPersonalizacion _repositorio;

    public ListarCamposEstandar(IRepositorioPersonalizacion repositorio) => _repositorio = repositorio;

    public async Task<IReadOnlyList<CampoEstandarDto>> EjecutarAsync(Guid empresaId, string? entidad, CancellationToken ct = default)
    {
        var campos = CamposEstandarCatalogo.PorEntidad(entidad);
        if (campos.Count == 0)
        {
            return Array.Empty<CampoEstandarDto>();
        }

        var reglas = (await _repositorio.ListarReglasEstandarAsync(empresaId, EntidadesPersonalizables.Normalizar(entidad), ct).ConfigureAwait(false))
            .ToDictionary(r => r.Clave, r => r.Obligatorio, StringComparer.OrdinalIgnoreCase);

        return campos
            .Select(c => new CampoEstandarDto(c.Clave, c.Etiqueta, reglas.TryGetValue(c.Clave, out var obl) && obl))
            .ToList();
    }
}

/// <summary>Caso de uso: marcar (o desmarcar) un campo de serie como obligatorio en la empresa.</summary>
public sealed class EstablecerObligatorioEstandar
{
    private readonly IRepositorioPersonalizacion _repositorio;
    private readonly IUnidadDeTrabajoPersonalizacion _unidad;
    private readonly IReloj _reloj;

    public EstablecerObligatorioEstandar(IRepositorioPersonalizacion repositorio, IUnidadDeTrabajoPersonalizacion unidad, IReloj reloj)
    {
        _repositorio = repositorio;
        _unidad = unidad;
        _reloj = reloj;
    }

    public async Task<Resultado> EjecutarAsync(Guid empresaId, string? entidad, string? clave, bool obligatorio, CancellationToken ct = default)
    {
        var ent = EntidadesPersonalizables.Normalizar(entidad);
        if (ent is null || !CamposEstandarCatalogo.EsValido(ent, clave))
        {
            return Resultado.Fallo(Error.Validacion("campo_estandar.clave_invalida", "Ese campo de serie no se puede configurar en esta entidad."));
        }

        var regla = await _repositorio.ObtenerReglaEstandarAsync(empresaId, ent, clave!.Trim().ToLowerInvariant(), ct).ConfigureAwait(false);
        if (regla is null)
        {
            var creada = ReglaCampoEstandar.Crear(empresaId, ent, clave, obligatorio, _reloj);
            if (creada.EsFallo)
            {
                return Resultado.Fallo(creada.Error);
            }

            _repositorio.AgregarReglaEstandar(creada.Valor);
        }
        else
        {
            regla.Establecer(obligatorio, _reloj);
        }

        await _unidad.GuardarCambiosAsync(ct).ConfigureAwait(false);
        return Resultado.Ok();
    }
}

/// <summary>
/// Caso de uso: validar que los campos de serie marcados obligatorios en la empresa vienen rellenos.
/// Lo invocan los endpoints de cada maestra antes de guardar; <paramref name="valores"/> lleva el valor
/// (o null) de cada campo de serie por su clave. Falla con el primer obligatorio vacío.
/// </summary>
public sealed class ValidarCamposEstandar
{
    private readonly IRepositorioPersonalizacion _repositorio;

    public ValidarCamposEstandar(IRepositorioPersonalizacion repositorio) => _repositorio = repositorio;

    public async Task<Resultado> EjecutarAsync(Guid empresaId, string? entidad, IReadOnlyDictionary<string, string?> valores, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(valores);
        return (await ComprobadorAsync(empresaId, entidad, ct).ConfigureAwait(false))(valores);
    }

    /// <summary>La comprobación de <see cref="EjecutarAsync"/> con las reglas ya leídas, para muchas fichas seguidas.</summary>
    public async Task<Func<IReadOnlyDictionary<string, string?>, Resultado>> ComprobadorAsync(Guid empresaId, string? entidad, CancellationToken ct = default)
    {
        var ent = EntidadesPersonalizables.Normalizar(entidad);
        if (ent is null)
        {
            return _ => Resultado.Ok();
        }

        // Una regla de un campo que la ficha ya no tiene (las cuentas de la familia pasaron a ser de cada empresa) no exige nada.
        var obligatorios = (await _repositorio.ListarReglasEstandarAsync(empresaId, ent, ct).ConfigureAwait(false))
            .Where(r => r.Obligatorio && CamposEstandarCatalogo.EsValido(ent, r.Clave))
            .ToList();

        return valores =>
        {
            foreach (var regla in obligatorios)
            {
                valores.TryGetValue(regla.Clave, out var valor);
                if (string.IsNullOrWhiteSpace(valor))
                {
                    var etiqueta = CamposEstandarCatalogo.Etiqueta(ent, regla.Clave);
                    return Resultado.Fallo(Error.Validacion("campo_estandar.obligatorio", $"El campo «{etiqueta}» es obligatorio en esta empresa."));
                }
            }

            return Resultado.Ok();
        };
    }

    /// <summary>
    /// Comprueba un único campo de serie (p. ej. el IBAN cuando se guarda desde la pestaña Bancos, fuera
    /// de la ficha): falla solo si la empresa lo marcó obligatorio y llega vacío.
    /// </summary>
    public async Task<Resultado> ComprobarCampoAsync(Guid empresaId, string? entidad, string clave, string? valor, CancellationToken ct = default)
    {
        var ent = EntidadesPersonalizables.Normalizar(entidad);
        if (ent is null || !string.IsNullOrWhiteSpace(valor))
        {
            return Resultado.Ok();
        }

        var obligatorio = (await _repositorio.ListarReglasEstandarAsync(empresaId, ent, ct).ConfigureAwait(false))
            .Any(r => r.Obligatorio && string.Equals(r.Clave, clave, StringComparison.Ordinal));
        return obligatorio
            ? Resultado.Fallo(Error.Validacion("campo_estandar.obligatorio", $"El campo «{CamposEstandarCatalogo.Etiqueta(ent, clave)}» es obligatorio en esta empresa."))
            : Resultado.Ok();
    }
}
