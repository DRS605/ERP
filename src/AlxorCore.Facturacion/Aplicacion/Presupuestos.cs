using AlxorCore.Facturacion.Dominio;
using AlxorCore.Nucleo.Aplicacion;
using AlxorCore.Nucleo.Comun;
using AlxorCore.Nucleo.Resultados;
using AlxorCore.Nucleo.Tiempo;
using AlxorCore.Terceros.Aplicacion;

namespace AlxorCore.Facturacion.Aplicacion;

/// <summary>Vista de una línea de presupuesto.</summary>
public sealed record LineaPresupuestoDto(
    string Descripcion, decimal Cantidad, decimal PrecioUnitario, decimal PorcentajeDescuento,
    string CodigoIva, decimal PorcentajeIva, decimal Base, decimal CuotaIva, Guid? ProductoId = null, KitDeLinea? Kit = null, string? ReferenciaCliente = null)
{
    public Guid Id { get; init; }

    /// <summary>Lo entregado con albaranes hechos directamente del presupuesto.</summary>
    public decimal CantidadServida { get; init; }

    /// <summary>Lo que está en pedidos.</summary>
    public decimal CantidadPedida { get; init; }

    /// <summary>Lo que el cliente ya no quiere, y por qué.</summary>
    public decimal CantidadCerrada { get; init; }

    public string? MotivoCerrada { get; init; }

    /// <summary>Lo que aún se puede pedir o entregar. Cero si el presupuesto ya no admite nada más.</summary>
    public decimal Pendiente { get; init; }

    /// <summary>El precio sin los cargos y abonos del presupuesto que van dentro de él.</summary>
    public decimal PrecioSinCargos { get; init; }

    /// <summary>Los cargos y abonos que lleva en su precio o en su coste.</summary>
    public IReadOnlyList<CargoDeLinea> Cargos { get; init; } = [];
}

/// <summary>Otra versión del mismo presupuesto.</summary>
public sealed record VersionPresupuesto(Guid Id, string NumeroCompleto, int Version, DateOnly Fecha, string Situacion, decimal Total, string Divisa = DivisasConocidas.Euro);

