using AlxorCore.Compras.Dominio;
using AlxorCore.Nucleo.Aplicacion;
using AlxorCore.Nucleo.Comun;
using AlxorCore.Nucleo.Resultados;
using AlxorCore.Organizacion.Aplicacion.Modelos;
using AlxorCore.Organizacion.Aplicacion.Puertos;
using AlxorCore.Terceros.Aplicacion;
using AlxorCore.Terceros.Dominio;

namespace AlxorCore.Compras.Aplicacion;

/// <summary>Algo de un maestro con el nombre que tenía al ponerlo en el documento.</summary>
public sealed record DeMaestro(Guid? Id, string? Nombre)
{
    public static readonly DeMaestro Ninguno = new(null, null);
}

/// <summary>La cabecera de un pedido de compra, ya comprobada y con los nombres puestos.</summary>
internal sealed record CabeceraPedido(DateOnly? FechaPrevista, string? DireccionEntrega, DeMaestro Almacen, string? Incoterm, DeMaestro Transportista, PortesCompra Portes, Guid? CentroCosteId,
    DeMaestro FormaPago, GestionDelPedido Gestion, string? Observaciones, string? NotasInternas)
{
    public Resultado Aplicar(PedidoCompra pedido)
    {
        if (pedido.EstablecerEntrega(FechaPrevista, DireccionEntrega) is { EsFallo: true } entrega)
        {
            return entrega;
        }

        if (pedido.EstablecerGestion(Gestion) is { EsFallo: true } gestion)
        {
            return gestion;
        }

        pedido.EstablecerAlmacen(Almacen.Id, Almacen.Nombre);
        pedido.EstablecerExpedicion(Incoterm, Transportista.Id, Transportista.Nombre, Portes);
        pedido.EstablecerCentroCoste(CentroCosteId);
        pedido.EstablecerFormaPago(FormaPago.Id, FormaPago.Nombre);
        return pedido.EstablecerNotas(Observaciones, NotasInternas);
    }
}

/// <summary>Con qué se empieza un pedido a un proveedor: lo habitual en él.</summary>
/// <param name="PlazoEntregaDias">Lo que tarda en servir. Null = su ficha no lo dice.</param>
/// <param name="PedidoMinimo">Lo mínimo que sirve, en su moneda.</param>
/// <param name="Idioma">En el que recibe sus documentos. Null = en español.</param>
public sealed record PropuestaPedidoCompra(string? Incoterm, PortesCompra Portes, DeMaestro Transportista, DeMaestro FormaPago, string? Observaciones, string Divisa, int? PlazoEntregaDias,
    DateOnly? FechaPrevista, decimal? PedidoMinimo, string? Idioma, DeMaestro Comprador);

/// <summary>La cabecera de un pedido de compra: lo habitual en el proveedor y si vale lo que se elige.</summary>
public sealed class CabecerasDePedido
{
    private readonly IConsultaProveedores _proveedores;
    private readonly ControlBloqueosTercero _bloqueos;
    private readonly ICondicionesTerceros _condiciones;
    private readonly IConsultaFormasPago _formasPago;
    private readonly IRepositorioTransportistas _transportistas;
    private readonly IEntradaInventarioCompras _inventario;
    private readonly IUsuariosDeEmpresa _usuarios;

    public CabecerasDePedido(IConsultaProveedores proveedores, ControlBloqueosTercero bloqueos, ICondicionesTerceros condiciones, IConsultaFormasPago formasPago, IRepositorioTransportistas transportistas,
        IEntradaInventarioCompras inventario, IUsuariosDeEmpresa usuarios)
    {
        _proveedores = proveedores;
        _bloqueos = bloqueos;
        _condiciones = condiciones;
        _formasPago = formasPago;
        _transportistas = transportistas;
        _inventario = inventario;
        _usuarios = usuarios;
    }

    /// <summary>Lo habitual en un proveedor. El transportista o la forma de pago que ya no valen no se proponen.</summary>
    public async Task<PropuestaPedidoCompra> DelProveedorAsync(Guid empresaId, ProveedorDto proveedor, DateOnly fecha, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(proveedor);
        var transportista = proveedor.TransportistaHabitualId is { } suyo ? await _transportistas.ObtenerPorIdAsync(suyo, ct).ConfigureAwait(false) : null;
        var actual = await _usuarios.ActualAsync(ct).ConfigureAwait(false);
        return new PropuestaPedidoCompra(proveedor.Incoterm, (PortesCompra)(int)proveedor.Portes, transportista is { Activo: true } ? new DeMaestro(transportista.Id, transportista.Nombre) : DeMaestro.Ninguno,
            await FormaPagoHabitualAsync(empresaId, proveedor, ct).ConfigureAwait(false), proveedor.ObservacionesDocumentos, proveedor.Divisa ?? DivisasConocidas.Euro, proveedor.PlazoEntregaDias,
            proveedor.PlazoEntregaDias is > 0 and var dias ? fecha.AddDays(dias) : null, proveedor.PedidoMinimo, proveedor.Idioma, actual.Id is null ? DeMaestro.Ninguno : new DeMaestro(actual.Id, actual.Nombre));
    }

