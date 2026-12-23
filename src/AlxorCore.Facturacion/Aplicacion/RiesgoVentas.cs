using AlxorCore.Facturacion.Dominio;
using AlxorCore.Nucleo.Aplicacion;
using AlxorCore.Nucleo.Autorizacion;
using AlxorCore.Nucleo.Comun;
using AlxorCore.Nucleo.Resultados;
using AlxorCore.Organizacion.Aplicacion.Puertos;

namespace AlxorCore.Facturacion.Aplicacion;

/// <summary>Lo que un pedido, o un albarán que no sale de ninguno, aporta al riesgo del cliente al que se factura, con IVA.</summary>
/// <param name="ClienteId">Al que se factura.</param>
/// <param name="AlbaranId">Null si es un pedido.</param>
/// <param name="EntregadoA">El cliente que lo recibe, si es otro.</param>
public sealed record PendienteFacturarPedidoDto(
    Guid? PedidoId, string NumeroCompleto, DateOnly Fecha, Guid ClienteId, string ClienteNombre, string Estado,
    decimal ServidoSinFacturar, decimal SinServir, Guid? AlbaranId = null, string? EntregadoA = null);

/// <summary>
/// Un albarán de venta con mercancía entregada y aún sin facturar: lo que le queda pendiente sin IVA
/// (<paramref name="Base"/>) y con IVA (<paramref name="Importe"/>).
/// </summary>
/// <param name="PedidoId">Null si es de varios pedidos o de ninguno.</param>
/// <param name="PedidoNumero">Los números de sus pedidos. Null si no sale de ninguno.</param>
/// <param name="ClienteId">Al que se factura.</param>
/// <param name="Estado">Si le falta algún precio, lo dice aquí.</param>
/// <param name="EntregadoA">El cliente que lo recibió, si es otro.</param>
public sealed record AlbaranPendienteFacturarDto(
    Guid AlbaranId, string NumeroCompleto, DateOnly Fecha, string? Referencia, Guid? PedidoId, string? PedidoNumero,
    Guid ClienteId, string ClienteNombre, decimal Base, decimal Importe, string Estado = nameof(EstadoAlbaranVenta.PendienteFacturar), string? EntregadoA = null);

/// <summary>
/// Calcula lo vendido que aún no es una factura: lo entregado con albarán, al precio del albarán, y lo pedido sin servir, con el IVA de cada base
/// según el catálogo de la empresa (sin recargo de equivalencia). Es la parte del riesgo de un cliente que aún no es una factura.
/// </summary>
public sealed class CalculoPendienteFacturar
{
    private readonly IRepositorioPedidosVenta _pedidos;
    private readonly IRepositorioAlbaranesVenta _albaranes;
    private readonly IRepositorioPresupuestos _presupuestos;
    private readonly IResolverIvaBasico? _resolverIva;

    public CalculoPendienteFacturar(IRepositorioPedidosVenta pedidos, IRepositorioAlbaranesVenta albaranes, IRepositorioPresupuestos presupuestos, IResolverIvaBasico? resolverIva = null)
    {
        _pedidos = pedidos;
        _albaranes = albaranes;
        _presupuestos = presupuestos;
        _resolverIva = resolverIva;
    }

    /// <summary>Albaranes con algo entregado y aún sin facturar, los que se facturan a un cliente o todos, del más antiguo al más reciente.</summary>
    public async Task<IReadOnlyList<AlbaranPendienteFacturarDto>> AlbaranesAsync(Guid empresaId, Guid? clienteId, CancellationToken ct = default)
    {
        var (pendiente, pedidos) = await CargarAsync(empresaId, clienteId, ct).ConfigureAwait(false);
        var porcentajes = new Dictionary<string, decimal>(StringComparer.OrdinalIgnoreCase);
        var resultado = new List<AlbaranPendienteFacturarDto>();
        foreach (var grupo in pendiente.Albaranes.GroupBy(x => x.Albaran))
        {
            var a = grupo.Key;
            var importe = 0m;
            foreach (var parte in grupo)
            {
                importe += await ConIvaAsync(empresaId, parte.Bases, porcentajes, ct).ConfigureAwait(false);
            }

            var numeros = a.PedidoIds.Select(id => pedidos.GetValueOrDefault(id)?.NumeroCompleto).OfType<string>().ToList();
            resultado.Add(new AlbaranPendienteFacturarDto(a.Id, a.NumeroCompleto, a.Fecha, a.Referencia, a.PedidoId, numeros.Count == 0 ? null : string.Join(", ", numeros),
                a.PagadorId, a.PagadorNombre, Redondeo.Dos(grupo.SelectMany(p => p.Bases).Sum(b => b.Base)), Redondeo.Dos(importe), a.Estado.ToString(), a.FacturarAId is null ? null : a.ClienteNombre));
        }

        return resultado;
    }

