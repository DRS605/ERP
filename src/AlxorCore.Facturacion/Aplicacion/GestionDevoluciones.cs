using AlxorCore.Catalogo.Aplicacion;
using AlxorCore.Facturacion.Dominio;
using AlxorCore.Nucleo.Aplicacion;
using AlxorCore.Nucleo.Resultados;
using AlxorCore.Nucleo.Tiempo;
using AlxorCore.Organizacion.Aplicacion.Puertos;
using AlxorCore.Organizacion.Dominio;

namespace AlxorCore.Facturacion.Aplicacion;

/// <summary>
/// Hace, recibe, cambia y anula las devoluciones de los clientes. Lo que llega entra en el almacén con el lote con el que salió, a su sitio o a la ubicación de
/// devoluciones, y se descuenta de lo que quedara por facturar de sus albaranes. Lo que ya se había facturado queda por abonar.
/// </summary>
public sealed class GestionDevoluciones
{
    private readonly IRepositorioDevolucionesVenta _devoluciones;
    private readonly IConsultaDevolucionesVenta _consulta;
    private readonly OrigenesDeDevolucion _origenes;
    private readonly PreparacionDevoluciones _preparacion;
    private readonly DevolucionesDeAlbaran _deAlbaran;
    private readonly CompensacionesDeReclamacion _reclamaciones;
    private readonly GestionMotivosIncidencia _motivos;
    private readonly CabecerasDeVenta _cabeceras;
    private readonly IConsultaAlmacenes _almacenes;
    private readonly IStockVentas _stock;
    private readonly IServicioNumeracion _numeracion;
    private readonly IResolverSerie _series;
    private readonly IControlBloqueoDocumentos _control;
    private readonly ContabilidadAlbaranes _contabilidad;
    private readonly DespacharSalida _despachar;
    private readonly IUnidadDeTrabajoFacturacion _unidad;
    private readonly IReloj _reloj;

    public GestionDevoluciones(IRepositorioDevolucionesVenta devoluciones, IConsultaDevolucionesVenta consulta, OrigenesDeDevolucion origenes, PreparacionDevoluciones preparacion,
        DevolucionesDeAlbaran deAlbaran, CompensacionesDeReclamacion reclamaciones, GestionMotivosIncidencia motivos, CabecerasDeVenta cabeceras, IConsultaAlmacenes almacenes, IStockVentas stock, IServicioNumeracion numeracion,
        IResolverSerie series, IControlBloqueoDocumentos control, ContabilidadAlbaranes contabilidad, DespacharSalida despachar, IUnidadDeTrabajoFacturacion unidad, IReloj reloj)
    {
        _devoluciones = devoluciones;
        _consulta = consulta;
        _origenes = origenes;
        _preparacion = preparacion;
        _deAlbaran = deAlbaran;
        _reclamaciones = reclamaciones;
        _motivos = motivos;
        _cabeceras = cabeceras;
        _almacenes = almacenes;
        _stock = stock;
        _numeracion = numeracion;
        _series = series;
        _control = control;
        _contabilidad = contabilidad;
        _despachar = despachar;
        _unidad = unidad;
        _reloj = reloj;
    }

    public async Task<Resultado<DevolucionVentaDto>> ObtenerAsync(Guid empresaId, Guid id, CancellationToken ct = default)
    {
        if (await _consulta.ObtenerAsync(empresaId, id, ct).ConfigureAwait(false) is not { } devolucion)
        {
            return No(NoExiste);
        }

        return Resultado.Ok(devolucion with { Idioma = devolucion.ClienteId is { } cliente ? await _cabeceras.IdiomaAsync(cliente, ct).ConfigureAwait(false) : null });
    }

