using AlxorCore.Facturacion.Dominio;
using AlxorCore.Nucleo.Aplicacion;
using AlxorCore.Nucleo.Autorizacion;
using AlxorCore.Nucleo.Comun;
using AlxorCore.Nucleo.Resultados;
using AlxorCore.Organizacion.Aplicacion.Puertos;

namespace AlxorCore.Facturacion.Aplicacion;

/// <summary>Lo que un pedido abierto aporta al riesgo de su cliente, con IVA.</summary>
public sealed record PendienteFacturarPedidoDto(
    Guid PedidoId, string NumeroCompleto, DateOnly Fecha, Guid ClienteId, string ClienteNombre, string Estado,
    decimal ServidoSinFacturar, decimal SinServir);

/// <summary>
/// Un albarán de venta con mercancía entregada y aún sin facturar: lo que le queda pendiente sin IVA
/// (<paramref name="Base"/>) y con IVA (<paramref name="Importe"/>).
/// </summary>
public sealed record AlbaranPendienteFacturarDto(
    Guid AlbaranId, string NumeroCompleto, DateOnly Fecha, string? Referencia, Guid PedidoId, string PedidoNumero,
    Guid ClienteId, string ClienteNombre, decimal Base, decimal Importe);

/// <summary>
/// Calcula lo pendiente de facturar de los pedidos de venta abiertos (confirmados o en curso), separando lo
/// servido con albarán y lo aún sin servir, con el IVA de cada base según el catálogo de la empresa (sin
/// recargo de equivalencia). Es la parte del riesgo de un cliente que aún no es una factura.
/// </summary>
public sealed class CalculoPendienteFacturar
{
    private readonly IRepositorioPedidosVenta _pedidos;
    private readonly IResolverIvaBasico? _resolverIva;
    private readonly IRepositorioAlbaranesVenta? _albaranes;

    public CalculoPendienteFacturar(IRepositorioPedidosVenta pedidos, IResolverIvaBasico? resolverIva = null, IRepositorioAlbaranesVenta? albaranes = null)
    {
        _pedidos = pedidos;
        _resolverIva = resolverIva;
        _albaranes = albaranes;
    }

    /// <summary>
    /// Albaranes de los pedidos abiertos (de un cliente o de todos) con algo entregado y aún sin facturar, del
    /// más antiguo al más reciente. Lo pendiente de cada línea se atribuye a sus albaranes más recientes.
    /// </summary>
    public async Task<IReadOnlyList<AlbaranPendienteFacturarDto>> AlbaranesAsync(Guid empresaId, Guid? clienteId, CancellationToken ct = default)
    {
        if (_albaranes is null)
        {
            return [];
        }

        var pedidos = await _pedidos.ListarAbiertosAsync(empresaId, clienteId, ct).ConfigureAwait(false);
        var porcentajes = new Dictionary<string, decimal>(StringComparer.OrdinalIgnoreCase);
        var resultado = new List<AlbaranPendienteFacturarDto>();
        foreach (var p in pedidos)
        {
            if (p.Lineas.All(l => l.CantidadServida <= l.CantidadFacturada))
            {
                continue;
            }

            var albaranes = await _albaranes.ListarPorPedidoAsync(empresaId, p.Id, ct).ConfigureAwait(false);
            var pendientes = p.PendienteAlbaranes(albaranes.Select(a => new AlbaranReparto(
                a.Id, a.Fecha, a.Numero, a.Lineas.Select(l => new LineaAlbaranReparto(l.LineaPedidoId, l.Cantidad)).ToList())));
            foreach (var a in albaranes)
            {
                if (!pendientes.TryGetValue(a.Id, out var bases) || bases.Count == 0)
                {
                    continue;
                }

                var baseTotal = Redondeo.Dos(bases.Sum(b => b.Base));
                var importe = await ConIvaAsync(empresaId, bases, porcentajes, ct).ConfigureAwait(false);
                resultado.Add(new AlbaranPendienteFacturarDto(a.Id, a.NumeroCompleto, a.Fecha, a.Referencia, p.Id, p.NumeroCompleto,
                    p.ClienteId, p.ClienteNombre, baseTotal, importe));
            }
        }

        return resultado.OrderBy(a => a.Fecha).ThenBy(a => a.NumeroCompleto, StringComparer.Ordinal).ToList();
    }

