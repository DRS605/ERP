using AlxorCore.Catalogo.Aplicacion;
using AlxorCore.Compras.Dominio;
using AlxorCore.Gastos.Aplicacion;
using AlxorCore.Nucleo.Aplicacion;
using AlxorCore.Nucleo.Comun;
using AlxorCore.Nucleo.Resultados;
using AlxorCore.Organizacion.Aplicacion.Puertos;
using AlxorCore.Terceros.Aplicacion;
using AlxorCore.Terceros.Dominio;

namespace AlxorCore.Compras.Aplicacion;

/// <summary>Lo que se factura de un pedido de compra con un mismo tipo de IVA, en euros: el gasto y su asiento se llevan en euros aunque el pedido vaya en otra moneda.</summary>
/// <param name="Conceptos">Los conceptos adicionales que van aparte.</param>
public sealed record GrupoIvaPedido(string CodigoIva, string Nombre, decimal Porcentaje, IReadOnlyList<LineaAFacturarCompra> Lineas, IReadOnlyList<ConceptoAFacturarCompra> Conceptos, MonedaDocumento Moneda)
{
    public decimal Base => Moneda.AEuros(Redondeo.Dos(Lineas.Sum(l => l.Importe) + Conceptos.Sum(c => c.Importe)));

    public decimal Cuota => Redondeo.Dos(Base * Porcentaje / 100m);

    /// <summary>El artículo de cada línea del pedido: lo que se añade a una sin cuenta propia va a la de su artículo.</summary>
    public IReadOnlyDictionary<Guid, Guid?> Articulos { get; init; } = new Dictionary<Guid, Guid?>();

    /// <summary>La base por artículos, con lo de cada línea que ya entró con albarán: para contabilizar cada uno en su cuenta.</summary>
    public IReadOnlyList<LineaContabilizable> Reparto
    {
        get
        {
            var suyas = Lineas.Select(l => new LineaContabilizable(l.Linea.ProductoId, Moneda.AEuros(l.Importe), l.ReconocidoAlRecibir(Moneda)))
                .Concat(Conceptos.Select(c =>
                {
                    var articulo = c.Concepto is { CuentaContable: null, LineaId: { } linea } ? Articulos.GetValueOrDefault(linea) : null;
                    return new LineaContabilizable(articulo, Moneda.AEuros(c.Importe), Descuento: articulo is null && c.Concepto.CuentaContable is null && c.Importe < 0m) { Cuenta = c.Concepto.CuentaContable };
                })).ToList();

            // Al pasar cada línea a euros pueden bailar unos céntimos: los lleva la mayor.
            if (suyas.Count > 0 && Base - suyas.Sum(l => l.Base) is not 0m and var baile)
            {
                var mayor = suyas.IndexOf(suyas.MaxBy(l => l.Base)!);
                suyas[mayor] = suyas[mayor] with { Base = suyas[mayor].Base + baile };
            }

            return RepartoContable.Agrupar(suyas);
        }
    }
}

/// <summary>De dónde sale el IVA de una línea que no lo dice.</summary>
/// <param name="Comun">El de todas, por el régimen del proveedor o porque se ha pedido. Null = el de cada artículo.</param>
/// <param name="Defecto">El de lo que no tiene uno propio.</param>
internal sealed record ReglaIva(string? Comun, string Defecto, CatalogoIva Catalogo);

/// <summary>Una línea de la propuesta de factura, con el IVA que le toca.</summary>
public sealed record LineaPropuestaFacturaDto(Guid LineaId, string Descripcion, decimal Cantidad, string? Unidad, decimal Importe, string CodigoIva);

/// <summary>Un concepto adicional que va aparte y falta por facturar.</summary>
/// <param name="Fijo">Es un importe que se factura una sola vez. Los demás van con la mercancía de cada factura.</param>
/// <param name="Incluido">Va en esta factura.</param>
public sealed record ConceptoPropuestaFacturaDto(Guid Id, string Concepto, decimal Cantidad, decimal Importe, string CodigoIva, bool Fijo, bool Incluido, Guid? LineaId);

public sealed record ImpuestoPropuestaFacturaDto(string CodigoIva, string Nombre, decimal Porcentaje, decimal Base, decimal Cuota);

