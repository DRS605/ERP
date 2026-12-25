using AlxorCore.Catalogo.Aplicacion;
using AlxorCore.Facturacion.Dominio;
using AlxorCore.Nucleo.Aplicacion;
using AlxorCore.Nucleo.Comun;
using AlxorCore.Nucleo.Resultados;
using AlxorCore.Nucleo.Tiempo;
using AlxorCore.Organizacion.Aplicacion.Puertos;
using AlxorCore.Organizacion.Dominio;
using AlxorCore.Terceros.Aplicacion;
using AlxorCore.Terceros.Dominio;

namespace AlxorCore.Facturacion.Aplicacion;

/// <summary>Un presupuesto como ha de quedar.</summary>
/// <param name="Lineas">Su precio, sin los cargos y abonos del presupuesto que van dentro de él.</param>
/// <param name="DiasValidez">Cuántos días vale desde su fecha, si no se dice hasta cuándo.</param>
/// <param name="Cargos">Null al cambiarlo = los que tiene.</param>
/// <param name="OmitirCargosDefecto">Al crearlo: sin los que la empresa mete siempre en el precio o en el coste.</param>
/// <param name="Fecha">Null = hoy al crearlo; al cambiarlo, la que tiene.</param>
/// <param name="Validez">Hasta qué día vale. Null = lo que digan los días o, sin ellos, los de siempre en la empresa; al cambiarlo, hasta el que valía.</param>
/// <param name="FacturarAId">A quién se facturaría. Null = a quien diga la ficha del cliente al crearlo; al cambiarlo, a quien se iba a facturar. Vacío = al que lo recibe.</param>
/// <param name="Cabecera">Lo que se deja sin decir en ella queda sin decir. Null = la habitual del cliente al crearlo; al cambiarlo, la que tiene. Los nombres los pone el programa.</param>
/// <param name="Divisa">En qué moneda van los precios, con su código ISO 4217. Null = la que tiene o, en uno nuevo, la del cliente al que se factura. Si cambia, lo que no se escriba de nuevo se pasa a la nueva.</param>
/// <param name="Cambio">Las unidades que se dan por un euro, si se ha acordado con el cliente. Null = el que tiene o, si no se había acordado y cambia de día, el de ese día; cero = el del día.</param>
public sealed record DatosPresupuesto(Guid ClienteId, IReadOnlyList<LineaComando> Lineas, int? DiasValidez = null, IReadOnlyList<CargoComando>? Cargos = null, bool OmitirCargosDefecto = false,
    DateOnly? Fecha = null, DateOnly? Validez = null, CabeceraPresupuesto? Cabecera = null, Guid? FacturarAId = null, string? Divisa = null, decimal? Cambio = null)
{
    /// <summary>El prefijo de la serie con la que se numera al crearlo. Null = la del cliente, la del centro o la general de la empresa. Al cambiarlo no se mira: su número es el que es.</summary>
    public string? Serie { get; init; }
}

/// <summary>Con qué se empieza un presupuesto de un cliente.</summary>
/// <param name="DiasValidez">Los que valen los presupuestos de la empresa si no se dice otra cosa.</param>
/// <param name="Abiertos">Los que tiene sin contestar, los últimos primero: para no repetir uno que ya está.</param>
public sealed record ParaPresupuestoDto(PropuestaCabecera Propuesta, int DiasValidez, IReadOnlyList<PresupuestoResumen> Abiertos);

