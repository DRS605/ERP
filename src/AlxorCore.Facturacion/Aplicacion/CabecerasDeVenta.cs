using AlxorCore.Facturacion.Dominio;
using AlxorCore.Nucleo.Aplicacion;
using AlxorCore.Nucleo.Comun;
using AlxorCore.Nucleo.Resultados;
using AlxorCore.Nucleo.Tiempo;
using AlxorCore.Organizacion.Aplicacion.Modelos;
using AlxorCore.Organizacion.Aplicacion.Puertos;
using AlxorCore.Organizacion.Dominio;
using AlxorCore.Terceros.Aplicacion;
using AlxorCore.Terceros.Dominio;

namespace AlxorCore.Facturacion.Aplicacion;

/// <summary>La forma de pago de un cliente.</summary>
public sealed record FormaPagoHabitual(Guid Id, string Nombre);

/// <summary>Lo habitual en un cliente: lo que llevan sus documentos si no se dice otra cosa.</summary>
public sealed record PropuestaCabecera(Guid? ComercialId, string? ComercialNombre, Guid? TransportistaId, string? TransportistaNombre, string? Incoterm, PortesFactura Portes, string? Observaciones)
{
    /// <summary>Cómo paga aquel al que se le factura si el documento no dice otra cosa. Null = su ficha no lo dice.</summary>
    public FormaPagoHabitual? FormaPago { get; init; }

    /// <summary>El otro cliente al que se factura lo suyo. Null = a él mismo.</summary>
    public ClientePagador? FacturarA { get; init; }

    /// <summary>La moneda en la que se factura a aquel al que se le factura.</summary>
    public string Divisa { get; init; } = DivisasConocidas.Euro;

    /// <summary>El próximo día en que sale su ruta. Null si no tiene o no sale en días fijos.</summary>
    public DateOnly? ProximoReparto { get; init; }
}

/// <summary>Cómo se llama un documento al decir qué le pasa a su cabecera.</summary>
/// <param name="Codigo">Por dónde empiezan sus códigos de error.</param>
/// <param name="Uno">Con su artículo.</param>
internal sealed record DocumentoConCabecera(string Codigo, string Nombre, string Uno)
{
    public static readonly DocumentoConCabecera Albaran = new("albaranventa", "albarán", "un albarán");

    public static readonly DocumentoConCabecera Pedido = new("pedido_venta", "pedido", "un pedido");

    public static readonly DocumentoConCabecera Presupuesto = new("presupuesto", "presupuesto", "un presupuesto");

    public static readonly DocumentoConCabecera Factura = new("factura", "factura", "una factura");

    public static readonly DocumentoConCabecera Devolucion = new("devolucion", "devolución", "una devolución");

    public static readonly DocumentoConCabecera Periodica = new("recurrente", "factura periódica", "una factura periódica");

    /// <summary>«el albarán», «la factura».</summary>
    public string ElNombre => $"{(Uno.StartsWith("una ", StringComparison.Ordinal) ? "la" : "el")} {Nombre}";
}

/// <summary>La cabecera de un presupuesto, de un pedido o de un albarán: lo habitual en el cliente y si vale lo que se elige.</summary>
public sealed class CabecerasDeVenta
{
    private readonly IRepositorioComerciales _comerciales;
    private readonly IRepositorioTransportistas _transportistas;
    private readonly PropuestaTransportista _propuestaTransportista;
    private readonly IRepositorioZonasReparto _zonas;
    private readonly IConsultaFormasPago _formasPago;
    private readonly ICondicionesTerceros _condiciones;
    private readonly IConsultaClientes _clientes;
    private readonly IReloj _reloj;

    public CabecerasDeVenta(IRepositorioComerciales comerciales, IRepositorioTransportistas transportistas, PropuestaTransportista propuestaTransportista, IRepositorioZonasReparto zonas,
        IConsultaFormasPago formasPago, ICondicionesTerceros condiciones, IConsultaClientes clientes, IReloj reloj)
    {
        _clientes = clientes;
        _comerciales = comerciales;
        _transportistas = transportistas;
        _propuestaTransportista = propuestaTransportista;
        _zonas = zonas;
        _formasPago = formasPago;
        _condiciones = condiciones;
        _reloj = reloj;
    }

