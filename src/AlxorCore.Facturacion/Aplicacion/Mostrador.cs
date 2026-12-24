using AlxorCore.Catalogo.Aplicacion;
using AlxorCore.Facturacion.Dominio;
using AlxorCore.Nucleo.Aplicacion;
using AlxorCore.Nucleo.Consultas;
using AlxorCore.Nucleo.Resultados;
using AlxorCore.Nucleo.Tiempo;
using AlxorCore.Terceros.Aplicacion;

namespace AlxorCore.Facturacion.Aplicacion;

/// <summary>Un ticket que se deja a medias.</summary>
/// <param name="Nombre">Para reconocerlo. Null = el del cliente o, sin él, el de quien lo deja.</param>
public sealed record AparcarTicketComando(IReadOnlyList<LineaAparcada> Lineas, string? Nombre = null, Guid? ClienteId = null, bool ConFactura = false, decimal Total = 0m);

public sealed record TicketAparcadoDto(Guid Id, string Nombre, Guid? ClienteId, string? ClienteNombre, bool ConFactura, IReadOnlyList<LineaAparcada> Lineas, decimal Total, DateTimeOffset AparcadoEn, string AparcadoPor)
{
    public static TicketAparcadoDto De(TicketAparcado t)
    {
        ArgumentNullException.ThrowIfNull(t);
        return new TicketAparcadoDto(t.Id, t.Nombre, t.ClienteId, t.ClienteNombre, t.ConFactura, t.Lineas, t.Total, t.AparcadoEn, t.AparcadoPorNombre);
    }
}

public interface IRepositorioTicketsAparcados
{
    void Agregar(TicketAparcado ticket);

    /// <summary>Los de la empresa, el que más espera primero.</summary>
    Task<IReadOnlyList<TicketAparcado>> ListarAsync(Guid empresaId, CancellationToken ct = default);

    Task<TicketAparcado?> ObtenerAsync(Guid empresaId, Guid id, CancellationToken ct = default);

    /// <summary>Lo quita. Falso si otro se ha adelantado.</summary>
    Task<bool> QuitarAsync(Guid empresaId, Guid id, CancellationToken ct = default);
}

public interface IConsultaMostrador
{
    /// <summary>Los artículos que llevan más tickets y facturas de mostrador desde ese día, el que más primero.</summary>
    Task<IReadOnlyList<Guid>> MasVendidosAsync(Guid empresaId, DateOnly desde, int cuantos, CancellationToken ct = default);

    /// <summary>Lo último que se ha vendido en el mostrador, lo más reciente primero.</summary>
    /// <param name="texto">En su número, en el de la factura por la que se cambió o en el nombre del cliente. Null = todo.</param>
    Task<IReadOnlyList<VentaReciente>> UltimasAsync(Guid empresaId, int cuantas, string? texto = null, CancellationToken ct = default);

    /// <summary>Lo que se ha vendido en un turno de caja.</summary>
    Task<VentasDeTurno> DeTurnoAsync(Guid empresaId, Guid turnoCajaId, CancellationToken ct = default);

    /// <summary>El número y el cliente de cada factura o ticket. Null el cliente si no se sabe quién es.</summary>
    Task<IReadOnlyDictionary<Guid, (string Numero, string? Cliente)>> NombresAsync(Guid empresaId, IReadOnlyCollection<Guid> facturas, CancellationToken ct = default);
}

/// <summary>Cuántos tickets o facturas se han hecho, lo que suman y del primero al último. Los números faltan si no hay ninguno.</summary>
public sealed record GrupoDeVentas(int Cuantas, decimal Total, string? Primera, string? Ultima);

/// <summary>Lo que ha vendido cada persona. Sin nombre, lo que no se sabe quién vendió.</summary>
public sealed record VentasDePersona(string? Nombre, int Cuantas, decimal Total);

/// <summary>Lo que se ha vendido en un turno de caja, sin contar lo anulado.</summary>
/// <param name="Anuladas">Los números de los tickets y las facturas que se anularon.</param>
/// <param name="Pendiente">Lo que quedó a deber al venderlo.</param>
public sealed record VentasDeTurno(GrupoDeVentas Tickets, GrupoDeVentas Facturas, IReadOnlyList<string> Anuladas, decimal Pendiente, IReadOnlyList<LineaCuadroImpuestos> Impuestos,
    IReadOnlyList<VentasDePersona> Personas);

