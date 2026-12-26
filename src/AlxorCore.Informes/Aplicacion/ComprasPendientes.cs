using System.Globalization;
using AlxorCore.Catalogo.Aplicacion;
using AlxorCore.Compras.Aplicacion;
using AlxorCore.Compras.Dominio;
using AlxorCore.Documentos.Aplicacion;
using AlxorCore.Nucleo.Aplicacion;
using AlxorCore.Nucleo.Comun;
using AlxorCore.Nucleo.Resultados;
using AlxorCore.Nucleo.Tiempo;
using static AlxorCore.Informes.Aplicacion.FormatoPrecios;

namespace AlxorCore.Informes.Aplicacion;

// ---------------------------------------------------------------------------
// Documentos de compra pendientes (C8): líneas de pedido por recibir, albaranes por facturar cotejados con la contabilidad y
// devoluciones que el proveedor no ha compensado. Los tres con los mismos filtros, agrupados con subtotales, como los de ventas.
// ---------------------------------------------------------------------------

/// <summary>Una línea puede estar en más de una.</summary>
public enum SituacionLineaPorRecibir
{
    /// <summary>Con la fecha prevista pasada.</summary>
    ConRetraso = 1,

    /// <summary>Con fecha prevista de hoy en adelante.</summary>
    Prevista = 2,

    SinFecha = 3,

    /// <summary>El pedido no consta como enviado al proveedor, o ha cambiado después de enviarlo.</summary>
    SinEnviar = 4,

    /// <summary>El proveedor ha facturado más de lo que ha entregado.</summary>
    FacturadaSinRecibir = 5,
}

/// <summary>Un albarán puede estar en más de una.</summary>
public enum SituacionAlbaranPorFacturar
{
    /// <summary>Tiene alguna línea sin precio.</summary>
    SinPrecio = 1,

    PorFacturar = 2,

    /// <summary>Ha pasado el plazo legal que tiene el proveedor para emitir la factura.</summary>
    FueraDePlazo = 3,

    /// <summary>La empresa contabiliza los albaranes y este no tiene asiento.</summary>
    SinContabilizar = 4,
}

public enum SituacionDevolucionPendiente
{
    /// <summary>Sigue en el almacén.</summary>
    PorEnviar = 1,

    PorAbonar = 2,
    PorReponer = 3,
}

/// <summary>Filtros comunes.</summary>
/// <param name="CompradorId">Solo pedidos.</param>
/// <param name="Texto">En el número, la referencia, el proveedor o el artículo.</param>
/// <param name="Desde">Fecha del documento; en los pedidos, la prevista de recepción.</param>
public sealed record FiltroComprasPendientes(DateOnly? Desde = null, DateOnly? Hasta = null, Guid? ProveedorId = null, Guid? CompradorId = null, Guid? AlmacenId = null, string? Texto = null,
    AgrupacionPendientes? Agrupar = null);

/// <param name="FechaPrevista">La de la línea o la del pedido. Null = sin fecha.</param>
/// <param name="DiasDeRetraso">Cero si no tiene fecha prevista o no ha pasado.</param>
/// <param name="Enviado">Consta como enviado al proveedor, tal como está ahora.</param>
/// <param name="Codigo">El del artículo. Null si la línea no lleva artículo.</param>
/// <param name="Facturada">Lo que el proveedor ha facturado de la línea, en su unidad.</param>
/// <param name="PendienteBase">Lo pendiente en la unidad de existencias del artículo.</param>
/// <param name="Importe">Lo pendiente, sin IVA y en euros.</param>
/// <param name="Kilos">Los netos de lo pendiente. Null = la ficha no dice lo que pesa.</param>
public sealed record LineaPorRecibir(Guid PedidoId, string Pedido, DateOnly Fecha, DateOnly? FechaPrevista, int DiasDeRetraso, bool Enviado, Guid? ProveedorId, string Proveedor, string? Referencia, string? Comprador,
    string? Almacen, Guid LineaId, Guid? ProductoId, string? Codigo, string Descripcion, string? ReferenciaProveedor, string? Unidad, Guid? FamiliaId, string? Familia, decimal Pedida, decimal Recibida, decimal Facturada,
    decimal Pendiente, decimal PendienteBase, string? UnidadBase, decimal Importe, decimal? Kilos)
{
    /// <summary>Cuándo se le reclamó por última vez al proveedor.</summary>
    public DateOnly? Reclamado { get; init; }
}

