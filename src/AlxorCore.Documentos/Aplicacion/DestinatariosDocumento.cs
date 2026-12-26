using AlxorCore.Compras.Aplicacion;
using AlxorCore.Facturacion.Aplicacion;
using AlxorCore.Facturacion.Dominio;
using AlxorCore.Nucleo.Aplicacion;
using AlxorCore.Nucleo.Comun;
using AlxorCore.Nucleo.Resultados;
using AlxorCore.Terceros.Aplicacion;

namespace AlxorCore.Documentos.Aplicacion;

/// <summary>Documento que se puede enviar por correo al cliente o, si es de compra, al proveedor.</summary>
public enum DocumentoCorreo
{
    Factura = 1,
    Presupuesto = 2,
    PedidoVenta = 3,
    AlbaranVenta = 4,
    DevolucionVenta = 5,
    Reclamacion = 6,
    PedidoCompra = 7,
    DevolucionCompra = 8,

    /// <summary>La petición de oferta a un proveedor. Se identifica por él dentro de la petición.</summary>
    PeticionOferta = 9,
}

/// <summary>
/// A quién enviar un documento: los emails del cliente, o del proveedor, para ese documento (facturas,
/// presupuestos, pedidos o albaranes), su email general, el de su ficha o el de su contacto principal.
/// Si al enviar se escriben direcciones, se usan esas (validadas); si no, las recomendadas.
/// </summary>
public sealed class DestinatariosDocumento
{
    private static readonly char[] Separadores = [' ', ',', ';', '<', '>', '(', ')'];

    private readonly IConsultaFacturas _facturas;
    private readonly IConsultaPresupuestos _presupuestos;
    private readonly IConsultaPedidosVenta _pedidos;
    private readonly IConsultaAlbaranesVenta _albaranes;
    private readonly IConsultaDevolucionesVenta _devoluciones;
    private readonly GestionReclamaciones _reclamaciones;
    private readonly IDestinatariosCorreo _destinatarios;
    private readonly IConsultaClientes _clientes;
    private readonly IRepositorioPedidos _pedidosCompra;
    private readonly IRepositorioDevolucionesCompra _devolucionesCompra;
    private readonly IRepositorioPeticionesOferta _peticionesOferta;

    public DestinatariosDocumento(IConsultaFacturas facturas, IConsultaPresupuestos presupuestos, IConsultaPedidosVenta pedidos,
        IConsultaAlbaranesVenta albaranes, IConsultaDevolucionesVenta devoluciones, GestionReclamaciones reclamaciones, IDestinatariosCorreo destinatarios, IConsultaClientes clientes,
        IRepositorioPedidos pedidosCompra, IRepositorioDevolucionesCompra devolucionesCompra, IRepositorioPeticionesOferta peticionesOferta)
    {
        _peticionesOferta = peticionesOferta;
        _devolucionesCompra = devolucionesCompra;
        _pedidosCompra = pedidosCompra;
        _clientes = clientes;
        _facturas = facturas;
        _presupuestos = presupuestos;
        _pedidos = pedidos;
        _albaranes = albaranes;
        _devoluciones = devoluciones;
        _reclamaciones = reclamaciones;
        _destinatarios = destinatarios;
    }

    /// <summary>Uso de email que corresponde a cada documento.</summary>
    public static UsoCorreo UsoDe(DocumentoCorreo documento) => documento switch
    {
        DocumentoCorreo.Factura => UsoCorreo.Facturas,
        DocumentoCorreo.Presupuesto => UsoCorreo.Presupuestos,
        DocumentoCorreo.PedidoVenta or DocumentoCorreo.PedidoCompra or DocumentoCorreo.PeticionOferta => UsoCorreo.Pedidos,
        DocumentoCorreo.Reclamacion => UsoCorreo.General,
        _ => UsoCorreo.Albaranes,
    };

    /// <summary>Emails candidatos para el documento, los recomendados primero.</summary>
    public async Task<Resultado<IReadOnlyList<DestinatarioCorreo>>> EjecutarAsync(Guid empresaId, DocumentoCorreo documento, Guid id, CancellationToken ct = default)
    {
        if (documento == DocumentoCorreo.Reclamacion)
        {
            return await DeReclamacionAsync(empresaId, id, ct).ConfigureAwait(false);
        }

        if (documento == DocumentoCorreo.PedidoCompra)
        {
            return await _pedidosCompra.ObtenerDtoAsync(empresaId, id, ct).ConfigureAwait(false) is not { } pedido
                ? Resultado.Fallo<IReadOnlyList<DestinatarioCorreo>>(Error.NoEncontrado("pedido.no_encontrado", "El pedido no existe."))
                : Resultado.Ok(pedido.ProveedorId is { } proveedor ? await _destinatarios.DeProveedorAsync(proveedor, UsoDe(documento), ct).ConfigureAwait(false) : []);
        }

        if (documento == DocumentoCorreo.DevolucionCompra)
        {
            return await _devolucionesCompra.ObtenerAsync(empresaId, id, ct).ConfigureAwait(false) is not { } devuelta
                ? Resultado.Fallo<IReadOnlyList<DestinatarioCorreo>>(ObtenerDevolucionCompra.NoExiste)
                : Resultado.Ok(devuelta.ProveedorId is { } aQuien ? await _destinatarios.DeProveedorAsync(aQuien, UsoDe(documento), ct).ConfigureAwait(false) : []);
        }

        if (documento == DocumentoCorreo.PeticionOferta)
        {
            return await DePeticionAsync(empresaId, id, ct).ConfigureAwait(false);
        }

        var cliente = await ClienteDeAsync(empresaId, documento, id, ct).ConfigureAwait(false);
        if (cliente.EsFallo)
        {
            return Resultado.Fallo<IReadOnlyList<DestinatarioCorreo>>(cliente.Error);
        }

        if (cliente.Valor is not { } clienteId)
        {
            return Resultado.Ok<IReadOnlyList<DestinatarioCorreo>>([]);
        }

        var suyos = await _destinatarios.DeClienteAsync(clienteId, UsoDe(documento), ct).ConfigureAwait(false);
        return Resultado.Ok(await AdministradorAsync(documento, id, clienteId, ct).ConfigureAwait(false) is { } administrador && suyos.All(d => d.Email != administrador.Email) ? [.. suyos, administrador] : suyos);
    }

