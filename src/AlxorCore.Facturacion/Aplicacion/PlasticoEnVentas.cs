using AlxorCore.Catalogo.Aplicacion;
using AlxorCore.Catalogo.Dominio;
using AlxorCore.Facturacion.Dominio;
using AlxorCore.Nucleo.Aplicacion;
using AlxorCore.Nucleo.Comun;
using AlxorCore.Organizacion.Aplicacion.Puertos;
using AlxorCore.Organizacion.Dominio;
using AlxorCore.Terceros.Aplicacion;

namespace AlxorCore.Facturacion.Aplicacion;

/// <summary>Las líneas de una factura con el impuesto de los envases de plástico ya puesto, y lo que hay que decir de él.</summary>
public sealed record LineasConPlastico(List<NuevaLinea> Lineas, string? Mencion);

/// <summary>
/// El impuesto sobre los envases de plástico en los documentos de venta: qué plástico lleva cada línea, cómo tributa para ese cliente y ese
/// día, y cómo se repercute —en una línea aparte o dentro del precio, según el ajuste de la empresa—.
/// </summary>
public sealed class PlasticoEnVentas
{
    private readonly IConsultaProductos _productos;
    private readonly IConsultaEmpresas _empresas;
    private readonly IAjustes _ajustes;
    private readonly IConsultaClientes _clientes;

    public PlasticoEnVentas(IConsultaProductos productos, IConsultaEmpresas empresas, IAjustes ajustes, IConsultaClientes clientes)
    {
        _productos = productos;
        _empresas = empresas;
        _ajustes = ajustes;
        _clientes = clientes;
    }

    /// <summary>
    /// Las líneas que llegan sin la del impuesto: la pone siempre el programa. Así una factura que se copia o se rectifica no la lleva dos veces.
    /// </summary>
    public static IReadOnlyList<LineaComando> SinImpuesto(IReadOnlyList<LineaComando> lineas)
    {
        ArgumentNullException.ThrowIfNull(lineas);
        return lineas.Any(EsImpuesto) ? lineas.Where(l => !EsImpuesto(l)).ToList() : lineas;

        static bool EsImpuesto(LineaComando l) => l.ProductoId is null && string.Equals(l.Descripcion?.Trim(), PlasticoDocumento.DescripcionLineaImpuesto, StringComparison.Ordinal);
    }

    /// <summary>Pone el impuesto en las líneas de una factura.</summary>
    /// <param name="cliente">Null = venta de contado.</param>
    /// <param name="aparte">En su línea o dentro del precio. Null = lo que diga el ajuste de la empresa.</param>
    /// <param name="deAntes">El plástico que ya llevaban esos artículos en la factura que se rectifica.</param>
    public async Task<LineasConPlastico> EnFacturaAsync(Guid empresaId, List<NuevaLinea> lineas, ClienteDto? cliente, DateOnly fecha, bool? aparte = null,
        IReadOnlyDictionary<Guid, IReadOnlyList<PlasticoDeLinea>>? deAntes = null, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(lineas);
        var paises = await PaisesAsync(lineas.Select(l => l.Origen?.Entregado?.Id), cliente, ct).ConfigureAwait(false);
        var suyo = await DeLineasAsync(lineas.ConvertAll(l => (l.ProductoId, l.Instantanea?.Kit, l.Origen?.Entregado is { } otro ? paises[otro.Id] : cliente?.Pais)), cliente, fecha, deAntes, ct).ConfigureAwait(false);
        if (suyo.All(p => p.Count == 0))
        {
            return new LineasConPlastico(lineas, null);
        }

        var conPlastico = lineas.Select((l, i) => suyo[i].Count == 0 ? l : l with { Plastico = suyo[i] }).ToList();
        var enSuLinea = aparte ?? await AparteAsync(empresaId, ct).ConfigureAwait(false);
        var mencion = PlasticoDocumento.Mencion(conPlastico.Select(l => (l.Cantidad, l.Plastico)), cliente?.InformarPlastico == true, enSuLinea ? null : Incluido);
        return new LineasConPlastico(enSuLinea ? PlasticoDocumento.ConLineaDeImpuesto(conPlastico) : PlasticoDocumento.ConImpuestoIncluido(conPlastico), mencion);
    }