/// <param name="Referencia">El número del albarán del proveedor.</param>
/// <param name="Dias">Desde la recepción.</param>
/// <param name="Plazo">El último día que tiene el proveedor para emitir la factura (art. 11 del RD 1619/2012).</param>
/// <param name="Contabilizado">Si tiene su asiento. Null = la empresa no contabiliza los albaranes.</param>
/// <param name="EnCuenta">Lo que debe haber de él en la cuenta de facturas pendientes de recibir, en euros. Cero si no está contabilizado.</param>
public sealed record AlbaranPorFacturar(Guid Id, string Numero, DateOnly Fecha, int Dias, Guid? ProveedorId, string Proveedor, string? Referencia, string? Almacen, IReadOnlyList<PedidoDeAlbaranDto> Pedidos, string Estado,
    SituacionAlbaranPorFacturar Situacion, int SinPrecio, DateOnly Plazo, bool? Contabilizado, decimal EnCuenta, decimal Base, decimal Importe);

/// <param name="Dias">Desde que salió o, si no ha salido, desde que se preparó.</param>
/// <param name="Importe">Lo que falta por compensar, sin IVA y en euros.</param>
public sealed record DevolucionSinCompensar(Guid Id, string Numero, DateOnly Fecha, DateOnly? FechaSalida, int Dias, Guid? ProveedorId, string Proveedor, SituacionDevolucionPendiente Situacion, CausaDevolucionCompra Causa,
    string? Autorizacion, string? Referencia, string Articulos, IReadOnlyList<DocumentoDeDevolucion> Albaranes, decimal Total, decimal Importe);

/// <summary>Los albaranes por facturar y el saldo de su cuenta: lo que hay en contabilidad ha de ser lo que está pendiente en el almacén.</summary>
/// <param name="Cuenta">La de facturas pendientes de recibir (4009).</param>
/// <param name="Saldo">El acreedor de la cuenta, hoy.</param>
/// <param name="Albaranes">Lo pendiente de facturar de los albaranes contabilizados.</param>
/// <param name="PorRegularizar">De facturas registradas que aún no tienen asiento.</param>
/// <param name="SinContabilizar">Cuántos albaranes por facturar no tienen asiento.</param>
/// <param name="ImporteSinContabilizar">Lo que suman.</param>
public sealed record CotejoDeAlbaranes(string Cuenta, decimal Saldo, decimal Albaranes, decimal PorRegularizar, int SinContabilizar, decimal ImporteSinContabilizar)
{
    /// <summary>Lo que hay en la cuenta que no es de ningún albarán: asientos manuales o anteriores a la puesta en marcha.</summary>
    public decimal Diferencia => Saldo - Albaranes - PorRegularizar;
}

/// <summary>Los documentos de compra en los que falta algo por hacer, para la pantalla, el impreso y la hoja de cálculo.</summary>
public sealed class ConsultarComprasPendientes
{
    private readonly IRepositorioPedidos _pedidos;
    private readonly IRepositorioAlbaranes _albaranes;
    private readonly IRepositorioDevolucionesCompra _devoluciones;
    private readonly IConsultaProductos _productos;
    private readonly ICotejoContable _cotejo;
    private readonly IReloj _reloj;

    public ConsultarComprasPendientes(IRepositorioPedidos pedidos, IRepositorioAlbaranes albaranes, IRepositorioDevolucionesCompra devoluciones, IConsultaProductos productos, ICotejoContable cotejo, IReloj reloj)
    {
        _pedidos = pedidos;
        _albaranes = albaranes;
        _devoluciones = devoluciones;
        _productos = productos;
        _cotejo = cotejo;
        _reloj = reloj;
    }

