using AlxorCore.Compras.Dominio;
using AlxorCore.Nucleo.Aplicacion;
using AlxorCore.Nucleo.Resultados;
using AlxorCore.Nucleo.Tiempo;
using AlxorCore.Terceros.Aplicacion;

namespace AlxorCore.Compras.Aplicacion;

/// <summary>Lo que hay que hacer con la solicitud de aprobación de un pedido después de guardarlo.</summary>
/// <param name="Anular">La que tenía ya no vale.</param>
/// <param name="Abrir">Necesita una nueva.</param>
internal sealed record CambioDeAprobacion(bool Anular = false, bool Abrir = false)
{
    public static readonly CambioDeAprobacion Nada = new();
}

/// <summary>Confirma y cancela los pedidos de compra, con la aprobación de los que la requieren por su importe.</summary>
public sealed class DecidirPedido
{
    private readonly IRepositorioPedidos _repo;
    private readonly IUnidadDeTrabajoCompras _unidad;
    private readonly IFlujoAprobaciones _aprobaciones;
    private readonly CabecerasDePedido _cabeceras;
    private readonly IUsuariosDeEmpresa _usuarios;
    private readonly IAvisosPeticion _avisos;

    /// <summary>Código de tipo de documento usado en las reglas de aprobación de pedidos de compra.</summary>
    public const string TipoDocumentoAprobacion = "Pedido";

    public DecidirPedido(IRepositorioPedidos repo, IUnidadDeTrabajoCompras unidad, IFlujoAprobaciones aprobaciones, CabecerasDePedido cabeceras, IUsuariosDeEmpresa usuarios, IAvisosPeticion avisos)
    {
        _repo = repo;
        _unidad = unidad;
        _aprobaciones = aprobaciones;
        _cabeceras = cabeceras;
        _usuarios = usuarios;
        _avisos = avisos;
    }

    internal static Error NoExiste() => Error.NoEncontrado("pedido.no_encontrado", "No se encontró el pedido.");

    /// <summary>
    /// Confirma un pedido. Si lo confirma un usuario y el importe supera el umbral de aprobación configurado, el pedido queda <b>pendiente de aprobación</b>
    /// (no se confirma ni avanza) y se abre una solicitud; en otro caso se confirma normalmente.
    /// </summary>
    public async Task<Resultado<PedidoDto>> ConfirmarAsync(Guid empresaId, Guid id, CancellationToken ct = default)
    {
        var pedido = await LeerAsync(empresaId, id, ct).ConfigureAwait(false);
        if (pedido is null)
        {
            return Resultado.Fallo<PedidoDto>(NoExiste());
        }

        var aprobacion = await ConfirmarSinGuardarAsync(pedido, await _cabeceras.ProveedorAsync(pedido.ProveedorId, ct).ConfigureAwait(false), ct).ConfigureAwait(false);
        if (aprobacion.EsFallo)
        {
            return Resultado.Fallo<PedidoDto>(aprobacion.Error);
        }

        await _unidad.GuardarCambiosAsync(ct).ConfigureAwait(false);
        if (aprobacion.Valor)
        {
            await AbrirSolicitudAsync(pedido, ct).ConfigureAwait(false);
        }

        return Resultado.Ok(PedidoDto.Desde(pedido));
    }

    /// <summary>Lo confirma o lo deja pendiente de aprobación, sin guardarlo. Devuelve si, una vez guardado, hay que abrir la solicitud.</summary>
    internal async Task<Resultado<bool>> ConfirmarSinGuardarAsync(PedidoCompra pedido, ProveedorDto? proveedor, CancellationToken ct)
    {
        if (pedido.Estado is EstadoPedido.Borrador && pedido.ProveedorId is not null && await _cabeceras.NoSeLePideAsync(proveedor, pedido.Fecha, ct).ConfigureAwait(false) is { } noSeLePide)
        {
            return Resultado.Fallo<bool>(noSeLePide);
        }

        var requiere = pedido.Estado is EstadoPedido.Borrador && await RequiereAsync(pedido, ct).ConfigureAwait(false);
        if ((requiere ? pedido.MarcarPendienteAprobacion() : pedido.Confirmar()) is { EsFallo: true } no)
        {
            return Resultado.Fallo<bool>(no.Error);
        }

        if (CabecerasDePedido.NoLlegaAlMinimo(pedido, proveedor) is { } minimo)
        {
            _avisos.Avisar(minimo);
        }

        return Resultado.Ok(requiere);
    }