/// <summary>
/// Lo que se registraría al facturar ahora un pedido de compra: qué líneas, con qué IVA y la base y la cuota de cada tipo,
/// para cotejarlo con la factura del proveedor antes de registrarla. En euros, al cambio del pedido.
/// </summary>
public sealed record PropuestaFacturaPedidoDto(
    Guid PedidoId, string Numero, string ProveedorTexto, decimal PorcentajeIrpf,
    IReadOnlyList<LineaPropuestaFacturaDto> Lineas, IReadOnlyList<ImpuestoPropuestaFacturaDto> Impuestos,
    decimal Base, decimal Cuota, decimal Retencion, decimal Total)
{
    public IReadOnlyList<ConceptoPropuestaFacturaDto> Conceptos { get; init; } = [];
}

/// <summary>
/// El IVA de las líneas de un pedido de compra y lo que suma cada tipo. A una línea le toca el de la clase del proveedor cuando
/// su régimen no es el general (intracomunitario, REAGP, ISP…); si es el general, el de compra de su artículo y, sin artículo,
/// el que tiene por defecto el proveedor o el general de la empresa. Al facturar, con un código indicado todo va con ese.
/// </summary>
public sealed class IvaDePedido
{
    private readonly IConsultaProductos _productos;
    private readonly IConsultaProveedores _proveedores;
    private readonly ICatalogoIvaEmpresa _catalogo;
    private readonly IIvaPorClase _porClase;
    private readonly IResolverIvaEmpresa _ivaEmpresa;
    private readonly IResolverIvaBasico _resolverIva;
    private readonly IConsultaEmpresas _empresas;

    public IvaDePedido(IConsultaProductos productos, IConsultaProveedores proveedores, ICatalogoIvaEmpresa catalogo, IIvaPorClase porClase,
        IResolverIvaEmpresa ivaEmpresa, IResolverIvaBasico resolverIva, IConsultaEmpresas empresas)
    {
        _empresas = empresas;
        _productos = productos;
        _proveedores = proveedores;
        _catalogo = catalogo;
        _porClase = porClase;
        _ivaEmpresa = ivaEmpresa;
        _resolverIva = resolverIva;
    }

    /// <param name="conceptos">Los conceptos adicionales que van aparte en esa factura.</param>
    public async Task<Resultado<IReadOnlyList<GrupoIvaPedido>>> RepartirAsync(Guid empresaId, PedidoCompra pedido, IReadOnlyList<LineaAFacturarCompra> lineas, IReadOnlyList<ConceptoAFacturarCompra> conceptos,
        string? codigoIva, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(pedido);
        ArgumentNullException.ThrowIfNull(lineas);
        ArgumentNullException.ThrowIfNull(conceptos);
        var proveedor = pedido.ProveedorId is { } id ? await _proveedores.ObtenerAsync(id, ct).ConfigureAwait(false) : null;
        var indicado = string.IsNullOrWhiteSpace(codigoIva) ? null : codigoIva.Trim();

        // La clase del proveedor solo hace falta si alguna línea no dice su IVA.
        var regla = await ReglaAsync(empresaId, indicado is null && lineas.Any(l => l.CodigoIva is null) ? proveedor : null, indicado, ct).ConfigureAwait(false);
        if (regla.EsFallo)
        {
            return Resultado.Fallo<IReadOnlyList<GrupoIvaPedido>>(regla.Error);
        }

        var catalogo = regla.Valor.Catalogo;
        var conCodigo = new List<(string Codigo, string Que, LineaAFacturarCompra? Linea, ConceptoAFacturarCompra? Concepto)>(lineas.Count + conceptos.Count);
        foreach (var linea in lineas)
        {
            conCodigo.Add((indicado ?? linea.CodigoIva ?? await QueLeTocaAsync(regla.Valor, linea.Linea.ProductoId, ct).ConfigureAwait(false), linea.Linea.Descripcion, linea, null));
        }

        conCodigo.AddRange(conceptos.Select(c => (indicado ?? c.Concepto.CodigoIva, c.Concepto.Concepto, (LineaAFacturarCompra?)null, (ConceptoAFacturarCompra?)c)));
        var articulos = pedido.Lineas.ToDictionary(l => l.Id, l => l.ProductoId);

        var grupos = new List<GrupoIvaPedido>();
        foreach (var grupo in conCodigo.GroupBy(x => x.Codigo, StringComparer.OrdinalIgnoreCase))
        {
            var iva = await ResolucionIva.ResolverAsync(_resolverIva, empresaId, grupo.Key, ct: ct).ConfigureAwait(false);
            if (iva.EsFallo)
            {
                return Resultado.Fallo<IReadOnlyList<GrupoIvaPedido>>(Error.Validacion(iva.Error.Codigo,
                    $"«{grupo.First().Que}»: la empresa no tiene el tipo de IVA «{grupo.Key}». Créalo en Tipos de IVA o selecciona otro para esta factura."));
            }

            var suyo = new GrupoIvaPedido(iva.Valor.Codigo, catalogo.Buscar(iva.Valor.Codigo)?.Nombre ?? iva.Valor.Codigo, iva.Valor.Porcentaje,
                grupo.Select(x => x.Linea).OfType<LineaAFacturarCompra>().ToList(), grupo.Select(x => x.Concepto).OfType<ConceptoAFacturarCompra>().ToList(), pedido.Moneda) { Articulos = articulos };
            if (suyo.Base < 0m)
            {
                return Resultado.Fallo<IReadOnlyList<GrupoIvaPedido>>(Error.Validacion("pedido.descuento_sin_base",
                    $"Los descuentos con «{suyo.Nombre}» superan lo que se factura con ese tipo de IVA: revisa el IVA de «{suyo.Conceptos.First(c => c.Importe < 0m).Concepto.Concepto}» en el pedido."));
            }

            grupos.Add(suyo);
        }

        return Resultado.Ok<IReadOnlyList<GrupoIvaPedido>>(grupos.OrderByDescending(g => g.Porcentaje).ThenBy(g => g.CodigoIva, StringComparer.Ordinal).ToList());
    }