    public async Task<Resultado<InformePendientes<LineaPorRecibir>>> PedidosAsync(Guid empresaId, FiltroComprasPendientes filtro, SituacionLineaPorRecibir? situacion, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(filtro);
        if (ComposicionPendientes.Comprobar(filtro.Desde, filtro.Hasta, filtro.Agrupar, AgrupacionPendientes.Proveedor, AgrupacionPendientes.Comprador, AgrupacionPendientes.Entrega, AgrupacionPendientes.Semana,
                AgrupacionPendientes.Mes, AgrupacionPendientes.Articulo, AgrupacionPendientes.Familia, AgrupacionPendientes.Almacen, AgrupacionPendientes.Pedido) is { } mal)
        {
            return Resultado.Fallo<InformePendientes<LineaPorRecibir>>(mal);
        }

        var hoy = _reloj.Hoy;
        var pedidos = (await _pedidos.PorRecibirAsync(empresaId, filtro.ProveedorId, ct).ConfigureAwait(false)).Where(p => filtro.CompradorId is null || p.CompradorId == filtro.CompradorId).ToList();
        var fichas = await _productos.ObtenerVariosAsync(pedidos.SelectMany(p => p.Lineas).Select(l => l.ProductoId).OfType<Guid>().Distinct().ToList(), ct).ConfigureAwait(false);
        var lineas = pedidos
            .SelectMany(p => p.Lineas.Where(l => p.SeEspera(l) && (filtro.AlmacenId is null || (l.AlmacenId ?? p.AlmacenId) == filtro.AlmacenId))
                .Select(l => De(p, l, l.ProductoId is { } id ? fichas.GetValueOrDefault(id) : null, hoy)))
            .Where(l => EnFechas(l.FechaPrevista ?? l.Fecha, filtro) && ConTexto(filtro.Texto, l.Pedido, l.Referencia, l.Proveedor, l.Codigo, l.Descripcion, l.ReferenciaProveedor))
            .OrderBy(l => l.FechaPrevista ?? DateOnly.MaxValue).ThenBy(l => l.Pedido, StringComparer.Ordinal).ToList();
        return Resultado.Ok(ComposicionPendientes.Componer(hoy, lineas, filtro.Agrupar ?? AgrupacionPendientes.Proveedor, situacion, Esta, l => l.PedidoId, l => l.Importe, Grupo, false, Completar));
    }

    public async Task<Resultado<InformePendientes<AlbaranPorFacturar>>> AlbaranesAsync(Guid empresaId, FiltroComprasPendientes filtro, SituacionAlbaranPorFacturar? situacion, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(filtro);
        if (ComposicionPendientes.Comprobar(filtro.Desde, filtro.Hasta, filtro.Agrupar, AgrupacionPendientes.Proveedor, AgrupacionPendientes.Situacion, AgrupacionPendientes.Mes, AgrupacionPendientes.Almacen) is { } mal)
        {
            return Resultado.Fallo<InformePendientes<AlbaranPorFacturar>>(mal);
        }

        var hoy = _reloj.Hoy;
        var albaranes = (await _albaranes.PendientesAsync(empresaId, filtro.ProveedorId, ct).ConfigureAwait(false))
            .Where(a => EnFechas(a.Fecha, filtro) && (filtro.AlmacenId is null || a.Lineas.Any(l => (l.AlmacenId ?? a.AlmacenId) == filtro.AlmacenId))).ToList();
        var numeros = await _pedidos.NumerosAsync(empresaId, albaranes.SelectMany(a => a.PedidoIds).Distinct().ToList(), ct).ConfigureAwait(false);
        var saldo = await SaldoAsync(empresaId, albaranes, hoy, ct).ConfigureAwait(false);
        var lineas = albaranes.Select(a => (Albaran: a, Fila: De(a, numeros, saldo?.Contabilizados, hoy)))
            .Where(x => ConTexto(filtro.Texto, [x.Fila.Numero, x.Fila.Referencia, x.Fila.Proveedor, .. x.Fila.Pedidos.Select(p => p.NumeroCompleto), .. x.Albaran.Lineas.Select(l => l.Descripcion)]))
            .Select(x => x.Fila).OrderBy(a => a.Fecha).ThenBy(a => a.Numero, StringComparer.Ordinal).ToList();
        var informe = ComposicionPendientes.Componer(hoy, lineas, filtro.Agrupar ?? AgrupacionPendientes.Proveedor, situacion, Esta, a => a.Id, a => a.Importe, Grupo, false);
        // Sin contabilidad de albaranes no hay nada que señalar en ellos.
        return Resultado.Ok(saldo is not null ? informe : informe with { Situaciones = informe.Situaciones.Where(s => s.Situacion != nameof(SituacionAlbaranPorFacturar.SinContabilizar)).ToList() });
    }

