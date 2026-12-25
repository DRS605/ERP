using AlxorCore.Catalogo.Dominio;
using AlxorCore.Nucleo.Resultados;
using AlxorCore.Nucleo.Tiempo;

namespace AlxorCore.Catalogo.Aplicacion;

/// <summary>Vista de un tipo de IVA configurable de la empresa.</summary>
public sealed record TipoIvaDto(
    Guid Id, string Codigo, string Nombre, decimal Porcentaje, decimal RecargoEquivalencia,
    ClaseIva Clase, string? MencionFactura, bool Activo, bool Repercute)
{
    /// <summary>Clave del régimen con la que se declara. Null = la de su clase.</summary>
    public string? ClaveRegimen { get; init; }

    /// <summary>Calificación con la que se declara. Null = la de su clase.</summary>
    public string? Calificacion { get; init; }

    /// <summary>Las claves con las que se declaran sus entregas de bienes.</summary>
    public ClaveDeclaracion EnBienes => ClavesDeclaracion.De(Clase, ClaveRegimen, Calificacion);

    /// <summary>Las claves con las que se declaran sus servicios.</summary>
    public ClaveDeclaracion EnServicios => ClavesDeclaracion.De(Clase, ClaveRegimen, Calificacion, servicio: true);

    public static TipoIvaDto Desde(TipoIva t) =>
        new(t.Id, t.Codigo, t.Nombre, t.Porcentaje, t.RecargoEquivalencia, t.Clase, t.MencionFactura, t.Activo, t.Clase.Repercute())
        {
            ClaveRegimen = t.ClaveRegimen,
            Calificacion = t.Calificacion,
        };
}

/// <summary>Datos para crear o actualizar un tipo de IVA.</summary>
public sealed record DatosTipoIva(string? Codigo, string? Nombre, decimal Porcentaje, decimal RecargoEquivalencia, ClaseIva Clase, string? MencionFactura)
{
    /// <summary>Null = la de la clase.</summary>
    public string? ClaveRegimen { get; init; }

    /// <summary>Null = la de la clase.</summary>
    public string? Calificacion { get; init; }
}

/// <summary>Resultado de resolver un código de IVA en el catálogo de la empresa (para facturar).</summary>
public sealed record IvaResuelto(string Codigo, decimal Porcentaje, decimal RecargoEquivalencia, ClaseIva Clase, decimal PorcentajeRepercutido, string? MencionFactura)
{
    /// <summary>La clave del régimen que lleva puesta el tipo. Null = la de su clase.</summary>
    public string? ClaveRegimen { get; init; }

    /// <summary>La calificación que lleva puesta el tipo. Null = la de su clase.</summary>
    public string? Calificacion { get; init; }

    /// <summary>Cómo se declara lo que lleva este tipo.</summary>
    public ClaveDeclaracion Clave(bool servicio, bool emisorEnRecargo) => ClavesDeclaracion.De(Clase, ClaveRegimen, Calificacion, servicio, emisorEnRecargo);
}

/// <summary>Repositorio de tipos de IVA por empresa.</summary>
public interface IRepositorioTiposIva
{
    void Agregar(TipoIva tipo);

    Task<TipoIva?> ObtenerPorIdAsync(Guid id, CancellationToken ct = default);

    Task<TipoIva?> ObtenerPorCodigoAsync(Guid empresaId, string codigo, CancellationToken ct = default);

    Task<IReadOnlyList<TipoIva>> ListarAsync(Guid empresaId, CancellationToken ct = default);

    Task<bool> ExisteCodigoAsync(Guid empresaId, string codigo, CancellationToken ct = default);
}

/// <summary>
/// Resuelve un código de IVA en el catálogo de la empresa (lo usa Facturación al emitir). Devuelve
/// <c>null</c> si la empresa no tiene ese código configurado, para que el emisor use el respaldo
/// estatal fijo (compatibilidad con empresas aún sin catálogo propio sembrado).
/// </summary>
public interface IResolverIvaEmpresa
{
    Task<IvaResuelto?> ResolverAsync(Guid empresaId, string codigo, CancellationToken ct = default);
}