    /// <summary>De dónde sale el IVA de lo que se le compra a un proveedor. Falla si su régimen pide un tipo que la empresa no tiene.</summary>
    /// <param name="indicado">El que se pide para todo. Null = según el proveedor y cada artículo.</param>
    internal async Task<Resultado<ReglaIva>> ReglaAsync(Guid empresaId, ProveedorDto? proveedor, string? indicado, CancellationToken ct)
    {
        var comun = indicado;
        if (comun is null && proveedor is not null && proveedor.RegimenIva != RegimenIvaProveedor.General)
        {
            var propuesto = await IvaDeCompra.ProponerAsync(empresaId, proveedor, _porClase, _ivaEmpresa, ct).ConfigureAwait(false);
            if (propuesto.EsFallo)
            {
                return Resultado.Fallo<ReglaIva>(propuesto.Error);
            }

            comun = propuesto.Valor;
        }

        return Resultado.Ok(new ReglaIva(comun, proveedor?.CodigoIvaDefecto ?? await _catalogo.GeneralAsync(ct).ConfigureAwait(false), await _catalogo.ObtenerAsync(ct).ConfigureAwait(false)));
    }

    /// <summary>El código de IVA de una línea: el que se elige, el que tenía o el que le toca. Falla si la empresa no tiene ese tipo.</summary>
    /// <param name="elegido">Null o vacío = no se dice.</param>
    /// <param name="actual">El que ya tenía la línea: se respeta aunque ahora esté desactivado.</param>
    internal async Task<Resultado<string>> CodigoAsync(Guid empresaId, ReglaIva regla, string? elegido, string? actual, ProductoDto? producto, string? descripcion, CancellationToken ct)
    {
        if (!string.IsNullOrWhiteSpace(elegido))
        {
            return regla.Catalogo.ParaCompra(elegido, actual);
        }

        var codigo = actual ?? regla.Comun ?? (producto is null ? null : regla.Catalogo.DeCompra(producto.CodigoIva, producto.CodigoIvaCompra)) ?? regla.Defecto;
        return codigo == actual || regla.Catalogo.Buscar(codigo) is not null || !(await ResolucionIva.ResolverAsync(_resolverIva, empresaId, codigo, ct: ct).ConfigureAwait(false)).EsFallo
            ? Resultado.Ok(codigo)
            : Resultado.Fallo<string>(Error.Validacion("pedido.iva_desconocido", $"«{descripcion}»: la empresa no tiene el tipo de IVA «{codigo}». Créalo en Tipos de IVA o selecciona otro para la línea."));
    }