    public async Task<Resultado<InformePendientes<DevolucionSinCompensar>>> DevolucionesAsync(Guid empresaId, FiltroComprasPendientes filtro, SituacionDevolucionPendiente? situacion, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(filtro);
        if (ComposicionPendientes.Comprobar(filtro.Desde, filtro.Hasta, filtro.Agrupar, AgrupacionPendientes.Proveedor, AgrupacionPendientes.Situacion, AgrupacionPendientes.Causa, AgrupacionPendientes.Mes) is { } mal)
        {
            return Resultado.Fallo<InformePendientes<DevolucionSinCompensar>>(mal);
        }

        var hoy = _reloj.Hoy;
        var lista = await _devoluciones.BuscarAsync(empresaId, new FiltroDevolucionesCompra(filtro.Desde, filtro.Hasta, filtro.ProveedorId, null, filtro.Texto, Pendientes: true), ct).ConfigureAwait(false);
        var lineas = lista.Devoluciones.Select(d => De(d, hoy)).OrderBy(d => d.FechaSalida ?? d.Fecha).ThenBy(d => d.Numero, StringComparer.Ordinal).ToList();
        return Resultado.Ok(ComposicionPendientes.Componer(hoy, lineas, filtro.Agrupar ?? AgrupacionPendientes.Proveedor, situacion, Esta, d => d.Id, d => d.Importe, Grupo, lista.HayMas));
    }

    /// <summary>El saldo de la cuenta de facturas pendientes de recibir frente a todos los albaranes por facturar.</summary>
    /// <returns>Null si la empresa no contabiliza los albaranes.</returns>
    public async Task<CotejoDeAlbaranes?> CotejarAsync(Guid empresaId, CancellationToken ct = default)
    {
        var albaranes = await _albaranes.PendientesAsync(empresaId, null, ct).ConfigureAwait(false);
        if (await SaldoAsync(empresaId, albaranes, _reloj.Hoy, ct).ConfigureAwait(false) is not { } saldo)
        {
            return null;
        }

        var sinAsiento = albaranes.Where(a => !saldo.Contabilizados.Contains(a.ContableId) && a.ReconocidoSinFactura > 0m).ToList();
        return new CotejoDeAlbaranes(saldo.Cuenta, saldo.Saldo, albaranes.Where(a => saldo.Contabilizados.Contains(a.ContableId)).Sum(a => a.ReconocidoSinFactura), saldo.PorRegularizar,
            sinAsiento.Count, sinAsiento.Sum(a => a.ReconocidoSinFactura));
    }

    private Task<SaldoPorFacturar?> SaldoAsync(Guid empresaId, IReadOnlyList<AlbaranCompra> albaranes, DateOnly hoy, CancellationToken ct) =>
        _cotejo.ObtenerAsync(empresaId, OrigenesContabilizacion.AlbaranCompra, albaranes.Select(a => a.ContableId).ToList(), hoy, ct);

    // ------------------------------------------------------------------------- Filtros

    private static bool EnFechas(DateOnly dia, FiltroComprasPendientes filtro) => (filtro.Desde is null || dia >= filtro.Desde) && (filtro.Hasta is null || dia <= filtro.Hasta);

    private static bool ConTexto(string? buscado, params string?[] textos) =>
        string.IsNullOrWhiteSpace(buscado) || (Plano(buscado) is var texto && textos.Any(t => t is not null && Plano(t).Contains(texto, StringComparison.Ordinal)));

    // ------------------------------------------------------------------------- Cada documento

