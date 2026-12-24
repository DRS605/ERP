using AlxorCore.Catalogo.Aplicacion;
using AlxorCore.Facturacion.Dominio;
using AlxorCore.Nucleo.Aplicacion;
using AlxorCore.Nucleo.Comun;
using AlxorCore.Nucleo.Resultados;
using AlxorCore.Nucleo.Tiempo;
using AlxorCore.Terceros.Aplicacion;
using AlxorCore.Terceros.Dominio;

namespace AlxorCore.Facturacion.Aplicacion;

// ---------------------------------------------------------------------------------------------
//  Contratos (DTOs y puertos)
// ---------------------------------------------------------------------------------------------

/// <summary>
/// Línea de una plantilla recurrente. Si se indica <see cref="ProductoId"/> se toman sus datos. Con <see cref="SegunTarifa"/> cada
/// factura lleva el precio y el descuento que le toquen al cliente el día que se emita; sin él, siempre los de la línea.
/// </summary>
public sealed record LineaRecurrenteComando(
    decimal Cantidad,
    string? Descripcion = null,
    decimal? PrecioUnitario = null,
    string? CodigoIva = null,
    decimal? PorcentajeDescuento = null,
    Guid? ProductoId = null,
    bool SegunTarifa = false);

/// <summary>Datos para crear/actualizar una factura recurrente.</summary>
public sealed record DatosFacturaRecurrente(
    string Nombre,
    Guid ClienteId,
    Periodicidad Periodicidad,
    DateOnly PrimeraEmision,
    IReadOnlyList<LineaRecurrenteComando> Lineas,
    DateOnly? FechaFin = null,
    decimal? PorcentajeIrpf = null);

/// <summary>Vista de una línea de plantilla recurrente.</summary>
public sealed record LineaRecurrenteDto(
    string Descripcion, decimal Cantidad, decimal PrecioUnitario, decimal PorcentajeDescuento,
    string CodigoIva, decimal PorcentajeIva, decimal Base, decimal CuotaIva, Guid? ProductoId = null, bool SegunTarifa = false);

/// <summary>Vista completa de una factura recurrente.</summary>
public sealed record FacturaRecurrenteDto(
    Guid Id,
    string Nombre,
    Guid ClienteId,
    string Periodicidad,
    DateOnly ProximaEmision,
    DateOnly? FechaFin,
    decimal PorcentajeIrpf,
    bool Activa,
    int FacturasGeneradas,
    DateOnly? UltimaEmision,
    decimal BaseImponible,
    decimal CuotaIva,
    decimal RetencionIrpf,
    decimal Total,
    IReadOnlyList<LineaRecurrenteDto> Lineas)
{
    public static FacturaRecurrenteDto Desde(FacturaRecurrente r)
    {
        var baseImponible = Redondeo.Dos(r.Lineas.Sum(l => l.Base));
        var cuotaIva = Redondeo.Dos(r.Lineas.Sum(l => l.CuotaIva));
        var retencion = Redondeo.Dos(baseImponible * r.PorcentajeIrpf / 100m);
        var total = Redondeo.Dos(baseImponible + cuotaIva - retencion);

        return new FacturaRecurrenteDto(
            r.Id, r.Nombre, r.ClienteId, r.Periodicidad.ToString(), r.ProximaEmision, r.FechaFin,
            r.PorcentajeIrpf, r.Activa, r.FacturasGeneradas, r.UltimaEmision,
            baseImponible, cuotaIva, retencion, total,
            r.Lineas.Select(l => new LineaRecurrenteDto(
                l.Descripcion, l.Cantidad, l.PrecioUnitario, l.PorcentajeDescuento, l.CodigoIva, l.PorcentajeIva, l.Base, l.CuotaIva, l.ProductoId, l.SegunTarifa)).ToList());
    }
}

/// <summary>Resumen de factura recurrente para listados.</summary>
/// <param name="SegunTarifa">Alguna línea lleva el precio que toque al emitir: el total es el de la última vez que se calculó.</param>
public sealed record FacturaRecurrenteResumen(
    Guid Id, string Nombre, string ClienteNombre, string Periodicidad,
    DateOnly ProximaEmision, bool Activa, decimal Total, bool SegunTarifa = false);

/// <summary>Repositorio de facturas recurrentes (escritura y acceso al agregado).</summary>
public interface IRepositorioFacturasRecurrentes
{
    void Agregar(FacturaRecurrente recurrente);

