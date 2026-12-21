using AlxorCore.Catalogo.Aplicacion;
using AlxorCore.Compras.Dominio;
using AlxorCore.Gastos.Aplicacion;
using AlxorCore.Nucleo.Aplicacion;
using AlxorCore.Nucleo.Comun;
using AlxorCore.Nucleo.Resultados;
using AlxorCore.Terceros.Aplicacion;
using AlxorCore.Terceros.Dominio;

namespace AlxorCore.Compras.Aplicacion;

/// <summary>Lo que se factura de un pedido de compra con un mismo tipo de IVA.</summary>
public sealed record GrupoIvaPedido(string CodigoIva, string Nombre, decimal Porcentaje, IReadOnlyList<LineaAFacturarCompra> Lineas)
{
    public decimal Base => Redondeo.Dos(Lineas.Sum(l => l.Importe));

    public decimal Cuota => Redondeo.Dos(Base * Porcentaje / 100m);

    /// <summary>La base por artículos, con lo de cada línea que ya entró con albarán: para contabilizar cada uno en su cuenta.</summary>
    public IReadOnlyList<LineaContabilizable> Reparto => RepartoContable.Agrupar(Lineas.Select(l =>
        new LineaContabilizable(l.Linea.ProductoId, l.Importe, Redondeo.Dos(l.CantidadRecibida * l.Linea.PrecioUnitario))));
}

/// <summary>Una línea de la propuesta de factura, con el IVA que le toca.</summary>
public sealed record LineaPropuestaFacturaDto(Guid LineaId, string Descripcion, decimal Cantidad, string? Unidad, decimal Importe, string CodigoIva);

public sealed record ImpuestoPropuestaFacturaDto(string CodigoIva, string Nombre, decimal Porcentaje, decimal Base, decimal Cuota);

/// <summary>
/// Lo que se registraría al facturar ahora un pedido de compra: qué líneas, con qué IVA y la base y la cuota de cada tipo,
/// para cotejarlo con la factura del proveedor antes de registrarla.
/// </summary>
public sealed record PropuestaFacturaPedidoDto(
    Guid PedidoId, string Numero, string ProveedorTexto, decimal PorcentajeIrpf,
    IReadOnlyList<LineaPropuestaFacturaDto> Lineas, IReadOnlyList<ImpuestoPropuestaFacturaDto> Impuestos,
    decimal Base, decimal Cuota, decimal Retencion, decimal Total);

/// <summary>
/// Reparte lo que se factura de un pedido por tipo de IVA. Con un código indicado, todo va con ese. Si no: el de la clase
/// del proveedor cuando su régimen no es el general (intracomunitario, REAGP, ISP…); si es el general, cada línea el IVA de
/// compra de su artículo y, sin artículo, el que tiene por defecto el proveedor o el general de la empresa.
/// </summary>
public sealed class IvaDePedido
{
    private readonly IConsultaProductos _productos;
    private readonly IConsultaProveedores _proveedores;
    private readonly ICatalogoIvaEmpresa _catalogo;
    private readonly IIvaPorClase _porClase;
    private readonly IResolverIvaEmpresa _ivaEmpresa;
    private readonly IResolverIvaBasico _resolverIva;

    public IvaDePedido(IConsultaProductos productos, IConsultaProveedores proveedores, ICatalogoIvaEmpresa catalogo, IIvaPorClase porClase,
        IResolverIvaEmpresa ivaEmpresa, IResolverIvaBasico resolverIva)
    {
        _productos = productos;
        _proveedores = proveedores;
        _catalogo = catalogo;
        _porClase = porClase;
        _ivaEmpresa = ivaEmpresa;
        _resolverIva = resolverIva;
    }

