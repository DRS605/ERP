using AlxorCore.Nucleo.Aplicacion;
using Microsoft.EntityFrameworkCore;

namespace AlxorCore.Inventario.Infraestructura;

/// <summary>
/// Implementación del puerto <see cref="IConsultaAlmacenes"/>: devuelve el nombre de un almacén de la
/// empresa. La usa Facturación para congelar el almacén de salida en la factura.
/// </summary>
internal sealed class ConsultaAlmacenes : IConsultaAlmacenes
{
    private readonly InventarioDbContext _contexto;

    public ConsultaAlmacenes(InventarioDbContext contexto) => _contexto = contexto;

    public async Task<string?> NombreAsync(Guid empresaId, Guid almacenId, CancellationToken ct = default)
    {
        return await _contexto.Almacenes.AsNoTracking()
            .Where(a => a.EmpresaId == empresaId && a.Id == almacenId)
            .Select(a => a.Nombre)
            .FirstOrDefaultAsync(ct).ConfigureAwait(false);
    }
}