    /// <summary>La devolución como quedaría recién recibida, sin número y sin guardarla, con los documentos de los que sale.</summary>
    internal async Task<Resultado<(DevolucionVenta Devolucion, DocumentosDevueltos Documentos)>> ProvisionalAsync(Guid empresaId, DevolucionVentaComando d, CancellationToken ct)
    {
        static Resultado<(DevolucionVenta, DocumentosDevueltos)> NoVale(Error error) => Resultado.Fallo<(DevolucionVenta, DocumentosDevueltos)>(error);
        ArgumentNullException.ThrowIfNull(d);
        var pedidas = d.Lineas ?? [];
        var motivo = await _motivos.ParaDevolverAsync(d.MotivoId, null, ct).ConfigureAwait(false);
        if (motivo.EsFallo)
        {
            return NoVale(motivo.Error);
        }

        var documentos = await _origenes.LeerAsync(empresaId, De(pedidas), ct).ConfigureAwait(false);
        var preparada = await _preparacion.LineasAsync(empresaId, documentos, pedidas, motivo.Valor, [], ct).ConfigureAwait(false);
        if (preparada.EsFallo)
        {
            return NoVale(preparada.Error);
        }

        var fecha = d.Fecha ?? _reloj.Hoy;
        if ((_preparacion.FechaNoValida(fecha, preparada.Valor.UltimaEntrega) ?? await PeriodoCerradoAsync(empresaId, fecha, ct).ConfigureAwait(false)) is { } noVale)
        {
            return NoVale(noVale);
        }

        var cabecera = await CabeceraAsync(d, null, ct).ConfigureAwait(false);
        if (cabecera.EsFallo)
        {
            return NoVale(cabecera.Error);
        }

        var devolucion = Hacer(empresaId, preparada.Valor, fecha, DevolucionVenta.SeriePorDefecto, 0, motivo.Valor, d, cabecera.Valor);
        return devolucion.EsFallo ? NoVale(devolucion.Error) : devolucion.Valor.Recibir(fecha) is { EsFallo: true } no ? NoVale(no.Error) : Resultado.Ok((devolucion.Valor, documentos));
    }

    public async Task<Resultado<DevolucionVentaDto>> CrearAsync(Guid empresaId, DevolucionVentaComando d, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(d);
        var pedidas = d.Lineas ?? [];
        var cuales = De(pedidas);
        await _origenes.ReservarAsync(empresaId, () => Task.FromResult(cuales), ct).ConfigureAwait(false);
        var reclamacion = d.ReclamacionId is { } compensa ? await _reclamaciones.LeerAsync(empresaId, compensa, ct).ConfigureAwait(false) : null;
        if (reclamacion is { EsFallo: true })
        {
            return No(reclamacion.Error);
        }

        var motivo = await _motivos.ParaDevolverAsync(d.MotivoId ?? reclamacion?.Valor.MotivoId, reclamacion?.Valor.MotivoId, ct).ConfigureAwait(false);
        if (motivo.EsFallo)
        {
            return No(motivo.Error);
        }

        var documentos = await _origenes.LeerAsync(empresaId, cuales, ct).ConfigureAwait(false);
        var preparada = await _preparacion.LineasAsync(empresaId, documentos, pedidas, motivo.Valor, reclamacion?.Valor.Lineas.Select(l => l.MotivoId).OfType<Guid>().ToList() ?? [], ct).ConfigureAwait(false);
        if (preparada.EsFallo)
        {
            return No(preparada.Error);
        }

        var fecha = d.Fecha ?? _reloj.Hoy;
        if ((_preparacion.FechaNoValida(fecha, preparada.Valor.UltimaEntrega) ?? await PeriodoCerradoAsync(empresaId, fecha, ct).ConfigureAwait(false)) is { } noVale)
        {
            return No(noVale);
        }

        var cabecera = await CabeceraAsync(d, null, ct).ConfigureAwait(false);
        if (cabecera.EsFallo)
        {
            return No(cabecera.Error);
        }

        // Con el número 0, para comprobar que se puede hacer antes de gastar uno y dejar un hueco.
        var serie = string.IsNullOrWhiteSpace(d.Serie) ? await _series.ResolverPrefijoAsync(empresaId, TipoDocumento.DevolucionVenta, preparada.Valor.PagadorId ?? preparada.Valor.ClienteId, ct).ConfigureAwait(false) : d.Serie;
        serie = string.IsNullOrWhiteSpace(serie) ? DevolucionVenta.SeriePorDefecto : serie.Trim().ToUpperInvariant();
        var provisional = Hacer(empresaId, preparada.Valor, fecha, serie, 0, motivo.Valor, d, cabecera.Valor);
        if (provisional.EsFallo)
        {
            return No(provisional.Error);
        }

        if (await _stock.NoSePuedeRecogerAsync(empresaId, _preparacion.Vuelven(documentos, provisional.Valor), provisional.Valor.AlmacenId, ct).ConfigureAwait(false) is { } noEntra)
        {
            return No(noEntra);
        }

        if (reclamacion is not null && CompensacionesDeReclamacion.NoCubre(reclamacion.Valor, provisional.Valor) is { } otraCosa)
        {
            return No(otraCosa);
        }

        var numero = await _numeracion.SiguienteAsync(empresaId, TipoDocumento.DevolucionVenta, fecha.Year, serie, ct).ConfigureAwait(false);
        if (numero.EsFallo)
        {
            return No(numero.Error);
        }

        var nueva = Hacer(empresaId, preparada.Valor, fecha, numero.Valor.Prefijo, (int)numero.Valor.Numero, motivo.Valor, d, cabecera.Valor);
        if (nueva.EsFallo)
        {
            return No(nueva.Error);
        }

        if (reclamacion is not null)
        {
            nueva.Valor.EstablecerReclamacion(reclamacion.Valor);
            if (await _reclamaciones.PonerDevolucionAsync(reclamacion.Valor, nueva.Valor, nueva: true, ct).ConfigureAwait(false) is { EsFallo: true } noCompensa)
            {
                return No(noCompensa.Error);
            }
        }

        _devoluciones.Agregar(nueva.Valor);
        if (d.Recibida)
        {
            return await EntrarAsync(nueva.Valor, documentos, fecha, ct).ConfigureAwait(false);
        }

        await _unidad.GuardarCambiosAsync(ct).ConfigureAwait(false);
        return await ObtenerAsync(empresaId, nueva.Valor.Id, ct).ConfigureAwait(false);
    }

