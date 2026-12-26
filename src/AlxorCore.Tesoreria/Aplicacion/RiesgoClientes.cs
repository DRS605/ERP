using AlxorCore.Facturacion.Aplicacion;
using AlxorCore.Nucleo.Comun;
using AlxorCore.Nucleo.Resultados;
using AlxorCore.Nucleo.Tiempo;
using AlxorCore.Organizacion.Aplicacion.Puertos;
using AlxorCore.Terceros.Aplicacion;
using AlxorCore.Tesoreria.Dominio;

namespace AlxorCore.Tesoreria.Aplicacion;

/// <summary>Cómo está el riesgo de un cliente frente a su límite.</summary>
public enum EstadoRiesgo
{
    /// <summary>El cliente no tiene límite de riesgo.</summary>
    SinLimite = 1,

    /// <summary>Por debajo del 80 % del límite.</summary>
    Holgado = 2,

    /// <summary>Entre el 80 % y el 100 % del límite.</summary>
    CercaDelLimite = 3,

    /// <summary>Por encima del límite.</summary>
    Superado = 4,
}

/// <summary>
/// Una factura (o un abono, con pendiente negativo) que forma parte del riesgo: lo pendiente de cobro, lo
/// que ya ha vencido y el vencimiento pendiente más próximo.
/// </summary>
public sealed record FacturaRiesgoDto(
    Guid Id, string Numero, string Tipo, DateOnly FechaEmision, DateOnly? ProximoVencimiento, decimal Total, decimal Pendiente, decimal Vencido, int DiasVencido);

/// <summary>Una partida de la cartera inicial del cliente aún pendiente de cobro.</summary>
public sealed record PartidaRiesgoDto(Guid Id, string? Referencia, DateOnly FechaEmision, DateOnly Vencimiento, decimal Pendiente, bool Vencida);

/// <summary>
/// Riesgo de un cliente a una fecha: su límite y avales, el desglose de lo que suma (facturas vencidas y por
/// vencer, abonos sin compensar, cartera inicial, lo servido sin facturar y lo pedido sin servir, todo con
/// IVA), qué entra según la empresa, cuánto le queda disponible, la parte que no cubren los avales y los
/// documentos que lo forman.
/// </summary>
public sealed record RiesgoClienteDto(
    Guid ClienteId, string? Codigo, string Nombre, DateOnly ALaFecha,
    decimal? Limite, decimal AvalVigente,
    decimal Vencido, decimal PorVencer, decimal AbonosPendientes, decimal CarteraInicial, decimal ServidoSinFacturar, decimal PedidoSinServir,
    bool IncluyeServidoSinFacturar, bool IncluyePedidosSinServir,
    decimal Riesgo, decimal? Disponible, decimal? PorcentajeConsumido, decimal Descubierto, EstadoRiesgo Estado,
    IReadOnlyList<FacturaRiesgoDto> Facturas, IReadOnlyList<PartidaRiesgoDto> PartidasCartera, IReadOnlyList<PendienteFacturarPedidoDto> Pedidos,
    IReadOnlyList<AvalClienteDto> Avales, IReadOnlyList<CambioLimiteRiesgoDto> Historial);

/// <summary>
/// El riesgo de un cliente en la lista de riesgos, con su desglose (lo pendiente de facturar se muestra aunque la
/// empresa no lo sume) y los días del vencimiento impagado más antiguo.
/// </summary>
public sealed record RiesgoClienteResumenDto(
    Guid ClienteId, string? Codigo, string Nombre, decimal? Limite, decimal AvalVigente, decimal Vencido, decimal Riesgo,
    decimal? Disponible, decimal? PorcentajeConsumido, decimal Descubierto, EstadoRiesgo Estado,
    decimal PorVencer = 0m, decimal AbonosPendientes = 0m, decimal CarteraInicial = 0m, decimal ServidoSinFacturar = 0m,
    decimal PedidoSinServir = 0m, int DiasVencido = 0);

/// <summary>Riesgo de los clientes de la empresa: los que tienen límite o algo pendiente, del más comprometido al menos.</summary>
public sealed record RiesgoClientesDto(
    DateOnly ALaFecha, bool IncluyeServidoSinFacturar, bool IncluyePedidosSinServir, decimal TotalRiesgo, decimal TotalVencido, int Superados,
    IReadOnlyList<RiesgoClienteResumenDto> Clientes);

