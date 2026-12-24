using System.Globalization;
using AlxorCore.Compras.Aplicacion;
using AlxorCore.Facturacion.Aplicacion;
using AlxorCore.Nucleo.Resultados;
using AlxorCore.Nucleo.Tiempo;
using AlxorCore.Terceros.Aplicacion;
using static AlxorCore.Informes.Aplicacion.FormatoPrecios;

namespace AlxorCore.Informes.Aplicacion;

// ---------------------------------------------------------------------------
// Documentos de venta pendientes (V5a): presupuestos sin respuesta, líneas de pedido por servir con las existencias que
// las cubren y albaranes sin facturar con su plazo legal. Los tres con los mismos filtros, agrupados con subtotales.
// ---------------------------------------------------------------------------

/// <summary>Por qué se agrupan los documentos pendientes. No todos valen para todas las clases de documento.</summary>
public enum AgrupacionPendientes
{
    Ninguna = 0,
    Cliente = 1,
    Comercial = 2,
    Zona = 3,
    Situacion = 4,
    Mes = 5,

    /// <summary>Por fecha de entrega. Solo pedidos.</summary>
    Entrega = 6,

    /// <summary>Por semana de entrega. Solo pedidos.</summary>
    Semana = 7,

    /// <summary>Solo pedidos.</summary>
    Articulo = 8,

    /// <summary>Solo pedidos.</summary>
    Familia = 9,

    /// <summary>Pedidos y albaranes.</summary>
    Almacen = 10,

    /// <summary>Solo pedidos.</summary>
    Pedido = 11,
}

public enum SituacionPresupuestoPendiente
{
    SinEnviar = 1,
    Enviado = 2,

    /// <summary>Sigue vigente, pero caduca en los próximos <see cref="ConsultarDocumentosPendientes.DiasDeAviso"/> días.</summary>
    ProximoACaducar = 3,
    Caducado = 4,

    /// <summary>El cliente ha pedido una parte.</summary>
    AceptadoEnParte = 5,
}

public enum SituacionPedidoPendiente
{
    /// <summary>Con la fecha de entrega pasada.</summary>
    ConRetraso = 1,

    /// <summary>Líneas con existencias para toda la cantidad pendiente.</summary>
    Servible = 2,

    /// <summary>Líneas sin existencias, o sin las suficientes.</summary>
    ConFalta = 3,
}

public enum SituacionAlbaranPendiente
{
    /// <summary>Tiene alguna línea sin precio.</summary>
    SinPrecio = 1,

    /// <summary>Con precio y dentro del plazo para facturar.</summary>
    PorFacturar = 2,

    /// <summary>Ha pasado el plazo legal para emitir la factura.</summary>
    FueraDePlazo = 3,
}

/// <summary>Filtros comunes.</summary>
/// <param name="ClienteId">El que recibe o al que se factura.</param>
/// <param name="ZonaId">La zona de reparto del cliente que recibe.</param>
/// <param name="Texto">En el número, la referencia, el cliente o el artículo.</param>
/// <param name="Desde">Fecha del documento; en los pedidos, la de entrega.</param>
public sealed record FiltroPendientes(DateOnly? Desde = null, DateOnly? Hasta = null, Guid? ClienteId = null, Guid? ComercialId = null, Guid? ZonaId = null, Guid? AlmacenId = null, string? Texto = null,
    AgrupacionPendientes? Agrupar = null);

/// <param name="Documentos">Cuántos documentos distintos suman.</param>
/// <param name="Importe">Pendiente, sin IVA y en euros.</param>
/// <param name="Kilos">Solo en pedidos. Null si no se sabe de ninguna línea.</param>
/// <param name="Cantidad">Solo al agrupar por artículo: lo pendiente en su unidad.</param>
/// <param name="Disponible">Solo al agrupar por artículo. Null = no lleva control de existencias.</param>
/// <param name="PorRecibir">Solo al agrupar por artículo: lo pendiente de recibir de proveedores.</param>
public sealed record TotalesPendientes(int Documentos, int Lineas, decimal Importe, decimal? Kilos = null, decimal? Cantidad = null, decimal? Disponible = null, decimal? PorRecibir = null);