/// <summary>Vista de un presupuesto.</summary>
public sealed record PresupuestoDto(
    Guid Id, string NumeroCompleto, Guid ClienteId, string ClienteNombre, DateOnly Fecha, DateOnly Validez,
    string Estado, decimal BaseImponible, decimal CuotaIva, decimal Total, Guid? FacturaId, IReadOnlyList<LineaPresupuestoDto> Lineas)
{
    /// <summary>Queda algo que se puede pedir o entregar.</summary>
    public bool ConPendiente { get; init; }

    /// <summary>El impuesto de los envases de plástico que se añadirá en la factura. Solo al consultar uno.</summary>
    public string? MencionPlastico { get; init; }

    /// <summary>Sus cargos y abonos: los que van aparte, los que están en el precio de sus líneas y los que solo son coste.</summary>
    public IReadOnlyList<CargoVentaDto> Cargos { get; init; } = [];

    /// <summary>Lo que suman las líneas, sin los cargos y abonos que van aparte.</summary>
    public decimal NetoLineas { get; init; }

    /// <summary>En qué está: como el estado, pero dice si ha caducado y, una vez aceptado, en qué acabó.</summary>
    public string Situacion { get; init; } = nameof(EstadoPresupuesto.Borrador);

    /// <summary>Se puede aceptar o rechazar: el cliente no ha contestado.</summary>
    public bool Abierto { get; init; }

    public int Version { get; init; } = 1;

    /// <summary>Todas sus versiones, la última primero. Vacío si solo hay esta. Solo al consultar uno.</summary>
    public IReadOnlyList<VersionPresupuesto> Versiones { get; init; } = [];

    /// <summary>Quién lo lleva, dónde se entregaría, cómo se pagaría y lo que se le dice al cliente.</summary>
    public CabeceraPresupuesto? Cabecera { get; init; }

    /// <summary>El cliente al que se facturaría, si no es el que lo recibe.</summary>
    public Guid? FacturarAId { get; init; }

    public string? FacturarANombre { get; init; }

    /// <summary>A quien se facturaría: al otro cliente o, si no lo hay, al que lo recibe.</summary>
    public Guid PagadorId => FacturarAId ?? ClienteId;

    /// <summary>El idioma en el que lo recibe el cliente. Null = en español. Solo al consultar uno.</summary>
    public string? Idioma { get; init; }

    /// <summary>Cómo paga el cliente al que se facturaría si el presupuesto no lo dice. Solo al consultar uno.</summary>
    public string? FormaPagoCliente { get; init; }

    public DateTimeOffset? EnviadoEn { get; init; }

    public string? EnviadoA { get; init; }

    public DateTimeOffset? RechazadoEn { get; init; }

    public string? MotivoRechazo { get; init; }

    /// <summary>Lo que suma por cada tipo de IVA, como se le ofreció.</summary>
    public required TotalesVenta Totales { get; init; }

    /// <summary>En la que están todos sus importes.</summary>
    public string Divisa { get; init; } = DivisasConocidas.Euro;

    /// <summary>Las unidades de su moneda que se dan por un euro.</summary>
    public decimal Cambio { get; init; } = 1m;

    /// <summary>Se ha acordado ese cambio con el cliente: es también el de los documentos que salgan de él.</summary>
    public bool CambioPactado { get; init; }

    /// <summary>Lo que pesa y abulta.</summary>
    public CargaDeVenta? Carga { get; init; }

    /// <param name="hoy">Para saber si ha caducado.</param>
    public static PresupuestoDto Desde(Presupuesto p, DateOnly hoy)
    {
        ArgumentNullException.ThrowIfNull(p);
        var cargos = CargoVentaDto.De(p, p.CargosAparte, p.Lineas.Select(l => (l.Cantidad, l.PorcentajeDescuento, l.Cargos)));
        return new PresupuestoDto(p.Id, p.NumeroCompleto, p.ClienteId, p.ClienteNombre, p.Fecha, p.Validez, p.Estado.ToString(), p.BaseImponible, p.CuotaIva, p.Total, p.FacturaId,
            p.Lineas.Select(l => new LineaPresupuestoDto(l.Descripcion, l.Cantidad, l.PrecioUnitario, l.PorcentajeDescuento, l.CodigoIva, l.PorcentajeIva, l.Base, l.CuotaIva, l.ProductoId, l.Kit, l.ReferenciaCliente)
            {
                Id = l.Id,
                CantidadServida = l.CantidadServida,
                CantidadPedida = l.CantidadPedida,
                CantidadCerrada = l.CantidadCerrada,
                MotivoCerrada = l.MotivoCerrada,
                Pendiente = p.Recuperable ? l.Pendiente : 0m,
                PrecioSinCargos = l.PrecioSinCargos,
                Cargos = l.Cargos,
            }).ToList())
        {
            ConPendiente = p.Recuperable && p.ConPendiente,
            NetoLineas = p.NetoLineas,
            Cargos = cargos,
            Situacion = p.Situacion(hoy),
            Abierto = p.Abierto,
            Version = p.Version,
            Cabecera = p.Cabecera,
            FacturarAId = p.FacturarAId,
            FacturarANombre = p.FacturarANombre,
            EnviadoEn = p.EnviadoEn,
            EnviadoA = p.EnviadoA,
            RechazadoEn = p.RechazadoEn,
            MotivoRechazo = p.MotivoRechazo,
            Divisa = p.Divisa,
            Cambio = p.Moneda.PorEuro,
            CambioPactado = p.CambioPactado,
            Totales = new TotalesVenta(p.BaseImponible, p.CuotaIva, p.CuotaRecargo, p.Total, p.Impuestos.Count > 0 ? p.Impuestos : SegunSusLineas(p, cargos)) { Suplidos = p.TotalSuplidos },
            Carga = CargaDeVenta.De(p.Lineas.Select(l => (l.ProductoId, l.Medidas, l.Cantidad))),
        };
    }

    /// <summary>Lo que suman por cada tipo de IVA los presupuestos anteriores a que se guardara: no llevaban recargo de equivalencia.</summary>
    private static List<IvaDeTotal> SegunSusLineas(Presupuesto p, IReadOnlyList<CargoVentaDto> cargos) =>
        p.Lineas.Select(l => (l.CodigoIva, l.PorcentajeIva, l.Base, Cuota: l.CuotaIva))
            .Concat(cargos.Where(c => c.Destino == DestinoCargo.Aparte).Select(c => (c.CodigoIva, PorcentajeIva: c.PorcentajeIva ?? 0m, Base: c.Importe, Cuota: Redondeo.Dos(c.Importe * (c.PorcentajeIva ?? 0m) / 100m))))
            .GroupBy(l => (l.CodigoIva, l.PorcentajeIva))
            .Select(g => new IvaDeTotal(g.Key.CodigoIva, g.Key.PorcentajeIva, g.Sum(l => l.Base), g.Sum(l => l.Cuota), 0m, 0m))
            .OrderByDescending(i => i.Porcentaje).ThenBy(i => i.CodigoIva, StringComparer.Ordinal).ToList();
}

