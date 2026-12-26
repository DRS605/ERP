using AlxorCore.Compras.Dominio;
using AlxorCore.Gastos.Aplicacion;
using AlxorCore.Nucleo.Aplicacion;
using AlxorCore.Nucleo.Comun;
using AlxorCore.Nucleo.Resultados;
using AlxorCore.Nucleo.Tiempo;
using AlxorCore.Organizacion.Aplicacion.Puertos;
using AlxorCore.Organizacion.Dominio;

namespace AlxorCore.Compras.Aplicacion;

/// <summary>Una devolución a proveedor con todo lo que se ve en su ficha: el estado de sus albaranes, de los que la reponen y de las rectificativas que la abonan.</summary>
public sealed class ObtenerDevolucionCompra
{
    private readonly IRepositorioDevolucionesCompra _devoluciones;
    private readonly IRepositorioAlbaranes _albaranes;
    private readonly IConsultaGastos _gastos;
    private readonly CabecerasDePedido _cabeceras;

    public ObtenerDevolucionCompra(IRepositorioDevolucionesCompra devoluciones, IRepositorioAlbaranes albaranes, IConsultaGastos gastos, CabecerasDePedido cabeceras) =>
        (_devoluciones, _albaranes, _gastos, _cabeceras) = (devoluciones, albaranes, gastos, cabeceras);

    public static readonly Error NoExiste = Error.NoEncontrado("devolucion_compra.no_encontrada", "La devolución no existe.");

    public async Task<Resultado<DevolucionCompraDto>> EjecutarAsync(Guid empresaId, Guid id, CancellationToken ct = default) =>
        await _devoluciones.ObtenerAsync(empresaId, id, ct).ConfigureAwait(false) is { } devolucion ? Resultado.Ok(await CompletarAsync(devolucion, ct).ConfigureAwait(false)) : Resultado.Fallo<DevolucionCompraDto>(NoExiste);

    internal async Task<DevolucionCompraDto> CompletarAsync(DevolucionCompra devolucion, CancellationToken ct)
    {
        var dto = DevolucionCompraDto.De(devolucion);
        var albaranes = new List<DocumentoDeDevolucion>();
        foreach (var a in dto.Albaranes)
        {
            albaranes.Add(await ConEstadoAsync(devolucion.EmpresaId, a, ct).ConfigureAwait(false));
        }

        var reposiciones = new List<DocumentoDeDevolucion>();
        foreach (var r in dto.Reposiciones)
        {
            reposiciones.Add(await ConEstadoAsync(devolucion.EmpresaId, r, ct).ConfigureAwait(false));
        }

        var abonos = new List<DocumentoDeDevolucion>();
        foreach (var a in dto.Abonos)
        {
            abonos.Add(await _gastos.ObtenerAsync(a.Id, ct).ConfigureAwait(false) is { } factura ? a with { Estado = factura.Estado, Referencia = factura.NumeroFacturaProveedor, Fecha = factura.Fecha } : a);
        }

        return dto with
        {
            Albaranes = albaranes, Reposiciones = reposiciones, Abonos = abonos, Idioma = (await _cabeceras.ProveedorAsync(devolucion.ProveedorId, ct).ConfigureAwait(false))?.Idioma,
        };
    }

    private async Task<DocumentoDeDevolucion> ConEstadoAsync(Guid empresaId, DocumentoDeDevolucion documento, CancellationToken ct) =>
        await _albaranes.ObtenerAsync(empresaId, documento.Id, ct).ConfigureAwait(false) is { } a ? documento with { Estado = a.Estado.ToString(), Referencia = a.Referencia, Fecha = a.Fecha } : documento;
}

/// <summary>Crea, cambia, envía, cierra y anula las devoluciones a proveedor.</summary>
public sealed class GestionDevolucionesCompra
{
    private readonly IRepositorioDevolucionesCompra _devoluciones;
    private readonly PreparacionDevolucionCompra _preparacion;
    private readonly DevueltoDeAlbaranes _devuelto;
    private readonly ISalidaInventarioCompras _inventario;
    private readonly AlmacenDeAlbaranesCompra _almacen;
    private readonly ContabilidadAlbaranesCompra _contabilidad;
    private readonly CabecerasDePedido _cabeceras;
    private readonly IControlBloqueoDocumentos _periodos;
    private readonly IResolverSerie _series;
    private readonly ObtenerDevolucionCompra _obtener;
    private readonly IUnidadDeTrabajoCompras _unidad;
    private readonly IReloj _reloj;