    /// <summary>Qué pasa con la aprobación de un pedido que se acaba de cambiar, antes de guardarlo.</summary>
    /// <param name="cambia">Ha cambiado algo de lo que se aprobó o se iba a aprobar.</param>
    /// <param name="antes">Lo que sumaba en euros.</param>
    internal async Task<Resultado<CambioDeAprobacion>> TrasCambiarAsync(PedidoCompra pedido, ProveedorDto? proveedor, bool confirmar, bool cambia, decimal antes, CancellationToken ct)
    {
        if (pedido.Estado is EstadoPedido.Borrador)
        {
            var confirmado = confirmar ? await ConfirmarSinGuardarAsync(pedido, proveedor, ct).ConfigureAwait(false) : Resultado.Ok(false);
            return confirmado.EsFallo ? Resultado.Fallo<CambioDeAprobacion>(confirmado.Error) : Resultado.Ok(new CambioDeAprobacion(Abrir: confirmado.Valor));
        }

        if (pedido.Estado is EstadoPedido.PendienteAprobacion)
        {
            if (!cambia)
            {
                return Resultado.Ok(CambioDeAprobacion.Nada);
            }

            // Lo que se iba a aprobar ya no es esto: otra solicitud o, si ya no hace falta, confirmado.
            var sigue = await RequiereAsync(pedido, ct).ConfigureAwait(false);
            if (!sigue)
            {
                pedido.Aprobar();
            }

            return Resultado.Ok(new CambioDeAprobacion(Anular: true, Abrir: sigue));
        }

        if (pedido.TotalEnEuros <= antes || !await RequiereAsync(pedido, ct).ConfigureAwait(false))
        {
            return Resultado.Ok(CambioDeAprobacion.Nada);
        }

        if (pedido.MarcarPendienteAprobacion().EsFallo)
        {
            return Resultado.Fallo<CambioDeAprobacion>(Error.Conflicto("pedido.ampliacion_con_aprobacion",
                $"Con ese importe el pedido {pedido.NumeroCompleto} requiere aprobación, y ya tiene recepciones o facturas: crea otro pedido con la diferencia."));
        }

        _avisos.Avisar($"El pedido {pedido.NumeroCompleto} vuelve a estar pendiente de aprobación por su nuevo importe.");
        return Resultado.Ok(new CambioDeAprobacion(Abrir: true));
    }

    internal async Task AplicarAsync(CambioDeAprobacion cambio, PedidoCompra pedido, CancellationToken ct)
    {
        if (cambio.Anular)
        {
            await _aprobaciones.AnularSolicitudAsync(pedido.EmpresaId, TipoDocumentoAprobacion, pedido.Id, ct).ConfigureAwait(false);
        }

        if (cambio.Abrir)
        {
            await AbrirSolicitudAsync(pedido, ct).ConfigureAwait(false);
        }
    }

    // Lo que hace el programa por su cuenta no lo aprueba nadie.
    private async Task<bool> RequiereAsync(PedidoCompra pedido, CancellationToken ct) =>
        (await _usuarios.ActualAsync(ct).ConfigureAwait(false)).Id is not null
        && await _aprobaciones.RequiereAprobacionAsync(pedido.EmpresaId, PorAprobar(pedido), ct).ConfigureAwait(false);

    private static DocumentoPorAprobar PorAprobar(PedidoCompra pedido) => new(TipoDocumentoAprobacion, pedido.TotalEnEuros, pedido.CentroCosteId);

    internal async Task AbrirSolicitudAsync(PedidoCompra pedido, CancellationToken ct) =>
        await _aprobaciones.AbrirSolicitudAsync(pedido.EmpresaId, PorAprobar(pedido), pedido.Id, $"{pedido.NumeroCompleto} · {pedido.ProveedorTexto}",
            (await _usuarios.ActualAsync(ct).ConfigureAwait(false)).Id ?? Guid.Empty, ct).ConfigureAwait(false);

