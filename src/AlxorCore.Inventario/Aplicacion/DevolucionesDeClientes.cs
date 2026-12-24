using AlxorCore.Inventario.Dominio;
using AlxorCore.Nucleo.Aplicacion;
using AlxorCore.Nucleo.Resultados;
using AlxorCore.Nucleo.Tiempo;

namespace AlxorCore.Inventario.Aplicacion;

/// <summary>Lo que devuelve un cliente de un artículo.</summary>
/// <param name="Lote">El que devuelve. Null = el que salió.</param>
/// <param name="ARevisar">Va a la ubicación de devoluciones.</param>
/// <param name="AlmacenId">Donde entra. Null = en el que salió.</param>
public sealed record RecogidaDeCliente(Guid ProductoId, decimal Cantidad, string? Lote, bool ARevisar, Guid? AlmacenId, string Motivo, DateOnly Fecha, DocumentoOrigen Documento);

/// <summary>
/// Lo que devuelven los clientes con un documento de devolución. Vuelve con el lote con el que salió, a su sitio o a la ubicación de devoluciones, de la que no se
/// sirve nada hasta que alguien lo revisa y lo traspasa. No guarda: lo hace quien la usa, con su unidad de trabajo.
/// </summary>
public sealed class DevolucionesDeClientes
{
    /// <summary>El código de la ubicación de devoluciones que se da de alta sola en el almacén que no tiene ninguna.</summary>
    public const string Codigo = "DEVOLUCIONES";

    private readonly SalidasStock _salidas;
    private readonly IRepositorioMovimientos _movimientos;
    private readonly IRepositorioAlmacenes _almacenes;
    private readonly AlmacenPorDefecto _porDefecto;
    private readonly UbicacionHabitual _habitual;
    private readonly LugaresStock _lugares;
    private readonly IReloj _reloj;
    private readonly Dictionary<Guid, Guid> _aRevisar = [];

    public DevolucionesDeClientes(SalidasStock salidas, IRepositorioMovimientos movimientos, IRepositorioAlmacenes almacenes, AlmacenPorDefecto porDefecto, UbicacionHabitual habitual,
        LugaresStock lugares, IReloj reloj)
    {
        _salidas = salidas;
        _movimientos = movimientos;
        _almacenes = almacenes;
        _porDefecto = porDefecto;
        _habitual = habitual;
        _lugares = lugares;
        _reloj = reloj;
    }

    /// <summary>Por qué no puede entrar nada en un almacén. Null si puede.</summary>
    public Task<Error?> NoEntraEnAsync(Guid almacenId, CancellationToken ct = default) => _lugares.AdmiteEntradaAsync(almacenId, ct: ct);

    /// <param name="conFactura">Salió con una factura o un ticket, sin albarán.</param>
    /// <param name="soloLoQueSalio">Lo que no conste que salió no entra: es de un artículo sin control de stock.</param>
    public async Task RecogerAsync(Guid empresaId, RecogidaDeCliente r, EntregaConAlbaran entrega, bool conFactura, bool soloLoQueSalio, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(r);
        ArgumentNullException.ThrowIfNull(entrega);
        var restante = ReglaReparto.Redondear(r.Cantidad);

        // Lo que salió de cada sitio y no ha vuelto, con lo último que salió por delante.
        var huecos = (await _movimientos.ListarVentasPorReferenciaAsync(empresaId, r.ProductoId, entrega.Referencia, ct).ConfigureAwait(false))
            .Where(m => conFactura || entrega.Es(m, _reloj))
            .GroupBy(m => new SitioSalida(m.AlmacenId, m.UbicacionId, m.Lote))
            .Select(g => (Sitio: g.Key, Pendiente: ReglaReparto.Redondear(-g.Sum(m => m.Cantidad))))
            .Where(h => h.Pendiente > 0m && (r.Lote is null || string.Equals(h.Sitio.Lote, r.Lote, StringComparison.Ordinal)))
            .Reverse().ToList();
        foreach (var (sitio, pendiente) in huecos)
        {
            if (restante <= 0m)
            {
                return;
            }

            var vuelve = Math.Min(restante, pendiente);
            await EntrarAsync(empresaId, r, entrega.Referencia, sitio.AlmacenId, sitio.UbicacionId, sitio.Lote, vuelve, ct).ConfigureAwait(false);
            restante = ReglaReparto.Redondear(restante - vuelve);
        }

        if (restante > 0m && !soloLoQueSalio)
        {
            var almacen = huecos.Count > 0 ? huecos[0].Sitio.AlmacenId : await _porDefecto.ResolverAsync(empresaId, ct).ConfigureAwait(false);
            await EntrarAsync(empresaId, r, entrega.Referencia, almacen, null, r.Lote, restante, ct).ConfigureAwait(false);
        }
    }