    public GestionDevolucionesCompra(IRepositorioDevolucionesCompra devoluciones, PreparacionDevolucionCompra preparacion, DevueltoDeAlbaranes devuelto, ISalidaInventarioCompras inventario, AlmacenDeAlbaranesCompra almacen,
        ContabilidadAlbaranesCompra contabilidad, CabecerasDePedido cabeceras, IControlBloqueoDocumentos periodos, IResolverSerie series, ObtenerDevolucionCompra obtener, IUnidadDeTrabajoCompras unidad, IReloj reloj)
    {
        _devoluciones = devoluciones;
        _preparacion = preparacion;
        _devuelto = devuelto;
        _inventario = inventario;
        _almacen = almacen;
        _contabilidad = contabilidad;
        _cabeceras = cabeceras;
        _periodos = periodos;
        _series = series;
        _obtener = obtener;
        _unidad = unidad;
        _reloj = reloj;
    }

    public async Task<Resultado<DevolucionCompraDto>> CrearAsync(Guid empresaId, DevolucionCompraComando c, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(c);

        // Antes de leer los albaranes: lo mismo no se puede devolver dos veces a la vez.
        await _unidad.BloquearAsync(Turnos.Compras(empresaId), ct).ConfigureAwait(false);
        var fecha = c.Fecha ?? _reloj.Hoy;
        if (await PeriodoAsync(empresaId, fecha, ct).ConfigureAwait(false) is { } cerrado)
        {
            return No(cerrado);
        }

        var preparada = await _preparacion.PrepararAsync(empresaId, c.ProveedorId, fecha, c.Lineas ?? [], null, ct).ConfigureAwait(false);
        if (preparada.EsFallo)
        {
            return No(preparada.Error);
        }

        var cabecera = await CabeceraAsync(c, null, ct).ConfigureAwait(false);
        if (cabecera.EsFallo)
        {
            return No(cabecera.Error);
        }

        var (lineas, proveedor, moneda) = preparada.Valor;
        var serie = await _series.ParaAsync(empresaId, TipoDocumento.DevolucionCompra, fecha.Year, c.Serie, proveedor.Id, null, ct).ConfigureAwait(false);
        if (serie.EsFallo)
        {
            return No(serie.Error);
        }

        var numero = await _devoluciones.SiguienteNumeroAsync(empresaId, serie.Valor, ct).ConfigureAwait(false);
        var creada = DevolucionCompra.Crear(empresaId, proveedor, fecha, serie.Valor.PrefijoONulo, numero, moneda, c.Compensacion, lineas, _reloj);
        if (creada.EsFallo)
        {
            return No(creada.Error);
        }

        var devolucion = creada.Valor;
        if (devolucion.EstablecerCabecera(cabecera.Valor) is { EsFallo: true } noVale)
        {
            return No(noVale.Error);
        }

        _devoluciones.Agregar(devolucion);
        if (c.Enviar)
        {
            return await EnviarAsync(devolucion, devolucion.Fecha, ct).ConfigureAwait(false);
        }

        await _unidad.GuardarCambiosAsync(ct).ConfigureAwait(false);
        return Resultado.Ok(await _obtener.CompletarAsync(devolucion, ct).ConfigureAwait(false));
    }