    /// <summary>Lo habitual en un cliente: su comercial, si sigue de alta, su transportista o el de su ruta, sus portes, su Incoterm, cómo paga y sus observaciones.</summary>
    internal async Task<PropuestaCabecera> DelClienteAsync(Guid empresaId, ClienteDto cliente, CancellationToken ct)
    {
        var comercial = cliente.ComercialId is { } id ? await _comerciales.ObtenerPorIdAsync(id, ct).ConfigureAwait(false) : null;
        comercial = comercial is { Activo: true } ? comercial : null;
        var transportista = await _propuestaTransportista.ParaClienteAsync(cliente, ct).ConfigureAwait(false);
        var otro = cliente.FacturarAId is { } pagadorId ? await _clientes.ObtenerAsync(pagadorId, ct).ConfigureAwait(false) : null;
        var zona = cliente.ZonaRepartoId is { } suya ? await _zonas.ObtenerPorIdAsync(suya, ct).ConfigureAwait(false) : null;
        return new PropuestaCabecera(comercial?.Id, comercial?.Nombre, transportista?.Id, transportista?.Nombre, cliente.Incoterm, CondicionesVentaCliente.Portes(cliente), cliente.ObservacionesDocumentos)
        {
            FormaPago = await HabitualAsync(empresaId, otro ?? cliente, ct).ConfigureAwait(false),
            FacturarA = otro is null ? null : new ClientePagador(otro.Id, otro.Nombre),
            Divisa = (otro ?? cliente).Divisa ?? DivisasConocidas.Euro,
            ProximoReparto = zona is { Activa: true } ? zona.ProximoReparto(_reloj.Hoy) : null,
        };
    }

    /// <summary>Un presupuesto anterior a que llevaran cabecera se queda con la habitual del cliente, que es la que ha enseñado hasta ahora.</summary>
    internal async Task<CabeceraPresupuesto> CompletarAsync(Presupuesto presupuesto, CancellationToken ct)
    {
        if (presupuesto.Cabecera is null)
        {
            presupuesto.EstablecerCabecera(await _clientes.ObtenerAsync(presupuesto.ClienteId, ct).ConfigureAwait(false) is { } cliente
                ? EdicionPresupuestos.DeSuFicha(await DelClienteAsync(presupuesto.EmpresaId, cliente, ct).ConfigureAwait(false)) : new CabeceraPresupuesto());
        }

        return presupuesto.Cabecera!;
    }

    /// <summary>El idioma en el que un cliente recibe sus documentos. Null = en español.</summary>
    internal async Task<string?> IdiomaAsync(Guid clienteId, CancellationToken ct) => (await _clientes.ObtenerAsync(clienteId, ct).ConfigureAwait(false))?.Idioma;

    /// <summary>Cómo paga un cliente si no se dice otra cosa: lo que tenga puesto en esta empresa o, si no, su ficha. Igual que al facturarle.</summary>
    internal async Task<FormaPagoHabitual?> HabitualAsync(Guid empresaId, ClienteDto cliente, CancellationToken ct)
    {
        var condiciones = await _condiciones.ClienteAsync(empresaId, cliente.Id, ct).ConfigureAwait(false);
        return (condiciones?.FormaPagoId ?? cliente.FormaPagoDefectoId) is { } id && await _formasPago.ObtenerAsync(id, ct).ConfigureAwait(false) is { } forma && MediosPago.ValeParaCobros(forma.Uso)
            ? new FormaPagoHabitual(forma.Id, forma.Nombre) : null;
    }

    /// <summary>La forma de pago habitual de un cliente. Null si no la tiene.</summary>
    public async Task<FormaPagoHabitual?> HabitualAsync(Guid empresaId, Guid clienteId, CancellationToken ct = default) =>
        await _clientes.ObtenerAsync(clienteId, ct).ConfigureAwait(false) is { } cliente ? await HabitualAsync(empresaId, cliente, ct).ConfigureAwait(false) : null;

    internal async Task<string?> NombreHabitualAsync(Guid empresaId, Guid clienteId, CancellationToken ct) => (await HabitualAsync(empresaId, clienteId, ct).ConfigureAwait(false))?.Nombre;

    /// <summary>La forma de pago habitual de cada uno de esos clientes. Los que no tienen no están.</summary>
    internal async Task<IReadOnlyDictionary<Guid, Guid>> HabitualesAsync(Guid empresaId, IReadOnlyCollection<ClienteDto> clientes, CancellationToken ct)
    {
        var condiciones = await _condiciones.ClientesAsync(empresaId, clientes.Select(c => c.Id).Distinct().ToList(), ct).ConfigureAwait(false);
        return clientes.DistinctBy(c => c.Id).Select(c => (c.Id, Forma: condiciones.GetValueOrDefault(c.Id)?.FormaPagoId ?? c.FormaPagoDefectoId)).Where(x => x.Forma is not null).ToDictionary(x => x.Id, x => x.Forma!.Value);
    }

    /// <param name="actual">El que ya lleva el documento o trae el pedido: se respeta aunque ahora esté de baja.</param>
    internal async Task<Resultado<(Guid? Id, string? Nombre)>> ComercialAsync(DocumentoConCabecera documento, Guid? elegido, Guid? actual, string? nombre, CancellationToken ct)
    {
        if (elegido is not { } id || id == Guid.Empty)
        {
            return Resultado.Ok<(Guid?, string?)>((null, null));
        }

        return id == actual ? Resultado.Ok<(Guid?, string?)>((actual, nombre)) : await _comerciales.ObtenerPorIdAsync(id, ct).ConfigureAwait(false) switch
        {
            null => Resultado.Fallo<(Guid?, string?)>(Error.Validacion($"{documento.Codigo}.comercial", "No existe ese comercial.")),
            { Activo: false } deBaja => Resultado.Fallo<(Guid?, string?)>(Error.Validacion($"{documento.Codigo}.comercial_de_baja",
                $"El comercial «{deBaja.Nombre}» está de baja: selecciona otro o deja {documento.ElNombre} sin comercial.")),
            var otro => Resultado.Ok<(Guid?, string?)>((otro.Id, otro.Nombre)),
        };
    }

