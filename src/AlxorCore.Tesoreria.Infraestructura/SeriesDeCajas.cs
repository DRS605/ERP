using AlxorCore.Organizacion.Aplicacion.Puertos;
using AlxorCore.Organizacion.Dominio;
using Microsoft.EntityFrameworkCore;

namespace AlxorCore.Tesoreria.Infraestructura;

/// <summary>Las cajas del mostrador que tienen su serie, también las de baja: se pueden volver a poner en uso.</summary>
internal sealed class SeriesDeCajas : IUsosDeSerie
{
    private readonly TesoreriaDbContext _contexto;

    public SeriesDeCajas(TesoreriaDbContext contexto) => _contexto = contexto;

    public async Task<IReadOnlyList<UsoDeSerie>> DeAsync(Guid empresaId, TipoDocumento tipo, string prefijo, CancellationToken ct = default)
    {
        var cajas = _contexto.Cajas.Where(c => c.EmpresaId == empresaId);
        var suyas = tipo switch
        {
            TipoDocumento.Ticket => cajas.Where(c => c.SerieTickets == prefijo),
            TipoDocumento.Factura => cajas.Where(c => c.SerieFacturas == prefijo),
            _ => null,
        };
        return suyas is null ? [] : await suyas.OrderBy(c => c.Codigo).Select(c => new UsoDeSerie("Caja", c.Nombre)).ToListAsync(ct).ConfigureAwait(false);
    }
}
