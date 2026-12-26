using AlxorCore.Compras.Dominio;
using AlxorCore.Nucleo.Aplicacion;
using AlxorCore.Nucleo.Comun;
using AlxorCore.Nucleo.Multiempresa;
using AlxorCore.Nucleo.Resultados;
using AlxorCore.Nucleo.Tiempo;
using AlxorCore.Organizacion.Aplicacion.Puertos;
using AlxorCore.Organizacion.Dominio;
using AlxorCore.Terceros.Aplicacion;
using AlxorCore.Terceros.Dominio;

namespace AlxorCore.Compras.Aplicacion;

/// <summary>Lo que un albarán cambia en los pedidos de los que trae mercancía.</summary>
internal static class PedidosDeAlbaranCompra
{
    /// <summary>
    /// Anota en los pedidos lo que se recibe. Lo que ya estuviera en una factura anterior a la mercancía queda apuntado para el albarán, línea a línea y en el orden en que vienen.
    /// </summary>
    /// <returns>Por cada línea, los gastos que ya la llevaban.</returns>
    public static Resultado<IReadOnlyList<IReadOnlyList<(Guid GastoId, decimal Cantidad)>>> Recibir(IReadOnlyList<PedidoCompra> pedidos, IReadOnlyList<(Guid? LineaPedidoId, decimal Cantidad)> lineas, decimal exceso)
    {
        var anticipado = lineas.Select(_ => (IReadOnlyList<(Guid GastoId, decimal Cantidad)>)[]).ToArray();
        foreach (var pedido in pedidos)
        {
            var suyas = lineas.Select((l, i) => (l.LineaPedidoId, l.Cantidad, Puesto: i)).Where(l => pedido.Lineas.Any(x => x.Id == l.LineaPedidoId)).ToList();
            foreach (var linea in suyas.GroupBy(l => l.LineaPedidoId!.Value))
            {
                Repartir([.. linea.Select(l => (l.Puesto, l.Cantidad))], pedido.FacturadoSinRecibir(linea.Key, linea.Sum(l => l.Cantidad)), anticipado);
            }

            if (pedido.RegistrarRecepcion(suyas.ConvertAll(l => (l.LineaPedidoId!.Value, l.Cantidad)), exceso) is { EsFallo: true } no)
            {
                return Resultado.Fallo<IReadOnlyList<IReadOnlyList<(Guid, decimal)>>>(no.Error);
            }
        }

        return Resultado.Ok<IReadOnlyList<IReadOnlyList<(Guid GastoId, decimal Cantidad)>>>(anticipado);
    }

    private static void Repartir(List<(int Puesto, decimal Cantidad)> lineas, IReadOnlyList<(Guid GastoId, decimal Cantidad)> facturado, IReadOnlyList<(Guid GastoId, decimal Cantidad)>[] anticipado)
    {
        var quedan = new Queue<(Guid GastoId, decimal Cantidad)>(facturado);
        foreach (var (puesto, cantidad) in lineas)
        {
            var suyo = new List<(Guid GastoId, decimal Cantidad)>();
            var falta = cantidad;
            while (falta > 0m && quedan.TryDequeue(out var de))
            {
                var toma = Math.Min(falta, de.Cantidad);
                suyo.Add((de.GastoId, toma));
                falta -= toma;
                if (de.Cantidad > toma)
                {
                    quedan = new Queue<(Guid GastoId, decimal Cantidad)>(quedan.Prepend((de.GastoId, de.Cantidad - toma)));
                }
            }

            anticipado[puesto] = suyo;
        }
    }

    public static void Anticipar(AlbaranCompra albaran, IReadOnlyList<DatosLineaAlbaran> lineas, IReadOnlyList<IReadOnlyList<(Guid GastoId, decimal Cantidad)>> anticipado)
    {
        foreach (var (linea, gastos) in lineas.Zip(anticipado))
        {
            foreach (var (gastoId, cantidad) in gastos)
            {
                albaran.AnotarAnticipado(gastoId, linea.Linea.SuId, cantidad);
            }
        }
    }

    public static void DeshacerRecepcion(AlbaranCompra albaran, IEnumerable<PedidoCompra> pedidos)
    {
        foreach (var pedido in pedidos)
        {
            pedido.DeshacerRecepcion(De(albaran, pedido.Id, l => l.Cantidad));
        }
    }

    /// <summary>Hace un cambio en un albarán y lleva a sus pedidos lo que por él deja de esperarse en una factura (se cierra, se devuelve) o vuelve a esperarse.</summary>
    /// <param name="pedidos">Todos los de las líneas que cambian.</param>
    public static T Cambiar<T>(AlbaranCompra albaran, IEnumerable<PedidoCompra> pedidos, Func<T> cambio)
    {
        var antes = albaran.Lineas.ToDictionary(l => l.Id, albaran.NoSeEspera);
        var resultado = cambio();
        foreach (var pedido in pedidos)
        {
            pedido.AnotarSinFactura(De(albaran, pedido.Id, l => albaran.NoSeEspera(l) - antes.GetValueOrDefault(l.Id)));
        }

        return resultado;
    }

    /// <summary>Los pedidos de los que trae mercancía, con seguimiento.</summary>
    public static async Task<IReadOnlyList<PedidoCompra>> LeerAsync(IRepositorioPedidos pedidos, AlbaranCompra a, CancellationToken ct) =>
        a.Lineas.Select(l => l.LineaPedidoId).OfType<Guid>().Distinct().ToList() is { Count: > 0 } lineas ? await pedidos.DeLineasAsync(a.EmpresaId, lineas, ct).ConfigureAwait(false) : [];

    private static List<(Guid LineaId, decimal Cantidad)> De(AlbaranCompra albaran, Guid pedidoId, Func<LineaAlbaran, decimal> cuanto) =>
        albaran.Lineas.Where(l => l.PedidoId == pedidoId && l.LineaPedidoId is not null).Select(l => (l.LineaPedidoId!.Value, cuanto(l))).Where(l => l.Item2 != 0m).ToList();
}

/// <summary>Lo que pasa después de guardar un albarán de compra: entra su mercancía, se asigna a los pedidos de venta que la esperan y se aprenden sus precios.</summary>
public sealed class AlmacenDeAlbaranesCompra
{
    private readonly IEntradaInventarioCompras _inventario;
    private readonly ISalidaInventarioCompras _salidas;
    private readonly IRepositorioDevolucionesCompra _devoluciones;
    private readonly IAsignacionVentas? _asignacion;