/// <summary>
/// Caso de uso: listar los tipos de IVA de la empresa. Si la empresa aún no tiene catálogo propio, lo
/// <b>siembra</b> con el conjunto estándar español (editable después).
/// </summary>
public sealed class ListarTiposIva
{
    private readonly IRepositorioTiposIva _tipos;
    private readonly IUnidadDeTrabajoCatalogo _uow;
    private readonly IReloj _reloj;

    public ListarTiposIva(IRepositorioTiposIva tipos, IUnidadDeTrabajoCatalogo uow, IReloj reloj)
    {
        _tipos = tipos;
        _uow = uow;
        _reloj = reloj;
    }

    public async Task<IReadOnlyList<TipoIvaDto>> EjecutarAsync(Guid empresaId, CancellationToken ct = default)
    {
        var existentes = await _tipos.ListarAsync(empresaId, ct).ConfigureAwait(false);
        if (existentes.Count == 0)
        {
            foreach (var (codigo, nombre, porcentaje, recargo, clase, mencion) in TipoIva.Predeterminados)
            {
                var creado = TipoIva.Crear(empresaId, codigo, nombre, porcentaje, recargo, clase, mencion, _reloj);
                if (creado.EsCorrecto)
                {
                    _tipos.Agregar(creado.Valor);
                }
            }

            await _uow.GuardarCambiosAsync(ct).ConfigureAwait(false);
            existentes = await _tipos.ListarAsync(empresaId, ct).ConfigureAwait(false);
        }

        return existentes.Select(TipoIvaDto.Desde).ToList();
    }
}

/// <summary>
/// Caso de uso: añadir a la empresa los tipos del IGIC canario que le falten. Primero siembra el catálogo estándar si aún no
/// lo tiene: una empresa canaria sigue necesitando los tipos de IVA para sus operaciones en la Península. Repetirlo no
/// duplica ni cambia los que ya tiene.
/// </summary>
public sealed class AnadirTiposCanarias
{
    private readonly ListarTiposIva _listar;
    private readonly IRepositorioTiposIva _tipos;
    private readonly IUnidadDeTrabajoCatalogo _uow;
    private readonly IReloj _reloj;

    public AnadirTiposCanarias(ListarTiposIva listar, IRepositorioTiposIva tipos, IUnidadDeTrabajoCatalogo uow, IReloj reloj)
    {
        _listar = listar;
        _tipos = tipos;
        _uow = uow;
        _reloj = reloj;
    }

    /// <summary>Devuelve los tipos que ha añadido (ninguno si ya los tenía todos).</summary>
    public async Task<IReadOnlyList<TipoIvaDto>> EjecutarAsync(Guid empresaId, CancellationToken ct = default)
    {
        var tiene = (await _listar.EjecutarAsync(empresaId, ct).ConfigureAwait(false)).Select(t => t.Codigo).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var nuevos = new List<TipoIvaDto>();
        foreach (var (codigo, nombre, porcentaje, recargo, clase, mencion) in TipoIva.PredeterminadosCanarias.Where(p => !tiene.Contains(p.Codigo)))
        {
            var creado = TipoIva.Crear(empresaId, codigo, nombre, porcentaje, recargo, clase, mencion, _reloj);
            if (creado.EsCorrecto)
            {
                _tipos.Agregar(creado.Valor);
                nuevos.Add(TipoIvaDto.Desde(creado.Valor));
            }
        }

        await _uow.GuardarCambiosAsync(ct).ConfigureAwait(false);
        return nuevos;
    }
}

