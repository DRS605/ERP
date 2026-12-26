using AlxorCore.Compras.Aplicacion;
using AlxorCore.Facturacion.Aplicacion;
using AlxorCore.Inventario.Aplicacion;
using AlxorCore.Inventario.Dominio;
using AlxorCore.Nucleo.Resultados;
using AlxorCore.Nucleo.Tiempo;
using AlxorCore.Terceros.Aplicacion;

namespace AlxorCore.Informes.Aplicacion;

/// <summary>Una entrada del lote en el almacén.</summary>
/// <param name="Documento">El albarán de compra, la orden de fabricación…</param>
/// <param name="SuAlbaran">El número del albarán del proveedor.</param>
public sealed record EntradaDeLoteDto(DateOnly Fecha, decimal Cantidad, string? Motivo, string? Documento, Guid? PedidoId, Guid? ProveedorId, string? Proveedor, string? SuAlbaran)
{
    /// <summary>El albarán de compra con el que entró. Null si no entró con ninguno.</summary>
    public Guid? AlbaranId { get; init; }
}

/// <summary>Lo que se ha devuelto del lote a un proveedor.</summary>
/// <param name="Autorizacion">El número con el que el proveedor la autorizó.</param>
public sealed record DevueltoDeLoteDto(DateOnly Fecha, decimal Cantidad, Guid? DevolucionId, string? Documento, Guid? ProveedorId, string? Proveedor, string? Autorizacion);

/// <summary>Una venta del lote, o de algo que lo lleva.</summary>
/// <param name="Cantidad">Lo que salió con ese documento menos lo que volvió.</param>
/// <param name="TipoDocumento">«Albaran», «Factura» o «Ticket». Null si no se encuentra.</param>
public sealed record VentaDeLoteDto(DateOnly Fecha, Guid ProductoId, string Articulo, string? Unidad, string? Lote, decimal Cantidad, string? TipoDocumento, Guid? DocumentoId, string? Documento,
    Guid? ClienteId, string Cliente, string? DireccionEnvio);

/// <summary>Lo que se ha llevado un cliente de un artículo afectado.</summary>
public sealed record LlevadoPorClienteDto(string Articulo, string? Lote, decimal Cantidad, string? Unidad);

/// <summary>A quién hay que avisar si el lote se retira, con lo que se llevó.</summary>
/// <param name="Telefono">El fijo y el móvil, si los tiene, separados por « · ».</param>
/// <param name="Documentos">«Albarán A2026/000004», «Ticket T-9»…</param>
public sealed record ClienteAfectadoDto(Guid? ClienteId, string Cliente, string? Telefono, string? Email, IReadOnlyList<LlevadoPorClienteDto> Lleva, IReadOnlyList<string> Documentos);

/// <summary>Lo que queda del lote o de algo que lo lleva.</summary>
/// <param name="Bloqueo">«Cuarentena», «Bloqueado» o «Retirada» si no se está sirviendo. Null si se puede servir.</param>
public sealed record QuedaDeLoteDto(Guid LoteId, Guid ProductoId, string Articulo, string? Unidad, string Lote, decimal Stock, decimal Reservado, string? Bloqueo);

/// <summary>A dónde ha ido todo lo que entró del lote.</summary>
/// <param name="Usado">Gastado en fabricar o al clasificar.</param>
/// <param name="Otros">Consumos, salidas y ajustes.</param>
/// <param name="SinJustificar">Lo que no cuadra: existencias cargadas o cambiadas sin movimiento. Lo normal es 0.</param>
public sealed record BalanceDeLoteDto(decimal Entrado, decimal Vendido, decimal Usado, decimal Otros, decimal Queda, decimal SinJustificar)
{
    /// <summary>Lo devuelto a los proveedores.</summary>
    public decimal Devuelto { get; init; }
}

/// <summary>La trazabilidad completa de un lote: de quién vino, de qué se hizo, en qué se ha usado y quién lo tiene.</summary>
/// <param name="Cortada">Hay tantos pasos que no están todos.</param>
public sealed record TrazabilidadLoteDto(Guid LoteId, Guid ProductoId, string? Referencia, string Articulo, string? Unidad, string Lote, string? LoteProveedor, DateOnly? Caducidad,
    DateOnly? FechaFabricacion, string? Origen, Guid? ProveedorId, string? Proveedor, string? ProveedorTelefono, string? ProveedorEmail, string? Retenido, DateOnly Dia, BalanceDeLoteDto Balance,
    IReadOnlyList<EntradaDeLoteDto> Entradas, IReadOnlyList<PasoTrazabilidad> HechoCon, IReadOnlyList<PasoTrazabilidad> UsadoEn, IReadOnlyList<VentaDeLoteDto> Ventas,
    IReadOnlyList<ClienteAfectadoDto> Clientes, IReadOnlyList<QuedaDeLoteDto> Queda, bool Cortada)
{
    /// <summary>Lo devuelto a los proveedores, sin las devoluciones anuladas.</summary>
    public IReadOnlyList<DevueltoDeLoteDto> Devoluciones { get; init; } = [];
}