    private LineaPorRecibir De(PedidoCompra p, LineaPedido l, ProductoDto? ficha, DateOnly hoy)
    {
        var prevista = p.FechaPrevistaDe(l);
        return new LineaPorRecibir(p.Id, p.NumeroCompleto, p.Fecha, prevista, prevista is { } dia && dia < hoy ? hoy.DayNumber - dia.DayNumber : 0, p.EnviadoEn is not null && !p.CambiadoTrasEnviar, p.ProveedorId, p.ProveedorTexto,
            p.Referencia, p.CompradorNombre, l.AlmacenNombre ?? p.AlmacenNombre, l.Id, l.ProductoId, ficha?.Referencia, l.Descripcion, l.ReferenciaProveedor, l.Unidad ?? ficha?.Unidad, ficha?.FamiliaId, ficha?.Familia,
            l.CantidadEnPie, l.CantidadRecibida, l.CantidadFacturada, l.PendienteRecibir, Math.Round(l.PendienteRecibir * l.FactorUnidad, 3, MidpointRounding.AwayFromZero), ficha?.Unidad,
            p.Moneda.AEuros(l.ImporteDe(l.PendienteRecibir)), l.Medidas?.Kilos(l.PendienteRecibir))
        {
            Reclamado = p.ReclamadoEn is { } cuando ? _reloj.Zona.Dia(cuando) : null,
        };
    }

    private static AlbaranPorFacturar De(AlbaranCompra a, IReadOnlyDictionary<Guid, string> pedidos, IReadOnlySet<Guid>? contabilizados, DateOnly hoy)
    {
        var r = AlbaranCompraResumen.De(a, pedidos);
        var plazo = ConsultarDocumentosPendientes.PlazoDeFactura(a.Fecha, particular: false);
        var contabilizado = contabilizados?.Contains(a.ContableId);
        return new AlbaranPorFacturar(a.Id, r.NumeroCompleto, a.Fecha, Math.Max(0, hoy.DayNumber - a.Fecha.DayNumber), a.ProveedorId, a.ProveedorTexto, a.Referencia, a.AlmacenNombre, r.Pedidos, a.Estado.ToString(),
            plazo < hoy ? SituacionAlbaranPorFacturar.FueraDePlazo : r.SinPrecio > 0 ? SituacionAlbaranPorFacturar.SinPrecio : SituacionAlbaranPorFacturar.PorFacturar, r.SinPrecio, plazo,
            contabilizado, contabilizado is true ? a.ReconocidoSinFactura : 0m, r.Base, r.PorFacturar);
    }

    private static DevolucionSinCompensar De(DevolucionCompraResumen d, DateOnly hoy)
    {
        var situacion = d.Estado switch
        {
            EstadoDevolucionCompra.PorAbonar => SituacionDevolucionPendiente.PorAbonar,
            EstadoDevolucionCompra.PorReponer => SituacionDevolucionPendiente.PorReponer,
            _ => SituacionDevolucionPendiente.PorEnviar,
        };
        return new DevolucionSinCompensar(d.Id, d.NumeroCompleto, d.Fecha, d.FechaSalida, Math.Max(0, hoy.DayNumber - (d.FechaSalida ?? d.Fecha).DayNumber), d.ProveedorId, d.ProveedorTexto, situacion, d.Causa, d.Autorizacion,
            d.Referencia, d.Articulos, d.Albaranes, d.Total, situacion == SituacionDevolucionPendiente.PorEnviar ? d.Total : d.PorCompensar);
    }

    // ------------------------------------------------------------------------- Situaciones

    private static bool Esta(LineaPorRecibir l, SituacionLineaPorRecibir s) => s switch
    {
        SituacionLineaPorRecibir.ConRetraso => l.DiasDeRetraso > 0,
        SituacionLineaPorRecibir.Prevista => l is { DiasDeRetraso: 0, FechaPrevista: not null },
        SituacionLineaPorRecibir.SinFecha => l.FechaPrevista is null,
        SituacionLineaPorRecibir.SinEnviar => !l.Enviado,
        _ => l.Facturada > l.Recibida,
    };

