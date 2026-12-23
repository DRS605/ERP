using AlxorCore.Catalogo.Aplicacion;
using AlxorCore.Facturacion.Dominio;
using AlxorCore.Nucleo.Aplicacion;
using AlxorCore.Nucleo.Resultados;
using AlxorCore.Nucleo.Tiempo;
using AlxorCore.Terceros.Aplicacion;
using AlxorCore.Terceros.Dominio;

namespace AlxorCore.Facturacion.Aplicacion;

/// <summary>Vista de una línea de presupuesto.</summary>
public sealed record LineaPresupuestoDto(
    string Descripcion, decimal Cantidad, decimal PrecioUnitario, decimal PorcentajeDescuento,
    string CodigoIva, decimal PorcentajeIva, decimal Base, decimal CuotaIva, Guid? ProductoId = null, KitDeLinea? Kit = null, string? ReferenciaCliente = null)
{
    public Guid Id { get; init; }

    /// <summary>Lo entregado con albaranes hechos directamente del presupuesto.</summary>
    public decimal CantidadServida { get; init; }

    /// <summary>El precio sin los cargos y abonos del presupuesto que van dentro de él.</summary>
    public decimal PrecioSinCargos { get; init; }

    /// <summary>Los cargos y abonos que lleva en su precio o en su coste.</summary>
    public IReadOnlyList<CargoDeLinea> Cargos { get; init; } = [];
}

/// <summary>Vista de un presupuesto.</summary>
public sealed record PresupuestoDto(
    Guid Id, string NumeroCompleto, Guid ClienteId, string ClienteNombre, DateOnly Fecha, DateOnly Validez,
    string Estado, decimal BaseImponible, decimal CuotaIva, decimal Total, Guid? FacturaId, IReadOnlyList<LineaPresupuestoDto> Lineas,
    Guid? PedidoVentaId)
{
    /// <summary>El impuesto de los envases de plástico que se añadirá en la factura. Solo al consultar uno.</summary>
    public string? MencionPlastico { get; init; }

    /// <summary>Sus cargos y abonos: los que van aparte, los que están en el precio de sus líneas y los que solo son coste.</summary>
    public IReadOnlyList<CargoVentaDto> Cargos { get; init; } = [];

    /// <summary>Lo que suman las líneas, sin los cargos y abonos que van aparte.</summary>
    public decimal NetoLineas { get; init; }

    public static PresupuestoDto Desde(Presupuesto p) => new(
        p.Id, p.NumeroCompleto, p.ClienteId, p.ClienteNombre, p.Fecha, p.Validez, p.Estado.ToString(),
        p.BaseImponible, p.CuotaIva, p.Total, p.FacturaId,
        p.Lineas.Select(l => new LineaPresupuestoDto(l.Descripcion, l.Cantidad, l.PrecioUnitario, l.PorcentajeDescuento, l.CodigoIva, l.PorcentajeIva, l.Base, l.CuotaIva, l.ProductoId, l.Kit, l.ReferenciaCliente) { Id = l.Id, CantidadServida = l.CantidadServida, PrecioSinCargos = l.PrecioSinCargos, Cargos = l.Cargos }).ToList(),
        p.PedidoVentaId)
    {
        NetoLineas = p.NetoLineas,
        Cargos = CargoVentaDto.De(p, p.CargosAparte, p.Lineas.Select(l => (l.Cantidad, l.PorcentajeDescuento, l.Cargos))),
    };
}

/// <summary>Resumen de presupuesto para listados.</summary>
public sealed record PresupuestoResumen(
    Guid Id, string NumeroCompleto, DateOnly Fecha, DateOnly Validez, string ClienteNombre, decimal Total, string Estado, Guid? FacturaId,
    Guid? PedidoVentaId = null, Guid? ClienteId = null)
{
    /// <summary>Se está entregando con albaranes, sin pasar por un pedido.</summary>
    public bool ConEntregas { get; init; }

    /// <summary>Con esos albaranes ya se ha entregado entero.</summary>
    public bool EntregadoDelTodo { get; init; }
}

/// <summary>Repositorio de presupuestos (escritura).</summary>
public interface IRepositorioPresupuestos
{
    Task<Presupuesto?> ObtenerPorIdAsync(Guid id, CancellationToken ct = default);