/// <param name="Id">El cliente, el artículo o el pedido del grupo, si es eso lo que agrupa.</param>
public sealed record GrupoPendiente<T>(string Clave, string Nombre, Guid? Id, string? Unidad, TotalesPendientes Totales, IReadOnlyList<T> Lineas);

/// <summary>Una cifra del encabezado: cuántos documentos están en esa situación y cuánto suman, antes de filtrar por ella.</summary>
public sealed record CifraPendiente(string Situacion, int Documentos, decimal Importe);

/// <param name="Total">Lo que cumple los filtros, sin contar el de situación.</param>
/// <param name="HayMas">Hay más documentos de los que se han leído.</param>
public sealed record InformePendientes<T>(DateOnly Hoy, AgrupacionPendientes Agrupacion, CifraPendiente Total, IReadOnlyList<CifraPendiente> Situaciones, TotalesPendientes Totales,
    IReadOnlyList<GrupoPendiente<T>> Grupos, bool HayMas);

/// <param name="Situaciones">En las que está: puede estar en más de una.</param>
/// <param name="DiasRestantes">Hasta que caduque; negativo si ya ha caducado. Null si está aceptado en parte.</param>
/// <param name="DiasDesdeEnvio">Null si no se ha enviado.</param>
public sealed record PresupuestoPendiente(Guid Id, string Numero, DateOnly Fecha, DateOnly Validez, Guid? ClienteId, string Cliente, string? FacturarA, string? Referencia, string? Comercial, string? Zona,
    SituacionPresupuestoPendiente Situacion, int? DiasRestantes, int? DiasDesdeEnvio, decimal Importe);

/// <param name="DiasDeRetraso">Cero si no tiene fecha de entrega o no ha pasado.</param>
/// <param name="PorRecibir">Del artículo, lo pendiente de recibir de proveedores.</param>
public sealed record PedidoPendiente(LineaPorServir Linea, string? Zona, int DiasDeRetraso, decimal PorRecibir)
{
    public bool Servible => Linea.Falta == 0m;
}

/// <param name="Plazo">El último día para emitir la factura (arts. 11 y 13 del RD 1619/2012).</param>
/// <param name="Dias">Desde la entrega.</param>
public sealed record AlbaranPendiente(Guid Id, string Numero, DateOnly Fecha, int Dias, Guid ClienteId, string Cliente, Guid PagadorId, string Pagador, string? Referencia, string? Comercial, string? Zona, string? Almacen,
    IReadOnlyList<DocumentoVinculado> Pedidos, string Estado, SituacionAlbaranPendiente Situacion, int SinPrecio, DateOnly Plazo, decimal Base, decimal Importe);

/// <summary>Los documentos de venta en los que falta algo por hacer, para la pantalla, el impreso y la hoja de cálculo.</summary>
public sealed class ConsultarDocumentosPendientes
{
    /// <summary>Con cuántos días de antelación se avisa de que un presupuesto caduca.</summary>
    public const int DiasDeAviso = 7;

    /// <summary>Cuántos documentos se leen como mucho.</summary>
    public const int Limite = 5000;

    private readonly IConsultaPresupuestos _presupuestos;
    private readonly CarteraDePedidos _cartera;
    private readonly IConsultaAlbaranesVenta _albaranes;
    private readonly IRepositorioPedidos _compras;
    private readonly IConsultaClientes _clientes;
    private readonly IRepositorioZonasReparto _zonas;
    private readonly IReloj _reloj;

    public ConsultarDocumentosPendientes(IConsultaPresupuestos presupuestos, CarteraDePedidos cartera, IConsultaAlbaranesVenta albaranes, IRepositorioPedidos compras, IConsultaClientes clientes,
        IRepositorioZonasReparto zonas, IReloj reloj)
    {
        _presupuestos = presupuestos;
        _cartera = cartera;
        _albaranes = albaranes;
        _compras = compras;
        _clientes = clientes;
        _zonas = zonas;
        _reloj = reloj;
    }