/// <summary>Un ticket, o una factura de mostrador, ya emitido.</summary>
/// <param name="EsFactura">Es una factura completa.</param>
/// <param name="Hora">Null en los que no se cobraron en el mostrador.</param>
/// <param name="Metodos">Con qué se pagó. Null si no se dijo o no se pagó nada.</param>
/// <param name="Pendiente">Lo que quedó a deber al venderlo.</param>
public sealed record VentaReciente(Guid Id, string Numero, bool EsFactura, DateOnly Fecha, TimeOnly? Hora, string? Cliente, decimal Total, string? Metodos, decimal Pendiente, bool Anulada)
{
    /// <summary>Null: no se dijo quién era.</summary>
    public Guid? ClienteId { get; init; }

    /// <summary>De un ticket, la factura por la que se cambió. Null si no se ha cambiado.</summary>
    public Guid? FacturaId { get; init; }

    public string? Factura { get; init; }

    /// <summary>Una rectificativa ha ocupado su lugar.</summary>
    public bool Corregida { get; init; }
}

/// <summary>Un artículo en el mostrador: a lo que se vende y lo que hay.</summary>
/// <param name="Precio">El de una unidad con IVA y con su descuento, en la tarifa del cliente.</param>
/// <param name="Hay">Lo que se puede vender. Null si no lleva control de existencias.</param>
public sealed record ArticuloMostrador(Guid Id, string? Referencia, string Nombre, string Unidad, decimal Precio, decimal? Hay);

/// <summary>Caso de uso: los artículos que se ofrecen en el mostrador, con el precio que se le diría al cliente.</summary>
public sealed class ArticulosMostrador
{
    /// <summary>Los que caben en pantalla: con más, es mejor escribir algo.</summary>
    public const int Maximo = 60;

    /// <summary>Lo que se mira hacia atrás para saber qué es lo que más se vende.</summary>
    public const int DiasHabituales = 90;

    private readonly BuscarProductos _buscar;
    private readonly IConsultaProductos _productos;
    private readonly IConsultaMostrador _ventas;
    private readonly LineasDeVenta _lineas;
    private readonly IStockParaEntregar _existencias;
    private readonly IReloj _reloj;

    public ArticulosMostrador(BuscarProductos buscar, IConsultaProductos productos, IConsultaMostrador ventas, LineasDeVenta lineas, IStockParaEntregar existencias, IReloj reloj)
    {
        _buscar = buscar;
        _productos = productos;
        _ventas = ventas;
        _lineas = lineas;
        _existencias = existencias;
        _reloj = reloj;
    }

    /// <summary>Los que se buscan, por nombre. Sin texto ni familia, los que más se venden en el mostrador y, si no llegan, los demás.</summary>
    /// <param name="almacenId">De qué almacén se vende. Null = de todos.</param>
    /// <param name="permitidas">Las actividades que puede ver quien busca. Null = todas.</param>
    public async Task<IReadOnlyList<ArticuloMostrador>> BuscarAsync(Guid empresaId, Guid grupoId, string? texto, Guid? familiaId, Guid? clienteId, Guid? almacenId, IReadOnlyCollection<Guid>? permitidas,
        CancellationToken ct = default)
    {
        var filtro = new FiltroProductos(texto, familiaId, ActividadesPermitidas: permitidas, Uso: UsoArticulo.Venta);
        var articulos = new List<ProductoDto>();
        if (string.IsNullOrWhiteSpace(texto) && familiaId is null)
        {
            var masVendidos = await _ventas.MasVendidosAsync(empresaId, _reloj.Hoy.AddDays(-DiasHabituales), Maximo, ct).ConfigureAwait(false);
            var suyos = await _productos.ObtenerVariosAsync(masVendidos, ct).ConfigureAwait(false);
            var visibles = permitidas is null || masVendidos.Count == 0 ? null : (await _productos.IdsAsync(filtro, ct).ConfigureAwait(false)).ToHashSet();
            articulos.AddRange(masVendidos.Select(id => suyos.GetValueOrDefault(id)).OfType<ProductoDto>().Where(p => p is { Activo: true, SeVende: true, EsPlantilla: false } && visibles?.Contains(p.Id) != false));
        }

        if (articulos.Count < Maximo)
        {
            var pagina = await _buscar.EjecutarAsync(grupoId, filtro, Paginacion.Normalizar(1, Maximo), empresaId, clienteId, ct).ConfigureAwait(false);
            var ya = articulos.Select(p => p.Id).ToHashSet();
            articulos.AddRange(pagina.Elementos.Where(p => !p.EsPlantilla && !ya.Contains(p.Id)).Take(Maximo - articulos.Count));
        }

        if (articulos.Count == 0)
        {
            return [];
        }

        var libro = await _lineas.PreciosAsync(empresaId, clienteId, _reloj.Hoy, articulos, ct).ConfigureAwait(false);
        var hay = await _existencias.ObtenerAsync(empresaId, articulos.Select(p => p.Id).ToList(), OrigenesMovimiento.Ticket, ct).ConfigureAwait(false);
        return articulos.Select(p => new ArticuloMostrador(p.Id, p.Referencia, p.Nombre, p.Unidad, AlxorCore.Nucleo.Comun.Redondeo.Dos(libro.Precio(p, 1m).NetoConIva), hay.HayPara([], p.Id, almacenId))).ToList();
    }
}