/// <summary>
/// Junta lo que sabe el almacén de un lote con las compras y las ventas: es el informe que pide una inspección y con el que se retira un
/// producto del mercado.
/// </summary>
public sealed class GenerarTrazabilidadLote
{
    private const string MostradorSinCliente = "Venta de mostrador";

    private readonly TrazabilidadLote _trazabilidad;
    private readonly IConsultaRecepciones _recepciones;
    private readonly IRepositorioDevolucionesCompra _devoluciones;
    private readonly IConsultaDestinosVenta _destinos;
    private readonly IConsultaClientes _clientes;
    private readonly IConsultaProveedores _proveedores;
    private readonly IConsultaSujetos _sujetos;
    private readonly IConsultaArticulosInventario _articulos;
    private readonly IReloj _reloj;

    public GenerarTrazabilidadLote(TrazabilidadLote trazabilidad, IConsultaRecepciones recepciones, IRepositorioDevolucionesCompra devoluciones, IConsultaDestinosVenta destinos, IConsultaClientes clientes, IConsultaProveedores proveedores,
        IConsultaSujetos sujetos, IConsultaArticulosInventario articulos, IReloj reloj)
    {
        _trazabilidad = trazabilidad;
        _recepciones = recepciones;
        _devoluciones = devoluciones;
        _destinos = destinos;
        _clientes = clientes;
        _proveedores = proveedores;
        _sujetos = sujetos;
        _articulos = articulos;
        _reloj = reloj;
    }

    public async Task<Resultado<TrazabilidadLoteDto>> EjecutarAsync(Guid empresaId, Guid loteId, CancellationToken ct = default)
    {
        if (await _trazabilidad.CadenaAsync(empresaId, loteId, ct).ConfigureAwait(false) is not { } cadena)
        {
            return Resultado.Fallo<TrazabilidadLoteDto>(Error.NoEncontrado("lote.no_encontrado", "El lote no existe."));
        }

        var (lote, articulo, hoy) = (cadena.Lote, cadena.Articulo, _reloj.Hoy);
        var suyos = cadena.Movimientos.Where(m => m.ProductoId == lote.ProductoId && m.Lote == lote.Codigo).ToList();
        var nombres = await _articulos.PorIdsAsync(cadena.Movimientos.Select(m => m.ProductoId).Append(lote.ProductoId).Distinct().ToList(), ct).ConfigureAwait(false);
        var ventas = await VentasAsync(empresaId, cadena.Movimientos, nombres, ct).ConfigureAwait(false);
        var orden = cadena.UsadoEn.Select(p => p.LoteId).Prepend(lote.Id).ToList();
        var proveedor = lote.ProveedorId is { } suyo ? await _proveedores.ObtenerAsync(suyo, ct).ConfigureAwait(false) : null;
        return Resultado.Ok(new TrazabilidadLoteDto(lote.Id, lote.ProductoId, articulo.Referencia, articulo.Nombre, articulo.Unidad, lote.Codigo, lote.LoteProveedor, lote.Caducidad,
            lote.FechaFabricacion, lote.Origen, lote.ProveedorId, proveedor?.Nombre, await TelefonosAsync(proveedor?.SujetoId, ct).ConfigureAwait(false), proveedor?.Email, lote.Retenido(hoy), hoy,
            Balance(suyos, cadena.Existencias.FirstOrDefault(e => e.Lote.Id == lote.Id)?.Stock ?? 0m),
            await EntradasAsync(empresaId, suyos, ct).ConfigureAwait(false), cadena.HechoCon, cadena.UsadoEn, ventas,
            await AfectadosAsync(ventas, ct).ConfigureAwait(false),
            cadena.Existencias.Where(e => e.Stock != 0m || e.Lote.Id == lote.Id).OrderBy(e => orden.IndexOf(e.Lote.Id)).Select(e =>
            {
                var suArticulo = nombres.GetValueOrDefault(e.Lote.ProductoId);
                return new QuedaDeLoteDto(e.Lote.Id, e.Lote.ProductoId, suArticulo?.Nombre ?? "(artículo)", suArticulo?.Unidad, e.Lote.Codigo, e.Stock, e.Reservado, e.Lote.BloqueoVigente(hoy)?.Tipo.ToString());
            }).ToList(),
            cadena.Cortada)
        {
            Devoluciones = await DevueltoAsync(empresaId, suyos, ct).ConfigureAwait(false),
        });
    }