    public async Task<Resultado<PedidoDto>> CancelarAsync(Guid empresaId, Guid id, CancellationToken ct = default)
    {
        var pedido = await LeerAsync(empresaId, id, ct).ConfigureAwait(false);
        if (pedido is null)
        {
            return Resultado.Fallo<PedidoDto>(NoExiste());
        }

        var esperaba = pedido.Estado is EstadoPedido.PendienteAprobacion;
        if (pedido.Cancelar() is { EsFallo: true } no)
        {
            return Resultado.Fallo<PedidoDto>(no.Error);
        }

        await _unidad.GuardarCambiosAsync(ct).ConfigureAwait(false);
        await AplicarAsync(new CambioDeAprobacion(Anular: esperaba), pedido, ct).ConfigureAwait(false);
        return Resultado.Ok(PedidoDto.Desde(pedido));
    }

    private async Task<PedidoCompra?> LeerAsync(Guid empresaId, Guid id, CancellationToken ct)
    {
        await _unidad.BloquearAsync(Turnos.Compras(empresaId), ct).ConfigureAwait(false);
        return await _repo.ObtenerPorIdAsync(id, ct).ConfigureAwait(false) is { } pedido && pedido.EmpresaId == empresaId ? pedido : null;
    }
}

/// <summary>Las líneas de un pedido cuyo pendiente se cierra o se vuelve a abrir.</summary>
/// <param name="LineaIds">Null = todas las que correspondan.</param>
/// <param name="Motivo">Por qué se cierra.</param>
public sealed record PendienteDePedidoComando(IReadOnlyList<Guid>? LineaIds = null, string? Motivo = null);

/// <summary>Por dónde se le ha hecho llegar el pedido al proveedor, si no ha sido con el correo del programa.</summary>
/// <param name="Destinatario">La dirección, el teléfono o la persona.</param>
public sealed record MarcarPedidoEnviadoComando(ViaEnvioPedido Via, string? Destinatario = null);

/// <summary>Lo que se hace con un pedido ya confirmado: cerrar lo que no se va a recibir y anotar que se le ha mandado al proveedor.</summary>
public sealed class SeguimientoPedidos
{
    private readonly IRepositorioPedidos _pedidos;
    private readonly CosteDeAlbaranes _coste;
    private readonly IUnidadDeTrabajoCompras _unidad;
    private readonly IReloj _reloj;

    public SeguimientoPedidos(IRepositorioPedidos pedidos, CosteDeAlbaranes coste, IUnidadDeTrabajoCompras unidad, IReloj reloj)
    {
        _coste = coste;
        _pedidos = pedidos;
        _unidad = unidad;
        _reloj = reloj;
    }

    public Task<Resultado<PedidoDto>> CerrarPendienteAsync(Guid empresaId, Guid id, PendienteDePedidoComando? comando, CancellationToken ct = default) =>
        CambiarAsync(empresaId, id, p => Anotando(p, p.CerrarPendiente(comando?.LineaIds, comando?.Motivo)), ct, otraMercancia: true);

    public Task<Resultado<PedidoDto>> ReabrirPendienteAsync(Guid empresaId, Guid id, PendienteDePedidoComando? comando, CancellationToken ct = default) =>
        CambiarAsync(empresaId, id, p => Anotando(p, p.ReabrirPendiente(comando?.LineaIds)), ct, otraMercancia: true);

    public Task<Resultado<PedidoDto>> MarcarEnviadoAsync(Guid empresaId, Guid id, MarcarPedidoEnviadoComando comando, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(comando);
        return CambiarAsync(empresaId, id, p => Enum.IsDefined(comando.Via) ? p.MarcarEnviado(comando.Via, comando.Destinatario, _reloj)
            : Resultado.Fallo(Error.Validacion("pedido.via_envio", "Indica la vía de envío.")), ct);
    }

