using AlxorCore.Facturacion.Aplicacion;
using AlxorCore.Facturacion.Dominio;
using Microsoft.EntityFrameworkCore;

namespace AlxorCore.Facturacion.Infraestructura;

/// <summary>Busca los albaranes, facturas y tickets de las salidas del almacén por su número.</summary>
internal sealed class ConsultaDestinosVenta : IConsultaDestinosVenta
{
    private readonly FacturacionDbContext _ctx;

    public ConsultaDestinosVenta(FacturacionDbContext ctx) => _ctx = ctx;

    public async Task<IReadOnlyDictionary<SalidaApuntada, DestinoVenta>> BuscarAsync(Guid empresaId, IReadOnlyCollection<SalidaApuntada> salidas, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(salidas);
        var resultado = new Dictionary<SalidaApuntada, DestinoVenta>();
        var numeros = salidas.Where(s => !s.ConAlbaran).Select(s => s.Numero).Distinct().ToList();
        if (numeros.Count > 0)
        {
            var facturas = (await _ctx.Facturas.AsNoTracking().Where(f => f.EmpresaId == empresaId && numeros.Contains(f.NumeroCompleto))
                    .Select(f => new
                    {
                        f.Id, f.NumeroCompleto, f.FechaEmision, f.TipoFactura, f.DireccionEnvio,
                        // De un ticket que se cambió por una factura se sabe quién es por ella.
                        ClienteId = _ctx.Facturas.Where(c => c.Id == f.CanjeadaEnId).Select(c => c.ClienteId).FirstOrDefault() ?? f.ClienteId,
                        ClienteNombre = _ctx.Facturas.Where(c => c.Id == f.CanjeadaEnId).Select(c => c.ClienteNombre).FirstOrDefault() ?? f.ClienteNombre,
                        Reciben = f.Lineas.Where(l => l.ProductoId != null && l.AlbaranId == null).Select(l => new { Id = l.EntregadoAId, Nombre = l.EntregadoANombre }).ToList(),
                    }).ToListAsync(ct).ConfigureAwait(false))
                .GroupBy(f => f.NumeroCompleto).ToDictionary(g => g.Key, g => g.First());
            foreach (var salida in salidas.Where(s => !s.ConAlbaran))
            {
                if (facturas.GetValueOrDefault(salida.Numero) is { } f)
                {
                    // Quien la recibe puede no ser quien la paga. Si salió para varios, se avisa al que la pagó y se dice a quiénes fue.
                    var (clienteId, cliente) = f.Reciben.Distinct().ToList() switch
                    {
                        [] or [{ Id: null }] => (f.ClienteId, f.ClienteNombre),
                        [var uno] => (uno.Id, uno.Nombre ?? f.ClienteNombre),
                        var varios => (f.ClienteId, $"{string.Join(", ", varios.Select(r => r.Nombre ?? f.ClienteNombre).Order(StringComparer.CurrentCultureIgnoreCase))} (se facturó a {f.ClienteNombre})"),
                    };
                    resultado[salida] = new DestinoVenta(f.TipoFactura == TipoFactura.Simplificada ? "Ticket" : "Factura", f.Id, f.NumeroCompleto, f.FechaEmision, clienteId, cliente, f.DireccionEnvio);
                }
            }
        }

        // El número completo de un albarán no se guarda: se buscan por el número suelto y se compara el completo.
        var sueltos = salidas.Where(s => s.ConAlbaran).Select(s => Suelto(s.Numero)).OfType<int>().Distinct().ToList();
        if (sueltos.Count > 0)
        {
            var albaranes = (await _ctx.AlbaranesVenta.AsNoTracking().Where(a => a.EmpresaId == empresaId && sueltos.Contains(a.Numero)).ToListAsync(ct).ConfigureAwait(false))
                .ToLookup(a => a.NumeroCompleto);
            foreach (var salida in salidas.Where(s => s.ConAlbaran))
            {
                // El albarán se hace antes de sacar la mercancía: es el último con ese número hecho antes.
                var a = albaranes[salida.Numero].Where(x => x.CreadoEn <= salida.Apuntada).MaxBy(x => x.CreadoEn);
                if (a is not null)
                {
                    resultado[salida] = new DestinoVenta("Albaran", a.Id, a.NumeroCompleto, a.Fecha, a.ClienteId, a.ClienteNombre, a.DireccionEnvio);
                }
            }
        }

        return resultado;
    }

    private static int? Suelto(string numero) =>
        int.TryParse(numero[(numero.LastIndexOf('/') + 1)..], System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var n) ? n : null;
}