    public AlmacenDeAlbaranesCompra(IEntradaInventarioCompras inventario, ISalidaInventarioCompras salidas, IRepositorioDevolucionesCompra devoluciones, IAsignacionVentas? asignacion = null)
    {
        (_salidas, _devoluciones) = (salidas, devoluciones);
        _inventario = inventario;
        _asignacion = asignacion;
    }

    /// <summary>Entra en el almacén la mercancía de un albarán nuevo. Lo que no pueda entrar no impide que entre lo demás.</summary>
    /// <returns>Qué no ha entrado, y por qué.</returns>
    internal async Task<IReadOnlyList<string>> EntrarAsync(AlbaranCompra albaran, CancellationToken ct)
    {
        var avisos = new List<string>();
        var recibidos = new HashSet<Guid>();
        foreach (var (linea, entrada) in Entradas(albaran))
        {
            var entro = await _inventario.RegistrarEntradaAsync(albaran.EmpresaId, albaran.Id, entrada, ct).ConfigureAwait(false);
            if (entro.EsFallo)
            {
                avisos.Add($"«{linea.Descripcion}» no ha entrado en el almacén: {entro.Error.Mensaje}");
            }
            else if (entro.Valor)
            {
                recibidos.Add(entrada.ProductoId);
            }
        }

        await AsignarAsync(albaran.EmpresaId, recibidos, ct).ConfigureAwait(false);
        return avisos;
    }

    /// <summary>Deja lo que entró con el albarán como dice ahora. Falla si hay que quitar lo que ya no está.</summary>
    internal async Task<Resultado<IReadOnlyCollection<Guid>>> RehacerAsync(AlbaranCompra albaran, CancellationToken ct)
    {
        var rehecho = await _inventario.RehacerAsync(albaran.EmpresaId, albaran.Id, Entradas(albaran).Select(e => e.Entrada).ToList(), ct).ConfigureAwait(false);
        if (rehecho.EsCorrecto)
        {
            await CorregirLoDevueltoAsync(albaran, ct).ConfigureAwait(false);
        }

        return rehecho;
    }

    /// <summary>Corrige el coste de lo que entró con el albarán, y el de lo que se haya devuelto de él, sin mover la mercancía.</summary>
    internal async Task CorregirCostesAsync(AlbaranCompra albaran, CancellationToken ct)
    {
        await _inventario.CorregirCostesAsync(albaran.EmpresaId, albaran.Id, Entradas(albaran).Select(e => e.Entrada).ToList(), ct).ConfigureAwait(false);
        await CorregirLoDevueltoAsync(albaran, ct).ConfigureAwait(false);
    }

    private async Task CorregirLoDevueltoAsync(AlbaranCompra albaran, CancellationToken ct)
    {
        foreach (var devolucion in (await _devoluciones.DeAlbaranesAsync(albaran.EmpresaId, [albaran.Id], ct).ConfigureAwait(false)).Where(d => d.HaSalido))
        {
            await _salidas.CorregirCostesAsync(devolucion, DevueltoDeAlbaranes.Costes(devolucion, [albaran]), ct).ConfigureAwait(false);
        }
    }

    internal Task<Resultado<IReadOnlyCollection<Guid>>> AnularAsync(AlbaranCompra albaran, CancellationToken ct) => _inventario.AnularAsync(albaran.EmpresaId, albaran.Id, ct);

    /// <summary>Lo que acaba de entrar se reserva para los pedidos de venta que lo esperaban.</summary>
    internal async Task AsignarAsync(Guid empresaId, IReadOnlyCollection<Guid> articulos, CancellationToken ct)
    {
        if (articulos.Count > 0 && _asignacion is not null)
        {
            await _asignacion.AsignarEntradaAsync(empresaId, articulos.ToHashSet(), ct).ConfigureAwait(false);
        }
    }

    private static IEnumerable<(LineaAlbaran Linea, EntradaDeAlbaran Entrada)> Entradas(AlbaranCompra a)
    {
        var origen = string.Join(" · ", new[] { a.ProveedorTexto, $"albarán {a.NumeroCompleto}", a.Referencia is null ? null : $"su albarán {a.Referencia}" }.Where(t => !string.IsNullOrWhiteSpace(t)));
        return a.Lineas.Where(l => l.ProductoId is not null).Select(l => (l, new EntradaDeAlbaran(l.ProductoId!.Value, l.Cantidad, l.FactorUnidad, l.AlmacenId ?? a.AlmacenId, a.ProveedorId,
            IConsultaRecepciones.Referencia(a.NumeroCompleto), a.Fecha, l.Lotes, a.CosteDeEntrada(l), origen)));
    }
}

/// <summary>Da de alta un albarán de compra: de uno o varios pedidos del mismo proveedor, sin pedido o con líneas de las dos clases.</summary>
public sealed class CrearAlbaranCompra
{
    internal static readonly DocumentoEnMoneda Documento = new("albaran", "un albarán");

    private readonly IRepositorioPedidos _pedidos;
    private readonly IRepositorioAlbaranes _albaranes;
    private readonly CabecerasDePedido _cabeceras;
    private readonly PreparacionAlbaranCompra _preparacion;
    private readonly ContabilidadAlbaranesCompra _contabilidad;
    private readonly CosteDeAlbaranes _coste;
    private readonly AlmacenDeAlbaranesCompra _almacen;
    private readonly PreciosAlRecibirPedido _precios;
    private readonly ReglasDeAlbaranCompra _reglas;
    private readonly MonedasDeDocumento _monedas;
    private readonly IResolverSerie _series;
    private readonly ObtenerAlbaranCompra _obtener;
    private readonly IAvisosPeticion _avisos;
    private readonly IUnidadDeTrabajoCompras _unidad;
    private readonly IReloj _reloj;

    public CrearAlbaranCompra(IRepositorioPedidos pedidos, IRepositorioAlbaranes albaranes, CabecerasDePedido cabeceras, PreparacionAlbaranCompra preparacion, ContabilidadAlbaranesCompra contabilidad,
        CosteDeAlbaranes coste, AlmacenDeAlbaranesCompra almacen, PreciosAlRecibirPedido precios, ReglasDeAlbaranCompra reglas, MonedasDeDocumento monedas, IResolverSerie series, ObtenerAlbaranCompra obtener, IAvisosPeticion avisos,
        IUnidadDeTrabajoCompras unidad, IReloj reloj)
    {
        _pedidos = pedidos;
        _albaranes = albaranes;
        _cabeceras = cabeceras;
        _preparacion = preparacion;
        _contabilidad = contabilidad;
        _coste = coste;
        _almacen = almacen;
        _precios = precios;
        _reglas = reglas;
        _monedas = monedas;
        _series = series;
        _obtener = obtener;
        _avisos = avisos;
        _unidad = unidad;
        _reloj = reloj;
    }