/// <summary>Resumen de presupuesto para listados.</summary>
/// <param name="Total">Con impuestos, en euros.</param>
public sealed record PresupuestoResumen(
    Guid Id, string NumeroCompleto, DateOnly Fecha, DateOnly Validez, string ClienteNombre, decimal Total, string Estado, Guid? FacturaId, Guid? ClienteId = null)
{
    /// <summary>Se ha aceptado, pero queda algo que no se ha pedido ni entregado.</summary>
    public bool FaltaAlgo { get; init; }

    /// <summary>En qué está: como el estado, pero dice si ha caducado y, una vez aceptado, en qué acabó o cuánto falta.</summary>
    public string Situacion { get; init; } = nameof(EstadoPresupuesto.Borrador);

    /// <summary>Se espera la respuesta del cliente, o que se le mande.</summary>
    public bool Abierto { get; init; }

    public int Version { get; init; } = 1;

    public string? Referencia { get; init; }

    public string? AtencionDe { get; init; }

    public string? ComercialNombre { get; init; }

    public string? FormaPagoNombre { get; init; }

    /// <summary>El cliente al que se facturaría, si no es el que lo recibe.</summary>
    public string? FacturarANombre { get; init; }

    public int Lineas { get; init; }

    /// <summary>Lo que suma, sin impuestos y en euros.</summary>
    public decimal Base { get; init; }

    /// <summary>Lo que aún no se ha pedido ni entregado, sin impuestos y en euros: entero mientras no se ha aceptado.</summary>
    public decimal BasePendiente { get; init; }

    public string Divisa { get; init; } = DivisasConocidas.Euro;

    /// <summary>Lo que suma en su moneda, sin impuestos, si no es el euro.</summary>
    public decimal? BaseDivisa { get; init; }

    /// <summary>Con impuestos, en su moneda, si no es el euro.</summary>
    public decimal? TotalDivisa { get; init; }

    public DateTimeOffset? EnviadoEn { get; init; }

    public string? MotivoRechazo { get; init; }

    /// <summary>Los pedidos o la factura en que acabó: «Pedido PV2026/00004».</summary>
    public string? AcaboEn { get; init; }

    public static PresupuestoResumen De(Presupuesto p, DateOnly hoy)
    {
        ArgumentNullException.ThrowIfNull(p);
        return new PresupuestoResumen(p.Id, p.NumeroCompleto, p.Fecha, p.Validez, p.ClienteNombre, p.Moneda.AEuros(p.Total), p.Estado.ToString(), p.FacturaId, p.ClienteId)
        {
            FaltaAlgo = !p.Abierto && p.Recuperable && p.ConPendiente,
            Situacion = p.Situacion(hoy),
            Abierto = p.Abierto,
            Version = p.Version,
            Referencia = p.Cabecera?.Referencia,
            AtencionDe = p.Cabecera?.AtencionDe,
            ComercialNombre = p.Cabecera?.ComercialNombre,
            FormaPagoNombre = p.Cabecera?.FormaPagoNombre,
            FacturarANombre = p.FacturarANombre,
            Lineas = p.Lineas.Count,
            Base = p.Moneda.AEuros(p.BaseImponible),
            BasePendiente = p.Moneda.AEuros(p.BasePendiente),
            Divisa = p.Divisa,
            BaseDivisa = p.Moneda.EsEuro ? null : p.BaseImponible,
            TotalDivisa = p.Moneda.EsEuro ? null : p.Total,
            EnviadoEn = p.EnviadoEn,
            MotivoRechazo = p.MotivoRechazo,
        };
    }
}