/// <summary>
/// Tipo de IVA de la empresa para una <b>clase</b> (entrega intracomunitaria, exportación, exento,
/// inversión del sujeto pasivo…). Lo usan los documentos de venta de un cliente con régimen de IVA
/// especial. Si la empresa aún no tiene catálogo, lo siembra con el estándar.
/// </summary>
public interface IIvaPorClase
{
    /// <summary>
    /// El tipo activo de esa clase: el estándar (INTRA, EXPORT, IVA0, ISP…; con varios, el primero del catálogo
    /// estándar, como REAGP12) si sigue activo; si no, el primero por código. Null si la empresa no tiene ninguno activo de esa clase.
    /// </summary>
    Task<IvaResuelto?> PorClaseAsync(Guid empresaId, ClaseIva clase, CancellationToken ct = default);
}

/// <summary>Implementación de <see cref="IIvaPorClase"/> sobre el catálogo de la empresa.</summary>
public sealed class IvaPorClase : IIvaPorClase
{
    private readonly ListarTiposIva _listar;

    public IvaPorClase(ListarTiposIva listar) => _listar = listar;

    public async Task<IvaResuelto?> PorClaseAsync(Guid empresaId, ClaseIva clase, CancellationToken ct = default)
    {
        var tipos = await _listar.EjecutarAsync(empresaId, ct).ConfigureAwait(false);
        var deLaClase = tipos.Where(t => t.Activo && t.Clase == clase).OrderBy(t => t.Codigo, StringComparer.Ordinal).ToList();
        var estandar = TipoIva.Predeterminados.Where(p => p.Clase == clase).Select(p => p.Codigo).ToList();
        // El primer estándar de la clase en el orden del catálogo (REAGP12 antes que REAGP105); si no queda
        // ninguno activo, el primero por código.
        var elegido = estandar
            .Select(codigo => deLaClase.FirstOrDefault(t => string.Equals(t.Codigo, codigo, StringComparison.OrdinalIgnoreCase)))
            .FirstOrDefault(t => t is not null) ?? deLaClase.FirstOrDefault();
        return elegido is null
            ? null
            : new IvaResuelto(elegido.Codigo, elegido.Porcentaje, elegido.RecargoEquivalencia, elegido.Clase,
                elegido.Repercute ? elegido.Porcentaje : 0m, elegido.MencionFactura) { ClaveRegimen = elegido.ClaveRegimen, Calificacion = elegido.Calificacion };
    }
}

/// <summary>Implementación de <see cref="AlxorCore.Nucleo.Aplicacion.IConsultaUsoIva"/> sobre el catálogo de la empresa.</summary>
public sealed class ConsultaUsoIva : AlxorCore.Nucleo.Aplicacion.IConsultaUsoIva
{
    private readonly ListarTiposIva _listar;

    public ConsultaUsoIva(ListarTiposIva listar) => _listar = listar;

    public async Task<AlxorCore.Nucleo.Aplicacion.UsoCodigoIva?> UsoAsync(Guid empresaId, string codigo, CancellationToken ct = default)
    {
        var tipos = await _listar.EjecutarAsync(empresaId, ct).ConfigureAwait(false);
        var tipo = tipos.FirstOrDefault(t => t.Activo && string.Equals(t.Codigo, codigo?.Trim(), StringComparison.OrdinalIgnoreCase));
        return tipo is null ? null : Uso(tipo.Clase);
    }

    public async Task<IReadOnlySet<string>> CodigosAsync(Guid empresaId, AlxorCore.Nucleo.Aplicacion.UsoCodigoIva uso, CancellationToken ct = default)
    {
        var tipos = await _listar.EjecutarAsync(empresaId, ct).ConfigureAwait(false);
        return tipos.Where(t => Uso(t.Clase) == uso).Select(t => t.Codigo).ToHashSet(StringComparer.OrdinalIgnoreCase);
    }