    public async Task<Resultado<InformePendientes<PresupuestoPendiente>>> PresupuestosAsync(Guid empresaId, Guid grupoId, FiltroPendientes filtro, SituacionPresupuestoPendiente? situacion, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(filtro);
        if (Comprobar(filtro, AgrupacionPendientes.Situacion, [AgrupacionPendientes.Cliente, AgrupacionPendientes.Comercial, AgrupacionPendientes.Zona, AgrupacionPendientes.Mes]) is { } mal)
        {
            return Resultado.Fallo<InformePendientes<PresupuestoPendiente>>(mal);
        }

        var hoy = _reloj.Hoy;
        var busqueda = new FiltroPresupuestos(filtro.Desde, filtro.Hasta, null, filtro.ClienteId, PresupuestosBuscados.Abiertos, filtro.ComercialId, filtro.Texto) { Limite = Limite };
        var abiertos = await _presupuestos.BuscarAsync(empresaId, busqueda, ct).ConfigureAwait(false);
        var aMedias = await _presupuestos.BuscarAsync(empresaId, busqueda with { Situacion = PresupuestosBuscados.AceptadosEnParte }, ct).ConfigureAwait(false);
        var zonas = await ZonasDeClientesAsync(grupoId, ct).ConfigureAwait(false);
        var lineas = abiertos.Presupuestos.Concat(aMedias.Presupuestos).Select(p => De(p, hoy, _reloj.Zona, zonas)).Where(p => filtro.ZonaId is null || zonas.Tiene(p.ClienteId, filtro.ZonaId))
            .OrderBy(p => p.Validez).ThenBy(p => p.Numero, StringComparer.Ordinal).ToList();
        return Resultado.Ok(Componer(hoy, lineas, filtro.Agrupar ?? AgrupacionPendientes.Situacion, situacion, Esta, p => p.Id, p => p.Importe, Grupo, abiertos.HayMas || aMedias.HayMas));
    }

    public async Task<Resultado<InformePendientes<PedidoPendiente>>> PedidosAsync(Guid empresaId, Guid grupoId, FiltroPendientes filtro, SituacionPedidoPendiente? situacion, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(filtro);
        if (Comprobar(filtro, AgrupacionPendientes.Cliente, [AgrupacionPendientes.Comercial, AgrupacionPendientes.Zona, AgrupacionPendientes.Entrega, AgrupacionPendientes.Semana, AgrupacionPendientes.Mes,
                AgrupacionPendientes.Articulo, AgrupacionPendientes.Familia, AgrupacionPendientes.Almacen, AgrupacionPendientes.Pedido]) is { } mal)
        {
            return Resultado.Fallo<InformePendientes<PedidoPendiente>>(mal);
        }

        var hoy = _reloj.Hoy;
        var zonas = await ZonasDeClientesAsync(grupoId, ct).ConfigureAwait(false);
        var porRecibir = (await _compras.PendienteRecibirAsync(empresaId, ct).ConfigureAwait(false)).GroupBy(c => c.ProductoId).ToDictionary(g => g.Key, g => g.Sum(c => c.PorRecibir));
        var texto = string.IsNullOrWhiteSpace(filtro.Texto) ? null : Plano(filtro.Texto);

        // Las existencias se reparten entre todos los pedidos antes de filtrar: lo que cubre a uno no depende de lo que se esté viendo.
        var lineas = (await _cartera.EjecutarAsync(empresaId, ct).ConfigureAwait(false))
            .Where(l => ((l.FechaEntrega ?? l.Fecha) is var dia && (filtro.Desde is null || dia >= filtro.Desde) && (filtro.Hasta is null || dia <= filtro.Hasta))
                && (filtro.ClienteId is null || l.ClienteId == filtro.ClienteId || l.PagadorId == filtro.ClienteId)
                && (filtro.ComercialId is null || l.ComercialId == filtro.ComercialId)
                && (filtro.AlmacenId is null || l.AlmacenId == filtro.AlmacenId)
                && (filtro.ZonaId is null || zonas.Tiene(l.ClienteId, filtro.ZonaId))
                && (texto is null || new[] { l.Pedido, l.Referencia, l.Cliente, l.Codigo, l.Descripcion }.Any(t => t is not null && Plano(t).Contains(texto, StringComparison.Ordinal))))
            .Select(l => new PedidoPendiente(l, zonas.De(l.ClienteId), l.FechaEntrega is { } entrega && entrega < hoy ? hoy.DayNumber - entrega.DayNumber : 0,
                l.ProductoId is { } articulo ? porRecibir.GetValueOrDefault(articulo) : 0m)).ToList();
        return Resultado.Ok(Componer(hoy, lineas, filtro.Agrupar ?? AgrupacionPendientes.Cliente, situacion, Esta, p => p.Linea.PedidoId, p => p.Linea.Importe, Grupo, false));
    }