    /// <summary>Pedidos abiertos con algo pendiente de facturar, de un cliente o de todos.</summary>
    public async Task<IReadOnlyList<PendienteFacturarPedidoDto>> PedidosAsync(Guid empresaId, Guid? clienteId, CancellationToken ct = default)
    {
        var pedidos = await _pedidos.ListarAbiertosAsync(empresaId, clienteId, ct).ConfigureAwait(false);
        var porcentajes = new Dictionary<string, decimal>(StringComparer.OrdinalIgnoreCase);
        var resultado = new List<PendienteFacturarPedidoDto>();
        foreach (var p in pedidos)
        {
            var pendiente = p.PendienteRiesgo();
            if (pendiente.EstaVacio)
            {
                continue;
            }

            var servido = await ConIvaAsync(empresaId, pendiente.ServidoSinFacturar, porcentajes, ct).ConfigureAwait(false);
            var sinServir = await ConIvaAsync(empresaId, pendiente.SinServir, porcentajes, ct).ConfigureAwait(false);
            if (servido == 0m && sinServir == 0m)
            {
                continue;
            }

            resultado.Add(new PendienteFacturarPedidoDto(p.Id, p.NumeroCompleto, p.Fecha, p.ClienteId, p.ClienteNombre, p.Estado.ToString(), servido, sinServir));
        }

        return resultado;
    }

    /// <summary>Lo que el pedido aporta al riesgo (servido sin facturar más sin servir), con IVA.</summary>
    public async Task<decimal> ImporteAsync(Guid empresaId, PedidoVenta pedido, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(pedido);
        var pendiente = pedido.PendienteRiesgo();
        var porcentajes = new Dictionary<string, decimal>(StringComparer.OrdinalIgnoreCase);
        return Redondeo.Dos(await ConIvaAsync(empresaId, pendiente.ServidoSinFacturar, porcentajes, ct).ConfigureAwait(false)
                            + await ConIvaAsync(empresaId, pendiente.SinServir, porcentajes, ct).ConfigureAwait(false));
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
/// Control del riesgo de un cliente al confirmar un pedido o emitir una factura. Compara el riesgo del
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

    public async Task<Resultado<DecisionRiesgo>> ComprobarAsync(
        Guid empresaId, Guid clienteId, decimal? limite, decimal importe, Guid? excluirPedidoId, DocumentoRiesgo documento, CancellationToken ct = default)
    {
        if (limite is not > 0m)
        {
            return Resultado.Ok(DecisionRiesgo.SinAviso);
        }

        var riesgo = await _riesgo.RiesgoClienteAsync(empresaId, clienteId, excluirPedidoId, ct).ConfigureAwait(false);
        var tras = Redondeo.Dos(riesgo + importe);
        if (tras <= limite.Value)
        {
            return Resultado.Ok(DecisionRiesgo.SinAviso);
        }

        var este = documento == DocumentoRiesgo.Pedido ? "este pedido" : "esta factura";
        var empresa = await _empresas.ObtenerAsync(empresaId, ct).ConfigureAwait(false);
        var politica = empresa?.ControlRiesgo ?? ControlRiesgo.Aviso;
        var supera = $"El cliente supera su límite de riesgo ({Redondeo.Formatear(limite.Value)} €): riesgo actual {Redondeo.Formatear(riesgo)} € + {este} {Redondeo.Formatear(importe)} € = {Redondeo.Formatear(tras)} €.";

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