    private static bool Esta(AlbaranPorFacturar a, SituacionAlbaranPorFacturar s) => s switch
    {
        SituacionAlbaranPorFacturar.SinPrecio => a.SinPrecio > 0,
        SituacionAlbaranPorFacturar.PorFacturar => a.SinPrecio == 0,
        SituacionAlbaranPorFacturar.SinContabilizar => a.Contabilizado is false,
        _ => a.Situacion == s,
    };

    private static bool Esta(DevolucionSinCompensar d, SituacionDevolucionPendiente s) => d.Situacion == s;

    // ------------------------------------------------------------------------- Agrupación

    private static GrupoSuyo Grupo(LineaPorRecibir l, AgrupacionPendientes por)
    {
        const string SinFecha = "Sin fecha prevista";
        return por switch
        {
            AgrupacionPendientes.Proveedor => GrupoSuyo.DelTercero(l.ProveedorId, l.Proveedor, "Sin proveedor"),
            AgrupacionPendientes.Comprador => GrupoSuyo.Nombrado(l.Comprador, "Sin comprador"),
            AgrupacionPendientes.Almacen => GrupoSuyo.Nombrado(l.Almacen, "Sin almacén"),
            AgrupacionPendientes.Familia => GrupoSuyo.DeLaFamilia(l.FamiliaId, l.Familia),
            AgrupacionPendientes.Articulo => GrupoSuyo.DelArticulo(l.ProductoId, l.Codigo, l.Descripcion, l.UnidadBase),
            AgrupacionPendientes.Mes => GrupoSuyo.DelMes(l.FechaPrevista, SinFecha),
            AgrupacionPendientes.Entrega => GrupoSuyo.DelDia(l.FechaPrevista, SinFecha),
            AgrupacionPendientes.Semana => GrupoSuyo.DeLaSemana(l.FechaPrevista, SinFecha),
            _ => new GrupoSuyo(l.PedidoId.ToString("N"), l.Referencia is { } suya ? $"{l.Pedido} · {l.Proveedor} · {suya}" : $"{l.Pedido} · {l.Proveedor}",
                (l.FechaPrevista ?? l.Fecha).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) + l.Pedido, l.PedidoId),
        };
    }

    private static GrupoSuyo Grupo(AlbaranPorFacturar a, AgrupacionPendientes por) => por switch
    {
        AgrupacionPendientes.Proveedor => GrupoSuyo.DelTercero(a.ProveedorId, a.Proveedor, "Sin proveedor"),
        AgrupacionPendientes.Almacen => GrupoSuyo.Nombrado(a.Almacen, "Sin almacén"),
        AgrupacionPendientes.Mes => GrupoSuyo.DelMes(a.Fecha, ""),
        _ => new GrupoSuyo(a.Situacion.ToString(), NombrePendientes.De(a.Situacion), a.Situacion switch { SituacionAlbaranPorFacturar.FueraDePlazo => "1", SituacionAlbaranPorFacturar.PorFacturar => "2", _ => "3" }),
    };

    private static GrupoSuyo Grupo(DevolucionSinCompensar d, AgrupacionPendientes por) => por switch
    {
        AgrupacionPendientes.Proveedor => GrupoSuyo.DelTercero(d.ProveedorId, d.Proveedor, "Sin proveedor"),
        AgrupacionPendientes.Causa => GrupoSuyo.Nombrado(GenerarPdfDevolucionCompra.NombreDe(d.Causa), ""),
        AgrupacionPendientes.Mes => GrupoSuyo.DelMes(d.Fecha, ""),
        _ => new GrupoSuyo(d.Situacion.ToString(), NombrePendientes.De(d.Situacion), ((int)d.Situacion).ToString(CultureInfo.InvariantCulture)),
    };

    private static TotalesPendientes Completar(TotalesPendientes suma, List<LineaPorRecibir> lineas, bool deUnArticulo) => suma with
    {
        Kilos = lineas.Exists(l => l.Kilos is not null) ? lineas.Sum(l => l.Kilos ?? 0m) : null,
        Cantidad = deUnArticulo ? lineas.Sum(l => l.PendienteBase) : null,
    };
}