    public async Task<Resultado<InformePendientes<AlbaranPendiente>>> AlbaranesAsync(Guid empresaId, Guid grupoId, FiltroPendientes filtro, SituacionAlbaranPendiente? situacion, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(filtro);
        if (Comprobar(filtro, AgrupacionPendientes.Cliente, [AgrupacionPendientes.Comercial, AgrupacionPendientes.Zona, AgrupacionPendientes.Situacion, AgrupacionPendientes.Mes, AgrupacionPendientes.Almacen]) is { } mal)
        {
            return Resultado.Fallo<InformePendientes<AlbaranPendiente>>(mal);
        }

        var hoy = _reloj.Hoy;
        var zonas = await ZonasDeClientesAsync(grupoId, ct).ConfigureAwait(false);
        var lista = await _albaranes.ListarAsync(empresaId, new FiltroAlbaranesVenta(filtro.Desde, filtro.Hasta, filtro.ClienteId, null, true, null, filtro.AlmacenId, filtro.ComercialId, null, filtro.Texto) { Limite = Limite }, ct)
            .ConfigureAwait(false);
        var lineas = lista.Albaranes.Where(a => filtro.ZonaId is null || zonas.Tiene(a.ClienteId, filtro.ZonaId)).Select(a => De(a, hoy, zonas))
            .OrderBy(a => a.Fecha).ThenBy(a => a.Numero, StringComparer.Ordinal).ToList();
        return Resultado.Ok(Componer(hoy, lineas, filtro.Agrupar ?? AgrupacionPendientes.Cliente, situacion, Esta, a => a.Id, a => a.Importe, Grupo, lista.HayMas));
    }

    // ------------------------------------------------------------------------- Cada documento

    private static PresupuestoPendiente De(PresupuestoResumen p, DateOnly hoy, ZonaHoraria zona, ClientesConZona clientes)
    {
        int? restan = p.Abierto ? p.Validez.DayNumber - hoy.DayNumber : null;
        var situacion = restan switch
        {
            null => SituacionPresupuestoPendiente.AceptadoEnParte,
            < 0 => SituacionPresupuestoPendiente.Caducado,
            <= DiasDeAviso => SituacionPresupuestoPendiente.ProximoACaducar,
            _ => p.EnviadoEn is null ? SituacionPresupuestoPendiente.SinEnviar : SituacionPresupuestoPendiente.Enviado,
        };
        return new PresupuestoPendiente(p.Id, p.NumeroCompleto, p.Fecha, p.Validez, p.ClienteId, p.ClienteNombre, p.FacturarANombre, p.Referencia, p.ComercialNombre, clientes.De(p.ClienteId), situacion, restan,
            p.EnviadoEn is { } envio ? Math.Max(0, hoy.DayNumber - zona.Dia(envio).DayNumber) : null, p.BasePendiente);
    }

    private static AlbaranPendiente De(AlbaranVentaResumen a, DateOnly hoy, ClientesConZona clientes)
    {
        var pagador = a.FacturarAId ?? a.ClienteId;
        var plazo = PlazoDeFactura(a.Fecha, clientes.EsParticular(pagador));
        var situacion = plazo < hoy ? SituacionAlbaranPendiente.FueraDePlazo : a.SinPrecio > 0 ? SituacionAlbaranPendiente.SinPrecio : SituacionAlbaranPendiente.PorFacturar;
        return new AlbaranPendiente(a.Id, a.NumeroCompleto, a.Fecha, Math.Max(0, hoy.DayNumber - a.Fecha.DayNumber), a.ClienteId, a.ClienteNombre, pagador, a.FacturarANombre ?? a.ClienteNombre, a.Referencia,
            a.ComercialNombre, clientes.De(a.ClienteId), a.AlmacenNombre, a.Pedidos, a.Estado, situacion, a.SinPrecio, plazo, a.Base, a.BasePendiente);
    }

