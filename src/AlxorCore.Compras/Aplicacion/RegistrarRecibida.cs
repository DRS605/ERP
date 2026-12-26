using AlxorCore.Gastos.Aplicacion;
using AlxorCore.Gastos.Dominio;
using AlxorCore.Nucleo.Aplicacion;
using AlxorCore.Nucleo.Comun;
using AlxorCore.Nucleo.Resultados;
using AlxorCore.Nucleo.Tiempo;
using AlxorCore.Recepcion.Aplicacion;
using AlxorCore.Recepcion.Dominio;

namespace AlxorCore.Compras.Aplicacion;

/// <summary>La factura de compra a la que corresponde un documento recibido.</summary>
public sealed record VincularRecibidaComando(Guid GastoId);

/// <summary>
/// Registra un documento recibido como factura de compra, con sus líneas, sus albaranes y sus pedidos, o lo vincula a una que ya está registrada. En los dos casos los ficheros recibidos se adjuntan a
/// la factura.
/// </summary>
public sealed class RegistrarRecibida
{
    private readonly IRepositorioFacturasRecibidas _recibidas;
    private readonly IUnidadDeTrabajoRecepcion _unidad;
    private readonly RegistrarFacturaCompra _registrar;
    private readonly AdjuntosDeGasto _adjuntos;
    private readonly IConsultaGastos _gastos;
    private readonly IUsuariosDeEmpresa _usuarios;
    private readonly IAvisosPeticion _avisos;
    private readonly IReloj _reloj;

    public RegistrarRecibida(IRepositorioFacturasRecibidas recibidas, IUnidadDeTrabajoRecepcion unidad, RegistrarFacturaCompra registrar, AdjuntosDeGasto adjuntos, IConsultaGastos gastos, IUsuariosDeEmpresa usuarios,
        IAvisosPeticion avisos, IReloj reloj) =>
        (_recibidas, _unidad, _registrar, _adjuntos, _gastos, _usuarios, _avisos, _reloj) = (recibidas, unidad, registrar, adjuntos, gastos, usuarios, avisos, reloj);

    /// <param name="solicitante">Quien la registra: si supera lo que se puede registrar sin aprobación, la pide en su nombre.</param>
    public async Task<Resultado<GastoDto>> EjecutarAsync(Guid empresaId, Guid id, RegistrarGastoComando comando, Guid solicitante, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(comando);
        var pendiente = await PendienteAsync(empresaId, id, ct).ConfigureAwait(false);
        if (pendiente.EsFallo)
        {
            return Resultado.Fallo<GastoDto>(pendiente.Error);
        }

        var factura = await _registrar.EjecutarAsync(empresaId, comando, solicitante, ct).ConfigureAwait(false);
        if (factura.EsCorrecto)
        {
            // La factura ya está registrada: el documento tiene que saberlo aunque quien lo pidió haya dejado de esperar.
            await AnotarAsync(empresaId, pendiente.Valor, factura.Valor, CancellationToken.None).ConfigureAwait(false);
        }

        return factura;
    }

    public async Task<Resultado<GastoDto>> VincularAsync(Guid empresaId, Guid id, VincularRecibidaComando comando, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(comando);
        var pendiente = await PendienteAsync(empresaId, id, ct).ConfigureAwait(false);
        if (pendiente.EsFallo)
        {
            return Resultado.Fallo<GastoDto>(pendiente.Error);
        }

        if (await _gastos.ObtenerAsync(comando.GastoId, ct).ConfigureAwait(false) is not { } factura)
        {
            return Resultado.Fallo<GastoDto>(Error.NoEncontrado("gasto.no_encontrado", "La factura de compra no existe."));
        }

        if (factura.Estado == nameof(EstadoGasto.Anulado))
        {
            return Resultado.Fallo<GastoDto>(Error.Conflicto("recepcion.factura_anulada", $"La factura {factura.NumeroCompleto} está anulada."));
        }

        await AnotarAsync(empresaId, pendiente.Valor, factura, ct).ConfigureAwait(false);
        return Resultado.Ok(factura);
    }