/// <param name="HayMas">Hay más de los que se devuelven: conviene acotar la búsqueda.</param>
public sealed record ListaPresupuestos(IReadOnlyList<PresupuestoResumen> Presupuestos, bool HayMas);

/// <summary>En qué están los presupuestos que se buscan.</summary>
public enum PresupuestosBuscados
{
    /// <summary>Los que el cliente aún no ha contestado, hayan caducado o no.</summary>
    Abiertos = 1,
    Borradores = 2,

    /// <summary>Los tiene el cliente y siguen valiendo.</summary>
    Enviados = 3,
    Caducados = 4,
    Aceptados = 5,
    Rechazados = 6,

    /// <summary>De los que hay una versión más nueva.</summary>
    Sustituidos = 7,

    /// <summary>Aceptados solo en parte: queda algo que ni se ha pedido ni se ha entregado, y no se ha dado por cerrado.</summary>
    AceptadosEnParte = 8,
}

/// <summary>Qué presupuestos se buscan.</summary>
/// <param name="ClienteId">Los que se le hacen a ese cliente y los que se le facturarían.</param>
/// <param name="CaducaHasta">Los que siguen abiertos y dejan de valer ese día o antes.</param>
/// <param name="Situacion">Null = todos menos las versiones que ya se sustituyeron por otra.</param>
/// <param name="Texto">En el número, la referencia, el cliente, a quién se dirige y los artículos.</param>
public sealed record FiltroPresupuestos(DateOnly? Desde = null, DateOnly? Hasta = null, DateOnly? CaducaHasta = null, Guid? ClienteId = null, PresupuestosBuscados? Situacion = null,
    Guid? ComercialId = null, string? Texto = null)
{
    public const int Maximo = 1000;

    /// <summary>Cuántos se devuelven como mucho.</summary>
    public int Limite { get; init; } = Maximo;
}

/// <summary>Repositorio de presupuestos (escritura).</summary>
public interface IRepositorioPresupuestos
{
    Task<Presupuesto?> ObtenerPorIdAsync(Guid id, CancellationToken ct = default);

    /// <summary>Presupuestos (con seguimiento) que se facturaron enteros con esa factura o cobraron con ella sus cargos de importe fijo.</summary>
    Task<IReadOnlyList<Presupuesto>> ListarPorFacturaAsync(Guid facturaId, CancellationToken ct = default);

    /// <summary>Esos presupuestos, para cambiarlos.</summary>
    Task<IReadOnlyList<Presupuesto>> ListarPorIdsAsync(Guid empresaId, IReadOnlyCollection<Guid> ids, CancellationToken ct = default);