    /// <summary>Cómo se le paga si el pedido no dice otra cosa: como diga esta empresa o, si no, su ficha. Igual que al registrar su factura.</summary>
    public async Task<DeMaestro> FormaPagoHabitualAsync(Guid empresaId, ProveedorDto proveedor, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(proveedor);
        var condiciones = await _condiciones.ProveedorAsync(empresaId, proveedor.Id, ct).ConfigureAwait(false);
        return (condiciones?.FormaPagoId ?? proveedor.FormaPagoDefectoId) is { } id && await _formasPago.ObtenerAsync(id, ct).ConfigureAwait(false) is { } forma && MediosPago.ValeParaPagos(forma.Uso)
            ? new DeMaestro(forma.Id, forma.Nombre) : DeMaestro.Ninguno;
    }

    /// <summary>Una forma de pago con su nombre, aunque esté de baja.</summary>
    internal async Task<DeMaestro> NombreFormaPagoAsync(Guid? id, CancellationToken ct) =>
        id is { } suya && await _formasPago.ObtenerAsync(suya, ct).ConfigureAwait(false) is { } forma ? new DeMaestro(forma.Id, forma.Nombre) : DeMaestro.Ninguno;

    /// <summary>La cabecera de un pedido nuevo: lo que el comando deja sin decir (null) lo pone la ficha del proveedor, y lo que manda vacío se queda sin ello.</summary>
    /// <param name="plazoDias">Lo que tarda el artículo que más tarda. Cero = no se sabe.</param>
    internal async Task<Resultado<CabeceraPedido>> NuevaAsync(Guid empresaId, CrearPedidoComando c, ProveedorDto? proveedor, DateOnly fecha, int plazoDias, CancellationToken ct)
    {
        var suya = proveedor is null ? null : await DelProveedorAsync(empresaId, proveedor, fecha, ct).ConfigureAwait(false);
        var plazo = plazoDias > 0 ? plazoDias : proveedor?.PlazoEntregaDias ?? 0;
        var elegidos = await ElegidosAsync(empresaId, new EleccionDeCabecera(c.AlmacenId, c.TransportistaId, c.FormaPagoId, c.CompradorId is { } otro && otro != Guid.Empty ? otro : null), null, ct).ConfigureAwait(false);
        if (elegidos.EsFallo)
        {
            return Resultado.Fallo<CabeceraPedido>(elegidos.Error);
        }

        var (almacen, transportista, formaPago, comprador) = elegidos.Valor;
        if (c.TransportistaId is null)
        {
            transportista = string.IsNullOrWhiteSpace(c.TransportistaNombre) ? suya?.Transportista ?? DeMaestro.Ninguno : DeMaestro.Ninguno;
        }

        return Resultado.Ok(new CabeceraPedido(c.FechaPrevista ?? (plazo > 0 ? fecha.AddDays(plazo) : null), c.DireccionEntrega, almacen, c.Incoterm ?? suya?.Incoterm, transportista,
            c.Portes == PortesCompra.NoAplica ? suya?.Portes ?? c.Portes : c.Portes, c.CentroCosteId, formaPago, await GestionAsync(c.CompradorId, comprador, c.AtencionDe, c.Referencia, ct).ConfigureAwait(false),
            c.Observaciones ?? suya?.Observaciones, c.NotasInternas));
    }

    // Sin decir quién lo compra, quien lo está haciendo.
    private async Task<GestionDelPedido> GestionAsync(Guid? elegido, DeMaestro comprador, string? atencionDe, string? referencia, CancellationToken ct)
    {
        var quien = elegido is null && await _usuarios.ActualAsync(ct).ConfigureAwait(false) is { Id: not null } actual ? new DeMaestro(actual.Id, actual.Nombre) : comprador;
        return new GestionDelPedido(quien.Id, quien.Nombre, atencionDe, referencia);
    }