    /// <summary>Los pedidos, y los albaranes que no salen de ninguno o se facturan a otro que su pedido, con algo pendiente de facturar a un cliente o a todos.</summary>
    public async Task<IReadOnlyList<PendienteFacturarPedidoDto>> PedidosAsync(Guid empresaId, Guid? clienteId, CancellationToken ct = default)
    {
        var (pendiente, pedidos) = await CargarAsync(empresaId, clienteId, ct).ConfigureAwait(false);
        var porcentajes = new Dictionary<string, decimal>(StringComparer.OrdinalIgnoreCase);
        var servido = new Dictionary<Guid, decimal>();
        var sueltos = new List<PendienteFacturarPedidoDto>();
        foreach (var x in pendiente.Albaranes)
        {
            var importe = await ConIvaAsync(empresaId, x.Bases, porcentajes, ct).ConfigureAwait(false);
            if (x.PedidoId is { } id && pedidos.TryGetValue(id, out var suPedido) && suPedido.PagadorId == x.Albaran.PagadorId)
            {
                servido[id] = servido.GetValueOrDefault(id) + importe;
            }
            else if (importe != 0m)
            {
                sueltos.Add(new PendienteFacturarPedidoDto(null, x.Albaran.NumeroCompleto, x.Albaran.Fecha, x.Albaran.PagadorId, x.Albaran.PagadorNombre, x.Albaran.Estado.ToString(), importe, 0m, x.Albaran.Id,
                    x.Albaran.FacturarAId is null ? null : x.Albaran.ClienteNombre));
            }
        }

        var sinServir = new Dictionary<Guid, decimal>();
        foreach (var x in pendiente.Pedidos)
        {
            sinServir[x.Pedido.Id] = await ConIvaAsync(empresaId, x.Bases, porcentajes, ct).ConfigureAwait(false);
        }

        return pedidos.Values.Where(p => clienteId is null || p.PagadorId == clienteId)
            .Select(p => new PendienteFacturarPedidoDto(p.Id, p.NumeroCompleto, p.Fecha, p.PagadorId, p.PagadorNombre, p.Estado.ToString(),
                Redondeo.Dos(servido.GetValueOrDefault(p.Id)), sinServir.GetValueOrDefault(p.Id), EntregadoA: p.FacturarAId is null ? null : p.ClienteNombre))
            .Where(p => p.ServidoSinFacturar != 0m || p.SinServir != 0m)
            .Concat(sueltos)
            .OrderBy(p => p.Fecha).ThenBy(p => p.NumeroCompleto, StringComparer.Ordinal).ToList();
    }

    /// <summary>Lo que el pedido aporta al riesgo al confirmarlo, con IVA.</summary>
    public Task<decimal> ImporteAsync(Guid empresaId, PedidoVenta pedido, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(pedido);
        return ConIvaAsync(empresaId, pedido.PendienteDeServir(), new Dictionary<string, decimal>(StringComparer.OrdinalIgnoreCase), ct);
    }

    /// <summary>Lo que suman esas bases con su IVA.</summary>
    public Task<decimal> ImporteAsync(Guid empresaId, IReadOnlyList<BasePorIva> bases, CancellationToken ct = default) =>
        ConIvaAsync(empresaId, bases, new Dictionary<string, decimal>(StringComparer.OrdinalIgnoreCase), ct);

    /// <summary>Los albaranes sin facturar y los pedidos: los abiertos y los de esos albaranes, aunque estén cancelados.</summary>
    private async Task<(PendienteVentas Pendiente, IReadOnlyDictionary<Guid, PedidoVenta> Pedidos)> CargarAsync(Guid empresaId, Guid? clienteId, CancellationToken ct)
    {
        var albaranes = await _albaranes.ListarPendientesAsync(empresaId, clienteId, PapelCliente.Paga, ct).ConfigureAwait(false);
        var pedidos = (await _pedidos.ListarAbiertosAsync(empresaId, clienteId, PapelCliente.Paga, ct).ConfigureAwait(false)).ToDictionary(p => p.Id);
        var faltan = albaranes.SelectMany(a => a.PedidoIds).Where(id => !pedidos.ContainsKey(id)).Distinct().ToList();
        foreach (var p in await _pedidos.ListarPorIdsAsync(empresaId, faltan, ct).ConfigureAwait(false))
        {
            pedidos[p.Id] = p;
        }

        var presupuestos = await _presupuestos.ListarPorIdsAsync(empresaId, albaranes.SelectMany(a => a.PresupuestoIds).Distinct().ToList(), ct).ConfigureAwait(false);
        return (PendienteVentas.Calcular(pedidos.Values, albaranes, presupuestos), pedidos);
    }

    private async Task<decimal> ConIvaAsync(Guid empresaId, IReadOnlyList<BasePorIva> bases, Dictionary<string, decimal> porcentajes, CancellationToken ct)
    {
        var total = 0m;
        foreach (var b in bases)
        {
            if (!porcentajes.TryGetValue(b.CodigoIva, out var porcentaje))
            {
                var iva = await ResolucionIva.ResolverAsync(_resolverIva, empresaId, b.CodigoIva, ct: ct).ConfigureAwait(false);
                porcentaje = iva.EsCorrecto ? iva.Valor.Porcentaje : 0m; // un código desconocido no impide calcular el riesgo
                porcentajes[b.CodigoIva] = porcentaje;
            }

            total += b.Base + Redondeo.Dos(b.Base * porcentaje / 100m);
        }

        return Redondeo.Dos(total);
    }
}