    public async Task<Resultado<AlbaranDto>> EjecutarAsync(Guid empresaId, CrearAlbaranCompraComando c, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(c);
        var pedidas = c.Lineas ?? [];
        if (pedidas.Count == 0)
        {
            return No(Error.Validacion("albaran.sin_lineas", "Indica las cantidades recibidas."));
        }

        // Antes de leer los pedidos: lo mismo no se puede recibir dos veces a la vez.
        await _unidad.BloquearAsync(Turnos.Compras(empresaId), ct).ConfigureAwait(false);
        var leidos = await _reglas.PedidosAsync(empresaId, pedidas, c.ProveedorId, ct).ConfigureAwait(false);
        if (leidos.EsFallo)
        {
            return No(leidos.Error);
        }

        var pedidos = leidos.Valor;
        var fecha = c.Fecha ?? _reloj.Hoy;
        var proveedorId = pedidos.Count > 0 ? pedidos[0].ProveedorId : c.ProveedorId;
        var proveedor = await _cabeceras.ProveedorAsync(proveedorId, ct).ConfigureAwait(false);
        if (await _reglas.NoSeLeRecibeAsync(empresaId, proveedorId, proveedor, fecha, conPedido: pedidos.Count > 0, ct).ConfigureAwait(false) is { } noSeLeRecibe)
        {
            return No(noSeLeRecibe);
        }

        var (centro, centroNoValido) = await _reglas.CentroAsync(empresaId, c.CentroCosteId, CabeceraDePedidos.Comun(pedidos, p => p.CentroCosteId), ct).ConfigureAwait(false);
        if (centroNoValido is not null)
        {
            return No(centroNoValido);
        }

        var moneda = await _monedas.ResolverAsync(Documento, empresaId, new MonedaPedida(c.Divisa, c.Cambio), proveedor?.Divisa, fecha, null, pedidos, ct).ConfigureAwait(false);
        if (moneda.EsFallo)
        {
            return No(moneda.Error);
        }

        var exceso = await _reglas.ExcesoAsync(empresaId, ct).ConfigureAwait(false);
        var recibido = PedidosDeAlbaranCompra.Recibir(pedidos, pedidas.Select(l => (l.LineaPedidoId, l.Cantidad)).ToList(), exceso);
        if (recibido.EsFallo)
        {
            return No(recibido.Error);
        }

        // Todo se comprueba ANTES de guardar nada: un albarán guardado cuya mercancía no puede entrar en el almacén dejaría el pedido recibido y el stock sin subir.
        var preparado = await _preparacion.PrepararAsync(empresaId, new ContenidoAlbaran(proveedor, moneda.Valor, fecha, pedidas, ConceptosDeCompra.DeAlbaranNuevo(c.Conceptos, pedidas), c.AlmacenId, pedidos, null), ct).ConfigureAwait(false);
        if (preparado.EsFallo)
        {
            return No(preparado.Error);
        }

        var cabecera = await CabeceraAsync(empresaId, c, proveedor, pedidos, preparado.Valor.Almacen, centro, fecha, ct).ConfigureAwait(false);
        if (cabecera.EsFallo)
        {
            return No(cabecera.Error);
        }

        var serie = await _series.ParaAsync(empresaId, TipoDocumento.AlbaranCompra, fecha.Year, c.Serie, proveedorId, centro, ct).ConfigureAwait(false);
        if (serie.EsFallo)
        {
            return No(serie.Error);
        }

        var numero = await _albaranes.SiguienteNumeroAsync(empresaId, serie.Valor, ct).ConfigureAwait(false);
        var retrato = proveedor is null ? null : CabecerasDePedido.Retrato(proveedor);
        var creado = AlbaranCompra.Crear(empresaId, new ProveedorDelAlbaran(proveedorId, proveedor?.Nombre ?? (pedidos is [var primero, ..] ? primero.ProveedorTexto : c.ProveedorTexto), retrato?.Nif, retrato?.Domicilio),
            fecha, numero, moneda.Valor, preparado.Valor.Lineas, _reloj, serie.Valor.PrefijoONulo, preparado.Valor.Conceptos);
        if (creado.EsFallo)
        {
            return No(creado.Error);
        }

        var albaran = creado.Valor;
        if (albaran.EstablecerCabecera(cabecera.Valor) is { EsFallo: true } noVale)
        {
            return No(noVale.Error);
        }

        PedidosDeAlbaranCompra.Anticipar(albaran, preparado.Valor.Lineas, recibido.Valor);
        ModificarPedidoCompra.Avisar(_avisos, preparado.Valor.Avisos);
        ModificarPedidoCompra.Avisar(_avisos, ReglasDeAlbaranCompra.Excesos(pedidos, albaran));
        if (c.FormaPagoId is null && pedidos.Select(p => p.FormaPagoId).Distinct().Count() > 1)
        {
            _avisos.Avisar("Los pedidos tienen formas de pago distintas: el albarán queda con la del proveedor.");
        }

        if (c.CentroCosteId is null && pedidos.Select(p => p.CentroCosteId).Distinct().Count() > 1)
        {
            _avisos.Avisar("Los pedidos tienen centros de coste distintos: el albarán queda sin centro de coste.");
        }

        // Lo que ya facturó el proveedor antes de que llegara.
        await _coste.CalcularAsync(albaran, null, null, ct).ConfigureAwait(false);
        await _reglas.AvisarSiRepetidoAsync(albaran, ct).ConfigureAwait(false);
        _albaranes.Agregar(albaran);
        await _contabilidad.PrepararAsync(albaran, ct).ConfigureAwait(false);
        await _unidad.GuardarCambiosAsync(ct).ConfigureAwait(false);
        await _contabilidad.DespacharAsync(empresaId, [], ct).ConfigureAwait(false);

        var noHanEntrado = await _almacen.EntrarAsync(albaran, ct).ConfigureAwait(false);
        await _precios.RegistrarAsync(empresaId, pedidos, albaran, c.ActualizarPrecios, ct).ConfigureAwait(false);
        return Resultado.Ok(await _obtener.CompletarAsync(albaran, ct).ConfigureAwait(false) with { Avisos = noHanEntrado.Count > 0 ? noHanEntrado : null });
    }