/// <summary>
/// Calcula el riesgo de los clientes de una empresa. Lo pendiente de cobro sale de las facturas emitidas
/// (lo cobrado se reparte entre sus vencimientos por orden, para separar lo vencido) y de la cartera inicial;
/// lo pendiente de facturar, de los pedidos confirmados o en curso. Lo servido sin facturar y lo pedido sin
/// servir se muestran siempre, pero solo suman al riesgo si la empresa lo decide. Un abono (rectificativa)
/// aún no compensado resta.
/// </summary>
public sealed class CalculoRiesgoClientes
{
    /// <summary>Porcentaje del límite a partir del cual un cliente está cerca del límite.</summary>
    public const decimal UmbralCercaDelLimite = 80m;

    private readonly IConsultaFacturas _facturas;
    private readonly IConsultaTesoreria _tesoreria;
    private readonly IRepositorioCarteraInicial _cartera;
    private readonly CalculoPendienteFacturar _pendiente;
    private readonly IConsultaCreditoClientes _credito;
    private readonly IConsultaEmpresas _empresas;
    private readonly IReloj _reloj;

    public CalculoRiesgoClientes(IConsultaFacturas facturas, IConsultaTesoreria tesoreria, IRepositorioCarteraInicial cartera, CalculoPendienteFacturar pendiente,
        IConsultaCreditoClientes credito, IConsultaEmpresas empresas, IReloj reloj)
    {
        _facturas = facturas;
        _tesoreria = tesoreria;
        _cartera = cartera;
        _pendiente = pendiente;
        _credito = credito;
        _empresas = empresas;
        _reloj = reloj;
    }

    private DateOnly Hoy => _reloj.Hoy;

    /// <summary>Riesgo que se compara con el límite del cliente, sin el pedido indicado.</summary>
    public async Task<decimal> RiesgoAsync(Guid empresaId, Guid clienteId, Guid? excluirPedidoId, CancellationToken ct = default)
    {
        var (servido, pedidos) = await AlcanceAsync(empresaId, ct).ConfigureAwait(false);
        var datos = await CargarAsync(empresaId, clienteId, ct).ConfigureAwait(false);
        var d = Desglosar(clienteId, datos, Hoy, excluirPedidoId);
        return Total(d, servido, pedidos);
    }

    /// <summary>Lo pendiente de cobro del cliente (facturas, abonos y cartera inicial), sin lo pendiente de facturar.</summary>
    public async Task<decimal> PendienteCobroAsync(Guid empresaId, Guid clienteId, CancellationToken ct = default)
    {
        var datos = await CargarAsync(empresaId, clienteId, ct).ConfigureAwait(false);
        var d = Desglosar(clienteId, datos, Hoy, null);
        return Total(d, false, false);
    }

    /// <summary>El riesgo de un cliente con todo su detalle.</summary>
    public async Task<Resultado<RiesgoClienteDto>> ClienteAsync(Guid empresaId, Guid clienteId, CancellationToken ct = default)
    {
        var hoy = Hoy;
        var credito = await _credito.ObtenerAsync(clienteId, hoy, ct).ConfigureAwait(false);
        if (credito is null)
        {
            return Resultado.Fallo<RiesgoClienteDto>(Error.NoEncontrado("cliente.no_encontrado", "El cliente no existe."));
        }

        var (servido, pedidos) = await AlcanceAsync(empresaId, ct).ConfigureAwait(false);
        var datos = await CargarAsync(empresaId, clienteId, ct).ConfigureAwait(false);
        var d = Desglosar(clienteId, datos, hoy, null);
        var riesgo = Total(d, servido, pedidos);
        var (disponible, porcentaje, estado) = Situacion(credito.LimiteRiesgo, riesgo);

        return Resultado.Ok(new RiesgoClienteDto(
            credito.ClienteId, credito.Codigo, credito.Nombre, hoy, credito.LimiteRiesgo, credito.AvalVigente,
            d.Vencido, d.PorVencer, d.Abonos, d.Cartera, d.Servido, d.SinServir, servido, pedidos,
            riesgo, disponible, porcentaje, Math.Max(0m, Redondeo.Dos(riesgo - credito.AvalVigente)), estado,
            d.Facturas, d.Partidas, d.Pedidos, credito.Avales, credito.Historial));
    }