    /// <summary>Cambia sus datos y, si aún no ha llegado, también lo que lleva y dónde entrará. El número y la fecha se quedan.</summary>
    public async Task<Resultado<DevolucionVentaDto>> ModificarAsync(Guid empresaId, Guid id, DevolucionVentaComando d, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(d);
        var leida = await LeerAsync(empresaId, id, d.Lineas is null ? null : De(d.Lineas), ct).ConfigureAwait(false);
        if (leida.EsFallo)
        {
            return No(leida.Error);
        }

        var (devolucion, documentos) = leida.Valor;
        if (devolucion.Estado is EstadoDevolucionVenta.Anulada)
        {
            return No(Error.Conflicto("devolucion.anulada", $"La devolución {devolucion.NumeroCompleto} está anulada."));
        }

        var motivo = await _motivos.ParaDevolverAsync(d.MotivoId ?? devolucion.MotivoId, devolucion.MotivoId, ct).ConfigureAwait(false);
        var cabecera = await CabeceraAsync(d, devolucion, ct).ConfigureAwait(false);
        if (motivo.EsFallo || cabecera.EsFallo)
        {
            return No(motivo.EsFallo ? motivo.Error : cabecera.Error);
        }

        if (d.Lineas is { } pedidas)
        {
            var preparada = await _preparacion.LineasAsync(empresaId, documentos, pedidas, motivo.Valor, devolucion.Lineas.Select(l => l.MotivoId).OfType<Guid>().ToList(), ct).ConfigureAwait(false);
            if (preparada.EsFallo)
            {
                return No(preparada.Error);
            }

            var p = preparada.Valor;
            if (p.ClienteId != devolucion.ClienteId || p.PagadorId != devolucion.FacturarAId || p.Moneda.Divisa != devolucion.Divisa)
            {
                return No(Error.Validacion("devolucion.varios_clientes", "Lo que lleva una devolución ha de ser del mismo cliente, facturarse al mismo y estar en la misma moneda: haz otra."));
            }

            if ((_preparacion.FechaNoValida(devolucion.Fecha, p.UltimaEntrega) ?? (devolucion.CambiarLineas(p.Lineas) is { EsFallo: true } noCambian ? noCambian.Error : null)) is { } noVale)
            {
                return No(noVale);
            }

            if (await _stock.NoSePuedeRecogerAsync(empresaId, _preparacion.Vuelven(documentos, devolucion), cabecera.Valor.AlmacenId, ct).ConfigureAwait(false) is { } noEntra)
            {
                return No(noEntra);
            }

            if (devolucion.ReclamacionId is { } compensa && await _reclamaciones.LeerAsync(empresaId, compensa, ct).ConfigureAwait(false) is { EsCorrecto: true, Valor: var reclamacion }
                && await _reclamaciones.PonerDevolucionAsync(reclamacion, devolucion, nueva: false, ct).ConfigureAwait(false) is { EsFallo: true } noCompensa)
            {
                return No(noCompensa.Error);
            }
        }

        if (devolucion.EstablecerMotivo(motivo.Valor, d.Explicacion) is { EsFallo: true } sinExplicar)
        {
            return No(sinExplicar.Error);
        }

        Poner(devolucion, d, cabecera.Valor);
        await _unidad.GuardarCambiosAsync(ct).ConfigureAwait(false);
        return await ObtenerAsync(empresaId, id, ct).ConfigureAwait(false);
    }