/// <summary>Documento de venta cuyo riesgo se comprueba.</summary>
public enum DocumentoRiesgo
{
    Pedido = 1,
    Factura = 2,

    /// <summary>Un albarán con algo que no sale de un pedido.</summary>
    Albaran = 3,
}

/// <summary>
/// Qué hacer con una venta que se ha comprobado contra el límite de riesgo: si hay que avisar (y con qué
/// texto) y si, por política de la empresa, se cobra al contado.
/// </summary>
public sealed record DecisionRiesgo(string? Aviso, bool ForzarContado)
{
    public static readonly DecisionRiesgo SinAviso = new(null, false);
}

/// <summary>
/// Control del riesgo de un cliente al confirmar un pedido, entregarle algo que no pidió o emitir una factura. Compara el riesgo del
/// cliente (sin el pedido que se confirma o factura) más el importe de la venta con su límite y aplica la
/// política de la empresa: avisar, bloquear o cobrar al contado. Con la política de bloqueo, un usuario con
/// permiso para forzar el riesgo que lo pide expresamente puede seguir: la venta sale con un aviso.
/// </summary>
public sealed class ControlRiesgoVenta
{
    private readonly IConsultaRiesgo _riesgo;
    private readonly IConsultaEmpresas _empresas;
    private readonly IPermisosUsuario? _permisos;

    public ControlRiesgoVenta(IConsultaRiesgo riesgo, IConsultaEmpresas empresas, IPermisosUsuario? permisos = null)
    {
        _riesgo = riesgo;
        _empresas = empresas;
        _permisos = permisos;
    }

    /// <param name="yaContado">Lo que esta venta ya sumaba en lo servido sin facturar: si la empresa lo cuenta, no se suma dos veces.</param>
    /// <param name="yaPedido">Lo que ya sumaba en lo pedido sin servir, si se está cambiando.</param>
    /// <param name="pagador">El nombre del cliente al que se factura, si no es el que lo recibe.</param>
    public async Task<Resultado<DecisionRiesgo>> ComprobarAsync(
        Guid empresaId, Guid clienteId, decimal? limite, decimal importe, Guid? excluirPedidoId, DocumentoRiesgo documento, decimal yaContado = 0m, decimal yaPedido = 0m, string? pagador = null,
        CancellationToken ct = default)
    {
        if (limite is not > 0m)
        {
            return Resultado.Ok(DecisionRiesgo.SinAviso);
        }

        var empresa = await _empresas.ObtenerAsync(empresaId, ct).ConfigureAwait(false);
        var riesgo = await _riesgo.RiesgoClienteAsync(empresaId, clienteId, excluirPedidoId, ct).ConfigureAwait(false);
        if (yaContado != 0m && (empresa?.RiesgoIncluyeServidoSinFacturar ?? true))
        {
            riesgo = Math.Max(0m, Redondeo.Dos(riesgo - yaContado));
        }

        if (yaPedido != 0m && (empresa?.RiesgoIncluyePedidosSinServir ?? true))
        {
            riesgo = Math.Max(0m, Redondeo.Dos(riesgo - yaPedido));
        }

        var tras = Redondeo.Dos(riesgo + importe);
        if (tras <= limite.Value)
        {
            return Resultado.Ok(DecisionRiesgo.SinAviso);
        }

        var este = documento switch
        {
            DocumentoRiesgo.Pedido => "este pedido",
            DocumentoRiesgo.Albaran => "este albarán",
            _ => "esta factura",
        };
        var politica = empresa?.ControlRiesgo ?? ControlRiesgo.Aviso;
        var supera = $"{(pagador is null ? "El cliente" : $"{pagador}, a quien se factura,")} supera su límite de riesgo ({Redondeo.Formatear(limite.Value)} €): riesgo actual {Redondeo.Formatear(riesgo)} € + {este} {Redondeo.Formatear(importe)} € = {Redondeo.Formatear(tras)} €.";

        if (politica == ControlRiesgo.Bloqueo)
        {
            if (_permisos?.FuerzaRiesgo == true)
            {
                return Resultado.Ok(new DecisionRiesgo($"{supera} Se ha seguido adelante con el permiso para forzar el riesgo.", false));
            }

            return Resultado.Fallo<DecisionRiesgo>(Error.Conflicto("riesgo.superado",
                $"{supera} La empresa bloquea las ventas por encima del límite; solo un usuario con permiso para forzar el riesgo puede seguir adelante."));
        }

        if (politica == ControlRiesgo.ForzarContado)
        {
            return documento == DocumentoRiesgo.Factura
                ? Resultado.Ok(new DecisionRiesgo($"{supera} Se cobra al contado.", true))
                : Resultado.Ok(new DecisionRiesgo($"{supera} Su factura se cobrará al contado.", false));
        }

        return Resultado.Ok(new DecisionRiesgo(supera, false));
    }
}