    // Lo que el albarán no dice es lo de sus pedidos, si todos dicen lo mismo, o lo habitual en el proveedor si se recibe sin pedido.
    private async Task<Resultado<CabeceraAlbaranCompra>> CabeceraAsync(Guid empresaId, CrearAlbaranCompraComando c, ProveedorDto? proveedor, IReadOnlyList<PedidoCompra> pedidos, DeMaestro almacen, Guid? centro, DateOnly fecha,
        CancellationToken ct)
    {
        var habitual = pedidos.Count == 0 && proveedor is not null ? await _cabeceras.DelProveedorAsync(empresaId, proveedor, fecha, ct).ConfigureAwait(false) : null;
        var delPedido = CabeceraDePedidos.MaestroComun(pedidos, p => (p.TransportistaId, p.TransportistaNombre));
        var transportista = c.TransportistaId is null ? Resultado.Ok(habitual?.Transportista ?? delPedido) : await _cabeceras.TransportistaAsync(c.TransportistaId, delPedido, "albarán", ct).ConfigureAwait(false);
        var formaDelPedido = CabeceraDePedidos.MaestroComun(pedidos, p => (p.FormaPagoId, p.FormaPagoNombre));
        var formaPago = transportista.EsFallo ? transportista : c.FormaPagoId is null ? Resultado.Ok(formaDelPedido) : await _cabeceras.FormaPagoAsync(c.FormaPagoId, formaDelPedido, ct).ConfigureAwait(false);
        return formaPago.EsFallo ? Resultado.Fallo<CabeceraAlbaranCompra>(formaPago.Error)
            : Resultado.Ok(new CabeceraAlbaranCompra(c.Referencia, almacen.Id, almacen.Nombre, c.Incoterm ?? habitual?.Incoterm ?? CabeceraDePedidos.Comun(pedidos, p => p.Incoterm), transportista.Valor.Id, transportista.Valor.Nombre,
                c.Portes == PortesCompra.NoAplica ? habitual?.Portes ?? CabeceraDePedidos.Comun(pedidos, p => p.Portes) : c.Portes, c.Matricula, c.Conductor, c.FechaSalida, c.FechaLlegada, centro,
                c.Observaciones ?? CabeceraDePedidos.Comun(pedidos, p => p.Observaciones))
            {
                FormaPagoId = formaPago.Valor.Id, FormaPagoNombre = formaPago.Valor.Nombre, Bultos = c.Bultos, PesoKg = c.PesoKg, NotasInternas = c.NotasInternas, Internacional = c.Internacional,
            });
    }

    private static Resultado<AlbaranDto> No(Error error) => Resultado.Fallo<AlbaranDto>(error);
}

/// <summary>Recibe mercancía de un pedido: hace su albarán.</summary>
public sealed class RecibirMercancia
{
    private readonly IRepositorioPedidos _pedidos;
    private readonly CrearAlbaranCompra _crear;
    private readonly IUnidadDeTrabajoCompras _unidad;

    public RecibirMercancia(IRepositorioPedidos pedidos, CrearAlbaranCompra crear, IUnidadDeTrabajoCompras unidad)
    {
        _pedidos = pedidos;
        _crear = crear;
        _unidad = unidad;
    }

    public async Task<Resultado<AlbaranDto>> EjecutarAsync(Guid empresaId, Guid pedidoId, RecibirMercanciaComando c, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(c);
        await _unidad.BloquearAsync(Turnos.Compras(empresaId), ct).ConfigureAwait(false);
        if (await _pedidos.ObtenerPorIdAsync(pedidoId, ct).ConfigureAwait(false) is not { } pedido || pedido.EmpresaId != empresaId)
        {
            return Resultado.Fallo<AlbaranDto>(Error.NoEncontrado("pedido.no_encontrado", "No se encontró el pedido."));
        }

        var lineas = c.Lineas ?? [];
        if (lineas.Any(l => pedido.Lineas.All(x => x.Id != l.LineaPedidoId)))
        {
            return Resultado.Fallo<AlbaranDto>(Error.Validacion("pedido.linea_desconocida", "Una línea recibida no pertenece al pedido."));
        }

        return await _crear.EjecutarAsync(empresaId, new CrearAlbaranCompraComando(
            lineas.Select(l => new LineaAlbaranCompraComando(l.Cantidad) { LineaPedidoId = l.LineaPedidoId, AlmacenId = l.AlmacenId, Lotes = l.LotesIndicados }).ToList(), pedido.ProveedorId, c.Fecha, c.Referencia, c.AlmacenId,
            c.Incoterm, c.TransportistaId, c.Portes, c.Matricula, c.Conductor, c.FechaSalida, c.FechaLlegada, c.CentroCosteId, c.Observaciones)
        {
            Serie = c.Serie, ActualizarPrecios = c.ActualizarPrecios,
        }, ct).ConfigureAwait(false);
    }
}

/// <summary>Lo que se comprueba al crear, cambiar o anular un albarán de compra.</summary>
public sealed class ReglasDeAlbaranCompra
{
    private readonly IRepositorioPedidos _pedidos;
    private readonly IRepositorioAlbaranes _albaranes;
    private readonly ControlBloqueosTercero _bloqueos;
    private readonly IControlBloqueoDocumentos _periodos;
    private readonly ImputacionCentros _centros;
    private readonly IAjustes _ajustes;
    private readonly IContextoEmpresa _contexto;
    private readonly IAvisosPeticion _avisos;

    public ReglasDeAlbaranCompra(IRepositorioPedidos pedidos, IRepositorioAlbaranes albaranes, ControlBloqueosTercero bloqueos, IControlBloqueoDocumentos periodos, ImputacionCentros centros, IAjustes ajustes,
        IContextoEmpresa contexto, IAvisosPeticion avisos)
    {
        _pedidos = pedidos;
        _albaranes = albaranes;
        _bloqueos = bloqueos;
        _periodos = periodos;
        _centros = centros;
        _ajustes = ajustes;
        _contexto = contexto;
        _avisos = avisos;
    }

    /// <summary>Los pedidos de esas líneas, con seguimiento y en el orden en que aparecen. Todos han de ser del mismo proveedor.</summary>
    /// <param name="proveedorId">El del albarán. Null = el de los pedidos.</param>
    internal async Task<Resultado<IReadOnlyList<PedidoCompra>>> PedidosAsync(Guid empresaId, IReadOnlyList<LineaAlbaranCompraComando> lineas, Guid? proveedorId, CancellationToken ct)
    {
        var ids = lineas.Select(l => l.LineaPedidoId).OfType<Guid>().Distinct().ToList();
        if (ids.Count == 0)
        {
            return Resultado.Ok<IReadOnlyList<PedidoCompra>>([]);
        }

        var pedidos = await _pedidos.DeLineasAsync(empresaId, ids, ct).ConfigureAwait(false);
        var deCada = pedidos.SelectMany(p => p.Lineas.Select(l => (l.Id, Pedido: p))).ToDictionary(x => x.Id, x => x.Pedido);
        if (ids.Exists(id => !deCada.ContainsKey(id)))
        {
            return Resultado.Fallo<IReadOnlyList<PedidoCompra>>(Error.Validacion("pedido.linea_desconocida", "Una línea recibida no pertenece al pedido."));
        }

        var suyos = ids.Select(id => deCada[id]).Distinct().ToList();
        var primero = suyos[0];
        var otro = suyos.Find(p => p.ProveedorId != (proveedorId ?? primero.ProveedorId) || (p.ProveedorId is null && !string.Equals(p.ProveedorTexto, primero.ProveedorTexto, StringComparison.OrdinalIgnoreCase)));
        return otro is null ? Resultado.Ok<IReadOnlyList<PedidoCompra>>(suyos)
            : Resultado.Fallo<IReadOnlyList<PedidoCompra>>(Error.Validacion("albaran.varios_proveedores", $"El pedido {otro.NumeroCompleto} es de {otro.ProveedorTexto}: cada albarán es de un solo proveedor."));
    }