    /// <summary>Presupuestos (con seguimiento) que acabaron en la factura indicada.</summary>
    Task<IReadOnlyList<Presupuesto>> ListarPorFacturaAsync(Guid facturaId, CancellationToken ct = default);

    /// <summary>Presupuestos (con seguimiento) que se convirtieron en el pedido indicado.</summary>
    Task<IReadOnlyList<Presupuesto>> ListarPorPedidoAsync(Guid pedidoId, CancellationToken ct = default);

    /// <summary>Esos presupuestos, para cambiarlos.</summary>
    Task<IReadOnlyList<Presupuesto>> ListarPorIdsAsync(Guid empresaId, IReadOnlyCollection<Guid> ids, CancellationToken ct = default);

    /// <summary>Los de un cliente que se pueden entregar directamente, del más antiguo al más reciente, solo para leer.</summary>
    Task<IReadOnlyList<Presupuesto>> ListarPorEntregarAsync(Guid empresaId, Guid clienteId, CancellationToken ct = default);

    void Agregar(Presupuesto presupuesto);

    /// <summary>Siguiente número correlativo de presupuesto de la empresa para un ejercicio.</summary>
    Task<long> SiguienteNumeroAsync(Guid empresaId, int ejercicio, CancellationToken ct = default);
}

/// <summary>Consultas de lectura de presupuestos.</summary>
public interface IConsultaPresupuestos
{
    Task<PresupuestoDto?> ObtenerAsync(Guid id, CancellationToken ct = default);

    Task<IReadOnlyList<PresupuestoResumen>> ListarAsync(Guid empresaId, CancellationToken ct = default);
}

/// <summary>Datos para crear o actualizar un presupuesto.</summary>
/// <param name="Lineas">Su precio, sin los cargos y abonos del presupuesto que van dentro de él.</param>
/// <param name="Cargos">Null al actualizarlo = los que tiene.</param>
/// <param name="OmitirCargosDefecto">Al crearlo: sin los que la empresa mete siempre en el precio o en el coste.</param>
public sealed record DatosPresupuesto(Guid ClienteId, IReadOnlyList<LineaComando> Lineas, int DiasValidez = 30, IReadOnlyList<CargoComando>? Cargos = null, bool OmitirCargosDefecto = false);

/// <summary>Caso de uso: crear un presupuesto.</summary>
public sealed class CrearPresupuesto
{
    private readonly IConsultaClientes _clientes;
    private readonly IConsultaProductos _productos;
    private readonly IRepositorioPresupuestos _presupuestos;
    private readonly IUnidadDeTrabajoFacturacion _unidadDeTrabajo;
    private readonly LineasDeVenta _lineasDeVenta;
    private readonly IIvaPorClase _ivaPorClase;
    private readonly ControlBloqueosTercero _bloqueos;
    private readonly CargosDeVenta _cargos;
    private readonly IReloj _reloj;

    public CrearPresupuesto(IConsultaClientes clientes, IConsultaProductos productos, IRepositorioPresupuestos presupuestos, IUnidadDeTrabajoFacturacion unidadDeTrabajo,
        LineasDeVenta lineasDeVenta, IIvaPorClase ivaPorClase, ControlBloqueosTercero bloqueos, CargosDeVenta cargos, IReloj reloj)
    {
        _cargos = cargos;
        _bloqueos = bloqueos;
        _lineasDeVenta = lineasDeVenta;
        _ivaPorClase = ivaPorClase;
        _clientes = clientes;
        _productos = productos;
        _presupuestos = presupuestos;
        _unidadDeTrabajo = unidadDeTrabajo;
        _reloj = reloj;
    }