    private static BalanceDeLoteDto Balance(List<MovimientoDto> movimientos, decimal queda)
    {
        // Los traspasos no cambian lo que hay: salen de un sitio y entran en otro.
        decimal Suma(Func<MovimientoDto, bool> cuales) => ReglaReparto.Redondear(movimientos.Where(cuales).Sum(m => m.Cantidad));
        var entrado = Suma(m => Es(m, TipoMovimientoInventario.Entrada));
        var vendido = -Suma(EsDeVenta);
        var usado = -Suma(m => m.OperacionId is not null && Es(m, TipoMovimientoInventario.Salida));
        var devuelto = -Suma(m => Es(m, TipoMovimientoInventario.DevolucionCompra));
        var otros = -Suma(m => Es(m, TipoMovimientoInventario.Consumo) || Es(m, TipoMovimientoInventario.Ajuste) || (m.OperacionId is null && Es(m, TipoMovimientoInventario.Salida)));
        return new BalanceDeLoteDto(entrado, vendido, usado, otros, queda, ReglaReparto.Redondear(queda - (entrado - vendido - usado - devuelto - otros))) { Devuelto = devuelto };
    }

    private async Task<List<EntradaDeLoteDto>> EntradasAsync(Guid empresaId, List<MovimientoDto> suyos, CancellationToken ct)
    {
        // Una entrada anulada no entró: ni ella ni lo que la deshace.
        var anuladas = suyos.Where(m => m.AnulaMovimientoId is not null).Select(m => m.AnulaMovimientoId!.Value).ToHashSet();
        var entradas = suyos.Where(m => Es(m, TipoMovimientoInventario.Entrada) && m.AnulaMovimientoId is null && !anuladas.Contains(m.Id)).OrderBy(m => m.Fecha).ThenBy(m => m.CreadoEn).ToList();
        var recepciones = await _recepciones.BuscarAsync(empresaId, entradas.Where(EsCompra).Select(m => new EntradaApuntada(m.Referencia!, m.CreadoEn)).ToList(), ct).ConfigureAwait(false);
        return entradas.ConvertAll(m =>
        {
            var compra = EsCompra(m) ? recepciones.GetValueOrDefault(new EntradaApuntada(m.Referencia!, m.CreadoEn)) : null;
            return new EntradaDeLoteDto(m.Fecha, m.Cantidad, m.Motivo, compra is null ? m.Referencia : $"Albarán {compra.Numero}", compra?.PedidoId, compra?.ProveedorId, compra?.Proveedor, compra?.SuAlbaran) { AlbaranId = compra?.AlbaranId };
        });
    }

    private async Task<List<DevueltoDeLoteDto>> DevueltoAsync(Guid empresaId, List<MovimientoDto> suyos, CancellationToken ct)
    {
        // Lo de una devolución anulada se compensa con lo que la deshace.
        var salidas = suyos.Where(m => Es(m, TipoMovimientoInventario.DevolucionCompra)).GroupBy(m => (m.OrigenId, m.Referencia))
            .Select(g => (Primera: g.OrderBy(m => m.CreadoEn).First(), Cantidad: ReglaReparto.Redondear(-g.Sum(m => m.Cantidad)))).Where(s => s.Cantidad != 0m).ToList();
        var documentos = await _devoluciones.ApuntadasAsync(empresaId, salidas.Select(s => s.Primera.OrigenId).OfType<Guid>().Distinct().ToList(), ct).ConfigureAwait(false);
        return salidas.OrderBy(s => s.Primera.Fecha).ThenBy(s => s.Primera.CreadoEn).Select(s =>
        {
            var d = s.Primera.OrigenId is { } id ? documentos.GetValueOrDefault(id) : null;
            return new DevueltoDeLoteDto(s.Primera.Fecha, s.Cantidad, d is null ? null : s.Primera.OrigenId, d?.NumeroCompleto ?? s.Primera.Referencia, d?.ProveedorId, d?.Proveedor, d?.Autorizacion);
        }).ToList();
    }