    /// <summary>Los de un cliente con algo que se puede pasar a un pedido o a un albarán, del más antiguo al más reciente, solo para leer.</summary>
    /// <param name="papel">Los que se le hicieron a ese cliente o los que se le facturan.</param>
    Task<IReadOnlyList<Presupuesto>> ListarRecuperablesAsync(Guid empresaId, Guid clienteId, PapelCliente papel, CancellationToken ct = default);

    void Agregar(Presupuesto presupuesto);

    void Eliminar(Presupuesto presupuesto);

    /// <summary>Todas las versiones de un presupuesto, para cambiarlas, de la primera a la última.</summary>
    /// <param name="originalId">La primera.</param>
    Task<IReadOnlyList<Presupuesto>> ListarVersionesAsync(Guid empresaId, Guid originalId, CancellationToken ct = default);

    /// <summary>Ha salido de él algún pedido, albarán o factura, aunque ya no valgan.</summary>
    Task<bool> TieneDocumentosAsync(Guid id, CancellationToken ct = default);

    /// <summary>El número que le toca al siguiente de la serie. Queda reservado hasta que se guarda, y si no se guarda lo lleva otro.</summary>
    Task<int> SiguienteNumeroAsync(Guid empresaId, NumeracionSerie serie, CancellationToken ct = default);
}

/// <summary>Consultas de lectura de presupuestos.</summary>
public interface IConsultaPresupuestos
{
    Task<PresupuestoDto?> ObtenerAsync(Guid id, CancellationToken ct = default);

    Task<IReadOnlyList<PresupuestoResumen>> ListarAsync(Guid empresaId, CancellationToken ct = default);

    Task<ListaPresupuestos> BuscarAsync(Guid empresaId, FiltroPresupuestos filtro, CancellationToken ct = default);

    /// <summary>Todas las versiones del presupuesto, la última primero. Vacío si solo hay una.</summary>
    Task<IReadOnlyList<VersionPresupuesto>> VersionesAsync(Guid id, CancellationToken ct = default);
}

/// <summary>Caso de uso: listar presupuestos.</summary>
public sealed class ListarPresupuestos
{
    private readonly IConsultaPresupuestos _consulta;

    public ListarPresupuestos(IConsultaPresupuestos consulta) => _consulta = consulta;

    public Task<IReadOnlyList<PresupuestoResumen>> EjecutarAsync(Guid empresaId, CancellationToken ct = default) =>
        _consulta.ListarAsync(empresaId, ct);

    public Task<ListaPresupuestos> BuscarAsync(Guid empresaId, FiltroPresupuestos filtro, CancellationToken ct = default) =>
        _consulta.BuscarAsync(empresaId, filtro, ct);
}

/// <summary>Caso de uso: obtener un presupuesto.</summary>
public sealed class ObtenerPresupuesto
{
    private readonly IConsultaPresupuestos _consulta;
    private readonly PlasticoEnVentas _plastico;
    private readonly CabecerasDeVenta _cabeceras;
    private readonly IConsultaClientes _clientes;

    public ObtenerPresupuesto(IConsultaPresupuestos consulta, PlasticoEnVentas plastico, CabecerasDeVenta cabeceras, IConsultaClientes clientes)
    {
        _consulta = consulta;
        _plastico = plastico;
        _cabeceras = cabeceras;
        _clientes = clientes;
    }