/// <summary>Hacer un presupuesto, cambiarlo mientras es un borrador y hacer otra versión cuando el cliente ya lo tiene.</summary>
public sealed class EdicionPresupuestos
{
    private readonly IConsultaClientes _clientes;
    private readonly IConsultaProductos _productos;
    private readonly IConsultaEmpresas _empresas;
    private readonly IAjustes _ajustes;
    private readonly IRepositorioPresupuestos _presupuestos;
    private readonly IConsultaPresupuestos _consulta;
    private readonly IRepositorioAlbaranesVenta _albaranes;
    private readonly IUnidadDeTrabajoFacturacion _unidad;
    private readonly IResolverSerie _series;
    private readonly IConsultaAlmacenes _almacenes;
    private readonly LineasDeVenta _lineasDeVenta;
    private readonly IIvaPorClase _ivaPorClase;
    private readonly ControlBloqueosTercero _bloqueos;
    private readonly PagadoresDeVenta _pagadores;
    private readonly MonedasDeVenta _monedas;
    private readonly CargosDeVenta _cargos;
    private readonly CabecerasDeVenta _cabeceras;
    private readonly ImputacionCentros _centros;
    private readonly TotalesDeVenta _totales;
    private readonly IReloj _reloj;

    public EdicionPresupuestos(IConsultaClientes clientes, IConsultaProductos productos, IConsultaEmpresas empresas, IAjustes ajustes, IRepositorioPresupuestos presupuestos, IConsultaPresupuestos consulta,
        IRepositorioAlbaranesVenta albaranes, IUnidadDeTrabajoFacturacion unidad, IResolverSerie series, IConsultaAlmacenes almacenes, LineasDeVenta lineasDeVenta, IIvaPorClase ivaPorClase,
        ControlBloqueosTercero bloqueos, PagadoresDeVenta pagadores, MonedasDeVenta monedas, CargosDeVenta cargos, CabecerasDeVenta cabeceras, ImputacionCentros centros, TotalesDeVenta totales, IReloj reloj)
    {
        _clientes = clientes;
        _productos = productos;
        _empresas = empresas;
        _ajustes = ajustes;
        _presupuestos = presupuestos;
        _consulta = consulta;
        _albaranes = albaranes;
        _unidad = unidad;
        _series = series;
        _almacenes = almacenes;
        _lineasDeVenta = lineasDeVenta;
        _ivaPorClase = ivaPorClase;
        _bloqueos = bloqueos;
        _pagadores = pagadores;
        _monedas = monedas;
        _cargos = cargos;
        _cabeceras = cabeceras;
        _centros = centros;
        _totales = totales;
        _reloj = reloj;
    }

    public async Task<Resultado<ParaPresupuestoDto>> EmpezarAsync(Guid empresaId, Guid clienteId, CancellationToken ct = default)
    {
        if (await _clientes.ObtenerAsync(clienteId, ct).ConfigureAwait(false) is not { } cliente)
        {
            return Resultado.Fallo<ParaPresupuestoDto>(NoExisteElCliente());
        }

        var abiertos = await _consulta.BuscarAsync(empresaId, new FiltroPresupuestos(ClienteId: clienteId, Situacion: PresupuestosBuscados.Abiertos), ct).ConfigureAwait(false);
        return Resultado.Ok(new ParaPresupuestoDto(await _cabeceras.DelClienteAsync(empresaId, cliente, ct).ConfigureAwait(false), await DiasValidezAsync(empresaId, ct).ConfigureAwait(false),
            abiertos.Presupuestos));
    }