    public async Task<Resultado<PresupuestoDto>> EjecutarAsync(Guid empresaId, DatosPresupuesto datos, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(datos);

        var cliente = await _clientes.ObtenerAsync(datos.ClienteId, ct).ConfigureAwait(false);
        if (cliente is null)
        {
            return Resultado.Fallo<PresupuestoDto>(Error.NoEncontrado("cliente.no_encontrado", "El cliente no existe."));
        }

        if (!cliente.Activo)
        {
            return Resultado.Fallo<PresupuestoDto>(TerceroDeBaja.Cliente(cliente.Nombre));
        }

        if (await _bloqueos.ClienteAsync(cliente, ProcesoBloqueado.Presupuestos, null, ct).ConfigureAwait(false) is { } bloqueo)
        {
            return Resultado.Fallo<PresupuestoDto>(bloqueo);
        }

        // Mismo IVA que tendrá la factura: catálogo de la empresa y régimen de IVA de la ficha del cliente.
        var regimen = await RegimenIvaVenta.ResolverAsync(empresaId, cliente, _ivaPorClase, ct).ConfigureAwait(false);
        if (regimen.EsFallo)
        {
            return Resultado.Fallo<PresupuestoDto>(regimen.Error);
        }

        if (await AlxorCore.Catalogo.Aplicacion.ArticuloEnDocumento.ComprobarVentaAsync(_productos, (datos.Lineas ?? []).Select(l => l.ProductoId), ct).ConfigureAwait(false) is { } articulo)
        {
            return Resultado.Fallo<PresupuestoDto>(articulo);
        }

        var hoy = _reloj.Hoy;
        var resolucion = await _lineasDeVenta.ResolverAsync(empresaId, datos.Lineas ?? [], _lineasDeVenta.Venta(cliente.Id, hoy, aMano: true), regimen.Valor, ct: ct).ConfigureAwait(false);
        if (resolucion.EsFallo)
        {
            return Resultado.Fallo<PresupuestoDto>(resolucion.Error);
        }

        var conCargos = await _cargos.PonerAsync(empresaId, cliente, resolucion.Valor, resolucion.Valor.ConvertAll(_ => true), datos.Cargos, !datos.OmitirCargosDefecto, esFactura: false, regimen.Valor, ct)
            .ConfigureAwait(false);
        if (conCargos.EsFallo)
        {
            return Resultado.Fallo<PresupuestoDto>(conCargos.Error);
        }

        var validez = hoy.AddDays(Math.Max(0, datos.DiasValidez));
        var numero = await _presupuestos.SiguienteNumeroAsync(empresaId, hoy.Year, ct).ConfigureAwait(false);
        var numeroCompleto = $"{Presupuesto.PrefijoNumero(hoy.Year)}{numero:000000}";

        var presupuesto = Presupuesto.Crear(empresaId, numeroCompleto, cliente.Id, cliente.Nombre, hoy, validez, conCargos.Valor.Lineas, _reloj, conCargos.Valor.Cargos);
        if (presupuesto.EsFallo)
        {
            return Resultado.Fallo<PresupuestoDto>(presupuesto.Error);
        }

        _presupuestos.Agregar(presupuesto.Valor);
        await _unidadDeTrabajo.GuardarCambiosAsync(ct).ConfigureAwait(false);
        return Resultado.Ok(PresupuestoDto.Desde(presupuesto.Valor));
    }
}

/// <summary>Caso de uso: actualizar un presupuesto en borrador.</summary>
public sealed class ActualizarPresupuesto
{
    private readonly IConsultaClientes _clientes;
    private readonly IConsultaProductos _productos;
    private readonly IRepositorioPresupuestos _presupuestos;
    private readonly IUnidadDeTrabajoFacturacion _unidadDeTrabajo;
    private readonly LineasDeVenta _lineasDeVenta;
    private readonly IIvaPorClase _ivaPorClase;
    private readonly ControlBloqueosTercero _bloqueos;
    private readonly CargosDeVenta _cargos;

    public ActualizarPresupuesto(IConsultaClientes clientes, IConsultaProductos productos, IRepositorioPresupuestos presupuestos, IUnidadDeTrabajoFacturacion unidadDeTrabajo,
        LineasDeVenta lineasDeVenta, IIvaPorClase ivaPorClase, ControlBloqueosTercero bloqueos, CargosDeVenta cargos)
    {
        _cargos = cargos;
        _bloqueos = bloqueos;
        _lineasDeVenta = lineasDeVenta;
        _ivaPorClase = ivaPorClase;
        _clientes = clientes;
        _productos = productos;
        _presupuestos = presupuestos;
        _unidadDeTrabajo = unidadDeTrabajo;
    }