    Task<FacturaRecurrente?> ObtenerPorIdAsync(Guid id, CancellationToken ct = default);

    /// <summary>Recurrencias vencidas (a emitir) de la empresa activa.</summary>
    Task<IReadOnlyList<FacturaRecurrente>> ListarVencidasAsync(DateOnly hoy, CancellationToken ct = default);

    /// <summary>Empresas que tienen alguna recurrencia vencida (para el proceso automático multiempresa).</summary>
    Task<IReadOnlyList<Guid>> EmpresasConVencidasAsync(DateOnly hoy, CancellationToken ct = default);
}

/// <summary>Consultas de lectura de facturas recurrentes.</summary>
public interface IConsultaFacturasRecurrentes
{
    Task<FacturaRecurrenteDto?> ObtenerAsync(Guid id, CancellationToken ct = default);

    Task<IReadOnlyList<FacturaRecurrenteResumen>> ListarAsync(Guid empresaId, CancellationToken ct = default);
}

// ---------------------------------------------------------------------------------------------
//  Casos de uso
// ---------------------------------------------------------------------------------------------

/// <summary>Resuelve las líneas de una plantilla recurrente, como las de cualquier documento de venta.</summary>
internal static class ResolucionLineasRecurrentes
{
    /// <param name="fecha">El día de los precios de las líneas que no los traen.</param>
    /// <param name="acordados">Los precios que ya tenía la plantilla.</param>
    public static async Task<Resultado<List<LineaPlantilla>>> ResolverAsync(LineasDeVenta lineasDeVenta, Guid empresaId, Guid clienteId, IReadOnlyList<LineaRecurrenteComando> lineas,
        DateOnly fecha, IReadOnlyCollection<PrecioAcordado>? acordados, CancellationToken ct)
    {
        if (lineas.Any(l => l.SegunTarifa && l.ProductoId is null))
        {
            return Resultado.Fallo<List<LineaPlantilla>>(Error.Validacion("recurrente.tarifa_sin_articulo", "Solo una línea con artículo puede ir según tarifa: las demás necesitan su precio."));
        }

        // La que va según tarifa guarda el precio de ese día para verlo; el bueno se pone al emitir cada factura.
        var pedidas = lineas.Select(l => new LineaComando(l.Cantidad, l.Descripcion, l.SegunTarifa ? null : l.PrecioUnitario, l.CodigoIva, l.SegunTarifa ? null : l.PorcentajeDescuento, l.ProductoId)).ToList();
        var resueltas = await lineasDeVenta.ResolverAsync(empresaId, pedidas, lineasDeVenta.Venta(clienteId, fecha, aMano: true, MonedaDocumento.Euro, acordados), ct: ct).ConfigureAwait(false);
        return resueltas.EsFallo
            ? Resultado.Fallo<List<LineaPlantilla>>(resueltas.Error)
            : Resultado.Ok(resueltas.Valor.Select((l, i) => new LineaPlantilla(l.Descripcion, l.Cantidad, l.PrecioUnitario, l.CodigoIva, l.PorcentajeIva, l.PorcentajeDescuento, l.ProductoId, lineas[i].SegunTarifa)).ToList());
    }
}

/// <summary>Caso de uso: crear una factura recurrente.</summary>
public sealed class CrearFacturaRecurrente
{
    private readonly IConsultaClientes _clientes;
    private readonly IConsultaProductos _productos;
    private readonly IRepositorioFacturasRecurrentes _repositorio;
    private readonly IUnidadDeTrabajoFacturacion _unidadDeTrabajo;
    private readonly LineasDeVenta _lineasDeVenta;
    private readonly ControlBloqueosTercero _bloqueos;
    private readonly IReloj _reloj;

    public CrearFacturaRecurrente(
        IConsultaClientes clientes, IConsultaProductos productos, IRepositorioFacturasRecurrentes repositorio,
        IUnidadDeTrabajoFacturacion unidadDeTrabajo, ControlBloqueosTercero bloqueos, LineasDeVenta lineasDeVenta, IReloj reloj)
    {
        _bloqueos = bloqueos;
        _clientes = clientes;
        _productos = productos;
        _repositorio = repositorio;
        _unidadDeTrabajo = unidadDeTrabajo;
        _lineasDeVenta = lineasDeVenta;
        _reloj = reloj;
    }