    /// <summary>Por qué no se le puede recibir mercancía a un proveedor ese día. Null = sí se puede.</summary>
    /// <param name="conPedido">A uno dado de baja se le recibe lo que ya se le había pedido.</param>
    internal async Task<Error?> NoSeLeRecibeAsync(Guid empresaId, Guid? proveedorId, ProveedorDto? proveedor, DateOnly fecha, bool conPedido, CancellationToken ct)
    {
        if (await _periodos.NoAdmiteAsync(empresaId, TipoDocumento.AlbaranCompra, fecha, "albaran", ct).ConfigureAwait(false) is { } cerrado)
        {
            return cerrado;
        }

        if (proveedorId is null)
        {
            return null;
        }

        return proveedor is null ? Error.Validacion("albaran.proveedor_desconocido", "El proveedor indicado no existe.")
            : !proveedor.Activo && !conPedido ? TerceroDeBaja.Proveedor(proveedor.Nombre)
            : await _bloqueos.ProveedorAsync(proveedor, ProcesoBloqueado.RecepcionesCompra, fecha, ct).ConfigureAwait(false);
    }

    /// <param name="deAntes">El de sus pedidos o el que ya tenía: vale aunque ahora esté de baja.</param>
    internal async Task<(Guid? Centro, Error? NoVale)> CentroAsync(Guid empresaId, Guid? elegido, Guid? deAntes, CancellationToken ct)
    {
        if (elegido is null || elegido == Guid.Empty)
        {
            return (elegido is null ? deAntes : null, null);
        }

        return (elegido, await _centros.ComprobarAsync(empresaId, elegido, deAntes, ct).ConfigureAwait(false));
    }

    internal async Task<decimal> ExcesoAsync(Guid empresaId, CancellationToken ct) =>
        _contexto.GrupoId is { } grupo ? Math.Max(0m, await _ajustes.ObtenerDecimalAsync(grupo, empresaId, CatalogoAjustes.ComprasExcesoRecepcion, ct).ConfigureAwait(false)) : 0m;

    internal async Task<Error?> PeriodoCerradoAsync(AlbaranCompra a, string queHacer, CancellationToken ct) =>
        await _periodos.NoDejaTocarAsync(a.EmpresaId, TipoDocumento.AlbaranCompra, a.Fecha, "albaran", $"El albarán {a.NumeroCompleto}", queHacer, ct).ConfigureAwait(false);

    internal async Task<Error?> PeriodoCerradoAsync(Guid empresaId, DateOnly fecha, CancellationToken ct) =>
        await _periodos.NoAdmiteAsync(empresaId, TipoDocumento.AlbaranCompra, fecha, "albaran", ct).ConfigureAwait(false);

    /// <summary>Avisa si otro albarán del proveedor lleva su mismo número: casi siempre es que se ha recibido dos veces.</summary>
    internal async Task AvisarSiRepetidoAsync(AlbaranCompra a, CancellationToken ct)
    {
        foreach (var contenedor in a.Internacional?.ContenedoresConError() ?? [])
        {
            _avisos.Avisar($"El dígito de control del contenedor {contenedor} no corresponde a su número: compruébalo.");
        }

        if (a is { Referencia: { } suya, ProveedorId: { } proveedorId } && await _albaranes.OtroConReferenciaAsync(a.EmpresaId, proveedorId, suya, a.Id, ct).ConfigureAwait(false) is { } otro)
        {
            _avisos.Avisar($"El albarán {otro} de {a.ProveedorTexto} ya tiene el número de proveedor «{suya}»: comprueba que no esté duplicado.");
        }
    }

    /// <summary>De qué líneas se ha recibido más de lo pedido.</summary>
    internal static IEnumerable<string> Excesos(IEnumerable<PedidoCompra> pedidos, AlbaranCompra a)
    {
        var suyas = a.Lineas.Select(l => l.LineaPedidoId).OfType<Guid>().ToHashSet();
        return pedidos.SelectMany(p => p.Lineas.Where(l => suyas.Contains(l.Id) && l.CantidadRecibida > l.Cantidad)
            .Select(l => $"«{l.Descripcion}»: recibidas {l.CantidadRecibida.EnEspanol()} de {l.Cantidad.EnEspanol()} pedidas en {p.NumeroCompleto}."));
    }
}

/// <summary>Cuando se anula una factura de compra, lo que facturó vuelve a estar pendiente en el pedido y en los albaranes con los que entró.</summary>
public sealed class LiberarGastoDeCompras
{
    private readonly IRepositorioPedidos _pedidos;
    private readonly IRepositorioAlbaranes _albaranes;
    private readonly ContabilidadAlbaranesCompra _contabilidad;
    private readonly CosteDeAlbaranes _coste;
    private readonly DevueltoDeAlbaranes _devuelto;
    private readonly IUnidadDeTrabajoCompras _unidad;

    public LiberarGastoDeCompras(IRepositorioPedidos pedidos, IRepositorioAlbaranes albaranes, ContabilidadAlbaranesCompra contabilidad, CosteDeAlbaranes coste, DevueltoDeAlbaranes devuelto, IUnidadDeTrabajoCompras unidad)
    {
        _devuelto = devuelto;
        _coste = coste;
        _pedidos = pedidos;
        _albaranes = albaranes;
        _contabilidad = contabilidad;
        _unidad = unidad;
    }