    /// <summary>La mercancía ha llegado: entra en el almacén.</summary>
    /// <param name="fecha">Null = hoy.</param>
    public async Task<Resultado<DevolucionVentaDto>> RecibirAsync(Guid empresaId, Guid id, DateOnly? fecha, CancellationToken ct = default)
    {
        var leida = await LeerAsync(empresaId, id, null, ct).ConfigureAwait(false);
        if (leida.EsFallo)
        {
            return No(leida.Error);
        }

        var (devolucion, documentos) = leida.Valor;
        var dia = fecha ?? _reloj.Hoy;
        if (dia > _reloj.Hoy)
        {
            return No(Error.Validacion("devolucion.fecha_futura", "No puede haber llegado un día que aún no ha llegado."));
        }

        if (devolucion.Estado is EstadoDevolucionVenta.PorRecibir)
        {
            var error = await PeriodoCerradoAsync(empresaId, dia, ct).ConfigureAwait(false)
                ?? PreparacionDevoluciones.NoCabe(documentos, devolucion.Lineas.Select(l => (l.LineaAlbaranId, l.LineaFacturaId, l.Descripcion, l.Cantidad)).ToList())
                ?? await _stock.NoSePuedeRecogerAsync(empresaId, _preparacion.Vuelven(documentos, devolucion), devolucion.AlmacenId, ct).ConfigureAwait(false);
            if (error is not null)
            {
                return No(error);
            }
        }

        return await EntrarAsync(devolucion, documentos, dia, ct).ConfigureAwait(false);
    }

    /// <summary>Lo que falta por abonar no se le abona.</summary>
    public async Task<Resultado<DevolucionVentaDto>> CerrarAsync(Guid empresaId, Guid id, string? motivo, CancellationToken ct = default) =>
        await CambiarAsync(empresaId, id, d => d.CerrarSinAbono(motivo, _reloj.AhoraUtc), ct).ConfigureAwait(false);

    /// <summary>Al final sí se le abona.</summary>
    public async Task<Resultado<DevolucionVentaDto>> ReabrirAsync(Guid empresaId, Guid id, CancellationToken ct = default) =>
        await CambiarAsync(empresaId, id, d => d.Reabrir(), ct).ConfigureAwait(false);

    /// <summary>Al final no se devolvió: si ya había entrado, sale otra vez del almacén, y vuelve a quedar por facturar lo que se había descontado.</summary>
    public async Task<Resultado<DevolucionVentaDto>> AnularAsync(Guid empresaId, Guid id, string? motivo, CancellationToken ct = default)
    {
        var leida = await LeerAsync(empresaId, id, null, ct).ConfigureAwait(false);
        if (leida.EsFallo)
        {
            return No(leida.Error);
        }

        var (devolucion, documentos) = leida.Valor;
        var habiaEntrado = devolucion.Recibida;
        if (devolucion.Anular(motivo, _reloj.AhoraUtc) is { EsFallo: true } no)
        {
            return No(no.Error);
        }

        await _reclamaciones.QuitarAsync(empresaId, id, ct).ConfigureAwait(false);
        await GuardarAsync(devolucion, documentos, habiaEntrado ? a => a.QuitarDevolucion(id) : null, ct).ConfigureAwait(false);
        if (habiaEntrado)
        {
            await _stock.DeshacerDevolucionAsync(empresaId, Documento(devolucion), $"Anulación de la devolución {devolucion.NumeroCompleto}", ct).ConfigureAwait(false);
        }

        return await ObtenerAsync(empresaId, id, ct).ConfigureAwait(false);
    }

    private static readonly Error NoExiste = Error.NoEncontrado("devolucion.no_encontrada", "La devolución no existe.");

