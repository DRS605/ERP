using AlxorCore.Nucleo.Dominio;

namespace AlxorCore.Facturacion.Dominio;

/// <summary>Estado de una solicitud de emisión de factura pendiente de aprobación.</summary>
public enum EstadoSolicitudFactura
{
    /// <summary>Pendiente de que un aprobador la valide.</summary>
    Pendiente = 1,

    /// <summary>Aprobada: la factura se ha emitido (ver <see cref="SolicitudFacturaPendiente.FacturaId"/>).</summary>
    Emitida = 2,

    /// <summary>Rechazada: no se emitió la factura.</summary>
    Descartada = 3,
}

/// <summary>
/// Petición de <b>emisión de factura retenida por aprobación</b>. Como una factura es inmutable una vez
/// emitida (lleva número correlativo y sello VeriFactu), no se puede crear «en borrador» y numerar
/// después: en su lugar se guarda el comando de emisión completo y, al aprobarse, se emite la factura
/// de verdad. Al rechazarse, se descarta sin emitir nada.
/// </summary>
public sealed class SolicitudFacturaPendiente : RaizAgregadoEmpresa<Guid>
{
    private SolicitudFacturaPendiente(Guid id) : base(id, Guid.Empty)
    {
        ComandoJson = null!;
        ClienteNombre = null!;
    }

    private SolicitudFacturaPendiente(Guid id, Guid empresaId, string comandoJson, string clienteNombre, decimal importe, Guid solicitanteUsuarioId, DateTimeOffset ahora)
        : base(id, empresaId)
    {
        ComandoJson = comandoJson;
        ClienteNombre = clienteNombre;
        Importe = importe;
        SolicitanteUsuarioId = solicitanteUsuarioId;
        Estado = EstadoSolicitudFactura.Pendiente;
        CreadoEn = ahora;
    }

    /// <summary>Comando de emisión serializado (JSON), para re-emitir la factura al aprobarla.</summary>
    public string ComandoJson { get; private set; }

    /// <summary>Nombre del cliente, para mostrar la solicitud sin deserializar el comando.</summary>
    public string ClienteNombre { get; private set; }

    /// <summary>Importe total proyectado de la factura.</summary>
    public decimal Importe { get; private set; }

    public Guid SolicitanteUsuarioId { get; private set; }

    public EstadoSolicitudFactura Estado { get; private set; }

    /// <summary>Id de la factura emitida al aprobarse (null mientras está pendiente o descartada).</summary>
    public Guid? FacturaId { get; private set; }

    public DateTimeOffset CreadoEn { get; private set; }

    public const int LongitudMaximaCliente = 200;

    public static SolicitudFacturaPendiente Crear(Guid empresaId, string comandoJson, string clienteNombre, decimal importe, Guid solicitanteUsuarioId, DateTimeOffset ahora)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(comandoJson);
        var cliente = string.IsNullOrWhiteSpace(clienteNombre) ? "Cliente" : clienteNombre.Trim();
        if (cliente.Length > LongitudMaximaCliente)
        {
            cliente = cliente[..LongitudMaximaCliente];
        }

        return new SolicitudFacturaPendiente(Guid.NewGuid(), empresaId, comandoJson, cliente, importe, solicitanteUsuarioId, ahora);
    }

    /// <summary>Marca la solicitud como emitida (al aprobarla). Idempotente: si ya se resolvió, no hace nada.</summary>
    public void MarcarEmitida(Guid facturaId)
    {
        if (Estado != EstadoSolicitudFactura.Pendiente)
        {
            return;
        }

        Estado = EstadoSolicitudFactura.Emitida;
        FacturaId = facturaId;
    }

    /// <summary>Descarta la solicitud (al rechazarla). Idempotente.</summary>
    public void Descartar()
    {
        if (Estado != EstadoSolicitudFactura.Pendiente)
        {
            return;
        }

        Estado = EstadoSolicitudFactura.Descartada;
    }
}