    public async Task EjecutarAsync(Guid empresaId, Guid gastoId, CancellationToken ct = default)
    {
        await _unidad.BloquearAsync(Turnos.Compras(empresaId), ct).ConfigureAwait(false);
        var pedidos = (await _pedidos.ListarPorGastoAsync(gastoId, ct).ConfigureAwait(false)).Where(p => p.EmpresaId == empresaId).ToList();
        var albaranes = await _albaranes.ListarPorGastoAsync(empresaId, gastoId, ct).ConfigureAwait(false);
        foreach (var pedido in pedidos)
        {
            pedido.LiberarGasto(gastoId);
        }

        var anteriores = new List<Guid>();
        foreach (var albaran in albaranes)
        {
            // Lo que llegó después de esa factura no se contabilizó al recibirlo, porque ya lo llevaba ella: ahora sí.
            var contabilizado = ContabilidadAlbaranesCompra.QueSeContabiliza(albaran);
            PedidosDeAlbaranCompra.Cambiar(albaran, await PedidosDeAlbaranCompra.LeerAsync(_pedidos, albaran, ct).ConfigureAwait(false), () => albaran.LiberarGasto(gastoId));
            await _devuelto.PonerAlDiaAsync(albaran, null, ct).ConfigureAwait(false);
            if (!string.Equals(contabilizado, ContabilidadAlbaranesCompra.QueSeContabiliza(albaran), StringComparison.Ordinal))
            {
                anteriores.Add(await _contabilidad.RenovarAsync(albaran, ct).ConfigureAwait(false));
            }
        }

        await _devuelto.DeshacerAbonoAsync(empresaId, gastoId, ct).ConfigureAwait(false);
        await _coste.SinFacturaAsync(empresaId, gastoId, albaranes, pedidos, ct).ConfigureAwait(false);
        await _unidad.GuardarCambiosAsync(ct).ConfigureAwait(false);
        if (anteriores.Count > 0)
        {
            await _contabilidad.DespacharAsync(empresaId, anteriores, ct).ConfigureAwait(false);
        }
    }
}

/// <summary>Cambia, cierra, reabre y anula albaranes de compra.</summary>
public sealed class GestionAlbaranesCompra
{
    private readonly IRepositorioPedidos _pedidos;
    private readonly IRepositorioAlbaranes _albaranes;
    private readonly CabecerasDePedido _cabeceras;
    private readonly PreparacionAlbaranCompra _preparacion;
    private readonly ContabilidadAlbaranesCompra _contabilidad;
    private readonly CosteDeAlbaranes _coste;
    private readonly DevueltoDeAlbaranes _devuelto;
    private readonly AlmacenDeAlbaranesCompra _almacen;
    private readonly PreciosAlRecibirPedido _precios;
    private readonly ReglasDeAlbaranCompra _reglas;
    private readonly MonedasDeDocumento _monedas;
    private readonly ObtenerAlbaranCompra _obtener;
    private readonly IAvisosPeticion _avisos;
    private readonly IUnidadDeTrabajoCompras _unidad;
    private readonly IReloj _reloj;

    public GestionAlbaranesCompra(IRepositorioPedidos pedidos, IRepositorioAlbaranes albaranes, CabecerasDePedido cabeceras, PreparacionAlbaranCompra preparacion, ContabilidadAlbaranesCompra contabilidad,
        CosteDeAlbaranes coste, DevueltoDeAlbaranes devuelto, AlmacenDeAlbaranesCompra almacen, PreciosAlRecibirPedido precios, ReglasDeAlbaranCompra reglas, MonedasDeDocumento monedas, ObtenerAlbaranCompra obtener,
        IAvisosPeticion avisos, IUnidadDeTrabajoCompras unidad, IReloj reloj)
    {
        _devuelto = devuelto;
        _pedidos = pedidos;
        _albaranes = albaranes;
        _cabeceras = cabeceras;
        _preparacion = preparacion;
        _contabilidad = contabilidad;
        _coste = coste;
        _almacen = almacen;
        _precios = precios;
        _reglas = reglas;
        _monedas = monedas;
        _obtener = obtener;
        _avisos = avisos;
        _unidad = unidad;
        _reloj = reloj;
    }