    internal static DocumentoOrigen Documento(DevolucionVenta devolucion) => new(OrigenesMovimiento.DevolucionVenta, devolucion.Id);

    private static Resultado<DevolucionVentaDto> No(Error error) => Resultado.Fallo<DevolucionVentaDto>(error);

    private static OrigenesPedidos De(IReadOnlyList<LineaDevolverComando> lineas) =>
        new(lineas.Select(l => l.AlbaranId).OfType<Guid>().Distinct().ToList(), lineas.Select(l => l.FacturaId).OfType<Guid>().Distinct().ToList());

    private async Task<Error?> PeriodoCerradoAsync(Guid empresaId, DateOnly fecha, CancellationToken ct) =>
        await _control.PermiteAsync(empresaId, TipoDocumento.DevolucionVenta, fecha, ct).ConfigureAwait(false) ? null
            : Error.Validacion("devolucion.periodo_bloqueado", "El periodo está cerrado para hacer devoluciones con esa fecha.");

    /// <summary>La devolución y sus documentos, reservados y tal como están ahora.</summary>
    /// <param name="ademas">Los documentos de los que va a salir, si se cambia lo que lleva.</param>
    internal async Task<Resultado<(DevolucionVenta Devolucion, DocumentosDevueltos Documentos)>> LeerAsync(Guid empresaId, Guid id, OrigenesPedidos? ademas, CancellationToken ct)
    {
        var cuales = new OrigenesPedidos([], []);
        await _origenes.ReservarAsync(empresaId, async () =>
        {
            var suyos = await _devoluciones.OrigenesAsync(empresaId, id, ct).ConfigureAwait(false) ?? new OrigenesPedidos([], []);
            return cuales = ademas is null ? suyos : new OrigenesPedidos(suyos.Albaranes.Union(ademas.Albaranes).ToList(), suyos.Facturas.Union(ademas.Facturas).ToList());
        }, ct).ConfigureAwait(false);
        return await _devoluciones.ObtenerAsync(empresaId, id, ct).ConfigureAwait(false) is { } devolucion
            ? Resultado.Ok((devolucion, await _origenes.LeerAsync(empresaId, cuales, ct).ConfigureAwait(false)))
            : Resultado.Fallo<(DevolucionVenta, DocumentosDevueltos)>(NoExiste);
    }

    private async Task<Resultado<DevolucionVentaDto>> CambiarAsync(Guid empresaId, Guid id, Func<DevolucionVenta, Resultado> cambio, CancellationToken ct)
    {
        var leida = await LeerAsync(empresaId, id, null, ct).ConfigureAwait(false);
        if (leida.EsFallo)
        {
            return No(leida.Error);
        }

        if (cambio(leida.Valor.Devolucion) is { EsFallo: true } no)
        {
            return No(no.Error);
        }

        await _unidad.GuardarCambiosAsync(ct).ConfigureAwait(false);
        return await ObtenerAsync(empresaId, id, ct).ConfigureAwait(false);
    }

    /// <summary>Quién la trae y dónde entra.</summary>
    private sealed record Cabecera(Guid? TransportistaId, string? Transportista, Guid? AlmacenId, string? Almacen);

    private async Task<Resultado<Cabecera>> CabeceraAsync(DevolucionVentaComando d, DevolucionVenta? actual, CancellationToken ct)
    {
        var transportista = await _cabeceras.TransportistaAsync(DocumentoConCabecera.Devolucion, d.TransportistaId, actual?.TransportistaId, actual?.TransportistaNombre, ct).ConfigureAwait(false);
        if (transportista.EsFallo)
        {
            return Resultado.Fallo<Cabecera>(transportista.Error);
        }

        var almacenId = d.AlmacenId is { } elegido && elegido != Guid.Empty ? elegido : (Guid?)null;
        var almacen = almacenId is { } id ? await _almacenes.NombreAsync(id, ct).ConfigureAwait(false) : null;
        return almacenId is not null && almacen is null ? Resultado.Fallo<Cabecera>(Error.Validacion("devolucion.almacen", "No existe ese almacén."))
            : Resultado.Ok(new Cabecera(transportista.Valor.Id, transportista.Valor.Nombre, almacenId, almacen));
    }