    public async Task<Resultado<PresupuestoDto>> CrearAsync(Guid empresaId, DatosPresupuesto datos, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(datos);
        var fecha = datos.Fecha ?? _reloj.Hoy;
        var preparado = await PrepararAsync(empresaId, datos, null, fecha, ct).ConfigureAwait(false);
        if (preparado.EsFallo)
        {
            return No(preparado.Error);
        }

        var p = preparado.Valor;
        var validez = datos.Validez ?? fecha.AddDays(Math.Max(0, datos.DiasValidez ?? await DiasValidezAsync(empresaId, ct).ConfigureAwait(false)));
        var serie = await _series.ParaAsync(empresaId, TipoDocumento.Presupuesto, fecha.Year, datos.Serie, p.Cliente.Id, p.Cabecera.CentroCosteId, ct).ConfigureAwait(false);
        if (serie.EsFallo)
        {
            return No(serie.Error);
        }

        var numero = await _presupuestos.SiguienteNumeroAsync(empresaId, serie.Valor, ct).ConfigureAwait(false);
        var presupuesto = Presupuesto.Crear(empresaId, serie.Valor.Prefijo, numero, p.Cliente.Id, p.Cliente.Nombre, fecha, validez, p.Lineas.Lineas, _reloj, p.Lineas.Cargos);
        if (presupuesto.EsFallo)
        {
            return No(presupuesto.Error);
        }

        presupuesto.Valor.EstablecerCabecera(p.Cabecera);
        presupuesto.Valor.EstablecerFacturarA(p.Pagador.Id, p.Pagador.Nombre);
        presupuesto.Valor.EstablecerMoneda(p.Moneda);
        await SumarAsync(presupuesto.Valor, ct).ConfigureAwait(false);
        _presupuestos.Agregar(presupuesto.Valor);
        await _unidad.GuardarCambiosAsync(ct).ConfigureAwait(false);
        return Resultado.Ok(PresupuestoDto.Desde(presupuesto.Valor, _reloj.Hoy));
    }

    public async Task<Resultado<PresupuestoDto>> ModificarAsync(Guid empresaId, Guid id, DatosPresupuesto datos, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(datos);

        // Que nadie lo esté mandando, entregando ni aceptando a la vez.
        await _albaranes.BloquearAsync(empresaId, ct).ConfigureAwait(false);
        if (await _presupuestos.ObtenerPorIdAsync(id, ct).ConfigureAwait(false) is not { } presupuesto)
        {
            return No(DecidirPresupuesto.NoExiste());
        }

        if (presupuesto.PuedeCambiarse() is { EsFallo: true } cerrado)
        {
            return No(cerrado.Error);
        }

        var fecha = datos.Fecha ?? presupuesto.Fecha;
        var preparado = await PrepararAsync(empresaId, datos, presupuesto, fecha, ct).ConfigureAwait(false);
        if (preparado.EsFallo)
        {
            return No(preparado.Error);
        }

        var p = preparado.Valor;
        var validez = datos.Validez ?? (datos.DiasValidez is { } dias ? fecha.AddDays(Math.Max(0, dias)) : presupuesto.Validez);
        if (presupuesto.Actualizar(p.Cliente.Id, p.Cliente.Nombre, fecha, validez, p.Lineas.Lineas, p.Lineas.Cargos) is { EsFallo: true } no)
        {
            return No(no.Error);
        }

        presupuesto.EstablecerCabecera(p.Cabecera);
        presupuesto.EstablecerFacturarA(p.Pagador.Id, p.Pagador.Nombre);
        presupuesto.EstablecerMoneda(p.Moneda);
        await SumarAsync(presupuesto, ct).ConfigureAwait(false);
        await _unidad.GuardarCambiosAsync(ct).ConfigureAwait(false);
        return Resultado.Ok(PresupuestoDto.Desde(presupuesto, _reloj.Hoy));
    }

    /// <summary>Otra oferta de lo mismo, para cambiarla, con los días de validez que tenía la anterior a contar desde hoy.</summary>
    public async Task<Resultado<PresupuestoDto>> NuevaVersionAsync(Guid empresaId, Guid id, CancellationToken ct = default)
    {
        await _albaranes.BloquearAsync(empresaId, ct).ConfigureAwait(false);
        if (await _presupuestos.ObtenerPorIdAsync(id, ct).ConfigureAwait(false) is not { } presupuesto)
        {
            return No(DecidirPresupuesto.NoExiste());
        }

        var hoy = _reloj.Hoy;
        await _cabeceras.CompletarAsync(presupuesto, ct).ConfigureAwait(false);
        var ultima = (await _presupuestos.ListarVersionesAsync(empresaId, presupuesto.OriginalId ?? presupuesto.Id, ct).ConfigureAwait(false)).Max(v => v.Version);
        var nueva = presupuesto.NuevaVersion(ultima + 1, hoy, hoy.AddDays(presupuesto.Validez.DayNumber - presupuesto.Fecha.DayNumber), _reloj);
        if (nueva.EsFallo)
        {
            return No(nueva.Error);
        }

        _presupuestos.Agregar(nueva.Valor);
        await _unidad.GuardarCambiosAsync(ct).ConfigureAwait(false);
        return Resultado.Ok(PresupuestoDto.Desde(nueva.Valor, hoy));
    }

