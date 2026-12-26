using AlxorCore.Organizacion.Aplicacion.Puertos;
using AlxorCore.Organizacion.Dominio;
using AlxorCore.Persistencia;
using AlxorCore.Tesoreria.Dominio;

namespace AlxorCore.Tesoreria.Infraestructura;

/// <summary>Los números que llevan los cobros, los pagos y los movimientos de tesorería.</summary>
internal sealed class NumerosDeTesoreria : INumerosUsados
{
    private static readonly TipoDocumento[] Suyos = [TipoDocumento.Cobro, TipoDocumento.Pago, TipoDocumento.MovimientoTesoreria];

    private readonly TesoreriaDbContext _contexto;

    public NumerosDeTesoreria(TesoreriaDbContext contexto) => _contexto = contexto;

    /// <summary>Los tipos de operación que comparten numeración con uno: los traspasos y los movimientos directos son la misma.</summary>
    internal static IReadOnlyList<TipoOperacion> DeSuContador(TipoOperacion tipo) =>
        (tipo is TipoOperacion.Cobro or TipoOperacion.Pago) ? [tipo] : [TipoOperacion.Traspaso, TipoOperacion.Apunte];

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

    private IQueryable<FilaNumerada>? Filas(Guid empresaId, TipoDocumento tipo)
    {
        IReadOnlyList<TipoOperacion> tipos = tipo switch
        {
            TipoDocumento.Cobro => DeSuContador(TipoOperacion.Cobro),
            TipoDocumento.Pago => DeSuContador(TipoOperacion.Pago),
            TipoDocumento.MovimientoTesoreria => DeSuContador(TipoOperacion.Traspaso),
            _ => [],
        };
        return tipos.Count == 0 ? null : _contexto.Operaciones.Where(o => o.EmpresaId == empresaId && tipos.Contains(o.Tipo))
            .Select(o => new FilaNumerada { Serie = o.Serie, Ejercicio = o.Ejercicio, Numero = o.Numero, Fecha = o.Fecha });
    }
}