    /// <param name="c">La devolución entera, como ha de quedar.</param>
    public async Task<Resultado<DevolucionCompraDto>> ModificarAsync(Guid empresaId, Guid id, DevolucionCompraComando c, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(c);
        await _unidad.BloquearAsync(Turnos.Compras(empresaId), ct).ConfigureAwait(false);
        if (await _devoluciones.ObtenerAsync(empresaId, id, ct).ConfigureAwait(false) is not { } devolucion)
        {
            return No(ObtenerDevolucionCompra.NoExiste);
        }

        var fecha = c.Fecha ?? devolucion.Fecha;
        var cambiaLaMercancia = c.Lineas is not null || fecha != devolucion.Fecha;
        if (cambiaLaMercancia && (await PeriodoAsync(devolucion, "sus líneas y su fecha no se pueden modificar", ct).ConfigureAwait(false) ?? await PeriodoAsync(empresaId, fecha, ct).ConfigureAwait(false)) is { } cerrado)
        {
            return No(cerrado);
        }

        if (devolucion.CambiarFecha(fecha) is { EsFallo: true } otroDia)
        {
            return No(otroDia.Error);
        }

        if (c.Lineas is { } pedidas)
        {
            // Primero, si se puede: es más útil saber que ya ha salido que lo que está mal en sus líneas.
            if (devolucion.CambiarLineas(devolucion.Lineas.Select(DatosDe).ToList()) is { EsFallo: true } yaSalio)
            {
                return No(yaSalio.Error);
            }

            var preparada = await _preparacion.PrepararAsync(empresaId, devolucion.ProveedorId, fecha, pedidas, devolucion, ct).ConfigureAwait(false);
            if (preparada.EsFallo)
            {
                return No(preparada.Error);
            }

            if (!DivisasConocidas.EsLaMisma(preparada.Valor.Moneda.Divisa, devolucion.Divisa))
            {
                return No(Error.Validacion("devolucion_compra.varias_divisas", $"La devolución {devolucion.NumeroCompleto} está en {devolucion.Divisa}: la mercancía recibida en otra divisa requiere otra devolución."));
            }

            if (devolucion.CambiarLineas(preparada.Valor.Lineas) is { EsFallo: true } noValen)
            {
                return No(noValen.Error);
            }
        }

        var cabecera = await CabeceraAsync(c, devolucion, ct).ConfigureAwait(false);
        if (cabecera.EsFallo)
        {
            return No(cabecera.Error);
        }

        if (devolucion.EstablecerCabecera(cabecera.Valor) is { EsFallo: true } noVale)
        {
            return No(noVale.Error);
        }

        // La compensación tiene su propia acción en cuanto la mercancía ha salido.
        if (devolucion.Estado is EstadoDevolucionCompra.Preparada && devolucion.CambiarCompensacion(c.Compensacion) is { EsFallo: true } noSePuede)
        {
            return No(noSePuede.Error);
        }

        if (c.Enviar && devolucion.Estado is EstadoDevolucionCompra.Preparada)
        {
            return await EnviarAsync(devolucion, devolucion.Fecha, ct).ConfigureAwait(false);
        }

        await _unidad.GuardarCambiosAsync(ct).ConfigureAwait(false);
        return Resultado.Ok(await _obtener.CompletarAsync(devolucion, ct).ConfigureAwait(false));
    }

    /// <summary>La mercancía sale del almacén. Lo que el proveedor no había facturado deja de estar pendiente de facturar.</summary>
    public async Task<Resultado<DevolucionCompraDto>> EnviarAsync(Guid empresaId, Guid id, DateOnly? fecha, CancellationToken ct = default)
    {
        await _unidad.BloquearAsync(Turnos.Compras(empresaId), ct).ConfigureAwait(false);
        return await _devoluciones.ObtenerAsync(empresaId, id, ct).ConfigureAwait(false) is { } devolucion ? await EnviarAsync(devolucion, fecha, ct).ConfigureAwait(false) : No(ObtenerDevolucionCompra.NoExiste);
    }

    private async Task<Resultado<DevolucionCompraDto>> EnviarAsync(DevolucionCompra devolucion, DateOnly? fecha, CancellationToken ct)
    {
        var dia = fecha ?? (_reloj.Hoy > devolucion.Fecha ? _reloj.Hoy : devolucion.Fecha);
        if (await PeriodoAsync(devolucion.EmpresaId, dia, ct).ConfigureAwait(false) is { } cerrado)
        {
            return No(cerrado);
        }

        var albaranes = await _devuelto.AlbaranesDeAsync(devolucion, ct).ConfigureAwait(false);
        if (devolucion.Enviar(dia) is { EsFallo: true } no)
        {
            return No(no.Error);
        }

        return await CambiarAsync(devolucion, albaranes, async () =>
        {
            var salida = await _inventario.SacarAsync(devolucion, DevueltoDeAlbaranes.Costes(devolucion, albaranes), ct).ConfigureAwait(false);
            return salida.EsFallo ? salida.Error : null;
        }, ct).ConfigureAwait(false);
    }