    public async Task<Resultado<PresupuestoDto>> EjecutarAsync(Guid empresaId, Guid id, CancellationToken ct = default)
    {
        if (await _consulta.ObtenerAsync(id, ct).ConfigureAwait(false) is not { } p)
        {
            return Resultado.Fallo<PresupuestoDto>(DecidirPresupuesto.NoExiste());
        }

        // Los anteriores a que llevara cabecera enseñan la que tendrá lo que salga de ellos: la de la ficha del cliente.
        var cabecera = p.Cabecera ?? (await _clientes.ObtenerAsync(p.ClienteId, ct).ConfigureAwait(false) is { } cliente
            ? EdicionPresupuestos.DeSuFicha(await _cabeceras.DelClienteAsync(empresaId, cliente, ct).ConfigureAwait(false)) : new CabeceraPresupuesto());
        return Resultado.Ok(p with
        {
            Cabecera = cabecera,
            MencionPlastico = await _plastico.EnOfertaAsync(empresaId, p.PagadorId, p.ClienteId, p.Fecha, p.Lineas.Select(l => (l.ProductoId, l.Cantidad, l.Kit)), ct).ConfigureAwait(false),
            Idioma = await _cabeceras.IdiomaAsync(p.ClienteId, ct).ConfigureAwait(false),
            FormaPagoCliente = cabecera.FormaPagoId is null ? await _cabeceras.NombreHabitualAsync(empresaId, p.PagadorId, ct).ConfigureAwait(false) : null,
            Versiones = await _consulta.VersionesAsync(id, ct).ConfigureAwait(false),
        });
    }
}

/// <summary>Lo que pasa con un presupuesto ya hecho: se le manda al cliente, dice que no, cambia de idea, o no llega a salir.</summary>
public sealed class DecidirPresupuesto
{
    private readonly IRepositorioPresupuestos _presupuestos;
    private readonly IRepositorioAlbaranesVenta _albaranes;
    private readonly CabecerasDeVenta _cabeceras;
    private readonly IUnidadDeTrabajoFacturacion _unidad;
    private readonly IReloj _reloj;

    public DecidirPresupuesto(IRepositorioPresupuestos presupuestos, IRepositorioAlbaranesVenta albaranes, CabecerasDeVenta cabeceras, IUnidadDeTrabajoFacturacion unidad, IReloj reloj)
    {
        _cabeceras = cabeceras;
        _presupuestos = presupuestos;
        _albaranes = albaranes;
        _unidad = unidad;
        _reloj = reloj;
    }

    internal static Error NoExiste() => Error.NoEncontrado("presupuesto.no_encontrado", "El presupuesto no existe.");

    /// <summary>Lo que se dice al aceptar uno que ya no valía: no se impide, porque lo decide quien vende.</summary>
    internal static string Caduco(Presupuesto presupuesto) => $"El presupuesto {presupuesto.NumeroCompleto} valía hasta el {presupuesto.Validez:dd/MM/yyyy} y se ha aceptado con sus precios.";

    /// <summary>Se le ha mandado por correo. Si ya no está pendiente, no cambia.</summary>
    public Task<Resultado> AnotarEnvioAsync(Guid empresaId, Guid id, string? destinatarios, CancellationToken ct = default) =>
        CambiarAsync(empresaId, id, p =>
        {
            p.AnotarEnvio(_reloj.AhoraUtc, destinatarios);
            return Resultado.Ok();
        }, ct);

    /// <summary>Se le ha dado de otra manera: en mano, por teléfono, por otro correo.</summary>
    public Task<Resultado> MarcarEnviadoAsync(Guid empresaId, Guid id, CancellationToken ct = default) =>
        CambiarAsync(empresaId, id, p =>
        {
            if (p.Estado != EstadoPresupuesto.Borrador)
            {
                return Resultado.Fallo(Error.Conflicto("presupuesto.no_borrador", $"El presupuesto {p.NumeroCompleto} no es un borrador."));
            }

            p.AnotarEnvio(_reloj.AhoraUtc, null);
            return Resultado.Ok();
        }, ct);

    /// <summary>El cliente ya no quiere lo que falta de esas líneas, o de todas: deja de esperarse.</summary>
    public Task<Resultado> DarPorCerradoAsync(Guid empresaId, Guid id, IReadOnlyList<Guid>? lineaIds, string? motivo, CancellationToken ct = default) =>
        CambiarAsync(empresaId, id, p => p.DarPorCerrado(lineaIds, motivo), ct);

    public Task<Resultado> VolverABorradorAsync(Guid empresaId, Guid id, CancellationToken ct = default) => CambiarAsync(empresaId, id, p => p.VolverABorrador(), ct);