    private Resultado<DevolucionVenta> Hacer(Guid empresaId, DevolucionPreparada p, DateOnly fecha, string serie, int numero, MotivoIncidencia motivo, DevolucionVentaComando d, Cabecera cabecera)
    {
        var devolucion = DevolucionVenta.Crear(empresaId, p.ClienteId, p.ClienteNombre, fecha, serie, numero, p.Moneda, p.Lineas, _reloj);
        if (devolucion.EsFallo)
        {
            return devolucion;
        }

        if (devolucion.Valor.EstablecerMotivo(motivo, d.Explicacion) is { EsFallo: true } no)
        {
            return Resultado.Fallo<DevolucionVenta>(no.Error);
        }

        devolucion.Valor.EstablecerFacturarA(p.PagadorId, p.PagadorNombre);
        Poner(devolucion.Valor, d, cabecera);
        return devolucion;
    }

    private static void Poner(DevolucionVenta devolucion, DevolucionVentaComando d, Cabecera cabecera)
    {
        devolucion.EstablecerAlmacen(cabecera.AlmacenId, cabecera.Almacen);
        devolucion.EstablecerTransporte(cabecera.TransportistaId, cabecera.Transportista, d.Matricula, d.Bultos);
        devolucion.EstablecerTextos(d.Referencia, d.Observaciones, d.NotasInternas);
    }

    private async Task<Resultado<DevolucionVentaDto>> EntrarAsync(DevolucionVenta devolucion, DocumentosDevueltos documentos, DateOnly fecha, CancellationToken ct)
    {
        if (devolucion.Recibir(fecha) is { EsFallo: true } no)
        {
            return No(no.Error);
        }

        var error = (Error?)null;
        await GuardarAsync(devolucion, documentos, a =>
        {
            var suyas = devolucion.Lineas.Where(l => l.AlbaranId == a.Id).Select(l => (l.Id, l.LineaAlbaranId!.Value, l.Cantidad)).ToList();
            error ??= suyas.Count > 0 && a.Devolver(devolucion.Id, suyas) is { EsFallo: true } noCabe ? noCabe.Error : null;
        }, ct, () => error is null).ConfigureAwait(false);
        if (error is not null)
        {
            return No(error);
        }

        await _stock.RecogerDevolucionAsync(devolucion.EmpresaId, _preparacion.Vuelven(documentos, devolucion), devolucion.AlmacenId, $"Devolución {devolucion.NumeroCompleto}: {devolucion.MotivoNombre}", fecha,
            Documento(devolucion), ct).ConfigureAwait(false);
        return await ObtenerAsync(devolucion.EmpresaId, devolucion.Id, ct).ConfigureAwait(false);
    }

    /// <summary>Guarda la devolución con lo que cambia en sus albaranes, en sus pedidos y en sus asientos.</summary>
    /// <param name="cambio">Lo que cambia en cada albarán. Null si nada.</param>
    /// <param name="sigue">Si, después de cambiarlos, se puede guardar.</param>
    private async Task GuardarAsync(DevolucionVenta devolucion, DocumentosDevueltos documentos, Action<AlbaranVenta>? cambio, CancellationToken ct, Func<bool>? sigue = null)
    {
        var deshacer = new List<Guid>();
        if (cambio is not null)
        {
            foreach (var albaran in documentos.Albaranes.Where(a => devolucion.AlbaranIds.Contains(a.Id)))
            {
                var antes = DevolucionesDeAlbaran.Descontado(albaran);
                cambio(albaran);
                if (sigue?.Invoke() == false)
                {
                    return;
                }

                // La que se acaba de hacer aún no está guardada, y no la encuentra.
                devolucion.PonerAlDia(albaran.LoDevuelto());
                if (await _deAlbaran.PonerAlDiaAsync(albaran, antes, ct).ConfigureAwait(false))
                {
                    deshacer.Add(await _contabilidad.RenovarAsync(albaran, ct).ConfigureAwait(false));
                }
            }
        }

        await _unidad.GuardarCambiosAsync(ct).ConfigureAwait(false);
        if (deshacer.Count > 0)
        {
            await _despachar.EjecutarAsync(ct: ct).ConfigureAwait(false);
            foreach (var anterior in deshacer)
            {
                await _contabilidad.DeshacerAsync(devolucion.EmpresaId, anterior, ct).ConfigureAwait(false);
            }
        }
    }
}