    /// <summary>
    /// El último día para facturar una entrega: antes del día 16 del mes siguiente o, si el cliente no es empresario, el último del mes (arts. 11.1 y 13.2 del RD 1619/2012).
    /// </summary>
    public static DateOnly PlazoDeFactura(DateOnly entrega, bool particular)
    {
        var siguiente = new DateOnly(entrega.Year, entrega.Month, 1).AddMonths(1);
        return particular ? siguiente.AddDays(-1) : siguiente.AddDays(14);
    }

    // ------------------------------------------------------------------------- Situaciones

    private static bool Esta(PresupuestoPendiente p, SituacionPresupuestoPendiente s) => s switch
    {
        SituacionPresupuestoPendiente.SinEnviar => p.DiasRestantes >= 0 && p.DiasDesdeEnvio is null,
        SituacionPresupuestoPendiente.Enviado => p.DiasRestantes >= 0 && p.DiasDesdeEnvio is not null,
        _ => p.Situacion == s,
    };

    private static bool Esta(PedidoPendiente p, SituacionPedidoPendiente s) => s switch
    {
        SituacionPedidoPendiente.ConRetraso => p.DiasDeRetraso > 0,
        SituacionPedidoPendiente.Servible => p.Servible,
        _ => !p.Servible,
    };

    private static bool Esta(AlbaranPendiente a, SituacionAlbaranPendiente s) => s switch
    {
        SituacionAlbaranPendiente.SinPrecio => a.SinPrecio > 0,
        SituacionAlbaranPendiente.PorFacturar => a.SinPrecio == 0,
        _ => a.Situacion == s,
    };

    // ------------------------------------------------------------------------- Agrupación

    /// <summary>De qué grupo es algo.</summary>
    /// <param name="Orden">Para los que no van por nombre: las fechas y las situaciones. Los que no tienen el dato, al final.</param>
    private sealed record Suyo(string Clave, string Nombre, string Orden = "", Guid? Id = null, string? Unidad = null);

    private static readonly string[] Meses = ["Enero", "Febrero", "Marzo", "Abril", "Mayo", "Junio", "Julio", "Agosto", "Septiembre", "Octubre", "Noviembre", "Diciembre"];

    private const string AlFinal = "\uffff";

    private static Suyo Nombrado(string? nombre, string sinEl) => string.IsNullOrWhiteSpace(nombre) ? new Suyo("", sinEl, AlFinal) : new Suyo(Plano(nombre), nombre);

    private static Suyo DelMes(DateOnly? dia, string sinFecha) => dia is { } d
        ? new Suyo(d.ToString("yyyy-MM", CultureInfo.InvariantCulture), $"{Meses[d.Month - 1]} de {d.Year.ToString(CultureInfo.InvariantCulture)}", d.ToString("yyyy-MM", CultureInfo.InvariantCulture))
        : new Suyo("", sinFecha, AlFinal);

    private static Suyo Grupo(PresupuestoPendiente p, AgrupacionPendientes por) => por switch
    {
        AgrupacionPendientes.Cliente => p.ClienteId is { } id ? new Suyo(id.ToString("N"), p.Cliente, Id: id) : Nombrado(p.Cliente, "Sin cliente"),
        AgrupacionPendientes.Comercial => Nombrado(p.Comercial, "Sin comercial"),
        AgrupacionPendientes.Zona => Nombrado(p.Zona, "Sin zona de reparto"),
        AgrupacionPendientes.Mes => DelMes(p.Fecha, ""),
        _ => new Suyo(p.Situacion.ToString(), NombrePendientes.De(p.Situacion), p.Situacion switch
        {
            SituacionPresupuestoPendiente.ProximoACaducar => "1", SituacionPresupuestoPendiente.Enviado => "2", SituacionPresupuestoPendiente.SinEnviar => "3", SituacionPresupuestoPendiente.AceptadoEnParte => "4", _ => "5",
        }),
    };