/// <summary>Caso de uso: dejar tickets a medias para atender a otro cliente, y seguir con ellos después.</summary>
public sealed class TicketsAparcados
{
    /// <summary>Más es que se están olvidando.</summary>
    public const int Maximo = 100;

    private readonly IRepositorioTicketsAparcados _tickets;
    private readonly IConsultaClientes _clientes;
    private readonly IUsuariosDeEmpresa _usuarios;
    private readonly IUnidadDeTrabajoFacturacion _unidadDeTrabajo;
    private readonly IReloj _reloj;

    public TicketsAparcados(IRepositorioTicketsAparcados tickets, IConsultaClientes clientes, IUsuariosDeEmpresa usuarios, IUnidadDeTrabajoFacturacion unidadDeTrabajo, IReloj reloj)
    {
        _tickets = tickets;
        _clientes = clientes;
        _usuarios = usuarios;
        _unidadDeTrabajo = unidadDeTrabajo;
        _reloj = reloj;
    }

    public async Task<IReadOnlyList<TicketAparcadoDto>> ListarAsync(Guid empresaId, CancellationToken ct = default) =>
        (await _tickets.ListarAsync(empresaId, ct).ConfigureAwait(false)).Select(TicketAparcadoDto.De).ToList();

    public async Task<Resultado<TicketAparcadoDto>> AparcarAsync(Guid empresaId, AparcarTicketComando comando, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(comando);
        (Guid, string)? cliente = null;
        if (comando.ClienteId is { } id)
        {
            if (await _clientes.ObtenerAsync(id, ct).ConfigureAwait(false) is not { } ficha)
            {
                return Resultado.Fallo<TicketAparcadoDto>(Error.NoEncontrado("cliente.no_encontrado", "El cliente no existe."));
            }

            cliente = (ficha.Id, ficha.Nombre);
        }

        if ((await _tickets.ListarAsync(empresaId, ct).ConfigureAwait(false)).Count >= Maximo)
        {
            return Resultado.Fallo<TicketAparcadoDto>(Error.Conflicto("ticket.demasiados_aparcados", $"Ya hay {Maximo} tickets guardados: cobra o borra alguno."));
        }

        var ticket = TicketAparcado.Crear(empresaId, comando.Nombre, cliente, comando.ConFactura, comando.Lineas ?? [], comando.Total, await _usuarios.ActualAsync(ct).ConfigureAwait(false), _reloj.AhoraUtc);
        if (ticket.EsFallo)
        {
            return Resultado.Fallo<TicketAparcadoDto>(ticket.Error);
        }

        _tickets.Agregar(ticket.Valor);
        await _unidadDeTrabajo.GuardarCambiosAsync(ct).ConfigureAwait(false);
        return Resultado.Ok(TicketAparcadoDto.De(ticket.Valor));
    }

    /// <summary>Sigue con él: deja de estar guardado, para que no lo cobren dos puestos.</summary>
    public async Task<Resultado<TicketAparcadoDto>> RecuperarAsync(Guid empresaId, Guid id, CancellationToken ct = default) =>
        await _tickets.ObtenerAsync(empresaId, id, ct).ConfigureAwait(false) is { } ticket && await _tickets.QuitarAsync(empresaId, id, ct).ConfigureAwait(false)
            ? Resultado.Ok(TicketAparcadoDto.De(ticket))
            : Resultado.Fallo<TicketAparcadoDto>(YaNoEsta());

    public async Task<Resultado> BorrarAsync(Guid empresaId, Guid id, CancellationToken ct = default) =>
        await _tickets.QuitarAsync(empresaId, id, ct).ConfigureAwait(false) ? Resultado.Ok() : Resultado.Fallo(YaNoEsta());

    private static Error YaNoEsta() => Error.NoEncontrado("ticket.aparcado_no_encontrado", "El ticket aparcado ya no existe: otro usuario lo ha recuperado o eliminado.");
}
