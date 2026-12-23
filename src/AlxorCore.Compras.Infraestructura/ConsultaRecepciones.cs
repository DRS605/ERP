using System.Globalization;
using AlxorCore.Compras.Aplicacion;
using Microsoft.EntityFrameworkCore;

namespace AlxorCore.Compras.Infraestructura;

/// <summary>Busca los albaranes de compra de las entradas del almacén por su número.</summary>
internal sealed class ConsultaRecepciones : IConsultaRecepciones
{
    private readonly ComprasDbContext _ctx;

    public ConsultaRecepciones(ComprasDbContext ctx) => _ctx = ctx;

    public async Task<IReadOnlyDictionary<EntradaApuntada, RecepcionDeCompra>> BuscarAsync(Guid empresaId, IReadOnlyCollection<EntradaApuntada> entradas, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(entradas);
        var resultado = new Dictionary<EntradaApuntada, RecepcionDeCompra>();
        var numeros = entradas.Select(e => Numero(e.Referencia)).OfType<int>().Distinct().ToList();
        if (numeros.Count == 0)
        {
            return resultado;
        }

        var albaranes = (await _ctx.Albaranes.AsNoTracking().Where(a => a.EmpresaId == empresaId && numeros.Contains(a.Numero)).ToListAsync(ct).ConfigureAwait(false)).ToLookup(a => a.Numero);
        var deEntrada = entradas.Distinct()
            // El albarán se hace antes de que entre la mercancía: es el último con ese número hecho antes.
            .Select(e => (Entrada: e, Albaran: Numero(e.Referencia) is { } n ? albaranes[n].Where(a => a.CreadoEn <= e.Apuntada).MaxBy(a => a.CreadoEn) : null))
            .Where(x => x.Albaran is not null).ToList();
        var ids = deEntrada.Select(x => x.Albaran!.PedidoId).Distinct().ToList();
        var pedidos = await _ctx.Pedidos.AsNoTracking().Where(p => p.EmpresaId == empresaId && ids.Contains(p.Id)).ToDictionaryAsync(p => p.Id, ct).ConfigureAwait(false);
        foreach (var (entrada, a) in deEntrada)
        {
            var pedido = pedidos.GetValueOrDefault(a!.PedidoId);
            resultado[entrada] = new RecepcionDeCompra(a.Id, a.NumeroCompleto, a.Fecha, a.Referencia, a.PedidoId, pedido?.NumeroCompleto ?? string.Empty, pedido?.ProveedorId, pedido?.ProveedorTexto ?? string.Empty);
        }

        return resultado;
    }

    private static int? Numero(string referencia)
    {
        var suelto = referencia[(referencia.LastIndexOf(' ') + 1)..];
        return int.TryParse(suelto, NumberStyles.None, CultureInfo.InvariantCulture, out var n) && referencia == IConsultaRecepciones.Referencia(n) ? n : null;
    }
}