    /// <summary>Lo que hay que añadir a la factura que se ha registrado con los datos del documento: sus ficheros y el número de registro.</summary>
    public async Task CompletarAsync(Guid empresaId, Guid id, CancellationToken ct = default)
    {
        if (await _recibidas.ObtenerPorIdAsync(id, ct).ConfigureAwait(false) is { GastoId: { } gastoId } recibida && recibida.EmpresaId == empresaId && await _gastos.ObtenerAsync(gastoId, ct).ConfigureAwait(false) is { } factura)
        {
            await AdjuntarAsync(empresaId, recibida, gastoId, ct).ConfigureAwait(false);
            recibida.Numerar(factura.NumeroCompleto, factura.TotalDivisa ?? factura.Total, factura.Divisa, (await _usuarios.ActualAsync(ct).ConfigureAwait(false)).Nombre, _reloj.AhoraUtc);
            await _unidad.GuardarCambiosAsync(ct).ConfigureAwait(false);
        }
    }

    private async Task<Resultado<FacturaRecibida>> PendienteAsync(Guid empresaId, Guid id, CancellationToken ct)
    {
        // Dos personas con el mismo documento abierto no lo registran dos veces.
        await _unidad.BloquearAsync(Turnos.De("recibida", id), ct).ConfigureAwait(false);
        return await _recibidas.ObtenerPorIdAsync(id, ct).ConfigureAwait(false) is not { } recibida || recibida.EmpresaId != empresaId ? Resultado.Fallo<FacturaRecibida>(ObtenerFacturaRecibida.NoExiste())
            : recibida.NoPendiente() is { } no ? Resultado.Fallo<FacturaRecibida>(no) : Resultado.Ok(recibida);
    }

    private async Task AnotarAsync(Guid empresaId, FacturaRecibida recibida, GastoDto factura, CancellationToken ct)
    {
        await AdjuntarAsync(empresaId, recibida, factura.Id, ct).ConfigureAwait(false);
        var quien = (await _usuarios.ActualAsync(ct).ConfigureAwait(false)).Nombre;
        recibida.Registrar(new RegistroDeRecibida(factura.Id, factura.NumeroCompleto, factura.ProveedorId, factura.ProveedorTexto, factura.NumeroFacturaProveedor, factura.FechaFactura ?? factura.Fecha, factura.BaseImponible,
            factura.TotalDivisa ?? factura.Total, factura.Divisa, factura.PorcentajeIrpf), quien, _reloj.AhoraUtc);
        await _unidad.GuardarCambiosAsync(ct).ConfigureAwait(false);
    }

    private async Task AdjuntarAsync(Guid empresaId, FacturaRecibida recibida, Guid gastoId, CancellationToken ct)
    {
        // La factura puede tener ya alguno de ellos, si se vincula o se vuelve a registrar.
        var suyos = (await _adjuntos.ListarAsync(empresaId, gastoId, ct).ConfigureAwait(false)).Select(a => (a.Nombre, a.Tamano)).ToHashSet();
        foreach (var (nombre, tipo, contenido) in recibida.Archivos.Select(a => (a.Nombre, a.Tipo, a.Contenido)).Prepend((recibida.NombreArchivo, recibida.TipoContenido, recibida.Contenido)))
        {
            if (suyos.Contains((FicheroRecibido.Nombre(nombre, AdjuntoGasto.LongitudMaximaNombre), contenido.Length)))
            {
                continue;
            }

            var hecho = await _adjuntos.AdjuntarAsync(empresaId, gastoId, nombre, new FicheroRecibido(FicheroRecibido.TipoDe(contenido) ?? tipo, contenido), ct).ConfigureAwait(false);
            if (hecho.EsFallo)
            {
                _avisos.Avisar($"{nombre} no se ha adjuntado a la factura: {hecho.Error.Mensaje}");
            }
        }
    }
}