    public Task<Resultado> RechazarAsync(Guid empresaId, Guid id, string? motivo, CancellationToken ct = default) => CambiarAsync(empresaId, id, p => p.Rechazar(motivo, _reloj.AhoraUtc), ct);

    public Task<Resultado> VolverAAbrirAsync(Guid empresaId, Guid id, CancellationToken ct = default) => CambiarAsync(empresaId, id, p => p.VolverAAbrir(), ct);

    /// <summary>Le da más días o apunta lo que se habla con el cliente, aunque ya lo tenga.</summary>
    public Task<Resultado> SeguirAsync(Guid empresaId, Guid id, DateOnly? validez, string? notasInternas, CancellationToken ct = default) =>
        CambiarAsync(empresaId, id, p => p.Seguir(validez ?? p.Validez, notasInternas), ct);

    /// <summary>Cambia solo hasta cuándo vale.</summary>
    public Task<Resultado> PonerValidezAsync(Guid empresaId, Guid id, DateOnly validez, CancellationToken ct = default) =>
        CambiarAsync(empresaId, id, p => p.Seguir(validez, p.Cabecera?.NotasInternas), ct);

    /// <summary>Borra un borrador que el cliente no ha visto. Si era una versión nueva, la anterior vuelve a estar como estaba.</summary>
    public async Task<Resultado> EliminarAsync(Guid empresaId, Guid id, CancellationToken ct = default)
    {
        await _albaranes.BloquearAsync(empresaId, ct).ConfigureAwait(false);
        if (await _presupuestos.ObtenerPorIdAsync(id, ct).ConfigureAwait(false) is not { } presupuesto)
        {
            return Resultado.Fallo(NoExiste());
        }

        if (presupuesto.PuedeBorrarse() is { EsFallo: true } no)
        {
            return no;
        }

        if (await _presupuestos.TieneDocumentosAsync(id, ct).ConfigureAwait(false))
        {
            return Resultado.Fallo(Error.Conflicto("presupuesto.no_borrable", $"El presupuesto {presupuesto.NumeroCompleto} ha generado otros documentos y se conserva en su trazabilidad: si no procede, recházalo."));
        }

        if (presupuesto.OriginalId is { } original)
        {
            (await _presupuestos.ListarVersionesAsync(empresaId, original, ct).ConfigureAwait(false)).LastOrDefault(v => v.Version < presupuesto.Version)?.Restaurar();
        }

        _presupuestos.Eliminar(presupuesto);
        await _unidad.GuardarCambiosAsync(ct).ConfigureAwait(false);
        return Resultado.Ok();
    }

    /// <summary>De uno en uno con lo que lo entrega o lo convierte en otro documento.</summary>
    private async Task<Resultado> CambiarAsync(Guid empresaId, Guid id, Func<Presupuesto, Resultado> cambio, CancellationToken ct)
    {
        await _albaranes.BloquearAsync(empresaId, ct).ConfigureAwait(false);
        if (await _presupuestos.ObtenerPorIdAsync(id, ct).ConfigureAwait(false) is not { } presupuesto)
        {
            return Resultado.Fallo(NoExiste());
        }

        await _cabeceras.CompletarAsync(presupuesto, ct).ConfigureAwait(false);
        if (cambio(presupuesto) is { EsFallo: true } no)
        {
            return no;
        }

        await _unidad.GuardarCambiosAsync(ct).ConfigureAwait(false);
        return Resultado.Ok();
    }
}

/// <summary>Cómo se factura un presupuesto que se acepta.</summary>
/// <param name="DiasVencimiento">Solo cuenta si no hay forma de pago ni plazo del cliente. Null = al contado.</param>
public sealed record AceptarPresupuestoComando(string? Serie = null, int? DiasVencimiento = null, DateOnly? FechaEmision = null);