    /// <summary>La cabecera con la que ha de quedar un pedido. Lo que ya llevaba se respeta aunque ahora esté de baja.</summary>
    internal async Task<Resultado<CabeceraPedido>> CambiadaAsync(Guid empresaId, ModificarPedidoCompraComando d, PedidoCompra pedido, CancellationToken ct)
    {
        var elegidos = await ElegidosAsync(empresaId, new EleccionDeCabecera(d.AlmacenId, d.TransportistaId, d.FormaPagoId, d.CompradorId), pedido, ct).ConfigureAwait(false);
        if (elegidos.EsFallo)
        {
            return Resultado.Fallo<CabeceraPedido>(elegidos.Error);
        }

        var (almacen, transportista, formaPago, comprador) = elegidos.Valor;
        return Resultado.Ok(new CabeceraPedido(d.FechaPrevista, d.DireccionEntrega, almacen, d.Incoterm, transportista, d.Portes, d.CentroCosteId, formaPago,
            new GestionDelPedido(comprador.Id, comprador.Nombre, d.AtencionDe, d.Referencia), d.Observaciones, d.NotasInternas));
    }

    private sealed record EleccionDeCabecera(Guid? AlmacenId, Guid? TransportistaId, Guid? FormaPagoId, Guid? CompradorId);

    private async Task<Resultado<(DeMaestro Almacen, DeMaestro Transportista, DeMaestro FormaPago, DeMaestro Comprador)>> ElegidosAsync(Guid empresaId, EleccionDeCabecera e, PedidoCompra? actual, CancellationToken ct)
    {
        var almacen = await AlmacenAsync(e.AlmacenId, new DeMaestro(actual?.AlmacenId, actual?.AlmacenNombre), ct).ConfigureAwait(false);
        var transportista = almacen.EsFallo ? almacen : await TransportistaAsync(e.TransportistaId, new DeMaestro(actual?.TransportistaId, actual?.TransportistaNombre), "pedido", ct).ConfigureAwait(false);
        var formaPago = transportista.EsFallo ? transportista : await FormaPagoAsync(e.FormaPagoId, new DeMaestro(actual?.FormaPagoId, actual?.FormaPagoNombre), ct).ConfigureAwait(false);
        var comprador = formaPago.EsFallo ? formaPago : await CompradorAsync(empresaId, e.CompradorId, new DeMaestro(actual?.CompradorId, actual?.CompradorNombre), ct).ConfigureAwait(false);
        return comprador.EsFallo ? Resultado.Fallo<(DeMaestro, DeMaestro, DeMaestro, DeMaestro)>(comprador.Error)
            : Resultado.Ok((almacen.Valor, transportista.Valor, formaPago.Valor, comprador.Valor));
    }

    /// <summary>El almacén en el que ha de entrar la mercancía. Null o vacío = sin decir.</summary>
    internal async Task<Resultado<DeMaestro>> AlmacenAsync(Guid? elegido, DeMaestro actual, CancellationToken ct)
    {
        if (elegido is not { } id || id == Guid.Empty || id == actual.Id)
        {
            return Resultado.Ok(elegido == actual.Id ? actual : DeMaestro.Ninguno);
        }

        var nombre = await _inventario.AlmacenParaPedirAsync(id, ct).ConfigureAwait(false);
        return nombre.EsFallo ? Resultado.Fallo<DeMaestro>(nombre.Error) : Resultado.Ok(new DeMaestro(id, nombre.Valor));
    }

    /// <param name="documento">«pedido» o «albarán».</param>
    internal async Task<Resultado<DeMaestro>> TransportistaAsync(Guid? elegido, DeMaestro actual, string documento, CancellationToken ct)
    {
        if (elegido is not { } id || id == Guid.Empty || id == actual.Id)
        {
            return Resultado.Ok(elegido == actual.Id ? actual : DeMaestro.Ninguno);
        }

        return await _transportistas.ObtenerPorIdAsync(id, ct).ConfigureAwait(false) switch
        {
            null => No($"{TextoPlano.SinAcentos(documento)}.transportista", "No existe ese transportista."),
            { Activo: false } deBaja => No($"{TextoPlano.SinAcentos(documento)}.transportista_de_baja", $"El transportista «{deBaja.Nombre}» está de baja: selecciona otro o deja el {documento} sin transportista."),
            var otro => Resultado.Ok(new DeMaestro(otro.Id, otro.Nombre)),
        };
    }