    /// <summary>Al final no se devuelve: lo que hubiera salido vuelve al almacén y a estar pendiente de facturar.</summary>
    public async Task<Resultado<DevolucionCompraDto>> AnularAsync(Guid empresaId, Guid id, string? motivo, CancellationToken ct = default)
    {
        await _unidad.BloquearAsync(Turnos.Compras(empresaId), ct).ConfigureAwait(false);
        if (await _devoluciones.ObtenerAsync(empresaId, id, ct).ConfigureAwait(false) is not { } devolucion)
        {
            return No(ObtenerDevolucionCompra.NoExiste);
        }

        var habiaSalido = devolucion.HaSalido;
        if (devolucion.Estado is not EstadoDevolucionCompra.Anulada && await PeriodoAsync(devolucion, "no se puede anular", ct).ConfigureAwait(false) is { } cerrado)
        {
            return No(cerrado);
        }

        var albaranes = await _devuelto.AlbaranesDeAsync(devolucion, ct).ConfigureAwait(false);
        if (devolucion.Anular(motivo, _reloj.AhoraUtc) is { EsFallo: true } no)
        {
            return No(no.Error);
        }

        return await CambiarAsync(devolucion, habiaSalido ? albaranes : [], async () =>
        {
            if (habiaSalido)
            {
                await _inventario.DeshacerAsync(devolucion, ct).ConfigureAwait(false);
            }

            return null;
        }, ct).ConfigureAwait(false);
    }

    /// <summary>Cambia lo que se le pide al proveedor: que lo abone o que lo reponga.</summary>
    public async Task<Resultado<DevolucionCompraDto>> CambiarCompensacionAsync(Guid empresaId, Guid id, CompensacionDevolucion compensacion, CancellationToken ct = default)
    {
        await _unidad.BloquearAsync(Turnos.Compras(empresaId), ct).ConfigureAwait(false);
        if (await _devoluciones.ObtenerAsync(empresaId, id, ct).ConfigureAwait(false) is not { } devolucion)
        {
            return No(ObtenerDevolucionCompra.NoExiste);
        }

        var albaranes = devolucion.HaSalido ? await _devuelto.AlbaranesDeAsync(devolucion, ct).ConfigureAwait(false) : [];
        return devolucion.CambiarCompensacion(compensacion) is { EsFallo: true } no ? No(no.Error)
            : await CambiarAsync(devolucion, albaranes, () => Task.FromResult<Error?>(null), ct).ConfigureAwait(false);
    }

    /// <summary>Se da por cerrada sin que el proveedor compense lo que falta.</summary>
    public Task<Resultado<DevolucionCompraDto>> CerrarAsync(Guid empresaId, Guid id, string? motivo, CancellationToken ct = default) => ConUnaAsync(empresaId, id, d => d.Cerrar(motivo, _reloj.AhoraUtc), ct);

    public Task<Resultado<DevolucionCompraDto>> ReabrirAsync(Guid empresaId, Guid id, CancellationToken ct = default) => ConUnaAsync(empresaId, id, d => d.Reabrir(), ct);

    private async Task<Resultado<DevolucionCompraDto>> ConUnaAsync(Guid empresaId, Guid id, Func<DevolucionCompra, Resultado> cambio, CancellationToken ct)
    {
        await _unidad.BloquearAsync(Turnos.Compras(empresaId), ct).ConfigureAwait(false);
        if (await _devoluciones.ObtenerAsync(empresaId, id, ct).ConfigureAwait(false) is not { } devolucion)
        {
            return No(ObtenerDevolucionCompra.NoExiste);
        }

        if (cambio(devolucion) is { EsFallo: true } no)
        {
            return No(no.Error);
        }

        await _unidad.GuardarCambiosAsync(ct).ConfigureAwait(false);
        return Resultado.Ok(await _obtener.CompletarAsync(devolucion, ct).ConfigureAwait(false));
    }

