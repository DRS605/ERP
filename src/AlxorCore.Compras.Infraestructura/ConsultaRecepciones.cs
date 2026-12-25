using System.Globalization;
using AlxorCore.Compras.Aplicacion;
using Microsoft.EntityFrameworkCore;

namespace AlxorCore.Compras.Infraestructura;

/// <summary>Busca los albaranes de compra de las entradas del almacén por su número.</summary>
internal sealed class ConsultaRecepciones : IConsultaRecepciones
{
    private readonly ComprasDbContext _ctx;
    private readonly IRepositorioPedidos _pedidos;

    public ConsultaRecepciones(ComprasDbContext ctx, IRepositorioPedidos pedidos)
    {
        _ctx = ctx;
        _pedidos = pedidos;
    }

    public async Task<IReadOnlyDictionary<EntradaApuntada, RecepcionDeCompra>> BuscarAsync(Guid empresaId, IReadOnlyCollection<EntradaApuntada> entradas, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(entradas);
        var resultado = new Dictionary<EntradaApuntada, RecepcionDeCompra>();
        var numeros = entradas.Select(e => DeReferencia(e.Referencia)?.Numero).OfType<int>().Distinct().ToList();
        if (numeros.Count == 0)
        {
            return resultado;
        }

        var albaranes = (await _ctx.Albaranes.AsNoTracking().AsSplitQuery().Where(a => a.EmpresaId == empresaId && numeros.Contains(a.Numero)).ToListAsync(ct).ConfigureAwait(false)).ToLookup(a => a.Numero);
        var deEntrada = entradas.Distinct()
            // El albarán se hace antes de que entre la mercancía: es el último con ese número hecho antes.
            .Select(e => (Entrada: e, Albaran: DeReferencia(e.Referencia) is var (n, completo)
                ? albaranes[n].Where(a => a.CreadoEn <= e.Apuntada && (completo is null || a.NumeroCompleto == completo)).MaxBy(a => a.CreadoEn)
                : null))
            .Where(x => x.Albaran is not null).ToList();
        var pedidos = await _pedidos.NumerosAsync(empresaId, deEntrada.SelectMany(x => x.Albaran!.PedidoIds).Distinct().ToList(), ct).ConfigureAwait(false);
        foreach (var (entrada, a) in deEntrada)
        {
            var suyos = a!.PedidoIds;
            resultado[entrada] = new RecepcionDeCompra(a.Id, a.NumeroCompleto, a.Fecha, a.Referencia, suyos is [var unico] ? unico : null,
                suyos.Count == 0 ? null : string.Join(", ", suyos.Select(p => pedidos.GetValueOrDefault(p, string.Empty))), a.ProveedorId, a.ProveedorTexto);
        }

        return resultado;
    }

    /// <summary>El número suelto y, si lo lleva, el completo. Lo apuntado antes de que cada serie tuviera su cuenta va sin ella: «Albarán 12».</summary>
    private static (int Numero, string? Completo)? DeReferencia(string referencia)
    {
        var principio = IConsultaRecepciones.Referencia(string.Empty);
        if (!referencia.StartsWith(principio, StringComparison.Ordinal))
        {
            return null;
        }

        var completo = referencia[principio.Length..];
        var barra = completo.LastIndexOf('/');
        return int.TryParse(completo[(barra + 1)..], NumberStyles.None, CultureInfo.InvariantCulture, out var n) ? (n, barra < 0 ? null : completo) : null;
    }
}