    /// <summary>La cabecera que le toca a un cliente por su ficha. Cómo paga no se apunta: si no se dice, se le cobra como diga su ficha ese día.</summary>
    internal static CabeceraPresupuesto DeSuFicha(PropuestaCabecera p) => new()
    {
        ComercialId = p.ComercialId,
        ComercialNombre = p.ComercialNombre,
        TransportistaId = p.TransportistaId,
        TransportistaNombre = p.TransportistaNombre,
        Incoterm = p.Incoterm,
        Portes = p.Portes,
        Observaciones = p.Observaciones,
    };

    private sealed record Preparado(ClienteDto Cliente, Pagador Pagador, MonedaDocumento Moneda, CabeceraPresupuesto Cabecera, LineasConCargos Lineas);

    /// <summary>Lo que se comprueba y se resuelve igual al hacerlo y al cambiarlo: el cliente, la cabecera, las líneas y sus cargos y abonos.</summary>
    /// <param name="actual">El que se cambia. Null si es nuevo.</param>
    private async Task<Resultado<Preparado>> PrepararAsync(Guid empresaId, DatosPresupuesto datos, Presupuesto? actual, DateOnly fecha, CancellationToken ct)
    {
        if (await _clientes.ObtenerAsync(datos.ClienteId, ct).ConfigureAwait(false) is not { } cliente)
        {
            return Resultado.Fallo<Preparado>(NoExisteElCliente());
        }

        var esSuyo = actual?.ClienteId == cliente.Id;
        if (!cliente.Activo && !esSuyo)
        {
            return Resultado.Fallo<Preparado>(TerceroDeBaja.Cliente(cliente.Nombre));
        }

        if (await _bloqueos.ClienteAsync(cliente, ProcesoBloqueado.Presupuestos, null, ct).ConfigureAwait(false) is { } bloqueo)
        {
            return Resultado.Fallo<Preparado>(bloqueo);
        }

        var aQuien = await _pagadores.ResolverAsync(DocumentoConCabecera.Presupuesto, cliente.Id, cliente, datos.FacturarAId, esSuyo ? [actual!] : [], ct).ConfigureAwait(false);
        if (aQuien.EsFallo)
        {
            return Resultado.Fallo<Preparado>(aQuien.Error);
        }

        var pagador = aQuien.Valor;
        if (await _pagadores.NoValidoAsync(pagador, cliente, cliente.Nombre, ProcesoBloqueado.Presupuestos, null, soloLoPedido: esSuyo && actual!.PagadorId == pagador.Id, ct).ConfigureAwait(false) is { } noSeLeFactura)
        {
            return Resultado.Fallo<Preparado>(noSeLeFactura);
        }

        var resuelta = await _monedas.ResolverAsync(DocumentoConCabecera.Presupuesto, empresaId, new MonedaPedida(datos.Divisa, datos.Cambio), pagador.Ficha, fecha, esSuyo ? (actual!.Moneda, actual.Fecha) : null, [], ct)
            .ConfigureAwait(false);
        if (resuelta.EsFallo)
        {
            return Resultado.Fallo<Preparado>(resuelta.Error);
        }

        // Si cambia de moneda, lo que no se escriba de nuevo se pasa a la nueva.
        var moneda = resuelta.Valor;
        var antes = actual?.Moneda ?? moneda;
        var cabecera = await CabeceraAsync(empresaId, cliente, datos.Cabecera, esSuyo ? actual!.Cabecera : null, ct).ConfigureAwait(false);
        if (cabecera.EsFallo)
        {
            return Resultado.Fallo<Preparado>(cabecera.Error);
        }

        // Mismo IVA que tendrá la factura: catálogo de la empresa y régimen de IVA de la ficha del cliente al que se le hará.
        var regimen = pagador.Ficha is null ? Resultado.Ok<IvaResuelto?>(null) : await RegimenIvaVenta.ResolverAsync(empresaId, pagador.Ficha, _ivaPorClase, ct).ConfigureAwait(false);
        if (regimen.EsFallo)
        {
            return Resultado.Fallo<Preparado>(regimen.Error);
        }

        // Si antes se iba a facturar a otro al que no le va igual el IVA, a lo que no se haya puesto a mano se le pone de nuevo.
        var otroIva = actual is not null && (await _pagadores.ConOtroIvaAsync(pagador.Ficha, [actual.PagadorId], ct).ConfigureAwait(false)).Count > 0;

        // Un borrador se sigue construyendo: lo que se le pone ha de poder venderse.
        IReadOnlyList<LineaComando> pedidas = (datos.Lineas ?? []).Select(l => l with { Id = Guid.NewGuid() }).ToList();
        if (otroIva)
        {
            var tenian = actual!.Lineas.Select(l => l.CodigoIva).ToHashSet(StringComparer.OrdinalIgnoreCase);
            pedidas = pedidas.Select(l => l.CodigoIva is { } suyo && tenian.Contains(suyo) ? l with { CodigoIva = null } : l).ToList();
        }

        if (await ArticuloEnDocumento.ComprobarVentaAsync(_productos, pedidas.Select(l => l.ProductoId), ct).ConfigureAwait(false) is { } articulo)
        {
            return Resultado.Fallo<Preparado>(articulo);
        }

        // Lo que ya se le ofreció a ese cliente se mantiene, aunque su tarifa haya cambiado y no deje tocar los precios.
        var ofrecidos = esSuyo ? actual!.Lineas.Where(l => l.ProductoId is not null).Select(l => new PrecioAcordado(l.ProductoId!.Value, moneda.PrecioDesde(l.PrecioSinCargos, antes), l.PorcentajeDescuento)).ToList() : null;
        var lineas = await _lineasDeVenta.ResolverAsync(empresaId, pedidas, _lineasDeVenta.Venta(cliente.Id, fecha, aMano: true, moneda, ofrecidos), regimen.Valor, ct: ct).ConfigureAwait(false);
        if (lineas.EsFallo)
        {
            return Resultado.Fallo<Preparado>(lineas.Error);
        }

        var cargos = datos.Cargos ?? (actual is null ? null : CargosDeVenta.EnLasNuevas(actual.Cargos.Select(c => c.Datos().Pasar(antes, moneda)), actual.Lineas.Select(l => (l.Id, l.ProductoId, l.Descripcion)),
            lineas.Valor.Select(l => (l.Id!.Value, l.ProductoId, l.Descripcion))).ConvertAll(CargoComando.De));
        if (otroIva && cargos is not null)
        {
            cargos = CargosDeVenta.SinIva(cargos, actual!.Cargos.Select(c => c.Datos()).ToList());
        }

        var conCargos = await _cargos.PonerAsync(empresaId, cliente, lineas.Valor, lineas.Valor.ConvertAll(_ => true), cargos, deSiempre: actual is null && !datos.OmitirCargosDefecto, esFactura: false,
            regimen.Valor, moneda, ct).ConfigureAwait(false);
        return conCargos.EsFallo ? Resultado.Fallo<Preparado>(conCargos.Error) : Resultado.Ok(new Preparado(cliente, pagador, moneda, cabecera.Valor, conCargos.Valor));
    }