    /// <param name="actual">El que ya lleva el documento o trae el pedido: se respeta aunque ahora esté de baja.</param>
    internal async Task<Resultado<(Guid? Id, string? Nombre)>> TransportistaAsync(DocumentoConCabecera documento, Guid? elegido, Guid? actual, string? nombre, CancellationToken ct)
    {
        if (elegido is not { } id || id == Guid.Empty)
        {
            return Resultado.Ok<(Guid?, string?)>((null, null));
        }

        return id == actual ? Resultado.Ok<(Guid?, string?)>((actual, nombre)) : await _transportistas.ObtenerPorIdAsync(id, ct).ConfigureAwait(false) switch
        {
            null => Resultado.Fallo<(Guid?, string?)>(Error.Validacion($"{documento.Codigo}.transportista", "No existe ese transportista.")),
            { Activo: false } deBaja => Resultado.Fallo<(Guid?, string?)>(Error.Validacion($"{documento.Codigo}.transportista_de_baja",
                $"El transportista «{deBaja.Nombre}» está de baja: selecciona otro o deja {documento.ElNombre} sin transportista.")),
            var otro => Resultado.Ok<(Guid?, string?)>((otro.Id, otro.Nombre)),
        };
    }

    /// <param name="elegida">Null o vacía = la del cliente cuando se facture.</param>
    /// <param name="actual">La que ya lleva el documento o trae el pedido: se respeta aunque ahora esté de baja.</param>
    internal async Task<Resultado<(Guid? Id, string? Nombre)>> FormaPagoAsync(Guid? elegida, Guid? actual, string? nombre, CancellationToken ct)
    {
        if (elegida is not { } id || id == Guid.Empty)
        {
            return Resultado.Ok<(Guid?, string?)>((null, null));
        }

        return id == actual ? Resultado.Ok<(Guid?, string?)>((actual, nombre)) : await _formasPago.ObtenerAsync(id, ct).ConfigureAwait(false) switch
        {
            null => Resultado.Fallo<(Guid?, string?)>(Error.Validacion("forma_pago.no_encontrada", "No existe esa forma de pago.")),
            { Activo: false } deBaja => Resultado.Fallo<(Guid?, string?)>(Error.Validacion("forma_pago.de_baja", $"La forma de pago «{deBaja.Nombre}» está de baja: selecciona otra o deja la del cliente.")),
            var forma when !MediosPago.ValeParaCobros(forma.Uso) => Resultado.Fallo<(Guid?, string?)>(NoCobra(forma)),
            var forma => Resultado.Ok<(Guid?, string?)>((forma.Id, forma.Nombre)),
        };
    }

    /// <summary>Cómo se cobra algo que sale de varios documentos: como digan, si coinciden. Null = como diga la ficha del cliente, que es la misma se haya puesto en ellos o no.</summary>
    /// <param name="documentos">Cuál es cada uno («El albarán A2026/3»), su forma de pago y cómo se llama.</param>
    internal async Task<Resultado<Guid?>> FormaPagoComunAsync(Guid empresaId, Guid clienteId, IReadOnlyList<(string Cual, Guid? FormaPagoId, string? Nombre)> documentos, string codigoError, CancellationToken ct)
    {
        var primero = documentos[0];
        if (documentos.All(d => d.FormaPagoId == primero.FormaPagoId))
        {
            return Resultado.Ok(primero.FormaPagoId);
        }

        var habitual = await HabitualAsync(empresaId, clienteId, ct).ConfigureAwait(false);
        foreach (var otro in documentos.Where(d => (d.FormaPagoId ?? habitual?.Id) != (primero.FormaPagoId ?? habitual?.Id)))
        {
            var suyo = $"{char.ToLowerInvariant(otro.Cual[0])}{otro.Cual[1..]}";
            return Resultado.Fallo<Guid?>(Error.Validacion(codigoError, $"{primero.Cual} se cobra {Como(primero.Nombre)} y {suyo}, {Como(otro.Nombre)}: selecciona la forma de cobro de la factura."));
        }

        return Resultado.Ok<Guid?>(null);

        string Como(string? nombre) => (nombre ?? habitual?.Nombre) is { } suya ? $"con «{suya}»" : "sin forma de pago";
    }

    private static Error NoCobra(FormaPagoDto forma) =>
        Error.Validacion("forma_pago.uso_incompatible", $"La forma de pago «{forma.Nombre}» es solo para pagos a proveedores; selecciona una de cobro.");
}
