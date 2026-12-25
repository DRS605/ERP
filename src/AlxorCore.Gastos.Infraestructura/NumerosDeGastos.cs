using AlxorCore.Gastos.Dominio;
using AlxorCore.Organizacion.Aplicacion.Puertos;
using AlxorCore.Organizacion.Dominio;
using AlxorCore.Persistencia;

namespace AlxorCore.Gastos.Infraestructura;

/// <summary>Los números de registro de las facturas de compra y los de los recibos de compensación y las autofacturas que expide la empresa.</summary>
internal sealed class NumerosDeGastos : INumerosUsados
{
    private readonly GastosDbContext _contexto;

    public NumerosDeGastos(GastosDbContext contexto) => _contexto = contexto;

    public async Task<IReadOnlyList<UsoDeNumeros>> ResumenAsync(Guid empresaId, CancellationToken ct = default)
    {
        var todos = new List<UsoDeNumeros>();
        foreach (var tipo in new[] { TipoDocumento.FacturaCompra, TipoDocumento.ReciboCompensacion, TipoDocumento.Autofactura, TipoDocumento.AutofacturaRectificativa })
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
        if (tipo == TipoDocumento.FacturaCompra)
        {
            return _contexto.Gastos.Where(g => g.EmpresaId == empresaId).Select(g => new FilaNumerada { Serie = g.Serie, Ejercicio = g.Ejercicio, Numero = g.Numero, Fecha = g.Fecha });
        }

        DocumentoExpedido? documento = tipo switch
        {
            TipoDocumento.ReciboCompensacion => DocumentoExpedido.ReciboCompensacion,
            TipoDocumento.Autofactura or TipoDocumento.AutofacturaRectificativa => DocumentoExpedido.Autofactura,
            _ => null,
        };

        // Las autofacturas que rectifican a otras van en su serie; los recibos de compensación, todos en la misma.
        var (esAutofactura, rectifica) = (documento == DocumentoExpedido.Autofactura, tipo == TipoDocumento.AutofacturaRectificativa);
        return documento is null ? null
            : _contexto.Gastos.Where(g => g.EmpresaId == empresaId && g.DocumentoExpedido == documento && (!esAutofactura || g.Rectificacion != null == rectifica))
                .Select(g => new FilaNumerada { Serie = g.ExpedidoSerie, Ejercicio = g.ExpedidoEjercicio ?? 0, Numero = g.ExpedidoNumero ?? 0, Fecha = g.Fecha });
    }
}