    /// <summary>El uso de una clase del catálogo.</summary>
    public static AlxorCore.Nucleo.Aplicacion.UsoCodigoIva Uso(ClaseIva clase) => clase switch
    {
        ClaseIva.Ordinario or ClaseIva.CriterioCaja or ClaseIva.Igic => AlxorCore.Nucleo.Aplicacion.UsoCodigoIva.Ordinario,
        ClaseIva.AgriculturaCompensacion => AlxorCore.Nucleo.Aplicacion.UsoCodigoIva.CompensacionAgraria,
        _ => AlxorCore.Nucleo.Aplicacion.UsoCodigoIva.Otro,
    };
}

/// <summary>Caso de uso: crear un tipo de IVA en la empresa.</summary>
public sealed class CrearTipoIva
{
    private readonly IRepositorioTiposIva _tipos;
    private readonly IUnidadDeTrabajoCatalogo _uow;
    private readonly IReloj _reloj;

    public CrearTipoIva(IRepositorioTiposIva tipos, IUnidadDeTrabajoCatalogo uow, IReloj reloj)
    {
        _tipos = tipos;
        _uow = uow;
        _reloj = reloj;
    }

    public async Task<Resultado<TipoIvaDto>> EjecutarAsync(Guid empresaId, DatosTipoIva datos, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(datos);

        var tipo = TipoIva.Crear(empresaId, datos.Codigo, datos.Nombre, datos.Porcentaje, datos.RecargoEquivalencia, datos.Clase, datos.MencionFactura, _reloj);
        if (tipo.EsFallo)
        {
            return Resultado.Fallo<TipoIvaDto>(tipo.Error);
        }

        if (tipo.Valor.FijarClaves(datos.ClaveRegimen, datos.Calificacion, _reloj) is { EsFallo: true } claves)
        {
            return Resultado.Fallo<TipoIvaDto>(claves.Error);
        }

        if (await _tipos.ExisteCodigoAsync(empresaId, tipo.Valor.Codigo, ct).ConfigureAwait(false))
        {
            return Resultado.Fallo<TipoIvaDto>(Error.Conflicto("tipoiva.codigo_duplicado", $"Ya existe un tipo de IVA con el código «{tipo.Valor.Codigo}»."));
        }

        _tipos.Agregar(tipo.Valor);
        await _uow.GuardarCambiosAsync(ct).ConfigureAwait(false);
        return Resultado.Ok(TipoIvaDto.Desde(tipo.Valor));
    }
}

/// <summary>Caso de uso: actualizar un tipo de IVA (nombre, porcentaje, clase, mención, activo).</summary>
public sealed class ActualizarTipoIva
{
    private readonly IRepositorioTiposIva _tipos;
    private readonly IUnidadDeTrabajoCatalogo _uow;
    private readonly IReloj _reloj;

    public ActualizarTipoIva(IRepositorioTiposIva tipos, IUnidadDeTrabajoCatalogo uow, IReloj reloj)
    {
        _tipos = tipos;
        _uow = uow;
        _reloj = reloj;
    }

    public async Task<Resultado<TipoIvaDto>> EjecutarAsync(Guid id, DatosTipoIva datos, bool activo, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(datos);

        var tipo = await _tipos.ObtenerPorIdAsync(id, ct).ConfigureAwait(false);
        if (tipo is null)
        {
            return Resultado.Fallo<TipoIvaDto>(Error.NoEncontrado("tipoiva.no_encontrado", "El tipo de IVA no existe."));
        }

        var r = tipo.Actualizar(datos.Nombre, datos.Porcentaje, datos.RecargoEquivalencia, datos.Clase, datos.MencionFactura, _reloj);
        if (r.EsFallo)
        {
            return Resultado.Fallo<TipoIvaDto>(r.Error);
        }

        if (tipo.FijarClaves(datos.ClaveRegimen, datos.Calificacion, _reloj) is { EsFallo: true } claves)
        {
            return Resultado.Fallo<TipoIvaDto>(claves.Error);
        }

        tipo.FijarActivo(activo, _reloj);
        await _uow.GuardarCambiosAsync(ct).ConfigureAwait(false);
        return Resultado.Ok(TipoIvaDto.Desde(tipo));
    }
}