    internal async Task<Resultado<DeMaestro>> FormaPagoAsync(Guid? elegida, DeMaestro actual, CancellationToken ct)
    {
        if (elegida is not { } id || id == Guid.Empty || id == actual.Id)
        {
            return Resultado.Ok(elegida == actual.Id ? actual : DeMaestro.Ninguno);
        }

        return await _formasPago.ObtenerAsync(id, ct).ConfigureAwait(false) switch
        {
            null => No("forma_pago.no_encontrada", "No existe esa forma de pago."),
            { Activo: false } deBaja => No("forma_pago.de_baja", $"La forma de pago «{deBaja.Nombre}» está de baja: selecciona otra o deja la del proveedor."),
            var forma when !MediosPago.ValeParaPagos(forma.Uso) => No("forma_pago.uso_incompatible", $"La forma de pago «{forma.Nombre}» es solo para cobros de clientes; selecciona una de pago."),
            var forma => Resultado.Ok(new DeMaestro(forma.Id, forma.Nombre)),
        };
    }

    /// <summary>Quién compra. Si el documento es nuevo y no se dice, quien lo está haciendo.</summary>
    internal async Task<Resultado<DeMaestro>> CompradorDeAsync(Guid empresaId, Guid? elegido, DeMaestro actual, bool nuevo, CancellationToken ct) =>
        elegido is null && nuevo && await _usuarios.ActualAsync(ct).ConfigureAwait(false) is { Id: not null } yo ? Resultado.Ok(new DeMaestro(yo.Id, yo.Nombre))
            : await CompradorAsync(empresaId, elegido, actual, ct).ConfigureAwait(false);

    private async Task<Resultado<DeMaestro>> CompradorAsync(Guid empresaId, Guid? elegido, DeMaestro actual, CancellationToken ct)
    {
        if (elegido is not { } id || id == Guid.Empty || id == actual.Id)
        {
            return Resultado.Ok(elegido == actual.Id ? actual : DeMaestro.Ninguno);
        }

        return (await _usuarios.ActivosAsync(empresaId, ct).ConfigureAwait(false)).FirstOrDefault(u => u.Id == id) is { } suyo
            ? Resultado.Ok(new DeMaestro(suyo.Id, suyo.Nombre)) : No("pedido.comprador", "El comprador no es un usuario activo de la empresa.");
    }

    /// <summary>Por qué no se le puede pedir nada a un proveedor. Null = sí se puede.</summary>
    internal async Task<Error?> NoSeLePideAsync(ProveedorDto? proveedor, DateOnly? fecha, CancellationToken ct) => proveedor switch
    {
        null => Error.Validacion("pedido.proveedor_desconocido", "El proveedor indicado no existe."),
        { Activo: false } => TerceroDeBaja.Proveedor(proveedor.Nombre),
        _ => await _bloqueos.ProveedorAsync(proveedor, ProcesoBloqueado.PedidosCompra, fecha, ct).ConfigureAwait(false),
    };

    internal async Task<ProveedorDto?> ProveedorAsync(Guid? id, CancellationToken ct) => id is { } suyo ? await _proveedores.ObtenerAsync(suyo, ct).ConfigureAwait(false) : null;

    /// <summary>El aviso de que un pedido no llega a lo mínimo que sirve su proveedor. Null = llega, o no se puede comparar.</summary>
    internal static string? NoLlegaAlMinimo(PedidoCompra pedido, ProveedorDto? proveedor)
    {
        if (proveedor?.PedidoMinimo is not (> 0m and var minimo))
        {
            return null;
        }

        var divisa = proveedor.Divisa ?? DivisasConocidas.Euro;
        var enEuros = DivisasConocidas.EsEuro(divisa);
        if (!enEuros && !DivisasConocidas.EsLaMisma(divisa, pedido.Divisa))
        {
            return null;
        }

        return (enEuros ? pedido.TotalEnEuros : pedido.Total) >= minimo ? null
            : $"El pedido {pedido.NumeroCompleto} ({pedido.Moneda.Formatear(pedido.Total)}) no alcanza el pedido mínimo de {proveedor.Nombre} ({Redondeo.Formatear(minimo)} {(enEuros ? "€" : divisa)}).";
    }

    /// <summary>El proveedor tal como es hoy: lo que se queda en el pedido.</summary>
    internal static ProveedorDelPedido Retrato(ProveedorDto p) => new(string.IsNullOrWhiteSpace(p.NifFiscal) ? p.NifIva : p.NifFiscal,
        string.Join('\n', DomicilioEnLineas.De(p.Calle, p.CodigoPostal, p.Poblacion, p.Provincia, p.Pais)));

    private static Resultado<DeMaestro> No(string codigo, string mensaje) => Resultado.Fallo<DeMaestro>(Error.Validacion(codigo, mensaje));
}