    /// <param name="almacenId">Del que salió.</param>
    private async Task EntrarAsync(Guid empresaId, RecogidaDeCliente r, string referencia, Guid almacenId, Guid? ubicacionId, string? lote, decimal cantidad, CancellationToken ct)
    {
        var almacen = r.AlmacenId ?? almacenId;
        var ubicacion = r.ARevisar ? await DeDevolucionesAsync(empresaId, almacen, ct).ConfigureAwait(false)
            : almacen == almacenId && ubicacionId is { } suya && (await _lugares.EnUsoAsync([suya], ct).ConfigureAwait(false)).Contains(suya) ? suya
            : await _habitual.ResolverAsync(empresaId, r.ProductoId, almacen, ct: ct).ConfigureAwait(false);
        (await _salidas.ObtenerOCrearAsync(empresaId, r.ProductoId, almacen, ubicacion, lote, ct).ConfigureAwait(false)).Aumentar(cantidad);
        _movimientos.Agregar(MovimientoInventario.Registrar(empresaId, r.ProductoId, almacen, ubicacion, TipoMovimientoInventario.DevolucionVenta, cantidad, r.Fecha, r.Motivo, referencia, _reloj, lote,
            origen: r.Documento));
    }

    /// <summary>La ubicación de devoluciones del almacén. Si no tiene ninguna en uso, se da de alta.</summary>
    private async Task<Guid> DeDevolucionesAsync(Guid empresaId, Guid almacenId, CancellationToken ct)
    {
        if (_aRevisar.TryGetValue(almacenId, out var resuelta))
        {
            return resuelta;
        }

        var suyas = await _almacenes.CargarUbicacionesAsync(almacenId, ct).ConfigureAwait(false);
        if (suyas.Where(u => u is { Tipo: TipoUbicacion.Devoluciones, Activa: true, Bloqueada: false }).OrderBy(u => u.Codigo, StringComparer.Ordinal).FirstOrDefault() is { } hay)
        {
            return _aRevisar[almacenId] = hay.Id;
        }

        var almacen = await _almacenes.ObtenerAsync(almacenId, ct).ConfigureAwait(false);
        var codigo = Enumerable.Range(1, suyas.Count + 1).Select(n => n == 1 ? Codigo : $"{Codigo}-{n}").First(c => !suyas.Any(u => string.Equals(u.Codigo, c, StringComparison.OrdinalIgnoreCase)));
        var nueva = Ubicacion.Crear(almacen?.EmpresaId ?? empresaId, almacen?.GrupoId ?? empresaId, almacenId, new DatosUbicacion(codigo, "Devoluciones de clientes") { Tipo = TipoUbicacion.Devoluciones },
            almacen?.EsCompartido ?? false).Valor;
        _almacenes.AgregarUbicacion(nueva);
        return _aRevisar[almacenId] = nueva.Id;
    }

    /// <summary>Saca otra vez lo que entró con una devolución que se anula: de donde se dejó y, si ya no está ahí, de lo que haya.</summary>
    /// <returns>Si ha movido algo.</returns>
    public async Task<bool> DeshacerAsync(Guid empresaId, DocumentoOrigen documento, string motivo, CancellationToken ct = default)
    {
        var entraron = (await _movimientos.DelDocumentoAsync(empresaId, documento, ct).ConfigureAwait(false))
            .GroupBy(m => (m.ProductoId, m.AlmacenId, m.UbicacionId, m.Lote, m.Referencia))
            .Select(g => (g.Key, Cantidad: ReglaReparto.Redondear(g.Sum(m => m.Cantidad)))).Where(g => g.Cantidad > 0m).ToList();
        foreach (var (sitio, cantidad) in entraron)
        {
            var orden = new OrdenSalida(sitio.ProductoId, cantidad, TipoMovimientoInventario.DevolucionVenta, motivo, sitio.Referencia, sitio.AlmacenId, sitio.UbicacionId, sitio.Lote, Documento: documento);
            var queda = await _salidas.ObtenerOCrearAsync(empresaId, sitio.ProductoId, sitio.AlmacenId, sitio.UbicacionId, sitio.Lote, ct).ConfigureAwait(false);
            var deAhi = Math.Min(cantidad, Math.Max(0m, queda.Cantidad));
            if (deAhi > 0m)
            {
                await _salidas.SacarDeAsync(empresaId, sitio.AlmacenId, orden with { Cantidad = deAhi }, ct).ConfigureAwait(false);
            }

            if (ReglaReparto.Redondear(cantidad - deAhi) is > 0m and var resto)
            {
                // Se revisó y se traspasó, o se vendió: el mismo lote de otro sitio y, si no, lo que haya.
                var delLote = sitio.Lote is null ? resto
                    : (await _salidas.SacarAsync(empresaId, orden with { Cantidad = resto, UbicacionId = null, Lotes = QueLotes.Todos, SiFalta = SiFaltaStock.SacarLoQueHaya }, ct).ConfigureAwait(false)).Valor;
                if (delLote > 0m)
                {
                    await _salidas.SacarAsync(empresaId, orden with { Cantidad = delLote, UbicacionId = null, Lote = null, Lotes = QueLotes.Todos, SiFalta = SiFaltaStock.DejarEnNegativo }, ct).ConfigureAwait(false);
                }
            }
        }

        return entraron.Count > 0;
    }
}