    private static Suyo Grupo(PedidoPendiente p, AgrupacionPendientes por)
    {
        var l = p.Linea;
        const string SinFecha = "Sin fecha de entrega";
        return por switch
        {
            AgrupacionPendientes.Cliente => new Suyo(l.ClienteId.ToString("N"), l.Cliente, Id: l.ClienteId),
            AgrupacionPendientes.Comercial => Nombrado(l.Comercial, "Sin comercial"),
            AgrupacionPendientes.Zona => Nombrado(p.Zona, "Sin zona de reparto"),
            AgrupacionPendientes.Almacen => Nombrado(l.Almacen, "Sin almacén"),
            AgrupacionPendientes.Familia => l.FamiliaId is { } familia ? new Suyo(familia.ToString("N"), l.Familia ?? SinFamilia) : new Suyo("", SinFamilia, AlFinal),
            AgrupacionPendientes.Articulo => l.ProductoId is { } articulo ? new Suyo(articulo.ToString("N"), l.Codigo is { Length: > 0 } codigo ? $"{codigo} · {l.Descripcion}" : l.Descripcion, Id: articulo, Unidad: l.Unidad)
                : new Suyo("", "Líneas sin artículo", AlFinal),
            AgrupacionPendientes.Mes => DelMes(l.FechaEntrega, SinFecha),
            AgrupacionPendientes.Entrega => l.FechaEntrega is { } dia ? new Suyo(dia.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), Fecha(dia), dia.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)) : new Suyo("", SinFecha, AlFinal),
            AgrupacionPendientes.Semana => l.FechaEntrega is { } dia ? DeLaSemana(dia) : new Suyo("", SinFecha, AlFinal),
            _ => new Suyo(l.PedidoId.ToString("N"), l.Referencia is { } suya ? $"{l.Pedido} · {l.Cliente} · {suya}" : $"{l.Pedido} · {l.Cliente}", (l.FechaEntrega ?? l.Fecha).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) + l.Pedido, l.PedidoId),
        };
    }

    private static Suyo Grupo(AlbaranPendiente a, AgrupacionPendientes por) => por switch
    {
        AgrupacionPendientes.Cliente => new Suyo(a.PagadorId.ToString("N"), a.Pagador, Id: a.PagadorId),
        AgrupacionPendientes.Comercial => Nombrado(a.Comercial, "Sin comercial"),
        AgrupacionPendientes.Zona => Nombrado(a.Zona, "Sin zona de reparto"),
        AgrupacionPendientes.Almacen => Nombrado(a.Almacen, "Sin almacén"),
        AgrupacionPendientes.Mes => DelMes(a.Fecha, ""),
        _ => new Suyo(a.Situacion.ToString(), NombrePendientes.De(a.Situacion), a.Situacion switch { SituacionAlbaranPendiente.FueraDePlazo => "1", SituacionAlbaranPendiente.PorFacturar => "2", _ => "3" }),
    };

    private static Suyo DeLaSemana(DateOnly dia)
    {
        var momento = dia.ToDateTime(TimeOnly.MinValue);
        var (anio, semana) = (ISOWeek.GetYear(momento), ISOWeek.GetWeekOfYear(momento));
        var lunes = DateOnly.FromDateTime(ISOWeek.ToDateTime(anio, semana, DayOfWeek.Monday));
        var clave = string.Create(CultureInfo.InvariantCulture, $"{anio:0000}-S{semana:00}");
        return new Suyo(clave, string.Create(CultureInfo.InvariantCulture, $"Semana {semana} · {Fecha(lunes)} a {Fecha(lunes.AddDays(6))}"), clave);
    }

    private static InformePendientes<T> Componer<T, TSituacion>(DateOnly hoy, List<T> lineas, AgrupacionPendientes por, TSituacion? situacion, Func<T, TSituacion, bool> esta, Func<T, Guid> documento,
        Func<T, decimal> importe, Func<T, AgrupacionPendientes, Suyo> grupo, bool hayMas)
        where TSituacion : struct, Enum
    {
        CifraPendiente Cifra(string nombre, List<T> suyas) => new(nombre, suyas.Select(documento).Distinct().Count(), suyas.Sum(importe));
        var cifras = Enum.GetValues<TSituacion>().Select(s => Cifra(s.ToString(), lineas.Where(l => esta(l, s)).ToList())).ToList();
        var visibles = situacion is { } pedida ? lineas.Where(l => esta(l, pedida)).ToList() : lineas;
        var grupos = por == AgrupacionPendientes.Ninguna
            ? visibles.Count == 0 ? [] : new List<GrupoPendiente<T>> { new("", "", null, null, Totales(visibles, documento, importe), visibles) }
            : visibles.Select(l => (Linea: l, Suyo: grupo(l, por))).GroupBy(x => x.Suyo.Clave, StringComparer.Ordinal).Select(g => (Suyo: g.First().Suyo, Lineas: g.Select(x => x.Linea).ToList()))
                .OrderBy(g => g.Suyo.Orden, StringComparer.Ordinal).ThenBy(g => Plano(g.Suyo.Nombre), StringComparer.Ordinal)
                .Select(g => new GrupoPendiente<T>(g.Suyo.Clave, g.Suyo.Nombre, g.Suyo.Id, g.Suyo.Unidad, Totales(g.Lineas, documento, importe, deUnArticulo: por == AgrupacionPendientes.Articulo && g.Suyo.Id is not null), g.Lineas)).ToList();
        return new InformePendientes<T>(hoy, por, Cifra("", lineas), cifras, Totales(visibles, documento, importe), grupos, hayMas);
    }

    private static TotalesPendientes Totales<T>(List<T> lineas, Func<T, Guid> documento, Func<T, decimal> importe, bool deUnArticulo = false)
    {
        var suma = new TotalesPendientes(lineas.Select(documento).Distinct().Count(), lineas.Count, lineas.Sum(importe));
        var pedidos = lineas.OfType<PedidoPendiente>().ToList();
        if (pedidos.Count == 0)
        {
            return suma;
        }

        suma = suma with { Kilos = pedidos.Exists(p => p.Linea.Kilos is not null) ? pedidos.Sum(p => p.Linea.Kilos ?? 0m) : null };
        return !deUnArticulo ? suma : suma with
        {
            Cantidad = pedidos.Sum(p => p.Linea.Pendiente),
            Disponible = pedidos.TrueForAll(p => p.Linea.Disponible is null) ? null : pedidos.Sum(p => p.Linea.Disponible ?? p.Linea.Pendiente),
            PorRecibir = pedidos[0].PorRecibir,
        };
    }

    private static Error? Comprobar(FiltroPendientes f, AgrupacionPendientes habitual, AgrupacionPendientes[] otras) =>
        f.Desde is { } desde && f.Hasta is { } hasta && hasta < desde ? Error.Validacion("informe.fechas", "La fecha final no puede ser anterior a la inicial.")
        : f.Agrupar is { } por && por != AgrupacionPendientes.Ninguna && por != habitual && !otras.Contains(por) ? Error.Validacion("informe.agrupacion", "Agrupación no disponible para estos documentos.")
        : null;

    // ------------------------------------------------------------------------- Clientes

    private sealed class ClientesConZona(IReadOnlyDictionary<Guid, ClienteDto> clientes, IReadOnlyDictionary<Guid, string> zonas)
    {
        public string? De(Guid? clienteId) => clienteId is { } id && clientes.GetValueOrDefault(id)?.ZonaRepartoId is { } zona ? zonas.GetValueOrDefault(zona) : null;

        public bool Tiene(Guid? clienteId, Guid? zonaId) => clienteId is { } id && clientes.GetValueOrDefault(id)?.ZonaRepartoId is { } zona && zona == zonaId;

        public bool EsParticular(Guid clienteId) => clientes.GetValueOrDefault(clienteId)?.EsParticular ?? false;
    }

    private async Task<ClientesConZona> ZonasDeClientesAsync(Guid grupoId, CancellationToken ct) => new(
        (await _clientes.ListarAsync(grupoId, incluirInactivos: true, ct: ct).ConfigureAwait(false)).ToDictionary(c => c.Id),
        (await _zonas.ListarAsync(grupoId, false, ct).ConfigureAwait(false)).ToDictionary(z => z.Id, z => z.Nombre));
}