    private async Task<string> QueLeTocaAsync(ReglaIva regla, Guid? productoId, CancellationToken ct) =>
        regla.Comun ?? (productoId is { } id && await _productos.ObtenerAsync(id, ct).ConfigureAwait(false) is { } articulo ? regla.Catalogo.DeCompra(articulo.CodigoIva, articulo.CodigoIvaCompra) : null)
            ?? regla.Defecto;

    /// <summary>Lo que suma un pedido con sus impuestos, en su moneda: las líneas y los conceptos adicionales que van aparte. Un tipo que la empresa ya no tiene sale sin cuota.</summary>
    public async Task<TotalesPedidoDto> TotalesAsync(Guid empresaId, ProveedorDto? proveedor, IReadOnlyList<LineaPedidoDto> lineas, IReadOnlyList<ConceptoPedidoDto> conceptos, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(lineas);
        return await TotalesAsync(empresaId, proveedor, lineas.Select(l => (l.CodigoIva, l.ProductoId, l.Importe)).ToList(), conceptos, ct).ConfigureAwait(false);
    }

    /// <summary>Lo que suman las líneas de un albarán y sus conceptos adicionales que van aparte, con sus impuestos y en su moneda.</summary>
    internal async Task<TotalesPedidoDto> TotalesAsync(Guid empresaId, ProveedorDto? proveedor, IReadOnlyList<(string? CodigoIva, Guid? ProductoId, decimal Importe)> lineas, IReadOnlyList<ConceptoPedidoDto> conceptos,
        CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(conceptos);
        var deSuClase = await ReglaAsync(empresaId, lineas.Any(l => l.CodigoIva is null) ? proveedor : null, null, ct).ConfigureAwait(false);
        var regla = deSuClase.EsFallo ? (await ReglaAsync(empresaId, null, null, ct).ConfigureAwait(false)).Valor : deSuClase.Valor;
        var conRecargo = (await _empresas.ObtenerAsync(empresaId, ct).ConfigureAwait(false))?.RegimenIva is Organizacion.Dominio.RegimenIva.RecargoEquivalencia;
        var conCodigo = new List<(string Codigo, decimal Importe)>(lineas.Count);
        foreach (var l in lineas)
        {
            conCodigo.Add((l.CodigoIva ?? await QueLeTocaAsync(regla, l.ProductoId, ct).ConfigureAwait(false), l.Importe));
        }

        conCodigo.AddRange(conceptos.Where(c => c.Destino == DestinoCargo.Aparte).Select(c => (c.CodigoIva, c.Importe)));

        var desglose = new List<IvaDePedidoDto>();
        foreach (var grupo in conCodigo.GroupBy(x => x.Codigo, StringComparer.OrdinalIgnoreCase))
        {
            var iva = await ResolucionIva.ResolverAsync(_resolverIva, empresaId, grupo.Key, conRecargo, ct).ConfigureAwait(false);
            var (porcentaje, recargo) = iva.EsFallo ? (0m, 0m) : (iva.Valor.Porcentaje, iva.Valor.RecargoEquivalencia);
            var neto = Redondeo.Dos(grupo.Sum(x => x.Importe));
            desglose.Add(new IvaDePedidoDto(grupo.Key, regla.Catalogo.Buscar(grupo.Key)?.Nombre ?? grupo.Key, porcentaje, recargo, neto, Redondeo.Dos(neto * porcentaje / 100m), Redondeo.Dos(neto * recargo / 100m)));
        }

        desglose = [.. desglose.OrderByDescending(g => g.Porcentaje).ThenBy(g => g.CodigoIva, StringComparer.Ordinal)];
        var (suma, cuotas, recargos) = (desglose.Sum(g => g.Base), desglose.Sum(g => g.Cuota), desglose.Sum(g => g.Recargo));
        return new TotalesPedidoDto(suma, cuotas, recargos, suma + cuotas + recargos, desglose);
    }
}

/// <summary>Caso de uso: la propuesta de factura de un pedido de compra (véase <see cref="PropuestaFacturaPedidoDto"/>).</summary>
public sealed class ProponerFacturaPedido
{
    private readonly IRepositorioPedidos _pedidos;
    private readonly IRepositorioAlbaranes _albaranes;
    private readonly IvaDePedido _iva;
    private readonly IConsultaProveedores _proveedores;