    public async Task<Resultado<PresupuestoDto>> EjecutarAsync(Guid id, DatosPresupuesto datos, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(datos);

        var presupuesto = await _presupuestos.ObtenerPorIdAsync(id, ct).ConfigureAwait(false);
        if (presupuesto is null)
        {
            return Resultado.Fallo<PresupuestoDto>(Error.NoEncontrado("presupuesto.no_encontrado", "El presupuesto no existe."));
        }

        var cliente = await _clientes.ObtenerAsync(datos.ClienteId, ct).ConfigureAwait(false);
        if (cliente is null)
        {
            return Resultado.Fallo<PresupuestoDto>(Error.NoEncontrado("cliente.no_encontrado", "El cliente no existe."));
        }

        if (await _bloqueos.ClienteAsync(cliente, ProcesoBloqueado.Presupuestos, null, ct).ConfigureAwait(false) is { } bloqueo)
        {
            return Resultado.Fallo<PresupuestoDto>(bloqueo);
        }

        var regimen = await RegimenIvaVenta.ResolverAsync(presupuesto.EmpresaId, cliente, _ivaPorClase, ct).ConfigureAwait(false);
        if (regimen.EsFallo)
        {
            return Resultado.Fallo<PresupuestoDto>(regimen.Error);
        }

        // Un borrador se sigue construyendo: lo que se le pone ha de poder venderse.
        if (await AlxorCore.Catalogo.Aplicacion.ArticuloEnDocumento.ComprobarVentaAsync(_productos, (datos.Lineas ?? []).Select(l => l.ProductoId), ct).ConfigureAwait(false) is { } articulo)
        {
            return Resultado.Fallo<PresupuestoDto>(articulo);
        }

        // Lo que ya se le ofreció a ese cliente se mantiene, aunque su tarifa haya cambiado y no deje tocar los precios.
        var ofrecidos = presupuesto.ClienteId == cliente.Id
            ? presupuesto.Lineas.Where(l => l.ProductoId is not null).Select(l => new PrecioAcordado(l.ProductoId!.Value, l.PrecioSinCargos, l.PorcentajeDescuento)).ToList()
            : null;
        var resolucion = await _lineasDeVenta.ResolverAsync(presupuesto.EmpresaId, datos.Lineas ?? [], _lineasDeVenta.Venta(cliente.Id, presupuesto.Fecha, aMano: true, ofrecidos),
            regimen.Valor, ct: ct).ConfigureAwait(false);
        if (resolucion.EsFallo)
        {
            return Resultado.Fallo<PresupuestoDto>(resolucion.Error);
        }

        var cargos = datos.Cargos ?? presupuesto.Cargos.Select(c => CargoComando.De(c.Datos())).ToList();
        var conCargos = await _cargos.PonerAsync(presupuesto.EmpresaId, cliente, resolucion.Valor, resolucion.Valor.ConvertAll(_ => true), cargos, deSiempre: false, esFactura: false, regimen.Valor, ct)
            .ConfigureAwait(false);
        if (conCargos.EsFallo)
        {
            return Resultado.Fallo<PresupuestoDto>(conCargos.Error);
        }

        var validez = presupuesto.Fecha.AddDays(Math.Max(0, datos.DiasValidez));
        var r = presupuesto.Actualizar(cliente.Id, cliente.Nombre, validez, conCargos.Valor.Lineas, conCargos.Valor.Cargos);
        if (r.EsFallo)
        {
            return Resultado.Fallo<PresupuestoDto>(r.Error);
        }

        await _unidadDeTrabajo.GuardarCambiosAsync(ct).ConfigureAwait(false);
        return Resultado.Ok(PresupuestoDto.Desde(presupuesto));
    }
}

/// <summary>Caso de uso: listar presupuestos.</summary>
public sealed class ListarPresupuestos
{
    private readonly IConsultaPresupuestos _consulta;

    public ListarPresupuestos(IConsultaPresupuestos consulta) => _consulta = consulta;

    public Task<IReadOnlyList<PresupuestoResumen>> EjecutarAsync(Guid empresaId, CancellationToken ct = default) =>
        _consulta.ListarAsync(empresaId, ct);
}

/// <summary>Caso de uso: obtener un presupuesto.</summary>
public sealed class ObtenerPresupuesto
{
    private readonly IConsultaPresupuestos _consulta;
    private readonly PlasticoEnVentas _plastico;

    public ObtenerPresupuesto(IConsultaPresupuestos consulta, PlasticoEnVentas plastico)
    {
        _consulta = consulta;
        _plastico = plastico;
    }