    /// <summary>Anota que se le ha mandado por correo.</summary>
    /// <param name="cuando">El momento en el que se leyó el pedido que se le ha mandado.</param>
    public Task<Resultado<PedidoDto>> EnviadoPorCorreoAsync(Guid empresaId, Guid id, string destinatarios, DateTimeOffset cuando, CancellationToken ct = default) =>
        CambiarAsync(empresaId, id, p => p.MarcarEnviado(ViaEnvioPedido.Email, destinatarios, cuando), ct);

    /// <summary>Anota que se le ha reclamado lo que falta por entregar.</summary>
    public Task<Resultado<PedidoDto>> ReclamadoAsync(Guid empresaId, Guid id, CancellationToken ct = default) => CambiarAsync(empresaId, id, p => p.Reclamar(_reloj.AhoraUtc), ct);

    public Task<Resultado<PedidoDto>> DesmarcarEnviadoAsync(Guid empresaId, Guid id, CancellationToken ct = default) =>
        CambiarAsync(empresaId, id, p =>
        {
            p.DesmarcarEnviado();
            return Resultado.Ok();
        }, ct);

    private Resultado Anotando(PedidoCompra pedido, Resultado hecho)
    {
        if (!hecho.EsFallo)
        {
            pedido.AnotarCambio(_reloj);
        }

        return hecho;
    }

    private async Task<Resultado<PedidoDto>> CambiarAsync(Guid empresaId, Guid id, Func<PedidoCompra, Resultado> accion, CancellationToken ct, bool otraMercancia = false)
    {
        await _unidad.BloquearAsync(Turnos.Compras(empresaId), ct).ConfigureAwait(false);
        if (await _pedidos.ObtenerPorIdAsync(id, ct).ConfigureAwait(false) is not { } pedido || pedido.EmpresaId != empresaId)
        {
            return Resultado.Fallo<PedidoDto>(DecidirPedido.NoExiste());
        }

        if (accion(pedido) is { EsFallo: true } no)
        {
            return Resultado.Fallo<PedidoDto>(no.Error);
        }

        if (otraMercancia)
        {
            await _coste.DePedidoAsync(pedido, ct).ConfigureAwait(false);
        }

        await _unidad.GuardarCambiosAsync(ct).ConfigureAwait(false);
        return Resultado.Ok(PedidoDto.Desde(pedido));
    }
}

/// <summary>
/// Aplica al pedido de compra la resolución de su solicitud de aprobación: al aprobar pasa a
/// confirmado (sigue el curso normal: recibir, facturar); al rechazar queda cancelado. Es idempotente:
/// si el pedido ya no está pendiente, no hace nada. Lo invoca el módulo Aprobaciones a través del
/// puerto <see cref="IAplicadorResolucionAprobacion"/>.
/// </summary>
public sealed class AplicadorResolucionPedidos : IAplicadorResolucionAprobacion
{
    private readonly IRepositorioPedidos _repo;
    private readonly IUnidadDeTrabajoCompras _unidad;

    public AplicadorResolucionPedidos(IRepositorioPedidos repo, IUnidadDeTrabajoCompras unidad)
    {
        _repo = repo;
        _unidad = unidad;
    }

    public async Task<Resultado> AplicarAsync(Guid empresaId, string tipoDocumento, Guid documentoId, bool aprobada, CancellationToken ct = default)
    {
        if (!string.Equals(tipoDocumento, DecidirPedido.TipoDocumentoAprobacion, StringComparison.OrdinalIgnoreCase) || documentoId == Guid.Empty)
        {
            return Resultado.Ok();
        }

        await _unidad.BloquearAsync(Turnos.Compras(empresaId), ct).ConfigureAwait(false);
        var pedido = await _repo.ObtenerPorIdAsync(documentoId, ct).ConfigureAwait(false);
        if (pedido is null || pedido.Estado != EstadoPedido.PendienteAprobacion)
        {
            return Resultado.Ok();
        }

        var resultado = aprobada ? pedido.Aprobar() : pedido.RechazarAprobacion();
        if (resultado.EsCorrecto)
        {
            await _unidad.GuardarCambiosAsync(ct).ConfigureAwait(false);
        }

        return resultado;
    }
}