    public async Task<Resultado<FacturaRecurrenteDto>> EjecutarAsync(Guid empresaId, DatosFacturaRecurrente datos, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(datos);

        if (datos.Lineas is null || datos.Lineas.Count == 0)
        {
            return Resultado.Fallo<FacturaRecurrenteDto>(Error.Validacion("recurrente.sin_lineas", "La factura recurrente debe tener al menos una línea."));
        }

        var cliente = await _clientes.ObtenerAsync(datos.ClienteId, ct).ConfigureAwait(false);
        if (cliente is null)
        {
            return Resultado.Fallo<FacturaRecurrenteDto>(Error.NoEncontrado("cliente.no_encontrado", "El cliente no existe."));
        }

        if (!cliente.Activo)
        {
            return Resultado.Fallo<FacturaRecurrenteDto>(TerceroDeBaja.Cliente(cliente.Nombre));
        }

        if (cliente.EsPotencial)
        {
            return Resultado.Fallo<FacturaRecurrenteDto>(CondicionesVentaCliente.ErrorPotencial(cliente));
        }

        if (await AlxorCore.Catalogo.Aplicacion.ArticuloEnDocumento.ComprobarVentaAsync(_productos, datos.Lineas.Select(l => l.ProductoId), ct).ConfigureAwait(false) is { } articulo)
        {
            return Resultado.Fallo<FacturaRecurrenteDto>(articulo);
        }

        // Una recurrente es una serie de facturas: no se programa a un cliente bloqueado para facturarle.
        if (await _bloqueos.ClienteAsync(cliente, ProcesoBloqueado.FacturasVenta, null, ct).ConfigureAwait(false) is { } bloqueo)
        {
            return Resultado.Fallo<FacturaRecurrenteDto>(bloqueo);
        }

        var hoy = _reloj.Hoy;
        var lineas = await ResolucionLineasRecurrentes.ResolverAsync(_lineasDeVenta, empresaId, cliente.Id, datos.Lineas, datos.PrimeraEmision > hoy ? datos.PrimeraEmision : hoy, null, ct).ConfigureAwait(false);
        if (lineas.EsFallo)
        {
            return Resultado.Fallo<FacturaRecurrenteDto>(lineas.Error);
        }

        var irpf = datos.PorcentajeIrpf ?? cliente.PorcentajeIrpfDefecto;
        var recurrente = FacturaRecurrente.Crear(
            empresaId, datos.Nombre, datos.ClienteId, datos.Periodicidad, datos.PrimeraEmision, datos.FechaFin, irpf, lineas.Valor, _reloj);
        if (recurrente.EsFallo)
        {
            return Resultado.Fallo<FacturaRecurrenteDto>(recurrente.Error);
        }

        _repositorio.Agregar(recurrente.Valor);
        await _unidadDeTrabajo.GuardarCambiosAsync(ct).ConfigureAwait(false);
        return Resultado.Ok(FacturaRecurrenteDto.Desde(recurrente.Valor));
    }
}

/// <summary>Caso de uso: actualizar una factura recurrente existente.</summary>
public sealed class ActualizarFacturaRecurrente
{
    private readonly IRepositorioFacturasRecurrentes _repositorio;
    private readonly IUnidadDeTrabajoFacturacion _unidadDeTrabajo;
    private readonly LineasDeVenta _lineasDeVenta;
    private readonly IReloj _reloj;

    public ActualizarFacturaRecurrente(IRepositorioFacturasRecurrentes repositorio, IUnidadDeTrabajoFacturacion unidadDeTrabajo, LineasDeVenta lineasDeVenta, IReloj reloj)
    {
        _repositorio = repositorio;
        _unidadDeTrabajo = unidadDeTrabajo;
        _lineasDeVenta = lineasDeVenta;
        _reloj = reloj;
    }