/// <summary>Caso de uso: aceptar un presupuesto convirtiéndolo en factura. La mercancía sale con ella.</summary>
public sealed class AceptarPresupuesto
{
    private readonly IRepositorioPresupuestos _presupuestos;
    private readonly IRepositorioAlbaranesVenta _albaranes;
    private readonly EmitirFactura _emitirFactura;
    private readonly CabecerasDeVenta _cabeceras;
    private readonly IAvisosPeticion _avisos;
    private readonly IReloj _reloj;

    public AceptarPresupuesto(IRepositorioPresupuestos presupuestos, IRepositorioAlbaranesVenta albaranes, CabecerasDeVenta cabeceras, EmitirFactura emitirFactura, IAvisosPeticion avisos, IReloj reloj)
    {
        _presupuestos = presupuestos;
        _albaranes = albaranes;
        _emitirFactura = emitirFactura;
        _cabeceras = cabeceras;
        _avisos = avisos;
        _reloj = reloj;
    }

    public async Task<Resultado<FacturaDto>> EjecutarAsync(Guid empresaId, Guid id, AceptarPresupuestoComando comando, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(comando);

        // Que nadie lo esté entregando ni pasando a un pedido a la vez.
        await _albaranes.BloquearAsync(empresaId, ct).ConfigureAwait(false);
        if (await _presupuestos.ObtenerPorIdAsync(id, ct).ConfigureAwait(false) is not { } presupuesto)
        {
            return Resultado.Fallo<FacturaDto>(DecidirPresupuesto.NoExiste());
        }

        if (presupuesto.PuedeAceptarse() is { EsFallo: true } no)
        {
            return Resultado.Fallo<FacturaDto>(no.Error);
        }

        var caducado = presupuesto.Caducado(_reloj.Hoy);
        var ids = presupuesto.Lineas.ToDictionary(l => l.Id, _ => Guid.NewGuid());
        var lineas = presupuesto.Lineas
            .Select(l => new LineaComando(l.Cantidad, l.Descripcion, l.PrecioUnitario, l.CodigoIva, l.PorcentajeDescuento, l.ProductoId)
            {
                Id = ids[l.Id],
                Instantanea = l.Instantanea(),
                Origen = new OrigenDeLinea(null, null, presupuesto.Cabecera?.Referencia, new PresupuestoDeLinea(presupuesto.Id, presupuesto.NumeroCompleto, l.Id), ReceptorDeLinea.De(presupuesto)),
            })
            .ToList();

        // Los que entran en el precio ya están en el de cada línea.
        var cargos = presupuesto.Cargos.Select(x => x.Datos()).Where(x => x.VaAparte).Select(x => CargoComando.De(x.EnOtra(ids))).ToList();
        var factura = new EmitirFacturaComando(presupuesto.PagadorId, lineas, comando.FechaEmision, Serie: comando.Serie, DiasVencimiento: comando.DiasVencimiento, Cargos: cargos);
        var c = await _cabeceras.CompletarAsync(presupuesto, ct).ConfigureAwait(false);
        factura = factura with
        {
            FormaPagoId = c.FormaPagoId,
            CentroCosteId = c.CentroCosteId,
            Referencia = c.Referencia,
            Observaciones = c.Observaciones ?? string.Empty,
            ComercialId = c.ComercialId ?? Guid.Empty,
            AlmacenId = c.AlmacenId,
            DireccionEnvio = c.DireccionEnvio,
            Incoterm = c.Incoterm ?? string.Empty,
            TransportistaId = c.TransportistaId ?? Guid.Empty,
            Portes = c.Portes,
        };

        var emitida = await _emitirFactura.DePresupuestoAsync(empresaId, factura, presupuesto, ct).ConfigureAwait(false);
        if (emitida.EsCorrecto && caducado)
        {
            _avisos.Avisar(DecidirPresupuesto.Caduco(presupuesto));
        }

        return emitida;
    }
}