    /// <summary>Las direcciones que se indicaron en la petición; si no, las de la ficha del proveedor para pedidos.</summary>
    private async Task<Resultado<IReadOnlyList<DestinatarioCorreo>>> DePeticionAsync(Guid empresaId, Guid ofertaId, CancellationToken ct)
    {
        if ((await _peticionesOferta.DeOfertaAsync(empresaId, ofertaId, ct).ConfigureAwait(false))?.Oferta(ofertaId) is not { } oferta)
        {
            return Resultado.Fallo<IReadOnlyList<DestinatarioCorreo>>(ConsultarPeticionesOferta.NoExiste());
        }

        var suyos = oferta.ProveedorId is { } proveedor ? await _destinatarios.DeProveedorAsync(proveedor, UsoDe(DocumentoCorreo.PeticionOferta), ct).ConfigureAwait(false) : [];
        var escritos = (oferta.Email ?? string.Empty).Split(Separadores, StringSplitOptions.RemoveEmptyEntries).Where(CorreoElectronico.EsValido).Select(e => CorreoElectronico.Normalizar(e)!).Distinct().ToList();
        return Resultado.Ok<IReadOnlyList<DestinatarioCorreo>>(escritos.Count == 0 ? suyos
            : [.. escritos.Select(e => new DestinatarioCorreo(e, null, "Petición de oferta", true)), .. suyos.Where(d => !escritos.Contains(d.Email)).Select(d => d with { Recomendado = false })]);
    }

    /// <summary>Si quien reclama dejó su email, se le contesta a esa dirección; si no, al email general del cliente.</summary>
    private async Task<Resultado<IReadOnlyList<DestinatarioCorreo>>> DeReclamacionAsync(Guid empresaId, Guid id, CancellationToken ct)
    {
        var reclamacion = await _reclamaciones.ObtenerAsync(empresaId, id, ct).ConfigureAwait(false);
        if (reclamacion.EsFallo)
        {
            return Resultado.Fallo<IReadOnlyList<DestinatarioCorreo>>(reclamacion.Error);
        }

        var suyos = reclamacion.Valor.ClienteId is { } cliente ? await _destinatarios.DeClienteAsync(cliente, UsoCorreo.General, ct).ConfigureAwait(false) : [];
        var escrito = reclamacion.Valor.Contacto?.Split(Separadores, StringSplitOptions.RemoveEmptyEntries).FirstOrDefault(CorreoElectronico.EsValido);
        return Resultado.Ok<IReadOnlyList<DestinatarioCorreo>>(escrito is null ? suyos
            : [new DestinatarioCorreo(CorreoElectronico.Normalizar(escrito)!, null, "Reclamante", true), .. suyos.Where(d => d.Email != CorreoElectronico.Normalizar(escrito)).Select(d => d with { Recomendado = false })]);
    }

    /// <summary>La rectificativa con la que se recupera el IVA por un concurso hay que mandársela también a su administrador (Reglamento del IVA art. 24.1). Null en lo demás.</summary>
    private async Task<DestinatarioCorreo?> AdministradorAsync(DocumentoCorreo documento, Guid id, Guid clienteId, CancellationToken ct) =>
        documento == DocumentoCorreo.Factura
        && await _facturas.ObtenerAsync(id, ct).ConfigureAwait(false) is { Rectificacion.Causa: CausaRectificacion.Concurso }
        && await _clientes.ObtenerAsync(clienteId, ct).ConfigureAwait(false) is { Concurso: { AdministradorEmail: { Length: > 0 } email } concurso }
            ? new DestinatarioCorreo(email, concurso.Administrador, "Administrador concursal", true) : null;

    /// <summary>
    /// Direcciones a las que enviar: las escritas (una o varias separadas por coma o punto y coma, todas
    /// válidas) o, si no se escribe ninguna, las recomendadas del cliente o del proveedor para ese documento.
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
                $"El {(documento is DocumentoCorreo.PedidoCompra or DocumentoCorreo.DevolucionCompra or DocumentoCorreo.PeticionOferta ? "proveedor" : "cliente")} no tiene email para enviarle este documento: añádelo en su ficha (pestaña Contacto) o indícalo al enviar."))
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
            case DocumentoCorreo.DevolucionVenta:
                var devolucion = await _devoluciones.ObtenerAsync(empresaId, id, ct).ConfigureAwait(false);
                return devolucion is null
                    ? Resultado.Fallo<Guid?>(Error.NoEncontrado("devolucion.no_encontrada", "La devolución no existe."))
                    : Resultado.Ok(devolucion.ClienteId);
            default:
                var albaran = await _albaranes.ObtenerAsync(empresaId, id, ct).ConfigureAwait(false);
                return albaran is null
                    ? Resultado.Fallo<Guid?>(Error.NoEncontrado("albaran_venta.no_encontrado", "El albarán no existe."))
                    : Resultado.Ok<Guid?>(albaran.ClienteId);
        }
    }
}