    public async Task<Resultado<FacturaRecurrenteDto>> EjecutarAsync(Guid id, DatosFacturaRecurrente datos, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(datos);

        var recurrente = await _repositorio.ObtenerPorIdAsync(id, ct).ConfigureAwait(false);
        if (recurrente is null)
        {
            return Resultado.Fallo<FacturaRecurrenteDto>(Error.NoEncontrado("recurrente.no_encontrada", "La factura recurrente no existe."));
        }

        var hoy = _reloj.Hoy;
        var acordados = recurrente.Lineas.Where(l => l.ProductoId is not null).Select(l => new PrecioAcordado(l.ProductoId!.Value, l.PrecioUnitario, l.PorcentajeDescuento)).ToList();
        var lineas = await ResolucionLineasRecurrentes.ResolverAsync(_lineasDeVenta, recurrente.EmpresaId, recurrente.ClienteId, datos.Lineas ?? [],
            datos.PrimeraEmision > hoy ? datos.PrimeraEmision : hoy, acordados, ct).ConfigureAwait(false);
        if (lineas.EsFallo)
        {
            return Resultado.Fallo<FacturaRecurrenteDto>(lineas.Error);
        }

        var actualizacion = recurrente.Actualizar(
            datos.Nombre, datos.Periodicidad, datos.PrimeraEmision, datos.FechaFin, datos.PorcentajeIrpf ?? recurrente.PorcentajeIrpf, lineas.Valor);
        if (actualizacion.EsFallo)
        {
            return Resultado.Fallo<FacturaRecurrenteDto>(actualizacion.Error);
        }

        await _unidadDeTrabajo.GuardarCambiosAsync(ct).ConfigureAwait(false);
        return Resultado.Ok(FacturaRecurrenteDto.Desde(recurrente));
    }
}

/// <summary>Caso de uso: activar o pausar una factura recurrente.</summary>
public sealed class CambiarEstadoFacturaRecurrente
{
    private readonly IRepositorioFacturasRecurrentes _repositorio;
    private readonly IUnidadDeTrabajoFacturacion _unidadDeTrabajo;

    public CambiarEstadoFacturaRecurrente(IRepositorioFacturasRecurrentes repositorio, IUnidadDeTrabajoFacturacion unidadDeTrabajo)
    {
        _repositorio = repositorio;
        _unidadDeTrabajo = unidadDeTrabajo;
    }

    public async Task<Resultado<FacturaRecurrenteDto>> EjecutarAsync(Guid id, bool activa, CancellationToken ct = default)
    {
        var recurrente = await _repositorio.ObtenerPorIdAsync(id, ct).ConfigureAwait(false);
        if (recurrente is null)
        {
            return Resultado.Fallo<FacturaRecurrenteDto>(Error.NoEncontrado("recurrente.no_encontrada", "La factura recurrente no existe."));
        }

        if (activa)
        {
            recurrente.Activar();
        }
        else
        {
            recurrente.Desactivar();
        }

        await _unidadDeTrabajo.GuardarCambiosAsync(ct).ConfigureAwait(false);
        return Resultado.Ok(FacturaRecurrenteDto.Desde(recurrente));
    }
}

/// <summary>Caso de uso: listar las facturas recurrentes de la empresa activa.</summary>
public sealed class ListarFacturasRecurrentes
{
    private readonly IConsultaFacturasRecurrentes _consulta;

    public ListarFacturasRecurrentes(IConsultaFacturasRecurrentes consulta) => _consulta = consulta;

    public Task<IReadOnlyList<FacturaRecurrenteResumen>> EjecutarAsync(Guid empresaId, CancellationToken ct = default) =>
        _consulta.ListarAsync(empresaId, ct);
}

/// <summary>Caso de uso: obtener una factura recurrente.</summary>
public sealed class ObtenerFacturaRecurrente
{
    private readonly IConsultaFacturasRecurrentes _consulta;

    public ObtenerFacturaRecurrente(IConsultaFacturasRecurrentes consulta) => _consulta = consulta;

    public async Task<Resultado<FacturaRecurrenteDto>> EjecutarAsync(Guid id, CancellationToken ct = default)
    {
        var dto = await _consulta.ObtenerAsync(id, ct).ConfigureAwait(false);
        return dto is null
            ? Resultado.Fallo<FacturaRecurrenteDto>(Error.NoEncontrado("recurrente.no_encontrada", "La factura recurrente no existe."))
            : Resultado.Ok(dto);
    }
}

/// <summary>Resultado de un proceso de emisión automática.</summary>
/// <param name="Omitidas">Recurrencias vencidas que no se pudieron emitir y por qué (cliente bloqueado, de baja…); se reintentan la próxima vez.</param>
public sealed record ResultadoEmisionRecurrente(int Emitidas, IReadOnlyList<Guid> FacturasCreadas, IReadOnlyList<string>? Omitidas = null);