    /// <summary>Lleva a sus albaranes lo que cambia en una devolución, mueve la mercancía y lo guarda todo.</summary>
    /// <param name="almacen">Lo que hay que hacer en el almacén, antes de guardar nada. Si falla, no cambia nada.</param>
    private async Task<Resultado<DevolucionCompraDto>> CambiarAsync(DevolucionCompra devolucion, IReadOnlyList<AlbaranCompra> albaranes, Func<Task<Error?>> almacen, CancellationToken ct)
    {
        var antes = DevueltoDeAlbaranes.QueSeContabiliza(albaranes);
        foreach (var albaran in albaranes)
        {
            await _devuelto.PonerAlDiaAsync(albaran, devolucion, ct).ConfigureAwait(false);
        }

        if (await almacen().ConfigureAwait(false) is { } noSePuede)
        {
            return No(noSePuede);
        }

        // La mercancía ya se ha movido: lo demás tiene que quedar guardado aunque quien lo pidió haya dejado de esperar.
        var anteriores = await _devuelto.RenovarAsync(albaranes, antes, CancellationToken.None).ConfigureAwait(false);
        await _unidad.GuardarCambiosAsync(CancellationToken.None).ConfigureAwait(false);
        if (anteriores.Count > 0)
        {
            await _contabilidad.DespacharAsync(devolucion.EmpresaId, anteriores, CancellationToken.None).ConfigureAwait(false);
        }

        // Lo que trajeron las facturas se reparte entre lo que se queda.
        foreach (var albaran in albaranes.Where(a => a.AjustesDeCoste.Count > 0))
        {
            await _almacen.CorregirCostesAsync(albaran, CancellationToken.None).ConfigureAwait(false);
        }

        return Resultado.Ok(await _obtener.CompletarAsync(devolucion, CancellationToken.None).ConfigureAwait(false));
    }

    private async Task<Resultado<CabeceraDevolucionCompra>> CabeceraAsync(DevolucionCompraComando c, DevolucionCompra? actual, CancellationToken ct)
    {
        var almacen = await _cabeceras.AlmacenAsync(c.AlmacenId, new DeMaestro(actual?.AlmacenId, actual?.AlmacenNombre), ct).ConfigureAwait(false);
        var transportista = almacen.EsFallo ? almacen : await _cabeceras.TransportistaAsync(c.TransportistaId, new DeMaestro(actual?.TransportistaId, actual?.TransportistaNombre), "devolución", ct).ConfigureAwait(false);
        return transportista.EsFallo ? Resultado.Fallo<CabeceraDevolucionCompra>(transportista.Error)
            : Resultado.Ok(new CabeceraDevolucionCompra(c.Causa, c.Explicacion, c.Autorizacion, c.Referencia, almacen.Valor.Id, almacen.Valor.Nombre, transportista.Valor.Id, transportista.Valor.Nombre, c.Portes, c.Matricula, c.Bultos,
                c.PesoKg, c.Observaciones, c.NotasInternas));
    }

    private static DatosLineaDevolucion DatosDe(LineaDevolucionCompra l) => new(DevolucionCompra.DatosDe(l) with { LineaId = null, NuevoId = l.Id },
        l is { AlbaranId: { } albaran, LineaAlbaranId: { } linea } ? new OrigenDeDevolucion(albaran, linea, l.AlbaranNumero!, l.AlbaranFecha!.Value, l.AlbaranReferencia) : null)
    {
        Lotes = l.Lotes, SinValorar = l.SinValorar, Causa = l.Causa,
    };

    private Task<Error?> PeriodoAsync(Guid empresaId, DateOnly fecha, CancellationToken ct) => _periodos.NoAdmiteAsync(empresaId, TipoDocumento.DevolucionCompra, fecha, "devolucion_compra", ct);

    private Task<Error?> PeriodoAsync(DevolucionCompra d, string queHacer, CancellationToken ct) =>
        _periodos.NoDejaTocarAsync(d.EmpresaId, TipoDocumento.DevolucionCompra, d.FechaSalida ?? d.Fecha, "devolucion_compra", $"La devolución {d.NumeroCompleto}", queHacer, ct);

    private static Resultado<DevolucionCompraDto> No(Error error) => Resultado.Fallo<DevolucionCompraDto>(error);
}
