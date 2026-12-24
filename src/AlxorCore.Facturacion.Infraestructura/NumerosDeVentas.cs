using AlxorCore.Organizacion.Aplicacion.Puertos;
using AlxorCore.Organizacion.Dominio;
using AlxorCore.Persistencia;
using Microsoft.EntityFrameworkCore;

namespace AlxorCore.Facturacion.Infraestructura;

/// <summary>Los números que llevan los documentos de venta, y las facturas periódicas que tienen puesta una serie.</summary>
internal sealed class NumerosDeVentas : INumerosUsados, IUsosDeSerie
{
    private static readonly TipoDocumento[] Suyos = [TipoDocumento.Factura, TipoDocumento.Presupuesto, TipoDocumento.PedidoVenta, TipoDocumento.AlbaranVenta, TipoDocumento.DevolucionVenta,
        TipoDocumento.ReclamacionVenta, TipoDocumento.CartaPorte];

    private readonly FacturacionDbContext _contexto;

    public NumerosDeVentas(FacturacionDbContext contexto) => _contexto = contexto;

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

    public async Task<IReadOnlyList<UsoDeSerie>> DeAsync(Guid empresaId, TipoDocumento tipo, string prefijo, CancellationToken ct = default) =>
        tipo != TipoDocumento.Factura ? []
            : await _contexto.FacturasRecurrentes.Where(r => r.EmpresaId == empresaId && r.Cabecera.Serie == prefijo).OrderBy(r => r.Nombre)
                .Select(r => new UsoDeSerie("Factura periódica", r.Nombre)).ToListAsync(ct).ConfigureAwait(false);

    private IQueryable<FilaNumerada>? Filas(Guid empresaId, TipoDocumento tipo) => tipo switch
    {
        TipoDocumento.Factura => _contexto.Facturas.Where(f => f.EmpresaId == empresaId)
            .Select(f => new FilaNumerada { Serie = f.Prefijo, Ejercicio = f.Ejercicio, Numero = f.Numero, Fecha = f.FechaEmision }),

        // Las versiones de un presupuesto llevan todas el número de la primera.
        TipoDocumento.Presupuesto => _contexto.Presupuestos.Where(p => p.EmpresaId == empresaId && p.Version == 1)
            .Select(p => new FilaNumerada { Serie = p.Serie, Ejercicio = p.Ejercicio, Numero = p.Numero, Fecha = p.Fecha }),
        TipoDocumento.PedidoVenta => _contexto.PedidosVenta.Where(p => p.EmpresaId == empresaId)
            .Select(p => new FilaNumerada { Serie = p.Serie, Ejercicio = p.Ejercicio, Numero = p.Numero, Fecha = p.Fecha }),
        TipoDocumento.AlbaranVenta => _contexto.AlbaranesVenta.Where(a => a.EmpresaId == empresaId)
            .Select(a => new FilaNumerada { Serie = a.Serie, Ejercicio = a.Fecha.Year, Numero = a.Numero, Fecha = a.Fecha }),
        TipoDocumento.DevolucionVenta => _contexto.DevolucionesVenta.Where(d => d.EmpresaId == empresaId)
            .Select(d => new FilaNumerada { Serie = d.Serie, Ejercicio = d.Ejercicio, Numero = d.Numero, Fecha = d.Fecha }),
        TipoDocumento.ReclamacionVenta => _contexto.ReclamacionesVenta.Where(r => r.EmpresaId == empresaId)
            .Select(r => new FilaNumerada { Serie = r.Serie, Ejercicio = r.Ejercicio, Numero = r.Numero, Fecha = r.Fecha }),
        TipoDocumento.CartaPorte => _contexto.CartasPorte.Where(c => c.EmpresaId == empresaId)
            .Select(c => new FilaNumerada { Serie = c.Serie, Ejercicio = c.Ejercicio, Numero = c.Numero, Fecha = c.FechaExpedicion }),
        _ => null,
    };
}