    /// <summary>
    /// Deja un albarán como se pide. Si cambia la mercancía, también cambian lo recibido en sus pedidos y lo que entró en el almacén; si cambia el precio, el coste con el que entró.
    /// </summary>
    public async Task<Resultado<AlbaranDto>> ModificarAsync(Guid empresaId, Guid albaranId, ModificarAlbaranCompraComando d, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(d);
        await _unidad.BloquearAsync(Turnos.Compras(empresaId), ct).ConfigureAwait(false);
        if (await _albaranes.ObtenerAsync(empresaId, albaranId, ct).ConfigureAwait(false) is not { } albaran)
        {
            return No(ObtenerAlbaranCompra.NoExiste());
        }

        if (albaran.PuedeCambiarse() is { EsFallo: true } cerrado)
        {
            return No(cerrado.Error);
        }

        // Sin decir las líneas, las que tiene.
        var lineas = d.Lineas ?? albaran.Lineas.Select(l => new LineaAlbaranCompraComando(l.Cantidad) { Id = l.Id, AlmacenId = l.AlmacenId }).ToList();
        var suyas = albaran.Lineas.ToDictionary(l => l.Id);
        var conOrigen = lineas.Select(l => l.Id is { } id && suyas.TryGetValue(id, out var suya) && l.LineaPedidoId is null ? l with { LineaPedidoId = suya.LineaPedidoId } : l).ToList();
        var leidos = await _reglas.PedidosAsync(empresaId, [.. conOrigen, .. albaran.Lineas.Select(l => new LineaAlbaranCompraComando(l.Cantidad) { LineaPedidoId = l.LineaPedidoId })], albaran.ProveedorId, ct).ConfigureAwait(false);
        if (leidos.EsFallo)
        {
            return No(leidos.Error);
        }

        var fecha = d.Fecha ?? albaran.Fecha;
        var pedidos = leidos.Valor;
        var proveedor = await _cabeceras.ProveedorAsync(albaran.ProveedorId, ct).ConfigureAwait(false);
        var otraMercancia = conOrigen.Count != suyas.Count || conOrigen.Exists(l => l.Id is not { } id || !suyas.TryGetValue(id, out var suya) || suya.Cantidad != l.Cantidad);
        var anticipado = otraMercancia ? await VolverARecibirAsync(empresaId, albaran, conOrigen, pedidos, ct).ConfigureAwait(false) : null;
        if (anticipado is { EsFallo: true })
        {
            return No(anticipado.Error);
        }

        var enSusPedidos = pedidos.Where(p => conOrigen.Exists(l => p.Lineas.Any(x => x.Id == l.LineaPedidoId))).ToList();
        var moneda = d.Divisa is null && d.Cambio is null && (albaran.Moneda.EsEuro || fecha == albaran.Fecha) ? Resultado.Ok(albaran.Moneda)
            : await _monedas.ResolverAsync(CrearAlbaranCompra.Documento, empresaId, new MonedaPedida(d.Divisa, d.Cambio), proveedor?.Divisa, fecha, (albaran.Moneda, albaran.Fecha), enSusPedidos, ct).ConfigureAwait(false);
        if (moneda.EsFallo)
        {
            return No(moneda.Error);
        }

        var preparado = await _preparacion.PrepararAsync(empresaId, new ContenidoAlbaran(proveedor, moneda.Valor, fecha, conOrigen, d.Conceptos, d.AlmacenId, enSusPedidos, albaran), ct).ConfigureAwait(false);
        if (preparado.EsFallo)
        {
            return No(preparado.Error);
        }

        var cabecera = await CabeceraAsync(empresaId, albaran, d, preparado.Valor.Almacen, ct).ConfigureAwait(false);
        if (cabecera.EsFallo)
        {
            return No(cabecera.Error);
        }

        // Con el periodo cerrado se pueden corregir el precio y los datos del albarán, pero no qué entró, cuándo ni dónde.
        var antes = Entradas(albaran);
        var contabilizado = ContabilidadAlbaranesCompra.QueSeContabiliza(albaran);
        var fechaDeAntes = albaran.Fecha;
        var periodo = await _reglas.PeriodoCerradoAsync(albaran, "si la mercancía no es correcta, regístrala con fecha posterior", ct).ConfigureAwait(false);
        if (Cambiar(albaran, fecha, moneda.Valor, preparado.Valor, cabecera.Valor) is { EsFallo: true } noVale)
        {
            return No(noVale.Error);
        }

        var cambiaLaMercancia = !antes.SequenceEqual(Entradas(albaran));
        if (cambiaLaMercancia && await _devuelto.ConDevolucionesAsync(albaran, "cambiar su mercancía, su fecha o su almacén", ct).ConfigureAwait(false) is { } conDevoluciones)
        {
            return No(conDevoluciones);
        }

        if (cambiaLaMercancia && (periodo ?? (fecha == fechaDeAntes ? null : await _reglas.PeriodoCerradoAsync(empresaId, fecha, ct).ConfigureAwait(false))) is { } enPeriodoCerrado)
        {
            return No(enPeriodoCerrado);
        }

        if (anticipado is not null)
        {
            PedidosDeAlbaranCompra.Anticipar(albaran, preparado.Valor.Lineas, anticipado.Valor);
            ModificarPedidoCompra.Avisar(_avisos, ReglasDeAlbaranCompra.Excesos(pedidos, albaran));
        }

        ModificarPedidoCompra.Avisar(_avisos, preparado.Valor.Avisos);
        await _reglas.AvisarSiRepetidoAsync(albaran, ct).ConfigureAwait(false);

        await _coste.CalcularAsync(albaran, null, null, ct).ConfigureAwait(false);
        await _devuelto.PonerAlDiaAsync(albaran, null, ct).ConfigureAwait(false);

        // Primero el almacén, que es lo único que puede fallar: si parte de la mercancía ya ha salido, no cambia nada.
        var tocados = await _almacen.RehacerAsync(albaran, ct).ConfigureAwait(false);
        if (tocados.EsFallo)
        {
            return No(tocados.Error);
        }

        await GuardarAsync(albaran, contabilizado, [], ct).ConfigureAwait(false);
        await _almacen.AsignarAsync(empresaId, tocados.Valor, ct).ConfigureAwait(false);
        if (d.Lineas is not null)
        {
            await _precios.RegistrarAsync(empresaId, pedidos, albaran, d.ActualizarPrecios, ct).ConfigureAwait(false);
        }

        return Resultado.Ok(await _obtener.CompletarAsync(albaran, ct).ConfigureAwait(false));
    }

    /// <summary>Deja en los pedidos lo que ahora dice el albarán que se ha recibido.</summary>
    private async Task<Resultado<IReadOnlyList<IReadOnlyList<(Guid GastoId, decimal Cantidad)>>>> VolverARecibirAsync(Guid empresaId, AlbaranCompra albaran, List<LineaAlbaranCompraComando> lineas, IReadOnlyList<PedidoCompra> pedidos,
        CancellationToken ct)
    {
        if (albaran.Facturaciones.Count > 0)
        {
            return Resultado.Fallo<IReadOnlyList<IReadOnlyList<(Guid, decimal)>>>(Error.Conflicto("albaran.facturado",
                $"El albarán {albaran.NumeroCompleto} ya está en una factura: su mercancía no se puede modificar."));
        }

        PedidosDeAlbaranCompra.DeshacerRecepcion(albaran, pedidos);
        return PedidosDeAlbaranCompra.Recibir(pedidos.Where(p => lineas.Exists(l => p.Lineas.Any(x => x.Id == l.LineaPedidoId))).ToList(), lineas.ConvertAll(l => (l.LineaPedidoId, l.Cantidad)),
            await _reglas.ExcesoAsync(empresaId, ct).ConfigureAwait(false));
    }

    private async Task<Resultado<CabeceraAlbaranCompra>> CabeceraAsync(Guid empresaId, AlbaranCompra a, ModificarAlbaranCompraComando d, DeMaestro almacen, CancellationToken ct)
    {
        var (centro, centroNoValido) = await _reglas.CentroAsync(empresaId, d.CentroCosteId ?? Guid.Empty, a.CentroCosteId, ct).ConfigureAwait(false);
        if (centroNoValido is not null)
        {
            return Resultado.Fallo<CabeceraAlbaranCompra>(centroNoValido);
        }

        var transportista = await _cabeceras.TransportistaAsync(d.TransportistaId, new DeMaestro(a.TransportistaId, a.TransportistaNombre), "albarán", ct).ConfigureAwait(false);
        var formaPago = transportista.EsFallo ? transportista : await _cabeceras.FormaPagoAsync(d.FormaPagoId, new DeMaestro(a.FormaPagoId, a.FormaPagoNombre), ct).ConfigureAwait(false);
        return formaPago.EsFallo ? Resultado.Fallo<CabeceraAlbaranCompra>(formaPago.Error)
            : Resultado.Ok(new CabeceraAlbaranCompra(d.Referencia, almacen.Id, almacen.Nombre, d.Incoterm, transportista.Valor.Id, transportista.Valor.Nombre, d.Portes, d.Matricula, d.Conductor, d.FechaSalida, d.FechaLlegada,
                centro, d.Observaciones)
            {
                FormaPagoId = formaPago.Valor.Id, FormaPagoNombre = formaPago.Valor.Nombre, Bultos = d.Bultos, PesoKg = d.PesoKg, NotasInternas = d.NotasInternas, Internacional = d.Internacional,
            });
    }

