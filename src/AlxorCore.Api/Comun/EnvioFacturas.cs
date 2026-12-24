using AlxorCore.Documentos.Aplicacion;
using AlxorCore.Facturacion.Aplicacion;
using AlxorCore.Nucleo.Resultados;

namespace AlxorCore.Api.Comun;

/// <summary>Manda una factura por correo al emitirla sola: las facturas son de un módulo y sus impresos, de otro.</summary>
public sealed class EnvioFacturas : IEnvioFacturas
{
    private readonly EnviarFacturaPorEmail _enviar;

    public EnvioFacturas(EnviarFacturaPorEmail enviar) => _enviar = enviar;

    public Task<Resultado> EnviarAsync(Guid empresaId, Guid facturaId, CancellationToken ct = default) => _enviar.EjecutarAsync(empresaId, new EnviarFacturaComando(facturaId, null), ct);
}