    /// <summary>El riesgo de todos los clientes del grupo en la empresa: los que tienen límite o algo pendiente.</summary>
    public async Task<RiesgoClientesDto> TodosAsync(Guid empresaId, Guid grupoId, CancellationToken ct = default)
    {
        var hoy = Hoy;
        var (servido, pedidos) = await AlcanceAsync(empresaId, ct).ConfigureAwait(false);
        var datos = await CargarAsync(empresaId, null, ct).ConfigureAwait(false);
        var creditos = await _credito.ListarAsync(grupoId, hoy, ct).ConfigureAwait(false);

        var lista = new List<RiesgoClienteResumenDto>();
        foreach (var c in creditos)
        {
            var d = Desglosar(c.ClienteId, datos, hoy, null);
            var riesgo = Total(d, servido, pedidos);
            if (c.LimiteRiesgo is null && riesgo == 0m && d.Servido == 0m && d.SinServir == 0m)
            {
                continue;
            }

            var (disponible, porcentaje, estado) = Situacion(c.LimiteRiesgo, riesgo);
            lista.Add(new RiesgoClienteResumenDto(c.ClienteId, c.Codigo, c.Nombre, c.LimiteRiesgo, c.AvalVigente, d.Vencido, riesgo,
                disponible, porcentaje, Math.Max(0m, Redondeo.Dos(riesgo - c.AvalVigente)), estado,
                d.PorVencer, d.Abonos, d.Cartera, d.Servido, d.SinServir, d.Facturas.Select(f => f.DiasVencido).DefaultIfEmpty(0).Max()));
        }

        lista = lista
            .OrderByDescending(x => x.Estado == EstadoRiesgo.Superado)
            .ThenByDescending(x => x.PorcentajeConsumido ?? -1m)
            .ThenByDescending(x => x.Riesgo)
            .ToList();
        return new RiesgoClientesDto(hoy, servido, pedidos, Redondeo.Dos(lista.Sum(x => x.Riesgo)), Redondeo.Dos(lista.Sum(x => x.Vencido)),
            lista.Count(x => x.Estado == EstadoRiesgo.Superado), lista);
    }

    /// <summary>Disponible, porcentaje consumido y estado del riesgo frente al límite.</summary>
    public static (decimal? Disponible, decimal? Porcentaje, EstadoRiesgo Estado) Situacion(decimal? limite, decimal riesgo)
    {
        if (limite is not > 0m)
        {
            return (null, null, EstadoRiesgo.SinLimite);
        }

        var porcentaje = Math.Round(riesgo / limite.Value * 100m, 1, MidpointRounding.AwayFromZero);
        var estado = riesgo > limite.Value ? EstadoRiesgo.Superado
            : riesgo * 100m >= limite.Value * UmbralCercaDelLimite ? EstadoRiesgo.CercaDelLimite
            : EstadoRiesgo.Holgado;
        return (Redondeo.Dos(limite.Value - riesgo), porcentaje, estado);
    }

    private static decimal Total(Desglose d, bool servido, bool pedidos) =>
        Math.Max(0m, Redondeo.Dos(d.Vencido + d.PorVencer + d.Abonos + d.Cartera + (servido ? d.Servido : 0m) + (pedidos ? d.SinServir : 0m)));

    private async Task<(bool Servido, bool Pedidos)> AlcanceAsync(Guid empresaId, CancellationToken ct)
    {
        var empresa = await _empresas.ObtenerAsync(empresaId, ct).ConfigureAwait(false);
        return (empresa?.RiesgoIncluyeServidoSinFacturar ?? true, empresa?.RiesgoIncluyePedidosSinServir ?? true);
    }

    private sealed record Datos(
        IReadOnlyList<FacturaResumen> Facturas,
        IReadOnlyDictionary<Guid, decimal> Cobrado,
        IReadOnlyDictionary<Guid, IReadOnlyList<VencimientoFacturaDto>> Vencimientos,
        IReadOnlyList<PartidaCarteraInicial> Partidas,
        IReadOnlyDictionary<Guid, decimal> CobradoPartidas,
        IReadOnlyList<PendienteFacturarPedidoDto> Pedidos,
        IReadOnlyDictionary<Guid, PagadoPorPlazo> Asignado);

    private sealed record Desglose(
        decimal Vencido, decimal PorVencer, decimal Abonos, decimal Cartera, decimal Servido, decimal SinServir,
        IReadOnlyList<FacturaRiesgoDto> Facturas, IReadOnlyList<PartidaRiesgoDto> Partidas, IReadOnlyList<PendienteFacturarPedidoDto> Pedidos);