    public async Task<Resultado<PresupuestoDto>> EjecutarAsync(Guid empresaId, Guid id, CancellationToken ct = default)
    {
        if (await _consulta.ObtenerAsync(id, ct).ConfigureAwait(false) is not { } p)
        {
            return Resultado.Fallo<PresupuestoDto>(Error.NoEncontrado("presupuesto.no_encontrado", "El presupuesto no existe."));
        }

        return Resultado.Ok(p with
        {
            MencionPlastico = await _plastico.EnOfertaAsync(empresaId, p.ClienteId, p.Fecha, p.Lineas.Select(l => (l.ProductoId, l.Cantidad, l.Kit)), ct).ConfigureAwait(false),
        });
    }
}

/// <summary>Caso de uso: rechazar un presupuesto.</summary>
public sealed class RechazarPresupuesto
{
    private readonly IRepositorioPresupuestos _presupuestos;
    private readonly IUnidadDeTrabajoFacturacion _unidadDeTrabajo;

    public RechazarPresupuesto(IRepositorioPresupuestos presupuestos, IUnidadDeTrabajoFacturacion unidadDeTrabajo)
    {
        _presupuestos = presupuestos;
        _unidadDeTrabajo = unidadDeTrabajo;
    }

    public async Task<Resultado> EjecutarAsync(Guid id, CancellationToken ct = default)
    {
        var presupuesto = await _presupuestos.ObtenerPorIdAsync(id, ct).ConfigureAwait(false);
        if (presupuesto is null)
        {
            return Resultado.Fallo(Error.NoEncontrado("presupuesto.no_encontrado", "El presupuesto no existe."));
        }

        var r = presupuesto.MarcarRechazado();
        if (r.EsFallo)
        {
            return r;
        }

        await _unidadDeTrabajo.GuardarCambiosAsync(ct).ConfigureAwait(false);
        return Resultado.Ok();
    }
}

/// <summary>Caso de uso: aceptar un presupuesto convirtiéndolo en factura.</summary>
public sealed class AceptarPresupuesto
{
    private readonly IRepositorioPresupuestos _presupuestos;
    private readonly EmitirFactura _emitirFactura;
    private readonly IUnidadDeTrabajoFacturacion _unidadDeTrabajo;

    public AceptarPresupuesto(IRepositorioPresupuestos presupuestos, EmitirFactura emitirFactura, IUnidadDeTrabajoFacturacion unidadDeTrabajo)
    {
        _presupuestos = presupuestos;
        _emitirFactura = emitirFactura;
        _unidadDeTrabajo = unidadDeTrabajo;
    }

    public async Task<Resultado<FacturaDto>> EjecutarAsync(Guid empresaId, Guid id, string? serie, int diasVencimiento, CancellationToken ct = default)
    {
        var presupuesto = await _presupuestos.ObtenerPorIdAsync(id, ct).ConfigureAwait(false);
        if (presupuesto is null)
        {
            return Resultado.Fallo<FacturaDto>(Error.NoEncontrado("presupuesto.no_encontrado", "El presupuesto no existe."));
        }

        if (presupuesto.Estado != EstadoPresupuesto.Borrador)
        {
            return Resultado.Fallo<FacturaDto>(Error.Conflicto("presupuesto.no_borrador", presupuesto.ConEntregas
                ? "El presupuesto ya se está entregando con albaranes: se facturan ellos."
                : "Solo se puede aceptar un presupuesto en borrador."));
        }

        var lineas = presupuesto.Lineas
            .Select(l => new LineaComando(l.Cantidad, l.Descripcion, l.PrecioUnitario, l.CodigoIva, l.PorcentajeDescuento, l.ProductoId) { Instantanea = l.Instantanea() })
            .ToList();

        // Los que entran en el precio ya están en el de cada línea.
        var cargos = presupuesto.Cargos.Where(c => c.Destino == DestinoCargo.Aparte).Select(c => CargoComando.De(c.Datos())).ToList();
        var comando = new EmitirFacturaComando(presupuesto.ClienteId, lineas, Serie: serie, DiasVencimiento: diasVencimiento, Cargos: cargos);
        var factura = await _emitirFactura.EjecutarAsync(empresaId, comando, ct).ConfigureAwait(false);
        if (factura.EsFallo)
        {
            return factura;
        }

        var r = presupuesto.MarcarAceptado(factura.Valor.Id);
        if (r.EsFallo)
        {
            return Resultado.Fallo<FacturaDto>(r.Error);
        }

        await _unidadDeTrabajo.GuardarCambiosAsync(ct).ConfigureAwait(false);
        return factura;
    }
}