    public async Task<Resultado<IReadOnlyList<GrupoIvaPedido>>> RepartirAsync(Guid empresaId, PedidoCompra pedido, IReadOnlyList<LineaAFacturarCompra> lineas,
        string? codigoIva, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(pedido);
        ArgumentNullException.ThrowIfNull(lineas);
        var proveedor = pedido.ProveedorId is { } id ? await _proveedores.ObtenerAsync(id, ct).ConfigureAwait(false) : null;
        var comun = string.IsNullOrWhiteSpace(codigoIva) ? null : codigoIva.Trim();
        if (comun is null && proveedor is not null && proveedor.RegimenIva != RegimenIvaProveedor.General)
        {
            var propuesto = await IvaDeCompra.ProponerAsync(empresaId, proveedor, _porClase, _ivaEmpresa, ct).ConfigureAwait(false);
            if (propuesto.EsFallo)
            {
                return Resultado.Fallo<IReadOnlyList<GrupoIvaPedido>>(propuesto.Error);
            }

            comun = propuesto.Valor;
        }

        var catalogo = await _catalogo.ObtenerAsync(ct).ConfigureAwait(false);
        var defecto = proveedor?.CodigoIvaDefecto ?? await _catalogo.GeneralAsync(ct).ConfigureAwait(false);
        var conCodigo = new List<(string Codigo, LineaAFacturarCompra Linea)>(lineas.Count);
        var articulos = new Dictionary<Guid, ProductoDto?>();
        foreach (var linea in lineas)
        {
            var codigo = comun;
            if (codigo is null && linea.Linea.ProductoId is { } productoId)
            {
                if (!articulos.TryGetValue(productoId, out var articulo))
                {
                    articulos[productoId] = articulo = await _productos.ObtenerAsync(productoId, ct).ConfigureAwait(false);
                }

                codigo = articulo is null ? null : catalogo.DeCompra(articulo.CodigoIva, articulo.CodigoIvaCompra);
            }

            conCodigo.Add((codigo ?? defecto, linea));
        }

        var grupos = new List<GrupoIvaPedido>();
        foreach (var grupo in conCodigo.GroupBy(x => x.Codigo, StringComparer.OrdinalIgnoreCase))
        {
            var iva = await ResolucionIva.ResolverAsync(_resolverIva, empresaId, grupo.Key, ct: ct).ConfigureAwait(false);
            if (iva.EsFallo)
            {
                return Resultado.Fallo<IReadOnlyList<GrupoIvaPedido>>(Error.Validacion(iva.Error.Codigo,
                    $"«{grupo.First().Linea.Linea.Descripcion}»: la empresa no tiene el tipo de IVA «{grupo.Key}». Créalo en Tipos de IVA o elige otro para esta factura."));
            }

            grupos.Add(new GrupoIvaPedido(iva.Valor.Codigo, catalogo.Buscar(iva.Valor.Codigo)?.Nombre ?? iva.Valor.Codigo, iva.Valor.Porcentaje,
                grupo.Select(x => x.Linea).ToList()));
        }

        return Resultado.Ok<IReadOnlyList<GrupoIvaPedido>>(grupos.OrderByDescending(g => g.Porcentaje).ThenBy(g => g.CodigoIva, StringComparer.Ordinal).ToList());
    }
}

/// <summary>Caso de uso: la propuesta de factura de un pedido de compra (véase <see cref="PropuestaFacturaPedidoDto"/>).</summary>
public sealed class ProponerFacturaPedido
{
    private readonly IRepositorioPedidos _pedidos;
    private readonly IvaDePedido _iva;
    private readonly IConsultaProveedores _proveedores;

    public ProponerFacturaPedido(IRepositorioPedidos pedidos, IvaDePedido iva, IConsultaProveedores proveedores)
    {
        _pedidos = pedidos;
        _iva = iva;
        _proveedores = proveedores;
    }

    public async Task<Resultado<PropuestaFacturaPedidoDto>> EjecutarAsync(Guid empresaId, Guid pedidoId, string? codigoIva = null, decimal? porcentajeIrpf = null,
        CancellationToken ct = default)
    {
        var pedido = await _pedidos.ObtenerPorIdAsync(pedidoId, ct).ConfigureAwait(false);
        if (pedido is null)
        {
            return Resultado.Fallo<PropuestaFacturaPedidoDto>(Error.NoEncontrado("pedido.no_encontrado", "No se encontró el pedido."));
        }

        var preparada = pedido.PrepararFactura();
        if (preparada.EsFallo)
        {
            return Resultado.Fallo<PropuestaFacturaPedidoDto>(preparada.Error);
        }

        var reparto = await _iva.RepartirAsync(empresaId, pedido, preparada.Valor, codigoIva, ct).ConfigureAwait(false);
        if (reparto.EsFallo)
        {
            return Resultado.Fallo<PropuestaFacturaPedidoDto>(reparto.Error);
        }

        var irpf = porcentajeIrpf ?? (pedido.ProveedorId is { } proveedorId
            ? (await _proveedores.ObtenerAsync(proveedorId, ct).ConfigureAwait(false))?.PorcentajeIrpfDefecto
            : null) ?? 0m;
        var impuestos = reparto.Valor.Select(g => new ImpuestoPropuestaFacturaDto(g.CodigoIva, g.Nombre, g.Porcentaje, g.Base, g.Cuota)).ToList();
        var lineas = reparto.Valor
            .SelectMany(g => g.Lineas.Select(l => new LineaPropuestaFacturaDto(l.Linea.Id, l.Linea.Descripcion, l.Cantidad, l.Linea.Unidad, l.Importe, g.CodigoIva)))
            .ToList();
        var baseTotal = impuestos.Sum(i => i.Base);
        var cuota = impuestos.Sum(i => i.Cuota);
        // Igual que al registrarla: cada gasto redondea su retención.
        var retencion = impuestos.Sum(i => Redondeo.Dos(i.Base * irpf / 100m));
        return Resultado.Ok(new PropuestaFacturaPedidoDto(pedido.Id, pedido.NumeroCompleto, pedido.ProveedorTexto, irpf, lineas, impuestos,
            baseTotal, cuota, retencion, baseTotal + cuota - retencion));
    }
}
