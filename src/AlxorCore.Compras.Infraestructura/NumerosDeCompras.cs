using AlxorCore.Organizacion.Aplicacion.Puertos;
using AlxorCore.Organizacion.Dominio;
using AlxorCore.Persistencia;

namespace AlxorCore.Compras.Infraestructura;

/// <summary>Los números que llevan los pedidos, los albaranes de compra y las devoluciones a proveedor.</summary>
internal sealed class NumerosDeCompras : INumerosUsados
{
    private static readonly TipoDocumento[] Suyos = [TipoDocumento.SolicitudCompra, TipoDocumento.PeticionOferta, TipoDocumento.PedidoCompra, TipoDocumento.AlbaranCompra, TipoDocumento.DevolucionCompra];

    private readonly ComprasDbContext _contexto;

    public NumerosDeCompras(ComprasDbContext contexto) => _contexto = contexto;

    public async Task<IReadOnlyList<UsoDeNumeros>> ResumenAsync(Guid empresaId, CancellationToken ct = default)
    {
        var todos = new List<UsoDeNumeros>();
        foreach (var tipo in Suyos)
        {
            var suyos = await Filas(empresaId, tipo)!.PorSerieAsync(ct).ConfigureAwait(false);
            todos.AddRange(suyos.Select(n => new UsoDeNumeros(tipo, n.Serie, n.Ejercicio, n.Primero, n.Ultimo, n.Documentos, n.Distintos, n.UltimaFecha)));
        }

        return todos;
    }

    public async Task<IReadOnlyList<NumeroUsado>?> NumerosAsync(Guid empresaId, TipoDocumento contador, string prefijo, int ejercicio, CancellationToken ct = default) =>
        Filas(empresaId, contador) is not { } filas ? null
            : (await filas.DeSerieAsync(prefijo, ejercicio, ct).ConfigureAwait(false)).Select(n => new NumeroUsado(n.Numero, n.Fecha)).ToList();

    private IQueryable<FilaNumerada>? Filas(Guid empresaId, TipoDocumento tipo) => tipo switch
    {
        TipoDocumento.SolicitudCompra => _contexto.Solicitudes.Where(s => s.EmpresaId == empresaId)
            .Select(s => new FilaNumerada { Serie = s.Serie, Ejercicio = s.Ejercicio, Numero = s.Numero, Fecha = s.Fecha }),
        TipoDocumento.PeticionOferta => _contexto.PeticionesOferta.Where(p => p.EmpresaId == empresaId)
            .Select(p => new FilaNumerada { Serie = p.Serie, Ejercicio = p.Ejercicio, Numero = p.Numero, Fecha = p.Fecha }),
        TipoDocumento.PedidoCompra => _contexto.Pedidos.Where(p => p.EmpresaId == empresaId)
            .Select(p => new FilaNumerada { Serie = p.Serie, Ejercicio = p.Ejercicio, Numero = p.Numero, Fecha = p.Fecha }),
        TipoDocumento.AlbaranCompra => _contexto.Albaranes.Where(a => a.EmpresaId == empresaId)
            .Select(a => new FilaNumerada { Serie = a.Serie, Ejercicio = a.Ejercicio, Numero = a.Numero, Fecha = a.Fecha }),
        TipoDocumento.DevolucionCompra => _contexto.Devoluciones.Where(d => d.EmpresaId == empresaId)
            .Select(d => new FilaNumerada { Serie = d.Serie, Ejercicio = d.Ejercicio, Numero = d.Numero, Fecha = d.Fecha }),
        _ => null,
    };
}