/// <summary>Emite una factura recurrente vencida y avanza su próxima fecha.</summary>
public sealed class EmitirFacturaRecurrente
{
    private readonly IRepositorioFacturasRecurrentes _repositorio;
    private readonly EmitirFactura _emitir;
    private readonly IUnidadDeTrabajoFacturacion _unidadDeTrabajo;

    public EmitirFacturaRecurrente(IRepositorioFacturasRecurrentes repositorio, EmitirFactura emitir, IUnidadDeTrabajoFacturacion unidadDeTrabajo)
    {
        _repositorio = repositorio;
        _emitir = emitir;
        _unidadDeTrabajo = unidadDeTrabajo;
    }

    public async Task<Resultado<Guid>> EjecutarAsync(Guid empresaId, Guid recurrenteId, DateOnly hoy, CancellationToken ct = default)
    {
        var recurrente = await _repositorio.ObtenerPorIdAsync(recurrenteId, ct).ConfigureAwait(false);
        if (recurrente is null)
        {
            return Resultado.Fallo<Guid>(Error.NoEncontrado("recurrente.no_encontrada", "La factura recurrente no existe."));
        }

        var comando = new EmitirFacturaComando(
            recurrente.ClienteId,
            recurrente.Lineas
                .Select(l => new LineaComando(l.Cantidad, l.Descripcion, l.SegunTarifa ? null : l.PrecioUnitario, l.CodigoIva, l.SegunTarifa ? null : l.PorcentajeDescuento, l.ProductoId))
                .ToList(),
            FechaEmision: hoy,
            PorcentajeIrpf: recurrente.PorcentajeIrpf) { Divisa = DivisasConocidas.Euro }; // los precios de la plantilla están en euros

        var factura = await _emitir.EjecutarAsync(empresaId, comando, ct).ConfigureAwait(false);
        if (factura.EsFallo)
        {
            return Resultado.Fallo<Guid>(factura.Error);
        }

        // Las líneas según tarifa se quedan con el precio que han llevado, para verlo hasta la siguiente.
        recurrente.PonerPrecios(factura.Valor.Lineas.Take(recurrente.Lineas.Count).Select(l => (l.PrecioUnitario, l.PorcentajeDescuento)).ToList());
        recurrente.RegistrarEmision(hoy);
        await _unidadDeTrabajo.GuardarCambiosAsync(ct).ConfigureAwait(false);
        return Resultado.Ok(factura.Valor.Id);
    }
}

/// <summary>
/// Caso de uso central de la facturación automática: emite todas las recurrencias vencidas de la
/// empresa activa. Cada una genera una factura ordinaria real (con numeración e invariantes) y
/// avanza su próxima fecha. Lo invoca tanto el proceso en segundo plano como el botón "emitir ahora".
/// </summary>
public sealed class EmitirFacturasRecurrentesVencidas
{
    private readonly IRepositorioFacturasRecurrentes _repositorio;
    private readonly IEjecutorAislado _aislado;
    private readonly IReloj _reloj;

    public EmitirFacturasRecurrentesVencidas(IRepositorioFacturasRecurrentes repositorio, IEjecutorAislado aislado, IReloj reloj)
    {
        _repositorio = repositorio;
        _aislado = aislado;
        _reloj = reloj;
    }

    public async Task<Resultado<ResultadoEmisionRecurrente>> EjecutarAsync(Guid empresaId, CancellationToken ct = default)
    {
        var hoy = _reloj.Hoy;
        var vencidas = await _repositorio.ListarVencidasAsync(hoy, ct).ConfigureAwait(false);

        var creadas = new List<Guid>();
        var omitidas = new List<string>();
        foreach (var recurrente in vencidas)
        {
            // Cada una por su cuenta: la que no se puede emitir no frena al resto ni le deja nada a medias. Queda vencida,
            // se dice por qué y se reintenta en la siguiente pasada.
            var factura = await _aislado.EjecutarAsync<EmitirFacturaRecurrente, Guid>(empresaId, caso => caso.EjecutarAsync(empresaId, recurrente.Id, hoy, ct)).ConfigureAwait(false);
            if (factura.EsFallo)
            {
                omitidas.Add($"{recurrente.Nombre}: {factura.Error.Mensaje}");
            }
            else
            {
                creadas.Add(factura.Valor);
            }
        }

        return Resultado.Ok(new ResultadoEmisionRecurrente(creadas.Count, creadas, omitidas));
    }
}