    /// <param name="actual">La que tiene, si sigue siendo del mismo cliente: lo que ya llevaba se respeta aunque ahora esté de baja.</param>
    private async Task<Resultado<CabeceraPresupuesto>> CabeceraAsync(Guid empresaId, ClienteDto cliente, CabeceraPresupuesto? pedida, CabeceraPresupuesto? actual, CancellationToken ct)
    {
        if (pedida is null)
        {
            return Resultado.Ok(actual ?? DeSuFicha(await _cabeceras.DelClienteAsync(empresaId, cliente, ct).ConfigureAwait(false)));
        }

        var comercial = await _cabeceras.ComercialAsync(DocumentoConCabecera.Presupuesto, pedida.ComercialId, actual?.ComercialId, actual?.ComercialNombre, ct).ConfigureAwait(false);
        var transportista = await _cabeceras.TransportistaAsync(DocumentoConCabecera.Presupuesto, pedida.TransportistaId, actual?.TransportistaId, actual?.TransportistaNombre, ct).ConfigureAwait(false);
        var formaPago = await _cabeceras.FormaPagoAsync(pedida.FormaPagoId, actual?.FormaPagoId, actual?.FormaPagoNombre, ct).ConfigureAwait(false);
        if (comercial.EsFallo || transportista.EsFallo || formaPago.EsFallo)
        {
            return Resultado.Fallo<CabeceraPresupuesto>(comercial.EsFallo ? comercial.Error : transportista.EsFallo ? transportista.Error : formaPago.Error);
        }

        if (await _centros.ComprobarAsync(empresaId, pedida.CentroCosteId, actual?.CentroCosteId, ct).ConfigureAwait(false) is { } centroNoValido)
        {
            return Resultado.Fallo<CabeceraPresupuesto>(centroNoValido);
        }

        var almacen = pedida.AlmacenId is not { } elegido || elegido == Guid.Empty ? Resultado.Ok(string.Empty)
            : elegido == actual?.AlmacenId ? Resultado.Ok(actual.AlmacenNombre ?? string.Empty)
            : await _almacenes.ParaServirAsync(elegido, ct).ConfigureAwait(false);
        return almacen.EsFallo ? Resultado.Fallo<CabeceraPresupuesto>(almacen.Error)
            : Resultado.Ok(pedida with
            {
                ComercialId = comercial.Valor.Id,
                ComercialNombre = comercial.Valor.Nombre,
                TransportistaId = transportista.Valor.Id,
                TransportistaNombre = transportista.Valor.Nombre,
                FormaPagoId = formaPago.Valor.Id,
                FormaPagoNombre = formaPago.Valor.Nombre,
                AlmacenNombre = almacen.Valor,
            });
    }

    /// <summary>Lo que suma con su IVA y su recargo de equivalencia, igual que sumará la factura.</summary>
    private async Task SumarAsync(Presupuesto presupuesto, CancellationToken ct) =>
        presupuesto.EstablecerImpuestos((await _totales.CalcularAsync(presupuesto.EmpresaId, PresupuestoDto.Desde(presupuesto, _reloj.Hoy), ct).ConfigureAwait(false)).Desglose);

    private async Task<int> DiasValidezAsync(Guid empresaId, CancellationToken ct)
    {
        var empresa = await _empresas.ObtenerAsync(empresaId, ct).ConfigureAwait(false);
        return Math.Max(0, await _ajustes.ObtenerEnteroAsync(empresa?.GrupoId ?? Guid.Empty, empresaId, CatalogoAjustes.VentasDiasValidezPresupuesto, ct).ConfigureAwait(false));
    }

    private static Error NoExisteElCliente() => Error.NoEncontrado("cliente.no_encontrado", "El cliente no existe.");

    private static Resultado<PresupuestoDto> No(Error error) => Resultado.Fallo<PresupuestoDto>(error);
}