    public ProponerFacturaPedido(IRepositorioPedidos pedidos, IRepositorioAlbaranes albaranes, IvaDePedido iva, IConsultaProveedores proveedores)
    {
        _albaranes = albaranes;
        _pedidos = pedidos;
        _iva = iva;
        _proveedores = proveedores;
    }

    /// <param name="sinConceptos">Los conceptos adicionales de importe fijo que esa factura no trae.</param>
    public async Task<Resultado<PropuestaFacturaPedidoDto>> EjecutarAsync(Guid empresaId, Guid pedidoId, string? codigoIva = null, decimal? porcentajeIrpf = null, IReadOnlyCollection<Guid>? sinConceptos = null,
        CancellationToken ct = default)
    {
        var pedido = await _pedidos.ObtenerPorIdAsync(pedidoId, ct).ConfigureAwait(false);
        if (pedido is null || pedido.EmpresaId != empresaId)
        {
            return Resultado.Fallo<PropuestaFacturaPedidoDto>(Error.NoEncontrado("pedido.no_encontrado", "No se encontró el pedido."));
        }

        var preparada = pedido.PrepararFactura();
        if (preparada.EsFallo)
        {
            return Resultado.Fallo<PropuestaFacturaPedidoDto>(preparada.Error);
        }

        if (pedido.NoPuedenQuedarFuera(sinConceptos) is { } noVale)
        {
            return Resultado.Fallo<PropuestaFacturaPedidoDto>(noVale);
        }

        var porAlbaranes = FacturacionDeAlbaranes.Repartir(preparada.Valor, await _albaranes.DePedidosAsync(empresaId, [pedidoId], ct).ConfigureAwait(false));
        if (porAlbaranes.EsFallo)
        {
            return Resultado.Fallo<PropuestaFacturaPedidoDto>(porAlbaranes.Error);
        }

        var (faltan, van) = (pedido.ConceptosAFacturar(porAlbaranes.Valor), pedido.ConceptosAFacturar(porAlbaranes.Valor, sinConceptos));
        var reparto = await _iva.RepartirAsync(empresaId, pedido, porAlbaranes.Valor, van, codigoIva, ct).ConfigureAwait(false);
        if (reparto.EsFallo)
        {
            return Resultado.Fallo<PropuestaFacturaPedidoDto>(reparto.Error);
        }

        var irpf = porcentajeIrpf ?? (pedido.ProveedorId is { } proveedorId
            ? (await _proveedores.ObtenerAsync(proveedorId, ct).ConfigureAwait(false))?.PorcentajeIrpfDefecto
            : null) ?? 0m;
        var impuestos = reparto.Valor.Select(g => new ImpuestoPropuestaFacturaDto(g.CodigoIva, g.Nombre, g.Porcentaje, g.Base, g.Cuota)).ToList();
        var lineas = reparto.Valor
            .SelectMany(g => g.Lineas.Select(l => new LineaPropuestaFacturaDto(l.Linea.Id, l.Linea.Descripcion, l.Cantidad, l.Linea.Unidad, pedido.Moneda.AEuros(l.Importe), g.CodigoIva)))
            .ToList();
        var baseTotal = impuestos.Sum(i => i.Base);
        var cuota = impuestos.Sum(i => i.Cuota);
        // Igual que al registrarla: cada gasto redondea su retención.
        var retencion = impuestos.Sum(i => Redondeo.Dos(i.Base * irpf / 100m));
        return Resultado.Ok(new PropuestaFacturaPedidoDto(pedido.Id, pedido.NumeroCompleto, pedido.ProveedorTexto, irpf, lineas, impuestos,
            baseTotal, cuota, retencion, baseTotal + cuota - retencion)
        {
            Conceptos = faltan.Select(c => (Suyo: van.FirstOrDefault(v => v.Concepto.Id == c.Concepto.Id), c)).Select(x => new ConceptoPropuestaFacturaDto(x.c.Concepto.Id, x.c.Concepto.Concepto,
                (x.Suyo ?? x.c).Calculado.Cantidad, pedido.Moneda.AEuros((x.Suyo ?? x.c).Importe), codigoIva is { Length: > 0 } ? codigoIva : x.c.Concepto.CodigoIva, x.c.Concepto.Calculo == CalculoCargo.Importe,
                x.Suyo is not null, x.c.Concepto.LineaId)).ToList(),
        });
    }
}