    /// <summary>Todo lo que hace falta para el riesgo de un cliente (o de todos), en pocas consultas.</summary>
    private async Task<Datos> CargarAsync(Guid empresaId, Guid? clienteId, CancellationToken ct)
    {
        var facturas = EfectoDeFacturas.ANombreDeSuFactura(await _facturas.ListarAsync(empresaId, ct).ConfigureAwait(false))
            .Where(f => f.ClienteId is not null && (clienteId is null || f.ClienteId == clienteId) && f.Estado == "Emitida")
            .ToList();
        var ids = facturas.Select(f => f.Id).ToList();
        var cobrado = ids.Count == 0
            ? new Dictionary<Guid, decimal>()
            : await _tesoreria.LiquidadoPorDocumentosAsync(TipoDocumentoTesoreria.Factura, ids, ct).ConfigureAwait(false);
        var vencimientos = ids.Count == 0
            ? new Dictionary<Guid, IReadOnlyList<VencimientoFacturaDto>>()
            : await _facturas.VencimientosPorFacturaAsync(empresaId, ids, ct).ConfigureAwait(false);

        var partidas = clienteId is { } cid
            ? await _cartera.ListarPorTerceroAsync(empresaId, SentidoMovimiento.Cobro, cid, ct).ConfigureAwait(false)
            : (await _cartera.ListarAsync(empresaId, SentidoMovimiento.Cobro, ct).ConfigureAwait(false)).Where(p => p.TerceroId is not null).ToList();
        var cobradoPartidas = partidas.Count == 0
            ? new Dictionary<Guid, decimal>()
            : await _tesoreria.LiquidadoPorDocumentosAsync(TipoDocumentoTesoreria.CarteraInicial, partidas.Select(p => p.Id).ToList(), ct).ConfigureAwait(false);

        var pedidos = await _pendiente.PedidosAsync(empresaId, clienteId, ct).ConfigureAwait(false);
        var asignado = await _tesoreria.AsignadoPorVencimientoAsync(TipoDocumentoTesoreria.Factura, ids, ct).ConfigureAwait(false);
        return new Datos(facturas, cobrado, vencimientos, partidas, cobradoPartidas, pedidos, asignado);
    }

    private static Desglose Desglosar(Guid clienteId, Datos datos, DateOnly hoy, Guid? excluirPedidoId)
    {
        decimal vencido = 0m, porVencer = 0m, abonos = 0m;
        var facturas = new List<FacturaRiesgoDto>();
        foreach (var f in datos.Facturas.Where(f => f.ClienteId == clienteId))
        {
            var cobrado = datos.Cobrado.TryGetValue(f.Id, out var c) ? c : 0m;
            var pendiente = Redondeo.Dos(f.Total - cobrado);
            if (pendiente == 0m)
            {
                continue;
            }

            if (pendiente < 0m)
            {
                // Abono aún no compensado ni devuelto: lo que se le debe al cliente rebaja su riesgo.
                abonos += pendiente;
                facturas.Add(new FacturaRiesgoDto(f.Id, f.NumeroCompleto, f.Tipo, f.FechaEmision, null, f.Total, pendiente, 0m, 0));
                continue;
            }

            var plazos = CarteraMultiplazo.PendientePorVencimiento(f.Id, f.Total, f.FechaVencimiento, cobrado, datos.Vencimientos, asignado: datos.Asignado.GetValueOrDefault(f.Id))
                .Where(p => p.Pendiente > 0m).ToList();
            var vencidoFactura = Redondeo.Dos(plazos.Where(p => p.Fecha < hoy).Sum(p => p.Pendiente));
            var masAntiguo = plazos.Count == 0 ? (DateOnly?)null : plazos.Min(p => p.Fecha);
            var proximo = plazos.Where(p => p.Fecha >= hoy).Select(p => (DateOnly?)p.Fecha).DefaultIfEmpty(masAntiguo).Min();
            vencido += vencidoFactura;
            porVencer += pendiente - vencidoFactura;
            facturas.Add(new FacturaRiesgoDto(f.Id, f.NumeroCompleto, f.Tipo, f.FechaEmision, proximo, f.Total, pendiente, vencidoFactura,
                vencidoFactura > 0m && masAntiguo is { } antiguo ? hoy.DayNumber - antiguo.DayNumber : 0));
        }

        decimal cartera = 0m;
        var partidas = new List<PartidaRiesgoDto>();
        foreach (var p in datos.Partidas.Where(p => p.TerceroId == clienteId))
        {
            var cobrado = datos.CobradoPartidas.TryGetValue(p.Id, out var c) ? c : 0m;
            var pendiente = Redondeo.Dos(p.Importe - cobrado);
            if (pendiente <= 0m)
            {
                continue;
            }

            cartera += pendiente;
            partidas.Add(new PartidaRiesgoDto(p.Id, p.Referencia, p.FechaEmision, p.Vencimiento, pendiente, p.Vencimiento < hoy));
        }

        var pedidos = datos.Pedidos.Where(p => p.ClienteId == clienteId && (excluirPedidoId is null || p.PedidoId != excluirPedidoId)).ToList();
        return new Desglose(
            Redondeo.Dos(vencido), Redondeo.Dos(porVencer), Redondeo.Dos(abonos), Redondeo.Dos(cartera),
            Redondeo.Dos(pedidos.Sum(p => p.ServidoSinFacturar)), Redondeo.Dos(pedidos.Sum(p => p.SinServir)),
            facturas.OrderBy(f => f.ProximoVencimiento ?? f.FechaEmision).ToList(), partidas.OrderBy(p => p.Vencimiento).ToList(), pedidos);
    }
}