    internal static Resultado Cambiar(AlbaranCompra a, DateOnly fecha, MonedaDocumento moneda, AlbaranPreparado preparado, CabeceraAlbaranCompra cabecera) =>
        a.CambiarFecha(fecha) is { EsFallo: true } otraFecha ? Resultado.Fallo(otraFecha.Error)
        : a.EstablecerMoneda(moneda) is { EsFallo: true } otraMoneda ? otraMoneda
        : a.CambiarLineas(preparado.Lineas) is { EsFallo: true } otrasLineas ? otrasLineas
        : a.EstablecerConceptos(preparado.Conceptos) is { EsFallo: true } otrosConceptos ? otrosConceptos
        : a.EstablecerCabecera(cabecera);

    /// <summary>Qué entró, cuándo y dónde: lo que no cambia con el periodo cerrado.</summary>
    private static List<(Guid?, decimal, Guid?, DateOnly, string)> Entradas(AlbaranCompra a) =>
        a.Lineas.Select(l => (l.ProductoId, l.Cantidad * l.FactorUnidad, l.AlmacenId ?? a.AlmacenId, a.Fecha, string.Join('|', l.Lotes))).ToList();

    /// <summary>Cierra lo que queda por facturar: el proveedor no lo va a cobrar (muestras, garantía, una reposición…). La mercancía se queda en el almacén.</summary>
    public Task<Resultado<AlbaranDto>> CerrarAsync(Guid empresaId, Guid albaranId, string? motivo, CancellationToken ct = default) =>
        CambiarEstadoAsync(empresaId, albaranId, a => a.CerrarSinFactura(motivo, _reloj.AhoraUtc), ct);

    /// <summary>Vuelve a dejar pendiente de facturar lo que se había cerrado.</summary>
    public Task<Resultado<AlbaranDto>> ReabrirAsync(Guid empresaId, Guid albaranId, CancellationToken ct = default) => CambiarEstadoAsync(empresaId, albaranId, a => a.Reabrir(), ct);

    private async Task<Resultado<AlbaranDto>> CambiarEstadoAsync(Guid empresaId, Guid albaranId, Func<AlbaranCompra, Resultado> cambio, CancellationToken ct)
    {
        await _unidad.BloquearAsync(Turnos.Compras(empresaId), ct).ConfigureAwait(false);
        if (await _albaranes.ObtenerAsync(empresaId, albaranId, ct).ConfigureAwait(false) is not { } albaran)
        {
            return No(ObtenerAlbaranCompra.NoExiste());
        }

        var contabilizado = ContabilidadAlbaranesCompra.QueSeContabiliza(albaran);
        if (PedidosDeAlbaranCompra.Cambiar(albaran, await PedidosDeAlbaranCompra.LeerAsync(_pedidos, albaran, ct).ConfigureAwait(false), () => cambio(albaran)) is { EsFallo: true } no)
        {
            return No(no.Error);
        }

        await GuardarAsync(albaran, contabilizado, [], ct).ConfigureAwait(false);
        return Resultado.Ok(await _obtener.CompletarAsync(albaran, ct).ConfigureAwait(false));
    }

    /// <summary>
    /// Anula un albarán que no se ha facturado: su mercancía sale del almacén, sus pedidos vuelven a esperarla y se deshace su asiento. El número no se reutiliza.
    /// </summary>
    public async Task<Resultado<AlbaranDto>> AnularAsync(Guid empresaId, Guid albaranId, string? motivo, CancellationToken ct = default)
    {
        await _unidad.BloquearAsync(Turnos.Compras(empresaId), ct).ConfigureAwait(false);
        if (await _albaranes.ObtenerAsync(empresaId, albaranId, ct).ConfigureAwait(false) is not { } albaran)
        {
            return No(ObtenerAlbaranCompra.NoExiste());
        }

        if (albaran.PuedeAnularse() is { EsFallo: true } noSePuede)
        {
            return No(noSePuede.Error);
        }

        if (await _devuelto.ConDevolucionesAsync(albaran, "anularlo", ct).ConfigureAwait(false) is { } conDevoluciones)
        {
            return No(conDevoluciones);
        }

        if (await _reglas.PeriodoCerradoAsync(albaran, "si no se va a facturar, ciérralo sin factura", ct).ConfigureAwait(false) is { } cerrado)
        {
            return No(cerrado);
        }

        var pedidos = await PedidosDeAlbaranCompra.LeerAsync(_pedidos, albaran, ct).ConfigureAwait(false);
        var contabilizado = ContabilidadAlbaranesCompra.QueSeContabiliza(albaran);
        if (PedidosDeAlbaranCompra.Cambiar(albaran, pedidos, () => albaran.Anular(motivo, _reloj.AhoraUtc)) is { EsFallo: true } no)
        {
            return No(no.Error);
        }

        PedidosDeAlbaranCompra.DeshacerRecepcion(albaran, pedidos);

        // El almacén antes que nada: si parte de la mercancía ya ha salido, el albarán no se puede anular.
        var tocados = await _almacen.AnularAsync(albaran, ct).ConfigureAwait(false);
        if (tocados.EsFallo)
        {
            return No(tocados.Error);
        }

        // Si repone una devolución, el proveedor vuelve a deberla.
        var deOtros = await _devuelto.DeshacerReposicionAsync(albaran, ct).ConfigureAwait(false);
        await GuardarAsync(albaran, contabilizado, deOtros, ct).ConfigureAwait(false);
        return Resultado.Ok(await _obtener.CompletarAsync(albaran, ct).ConfigureAwait(false));
    }

    /// <param name="contabilizado">Lo que se contabilizaba de él antes de cambiarlo.</param>
    /// <param name="deOtros">Los asientos de otros albaranes que también hay que deshacer.</param>
    private async Task GuardarAsync(AlbaranCompra albaran, string contabilizado, IReadOnlyList<Guid> deOtros, CancellationToken ct)
    {
        var anteriores = deOtros.ToList();
        if (!string.Equals(contabilizado, ContabilidadAlbaranesCompra.QueSeContabiliza(albaran), StringComparison.Ordinal))
        {
            anteriores.Add(await _contabilidad.RenovarAsync(albaran, ct).ConfigureAwait(false));
        }

        await _unidad.GuardarCambiosAsync(ct).ConfigureAwait(false);
        if (anteriores.Count > 0)
        {
            await _contabilidad.DespacharAsync(albaran.EmpresaId, anteriores, ct).ConfigureAwait(false);
        }
    }

    private static Resultado<AlbaranDto> No(Error error) => Resultado.Fallo<AlbaranDto>(error);
}
