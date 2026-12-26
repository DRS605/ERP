using AlxorCore.Facturacion.Dominio;
using AlxorCore.Nucleo.Comun;
using AlxorCore.Nucleo.Resultados;

namespace AlxorCore.Facturacion.Aplicacion;

/// <summary>Una línea de una factura que espera aprobación.</summary>
public sealed record LineaPorAprobar(string Descripcion, decimal Cantidad, decimal PrecioUnitario, decimal PorcentajeDescuento, decimal Importe, string? CodigoIva);

/// <summary>Una factura de venta retenida hasta que se apruebe.</summary>
/// <param name="Estado">«Pendiente», «Emitida» o «Descartada».</param>
/// <param name="FacturaId">La factura, una vez emitida.</param>
/// <param name="Prevista">Cómo quedaría si se emitiera ahora. Null si ya se ha resuelto.</param>
/// <param name="Impedimento">Por qué no se podría emitir ahora.</param>
public sealed record FacturaPorAprobarDto(
    Guid Id, Guid ClienteId, string Cliente, decimal Importe, string Estado, Guid? FacturaId, DateOnly? FechaEmision, string? Referencia, string? Observaciones, string? NotasInternas, string Divisa,
    IReadOnlyList<LineaPorAprobar> Lineas, FacturaNuevaPrevista? Prevista, string? Impedimento);

/// <summary>Enseña la factura de venta a quien la ha de aprobar, antes de que exista.</summary>
public sealed class ConsultaFacturaPorAprobar
{
    private readonly IRepositorioSolicitudFactura _solicitudes;
    private readonly NuevaFactura _nueva;

    public ConsultaFacturaPorAprobar(IRepositorioSolicitudFactura solicitudes, NuevaFactura nueva)
    {
        _solicitudes = solicitudes;
        _nueva = nueva;
    }

    public async Task<Resultado<FacturaPorAprobarDto>> ObtenerAsync(Guid empresaId, Guid id, CancellationToken ct = default)
    {
        if (await _solicitudes.ObtenerAsync(id, ct).ConfigureAwait(false) is not { } solicitud || solicitud.EmpresaId != empresaId
            || System.Text.Json.JsonSerializer.Deserialize<EmitirFacturaComando>(solicitud.ComandoJson) is not { } comando)
        {
            return Resultado.Fallo<FacturaPorAprobarDto>(Error.NoEncontrado("factura.no_encontrada", "La factura no existe."));
        }

        var prevista = solicitud.Estado is EstadoSolicitudFactura.Pendiente ? await _nueva.PreverAsync(empresaId, comando, Guid.Empty, ct).ConfigureAwait(false) : null;
        return Resultado.Ok(new FacturaPorAprobarDto(solicitud.Id, comando.ClienteId, solicitud.ClienteNombre, solicitud.Importe, solicitud.Estado.ToString(), solicitud.FacturaId, comando.FechaEmision,
            comando.Referencia, comando.Observaciones, comando.NotasInternas, comando.Divisa ?? DivisasConocidas.Euro,
            comando.Lineas.Select(l =>
            {
                var (precio, descuento) = (l.PrecioUnitario ?? 0m, l.PorcentajeDescuento ?? 0m);
                return new LineaPorAprobar(l.Descripcion ?? string.Empty, l.Cantidad, precio, descuento, Redondeo.Dos(l.Cantidad * precio * (1m - (descuento / 100m))), l.CodigoIva);
            }).ToList(),
            prevista is { EsCorrecto: true } ? prevista.Valor : null, prevista is { EsFallo: true } ? prevista.Error.Mensaje : prevista?.Valor.Impedimento));
    }
}