    /// <summary>El plástico de un albarán, línea a línea, y lo que dice de él: aún no se cobra, pero la entrega es la que tributa.</summary>
    /// <param name="cliente">Aquel al que se factura.</param>
    /// <returns>Si el precio lleva el impuesto dentro.</returns>
    public async Task<bool> FijarEnAlbaranAsync(AlbaranVenta albaran, ClienteDto? cliente, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(albaran);
        var lineas = albaran.Lineas;
        var pais = await PaisAsync(albaran.FacturarAId is null ? null : albaran.ClienteId, cliente, ct).ConfigureAwait(false);
        var suyo = await DeLineasAsync(lineas.Select(l => (l.ProductoId, l.Kit, pais)).ToList(), cliente, albaran.Fecha, null, ct).ConfigureAwait(false);
        if (suyo.All(p => p.Count == 0))
        {
            // Si se ha cambiado, puede que antes lo llevara.
            albaran.EstablecerPlastico(suyo, null);
            return false;
        }

        var aparte = await AparteAsync(albaran.EmpresaId, ct).ConfigureAwait(false);
        albaran.EstablecerPlastico(suyo, PlasticoDocumento.Mencion(lineas.Zip(suyo, (l, p) => (l.Cantidad, (IReadOnlyList<PlasticoDeLinea>?)p)), cliente?.InformarPlastico == true,
            aparte ? EnLaFactura : Incluido));
        return !aparte;
    }

    /// <summary>¿Va el impuesto dentro del precio de un albarán que ya tiene fijado su plástico?</summary>
    public async Task<bool> VaEnElPrecioAsync(AlbaranVenta albaran, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(albaran);
        return albaran.Lineas.Any(l => l.Plastico.Count > 0) && !await AparteAsync(albaran.EmpresaId, ct).ConfigureAwait(false);
    }

    /// <summary>
    /// Lo que un presupuesto o un pedido avisan del impuesto: sus importes son sin él si va aparte en la factura. Null si no lleva plástico
    /// que fabrique la empresa.
    /// </summary>
    /// <param name="clienteId">Aquel al que se factura.</param>
    /// <param name="recibeId">El que lo recibe.</param>
    public async Task<string?> EnOfertaAsync(Guid empresaId, Guid clienteId, Guid recibeId, DateOnly fecha, IEnumerable<(Guid? ProductoId, decimal Cantidad, KitDeLinea? Kit)> lineas, CancellationToken ct = default)
    {
        var suyas = lineas.ToList();
        var cliente = await _clientes.ObtenerAsync(clienteId, ct).ConfigureAwait(false);
        var pais = await PaisAsync(recibeId == clienteId ? null : recibeId, cliente, ct).ConfigureAwait(false);
        var plasticos = await DeLineasAsync(suyas.ConvertAll(l => (l.ProductoId, l.Kit, pais)), cliente, fecha, null, ct).ConfigureAwait(false);
        return plasticos.All(p => p.Count == 0) ? null
            : PlasticoDocumento.Mencion(suyas.Zip(plasticos, (l, p) => (l.Cantidad, (IReadOnlyList<PlasticoDeLinea>?)p)), informar: false,
                await AparteAsync(empresaId, ct).ConfigureAwait(false) ? EnLaFactura : Incluido);
    }

    /// <summary>
    /// Los kilos de plástico por los que la factura de ese cliente añadirá el impuesto en cada unidad de esos artículos, para enseñarlo antes
    /// de emitirla. Sin los que no lo llevan, y vacío si la empresa lo tiene dentro del precio.
    /// </summary>
    /// <param name="clienteId">El que lo recibe.</param>
    /// <param name="facturarAId">Aquel al que se factura. Null = a quien diga la ficha del que lo recibe; vacío, a él mismo.</param>
    public async Task<IReadOnlyDictionary<Guid, decimal>> KgAparteAsync(Guid empresaId, Guid? clienteId, Guid? facturarAId, DateOnly fecha, IReadOnlyCollection<Guid> productoIds, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(productoIds);
        var kits = await _productos.KitsAsync(productoIds, ct).ConfigureAwait(false);
        var ids = productoIds.Distinct().ToList();
        var recibe = clienteId is { } id ? await _clientes.ObtenerAsync(id, ct).ConfigureAwait(false) : null;
        var cliente = (facturarAId ?? recibe?.FacturarAId) is { } otro && otro != Guid.Empty && otro != clienteId ? await _clientes.ObtenerAsync(otro, ct).ConfigureAwait(false) ?? recibe : recibe;
        var plasticos = await DeLineasAsync(ids.ConvertAll(p => ((Guid?)p, kits.TryGetValue(p, out var kit) ? ResolucionLineasFactura.DeCatalogo(kit) : null, recibe?.Pais)), cliente, fecha, null, ct).ConfigureAwait(false);
        var kg = ids.Zip(plasticos, (p, suyo) => (p, Kg: PlasticoDocumento.KgRepercutidos(suyo))).Where(x => x.Kg > 0m).ToDictionary(x => x.p, x => x.Kg);
        return kg.Count > 0 && await AparteAsync(empresaId, ct).ConfigureAwait(false) ? kg : new Dictionary<Guid, decimal>();
    }

