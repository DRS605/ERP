using AlxorCore.Facturacion.Aplicacion;
using AlxorCore.Nucleo.Aplicacion;
using AlxorCore.Nucleo.Comun;
using AlxorCore.Nucleo.Resultados;

namespace AlxorCore.Documentos.Aplicacion;

/// <summary>Documento de venta que se puede enviar por correo al cliente.</summary>
public enum DocumentoCorreo
{
    Factura = 1,
    Presupuesto = 2,
    PedidoVenta = 3,
    AlbaranVenta = 4,
}

/// <summary>
/// A quién enviar un documento de venta: los emails del cliente para ese documento (facturas,
/// presupuestos, pedidos o albaranes), su email general, el de su ficha o el de su contacto principal.
/// Si al enviar se escriben direcciones, se usan esas (validadas); si no, las recomendadas.
/// </summary>
public sealed class DestinatariosDocumento
{
    private readonly IConsultaFacturas _facturas;
    private readonly IConsultaPresupuestos _presupuestos;
    private readonly IConsultaPedidosVenta _pedidos;
    private readonly IConsultaAlbaranesVenta _albaranes;
    private readonly IDestinatariosCorreo _destinatarios;

    public DestinatariosDocumento(IConsultaFacturas facturas, IConsultaPresupuestos presupuestos, IConsultaPedidosVenta pedidos,
        IConsultaAlbaranesVenta albaranes, IDestinatariosCorreo destinatarios)
    {
        _facturas = facturas;
        _presupuestos = presupuestos;
        _pedidos = pedidos;
        _albaranes = albaranes;
        _destinatarios = destinatarios;
    }

    /// <summary>Uso de email que corresponde a cada documento.</summary>
    public static UsoCorreo UsoDe(DocumentoCorreo documento) => documento switch
    {
        DocumentoCorreo.Factura => UsoCorreo.Facturas,
        DocumentoCorreo.Presupuesto => UsoCorreo.Presupuestos,
        DocumentoCorreo.PedidoVenta => UsoCorreo.Pedidos,
        _ => UsoCorreo.Albaranes,
    };

    /// <summary>Emails candidatos para el documento, los recomendados primero.</summary>
    public async Task<Resultado<IReadOnlyList<DestinatarioCorreo>>> EjecutarAsync(Guid empresaId, DocumentoCorreo documento, Guid id, CancellationToken ct = default)
    {
        var cliente = await ClienteDeAsync(empresaId, documento, id, ct).ConfigureAwait(false);
        if (cliente.EsFallo)
        {
            return Resultado.Fallo<IReadOnlyList<DestinatarioCorreo>>(cliente.Error);
        }

        return cliente.Valor is { } clienteId
            ? Resultado.Ok(await _destinatarios.DeClienteAsync(clienteId, UsoDe(documento), ct).ConfigureAwait(false))
            : Resultado.Ok<IReadOnlyList<DestinatarioCorreo>>([]);
    }

    /// <summary>
    /// Direcciones a las que enviar: las escritas (una o varias separadas por coma o punto y coma, todas
    /// válidas) o, si no se escribe ninguna, las recomendadas del cliente para ese documento.
    /// </summary>
    public async Task<Resultado<string>> ParaEnviarAsync(Guid empresaId, DocumentoCorreo documento, Guid id, string? escritas, CancellationToken ct = default)
    {
        if (!string.IsNullOrWhiteSpace(escritas))
        {
            var lista = escritas.Split(new[] { ',', ';' }, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
            var mala = lista.FirstOrDefault(e => !CorreoElectronico.EsValido(e));
            if (mala is not null)
            {
                return Resultado.Fallo<string>(Error.Validacion("correo.destinatario_invalido", $"El email «{mala}» no es válido: debe ser del tipo nombre@dominio.es."));
            }

            return Resultado.Ok(string.Join(", ", lista.Select(e => CorreoElectronico.Normalizar(e)!)));
        }

        var candidatos = await EjecutarAsync(empresaId, documento, id, ct).ConfigureAwait(false);
        if (candidatos.EsFallo)
        {
            return Resultado.Fallo<string>(candidatos.Error);
        }

        var recomendados = candidatos.Valor.Where(d => d.Recomendado).Select(d => d.Email).ToList();
        return recomendados.Count == 0
            ? Resultado.Fallo<string>(Error.Validacion("correo.destinatario",
                "El cliente no tiene email para enviarle este documento: añádelo en su ficha (pestaña Contacto) o escríbelo al enviar."))
            : Resultado.Ok(string.Join(", ", recomendados));
    }

    private async Task<Resultado<Guid?>> ClienteDeAsync(Guid empresaId, DocumentoCorreo documento, Guid id, CancellationToken ct)
    {
        switch (documento)
        {
            case DocumentoCorreo.Factura:
                var factura = await _facturas.ObtenerAsync(id, ct).ConfigureAwait(false);
                return factura is null
                    ? Resultado.Fallo<Guid?>(Error.NoEncontrado("factura.no_encontrada", "La factura no existe."))
                    : Resultado.Ok(factura.ClienteId);
            case DocumentoCorreo.Presupuesto:
                var presupuesto = await _presupuestos.ObtenerAsync(id, ct).ConfigureAwait(false);
                return presupuesto is null
                    ? Resultado.Fallo<Guid?>(Error.NoEncontrado("presupuesto.no_encontrado", "El presupuesto no existe."))
                    : Resultado.Ok<Guid?>(presupuesto.ClienteId);
            case DocumentoCorreo.PedidoVenta:
                var pedido = await _pedidos.ObtenerAsync(id, ct).ConfigureAwait(false);
                return pedido is null
                    ? Resultado.Fallo<Guid?>(Error.NoEncontrado("pedido_venta.no_encontrado", "El pedido no existe."))
                    : Resultado.Ok<Guid?>(pedido.ClienteId);
            default:
                var albaran = await _albaranes.ObtenerAsync(empresaId, id, ct).ConfigureAwait(false);
                if (albaran is null)
                {
                    return Resultado.Fallo<Guid?>(Error.NoEncontrado("albaran_venta.no_encontrado", "El albarán no existe."));
                }

                var origen = await _pedidos.ObtenerAsync(albaran.PedidoId, ct).ConfigureAwait(false);
                return Resultado.Ok(origen?.ClienteId);
        }
    }
}