    private async Task<IReadOnlyList<VentaDeLoteDto>> VentasAsync(Guid empresaId, IReadOnlyList<MovimientoDto> movimientos, IReadOnlyDictionary<Guid, ArticuloInventario> nombres, CancellationToken ct)
    {
        // Lo que volvió lleva el número del documento con el que salió: se busca el de la salida más cercana.
        var deVenta = movimientos.Where(EsDeVenta).OrderBy(m => m.CreadoEn).ToList();
        var salidas = deVenta.Where(m => m.Referencia is not null).Select(m => (Movimiento: m, Salida: Apuntada(m, deVenta))).ToList();
        var destinos = await _destinos.BuscarAsync(empresaId, salidas.Select(s => s.Salida).Distinct().ToList(), ct).ConfigureAwait(false);
        var porMovimiento = salidas.ToDictionary(s => s.Movimiento.Id, s => destinos.GetValueOrDefault(s.Salida));
        return deVenta
            .Select(m => (Movimiento: m, Destino: porMovimiento.GetValueOrDefault(m.Id)))
            .GroupBy(x => (x.Movimiento.ProductoId, x.Movimiento.Lote, Documento: x.Destino?.DocumentoId, Referencia: x.Destino is null ? x.Movimiento.Referencia : null))
            .Select(g =>
            {
                var (m, destino) = g.First();
                var articulo = nombres.GetValueOrDefault(m.ProductoId);
                return new VentaDeLoteDto(destino?.Fecha ?? m.Fecha, m.ProductoId, articulo?.Nombre ?? "(artículo)", articulo?.Unidad, m.Lote, ReglaReparto.Redondear(-g.Sum(x => x.Movimiento.Cantidad)),
                    destino?.Tipo, destino?.DocumentoId, destino?.Numero ?? m.Referencia, destino?.ClienteId,
                    destino is null ? "(sin documento)" : string.IsNullOrWhiteSpace(destino.Cliente) ? MostradorSinCliente : destino.Cliente, destino?.DireccionEnvio);
            })
            .Where(v => v.Cantidad != 0m)
            .OrderByDescending(v => v.Fecha).ThenByDescending(v => v.Documento, StringComparer.Ordinal)
            .ToList();
    }

    private static SalidaApuntada Apuntada(MovimientoDto m, List<MovimientoDto> deVenta)
    {
        var salida = m.Cantidad < 0m ? m : deVenta.LastOrDefault(x => x.Cantidad < 0m && x.Referencia == m.Referencia && x.ProductoId == m.ProductoId && x.CreadoEn <= m.CreadoEn) ?? m;
        return new SalidaApuntada(m.Referencia!, salida.Motivo is { } motivo && motivo.StartsWith("Entrega", StringComparison.Ordinal), salida.CreadoEn);
    }

    private async Task<List<ClienteAfectadoDto>> AfectadosAsync(IReadOnlyList<VentaDeLoteDto> ventas, CancellationToken ct)
    {
        var afectados = new List<ClienteAfectadoDto>();
        foreach (var g in ventas.Where(v => v.Cantidad > 0m).GroupBy(v => (v.ClienteId, Cliente: v.ClienteId is null ? v.Cliente : null)))
        {
            var cliente = g.Key.ClienteId is { } id ? await _clientes.ObtenerAsync(id, ct).ConfigureAwait(false) : null;
            afectados.Add(new ClienteAfectadoDto(g.Key.ClienteId, cliente?.Nombre ?? g.First().Cliente, await TelefonosAsync(cliente?.SujetoId, ct).ConfigureAwait(false), cliente?.Email,
                g.GroupBy(v => (v.ProductoId, v.Lote)).Select(a => new LlevadoPorClienteDto(a.First().Articulo, a.Key.Lote, ReglaReparto.Redondear(a.Sum(v => v.Cantidad)), a.First().Unidad)).ToList(),
                g.Where(v => v.Documento is not null).Select(ImpresoTrazabilidadLote.Documento).Distinct().ToList()));
        }

        return afectados.OrderBy(a => a.Cliente, StringComparer.OrdinalIgnoreCase).ToList();
    }

    private static bool Es(MovimientoDto m, TipoMovimientoInventario tipo) => m.Tipo == tipo.ToString();

    private static bool EsDeVenta(MovimientoDto m) => Es(m, TipoMovimientoInventario.Venta) || Es(m, TipoMovimientoInventario.DevolucionVenta);

    private static bool EsCompra(MovimientoDto m) => m.Motivo == MotivosEntrada.Recepcion && m.Referencia is not null;

    private async Task<string?> TelefonosAsync(Guid? sujetoId, CancellationToken ct) =>
        sujetoId is { } id && await _sujetos.ObtenerAsync(id, ct).ConfigureAwait(false) is { } s
            && string.Join(" · ", new[] { s.Telefono, s.Movil }.Where(t => !string.IsNullOrWhiteSpace(t))) is { Length: > 0 } telefonos ? telefonos : null;
}