    private static string EnLaFactura(string cuota, string kilos) => $"en la factura se añaden {cuota} por {kilos} de plástico no reciclado";

    internal static string Incluido(string cuota, string kilos) => $"el precio incluye {cuota} por {kilos} de plástico no reciclado";

    private async Task<bool> AparteAsync(Guid empresaId, CancellationToken ct)
    {
        var empresa = await _empresas.ObtenerAsync(empresaId, ct).ConfigureAwait(false);
        return await _ajustes.ObtenerBooleanoAsync(empresa?.GrupoId ?? Guid.Empty, empresaId, CatalogoAjustes.VentasImpuestoPlasticoAparte, ct).ConfigureAwait(false);
    }

    /// <summary>A qué país va lo que recibe otro cliente distinto del que lo paga. Si ya no existe, al del que lo paga.</summary>
    /// <param name="recibeId">Null = el mismo que lo paga.</param>
    private async Task<string?> PaisAsync(Guid? recibeId, ClienteDto? cliente, CancellationToken ct) =>
        recibeId is { } id && await _clientes.ObtenerAsync(id, ct).ConfigureAwait(false) is { } recibe ? recibe.Pais : cliente?.Pais;

    private async Task<Dictionary<Guid, string?>> PaisesAsync(IEnumerable<Guid?> reciben, ClienteDto? cliente, CancellationToken ct)
    {
        var paises = new Dictionary<Guid, string?>();
        foreach (var id in reciben.OfType<Guid>().Distinct().ToList())
        {
            paises[id] = await PaisAsync(id, cliente, ct).ConfigureAwait(false);
        }

        return paises;
    }

    /// <param name="lineas">Con el país al que va cada una.</param>
    /// <param name="cliente">El que lo compra: de él es la exención, si la tiene.</param>
    private async Task<List<IReadOnlyList<PlasticoDeLinea>>> DeLineasAsync(IReadOnlyList<(Guid? ProductoId, KitDeLinea? Kit, string? Pais)> lineas, ClienteDto? cliente, DateOnly fecha,
        IReadOnlyDictionary<Guid, IReadOnlyList<PlasticoDeLinea>>? deAntes, CancellationToken ct)
    {
        var ids = lineas.Where(l => l.ProductoId is not null && fecha >= ImpuestoPlastico.EnVigorDesde).SelectMany(l => (l.Kit?.Componentes ?? []).Select(c => c.ProductoId).Prepend(l.ProductoId!.Value)).Distinct().ToList();
        var plasticos = await _productos.PlasticosAsync(ids, ct).ConfigureAwait(false);
        return lineas.Select(l => l.ProductoId is not { } id ? []
            : deAntes is not null && deAntes.TryGetValue(id, out var suyo) ? suyo
            : (l.Kit?.Componentes ?? []).Select(c => (c.ProductoId, c.Cantidad)).Prepend((ProductoId: id, Cantidad: 1m))
                .Where(x => plasticos.ContainsKey(x.ProductoId))
                .Select(x => EnLinea(plasticos[x.ProductoId], x.Cantidad, cliente, l.Pais, fecha))
                .ToList()).ToList();
    }

    private static PlasticoDeLinea EnLinea(PlasticoDeArticulo articulo, decimal unidades, ClienteDto? cliente, string? pais, DateOnly fecha)
    {
        var p = articulo.Plastico;
        return new PlasticoDeLinea(articulo.ProductoId, articulo.Nombre, p.Clave, Math.Round(p.Kg * unidades, 6, MidpointRounding.AwayFromZero),
            Math.Round(p.KgNoReciclado * unidades, 6, MidpointRounding.AwayFromZero), Regimen(p, cliente, pais, fecha), p.Fabricado);
    }

    /// <summary>
    /// Cómo tributa ese plástico para ese cliente, según a qué país va. Lo que cambia con él solo cuenta en lo que fabrica la empresa: por lo comprado ya se pagó el
    /// impuesto, y quien puede pedir que se lo devuelvan es quien lo soportó.
    /// </summary>
    private static RegimenPlastico Regimen(DatosPlastico p, ClienteDto? cliente, string? destino, DateOnly fecha)
    {
        if (!p.Fabricado || p.Regimen != RegimenPlastico.Sujeto || cliente is null)
        {
            return p.Regimen;
        }

        if (PaisesUe.Normalizar(destino) is { Length: > 0 } pais && pais != "ES")
        {
            return RegimenPlastico.EnviadoFuera;
        }

        return cliente.ExencionPlastico is { } exencion && cliente.DeclaracionPlastico is { } desde && desde <= fecha && ImpuestoPlastico.ValeParaFicha(exencion, p.Clave) ? exencion : p.Regimen;
    }
}
