using AlxorCore.Catalogo.Aplicacion;
using AlxorCore.Compras.Dominio;
using AlxorCore.Nucleo.Aplicacion;
using AlxorCore.Nucleo.Comun;
using AlxorCore.Nucleo.Resultados;
using AlxorCore.Nucleo.Tiempo;
using AlxorCore.Terceros.Aplicacion;

namespace AlxorCore.Compras.Aplicacion;

/// <summary>Un concepto adicional de compra de los que la empresa añade siempre o guarda para elegirlo. Sus importes están en euros.</summary>
/// <param name="CodigoIva">Null = el que corresponda al proveedor de cada pedido.</param>
/// <param name="Orden">En el que se aplican (menor primero).</param>
public sealed record ConceptoPorDefectoDto(Guid Id, string Concepto, decimal Valor, string? CodigoIva, bool EsAbono, CalculoCargo Calculo, DestinoCargo Destino, RepartoCargo Reparto, BaseCargo Base, bool Activo, int Orden,
    AmbitoConceptoCompra Ambito, string? TipoProveedorDestino, Guid? ProveedorDestinoId)
{
    /// <summary>Cómo se llama en los otros idiomas de los documentos, por código de idioma.</summary>
    public IReadOnlyDictionary<string, string> ConceptoEnIdiomas { get; init; } = Traducciones.Ninguna;

    /// <summary>La cuenta de gasto de su línea, si va aparte. Null = la que digan las reglas de contabilización.</summary>
    public string? Cuenta { get; init; }

    /// <summary>Si es solo coste, el proveedor que lo factura.</summary>
    public Guid? AcreedorId { get; init; }

    public string? AcreedorNombre { get; init; }

    /// <summary>Va aparte, pero es parte de lo que cuesta la mercancía.</summary>
    public bool EnCoste { get; init; }

    /// <summary>El artículo al que se limita. Con él o con una familia, entra en cada una de sus líneas.</summary>
    public Guid? ProductoId { get; init; }

    public string? ProductoNombre { get; init; }

    /// <summary>La familia a la que se limita, con sus subfamilias.</summary>
    public Guid? FamiliaId { get; init; }

    public string? FamiliaNombre { get; init; }

    public static ConceptoPorDefectoDto Desde(ConceptoPorDefecto c, DestinoDeConcepto? destino = null)
    {
        ArgumentNullException.ThrowIfNull(c);
        return new(c.Id, c.Concepto, c.Valor, c.CodigoIva, c.EsAbono, c.Calculo, c.Destino, c.Reparto, c.Base, c.Activo, c.Orden, c.Ambito, c.TipoProveedorDestino, c.ProveedorDestinoId)
        {
            ConceptoEnIdiomas = c.ConceptoEnIdiomas, Cuenta = c.CuentaContable, AcreedorId = c.AcreedorId, AcreedorNombre = c.AcreedorNombre, EnCoste = c.EnCoste,
            ProductoId = c.ProductoId, ProductoNombre = c.ProductoId is null ? null : destino?.Nombre, FamiliaId = c.FamiliaId, FamiliaNombre = c.FamiliaId is null ? null : destino?.Nombre,
        };
    }
}

/// <summary>Los datos de un concepto adicional de compra por defecto.</summary>
/// <param name="CodigoIva">Null = el que corresponda al proveedor de cada pedido o, si se limita a un artículo o a una familia, el de cada línea.</param>
/// <param name="ConceptoEnIdiomas">Cómo se llama en los otros idiomas de los documentos, por código de idioma. Null = no cambia.</param>
public sealed record ConceptoPorDefectoComando(string? Concepto, decimal Valor, string? CodigoIva = null, bool EsAbono = false, CalculoCargo Calculo = CalculoCargo.Importe, DestinoCargo Destino = DestinoCargo.Aparte,
    RepartoCargo Reparto = RepartoCargo.PorImporte, BaseCargo Base = BaseCargo.Neto, int Orden = 0, AmbitoConceptoCompra Ambito = AmbitoConceptoCompra.Global, string? TipoProveedorDestino = null,
    Guid? ProveedorDestinoId = null, IReadOnlyDictionary<string, string?>? ConceptoEnIdiomas = null, string? Cuenta = null, Guid? AcreedorId = null, bool EnCoste = false)
{
    /// <summary>El artículo al que se limita: entra en cada una de sus líneas. Null = a ninguno.</summary>
    public Guid? ProductoId { get; init; }

    /// <summary>La familia a la que se limita, con sus subfamilias: entra en cada una de las líneas de sus artículos. Null = a ninguna.</summary>
    public Guid? FamiliaId { get; init; }
}

/// <summary>Un concepto adicional de los de la empresa, listo para ponerlo en un pedido y en su moneda.</summary>
/// <param name="CodigoIva">Null = el que corresponda al proveedor o, si se pone en una línea, el de ella.</param>
/// <param name="PorDefecto">Se añade siempre. Si no, está guardado para elegirlo.</param>
public sealed record ConceptoParaPedidoDto(string Concepto, decimal Valor, string? CodigoIva, bool EsAbono, CalculoCargo Calculo, DestinoCargo Destino, RepartoCargo Reparto, BaseCargo Base, bool PorDefecto, string? Cuenta,
    Guid? AcreedorId, string? AcreedorNombre, bool EnCoste)
{
    internal static ConceptoParaPedidoDto De(ConceptoPorDefecto c, MonedaDocumento moneda)
    {
        var suyo = new DatosCargo(c.Concepto, c.Valor, string.Empty, c.Calculo).Pasar(MonedaDocumento.Euro, moneda);
        return new(c.Concepto, suyo.Valor, c.CodigoIva, c.EsAbono, c.Calculo, c.Destino, c.Reparto, c.Base, c.Ambito != AmbitoConceptoCompra.AMano, c.CuentaContable, c.AcreedorId, c.AcreedorNombre, c.EnCoste);
    }

    internal ConceptoCompraComando ComoPedido() => new(Concepto, Valor, CodigoIva, EsAbono, Calculo, Destino, Reparto, Base, PorDefecto, Cuenta, AcreedorId, EnCoste);
}

/// <summary>Repositorio de los conceptos adicionales de compra por defecto (por empresa).</summary>
public interface IRepositorioConceptosPorDefecto
{
    void Agregar(ConceptoPorDefecto concepto);

    void Eliminar(ConceptoPorDefecto concepto);

    Task<ConceptoPorDefecto?> ObtenerAsync(Guid empresaId, Guid id, CancellationToken ct = default);

    /// <summary>Todos, en el orden en que se aplican.</summary>
    Task<IReadOnlyList<ConceptoPorDefecto>> ListarAsync(Guid empresaId, CancellationToken ct = default);
}

/// <summary>Los conceptos adicionales que la empresa tiene para sus pedidos de compra: los que añade siempre a un proveedor y los que guarda para elegirlos.</summary>
public sealed class ConceptosDeLaEmpresa
{
    private readonly IRepositorioConceptosPorDefecto _repositorio;
    private readonly CabecerasDePedido _cabeceras;
    private readonly MonedasDeDocumento _monedas;
    private readonly IConsultaProductos _productos;
    private readonly IReloj _reloj;

    public ConceptosDeLaEmpresa(IRepositorioConceptosPorDefecto repositorio, CabecerasDePedido cabeceras, MonedasDeDocumento monedas, IConsultaProductos productos, IReloj reloj)
    {
        _productos = productos;
        _repositorio = repositorio;
        _cabeceras = cabeceras;
        _monedas = monedas;
        _reloj = reloj;
    }

    /// <summary>
    /// Los que se añaden siempre a los pedidos de ese proveedor, en su orden: los de todos, los de su tipo y los suyos. Primero, en cada línea, los que se limitan a
    /// su artículo o a su familia y, al final, los de todo el documento.
    /// </summary>
    /// <param name="proveedor">Null = uno sin ficha.</param>
    /// <param name="articulos">El de cada línea, en su orden. Null = una línea sin artículo.</param>
    internal async Task<IReadOnlyList<ConceptoCompraComando>> DeSiempreAsync(Guid empresaId, ProveedorDto? proveedor, MonedaDocumento moneda, IReadOnlyList<Guid?> articulos, CancellationToken ct)
    {
        var suyos = (await _repositorio.ListarAsync(empresaId, ct).ConfigureAwait(false)).Where(c => c.Activo && c.AplicaA(proveedor?.Id, proveedor?.Tipo)).ToList();
        var porArticulo = await ConceptosPorArticulo.DeCadaUnoAsync(_productos, suyos, c => c.Articulos, articulos.OfType<Guid>(), ct).ConfigureAwait(false);
        var deLineas = articulos.SelectMany((a, i) => a is { } id && porArticulo.TryGetValue(id, out var cuales) ? cuales.Select(c => ConceptoParaPedidoDto.De(c, moneda).ComoPedido() with { Linea = i + 1 }) : []);
        return [.. deLineas, .. suyos.Where(c => !c.Articulos.EsDeLinea).Select(c => ConceptoParaPedidoDto.De(c, moneda).ComoPedido())];
    }

    /// <summary>Los mismos de todo el documento, para verlos antes de hacer el pedido.</summary>
    /// <param name="proveedorId"><see cref="Guid.Empty"/> = uno sin ficha, al que solo se le añaden los de todos.</param>
    /// <param name="divisa">En qué moneda. Null = en la del proveedor.</param>
    /// <param name="cambio">Las unidades que se dan por un euro. Null = el cambio de hoy.</param>
    public async Task<Resultado<IReadOnlyList<ConceptoParaPedidoDto>>> DeProveedorAsync(Guid empresaId, Guid proveedorId, string? divisa, decimal? cambio, CancellationToken ct = default)
    {
        var proveedor = await _cabeceras.ProveedorAsync(proveedorId, ct).ConfigureAwait(false);
        if (proveedor is null && proveedorId != Guid.Empty)
        {
            return Resultado.Fallo<IReadOnlyList<ConceptoParaPedidoDto>>(Error.NoEncontrado("proveedor.no_encontrado", "El proveedor no existe."));
        }

        return await EnMonedaAsync(empresaId, c => !c.Articulos.EsDeLinea && c.AplicaA(proveedor?.Id, proveedor?.Tipo), divisa, proveedor?.Divisa, cambio, ct).ConfigureAwait(false);
    }

    /// <summary>Los que entran en las líneas de esos artículos al comprárselos a ese proveedor, por artículo. Los artículos sin ninguno no salen.</summary>
    /// <param name="proveedorId"><see cref="Guid.Empty"/> = uno sin ficha.</param>
    public async Task<Resultado<IReadOnlyDictionary<Guid, IReadOnlyList<ConceptoParaPedidoDto>>>> DeArticulosAsync(Guid empresaId, Guid proveedorId, IReadOnlyCollection<Guid> articulos, string? divisa, decimal? cambio,
        CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(articulos);
        var proveedor = await _cabeceras.ProveedorAsync(proveedorId, ct).ConfigureAwait(false);
        if (proveedor is null && proveedorId != Guid.Empty)
        {
            return Resultado.Fallo<IReadOnlyDictionary<Guid, IReadOnlyList<ConceptoParaPedidoDto>>>(Error.NoEncontrado("proveedor.no_encontrado", "El proveedor no existe."));
        }

        var suyos = (await _repositorio.ListarAsync(empresaId, ct).ConfigureAwait(false)).Where(c => c.Activo && c.AplicaA(proveedor?.Id, proveedor?.Tipo)).ToList();
        var porArticulo = await ConceptosPorArticulo.DeCadaUnoAsync(_productos, suyos, c => c.Articulos, articulos, ct).ConfigureAwait(false);
        if (porArticulo.Count == 0)
        {
            return Resultado.Ok<IReadOnlyDictionary<Guid, IReadOnlyList<ConceptoParaPedidoDto>>>(new Dictionary<Guid, IReadOnlyList<ConceptoParaPedidoDto>>());
        }

        var moneda = await MonedaAsync(empresaId, divisa, proveedor?.Divisa, cambio, ct).ConfigureAwait(false);
        return moneda.EsFallo ? Resultado.Fallo<IReadOnlyDictionary<Guid, IReadOnlyList<ConceptoParaPedidoDto>>>(moneda.Error)
            : Resultado.Ok<IReadOnlyDictionary<Guid, IReadOnlyList<ConceptoParaPedidoDto>>>(porArticulo.ToDictionary(a => a.Key,
                a => (IReadOnlyList<ConceptoParaPedidoDto>)a.Value.Select(c => ConceptoParaPedidoDto.De(c, moneda.Valor)).ToList()));
    }

    /// <summary>Los guardados para elegirlos al hacer un pedido, en su orden.</summary>
    public Task<Resultado<IReadOnlyList<ConceptoParaPedidoDto>>> GuardadosAsync(Guid empresaId, string? divisa, decimal? cambio, CancellationToken ct = default) =>
        EnMonedaAsync(empresaId, c => c.Ambito == AmbitoConceptoCompra.AMano, divisa, null, cambio, ct);

    private async Task<Resultado<IReadOnlyList<ConceptoParaPedidoDto>>> EnMonedaAsync(Guid empresaId, Func<ConceptoPorDefecto, bool> cuales, string? divisa, string? laSuya, decimal? cambio, CancellationToken ct)
    {
        var suyos = (await _repositorio.ListarAsync(empresaId, ct).ConfigureAwait(false)).Where(c => c.Activo && cuales(c)).ToList();
        if (suyos.Count == 0)
        {
            return Resultado.Ok<IReadOnlyList<ConceptoParaPedidoDto>>([]);
        }

        var moneda = await MonedaAsync(empresaId, divisa, laSuya, cambio, ct).ConfigureAwait(false);
        return moneda.EsFallo ? Resultado.Fallo<IReadOnlyList<ConceptoParaPedidoDto>>(moneda.Error)
            : Resultado.Ok<IReadOnlyList<ConceptoParaPedidoDto>>(suyos.ConvertAll(c => ConceptoParaPedidoDto.De(c, moneda.Valor)));
    }

    private Task<Resultado<MonedaDocumento>> MonedaAsync(Guid empresaId, string? divisa, string? laSuya, decimal? cambio, CancellationToken ct) =>
        _monedas.ResolverAsync(ModificarPedidoCompra.Documento, empresaId, new MonedaPedida(divisa, cambio), laSuya, _reloj.Hoy, null, [], ct);
}

/// <summary>Caso de uso: mantener los conceptos adicionales de compra por defecto de la empresa.</summary>
public sealed class GestionConceptosPorDefecto
{
    private readonly IRepositorioConceptosPorDefecto _repositorio;
    private readonly DetallesDeCargos _detalles;
    private readonly IvaDePedido _iva;
    private readonly CabecerasDePedido _cabeceras;
    private readonly IConsultaTiposTercero _tipos;
    private readonly ConceptosPorArticulo _articulos;
    private readonly IUnidadDeTrabajoCompras _unidad;
    private readonly IReloj _reloj;

    public GestionConceptosPorDefecto(IRepositorioConceptosPorDefecto repositorio, DetallesDeCargos detalles, IvaDePedido iva, CabecerasDePedido cabeceras, IConsultaTiposTercero tipos, ConceptosPorArticulo articulos,
        IUnidadDeTrabajoCompras unidad, IReloj reloj)
    {
        _articulos = articulos;
        _repositorio = repositorio;
        _detalles = detalles;
        _iva = iva;
        _cabeceras = cabeceras;
        _tipos = tipos;
        _unidad = unidad;
        _reloj = reloj;
    }

    public async Task<IReadOnlyList<ConceptoPorDefectoDto>> ListarAsync(Guid empresaId, CancellationToken ct = default) =>
        await ConNombresAsync(await _repositorio.ListarAsync(empresaId, ct).ConfigureAwait(false), ct).ConfigureAwait(false);

    public async Task<Resultado<ConceptoPorDefectoDto>> ObtenerAsync(Guid empresaId, Guid id, CancellationToken ct = default) =>
        await _repositorio.ObtenerAsync(empresaId, id, ct).ConfigureAwait(false) is { } concepto ? Resultado.Ok(await ConNombreAsync(concepto, ct).ConfigureAwait(false)) : Resultado.Fallo<ConceptoPorDefectoDto>(NoExiste());

    private async Task<List<ConceptoPorDefectoDto>> ConNombresAsync(IReadOnlyList<ConceptoPorDefecto> conceptos, CancellationToken ct) =>
        conceptos.Zip(await _articulos.DestinosAsync(conceptos.Select(c => c.Articulos).ToList(), ct).ConfigureAwait(false), ConceptoPorDefectoDto.Desde).ToList();

    private async Task<ConceptoPorDefectoDto> ConNombreAsync(ConceptoPorDefecto concepto, CancellationToken ct) => (await ConNombresAsync([concepto], ct).ConfigureAwait(false))[0];

    public async Task<Resultado<ConceptoPorDefectoDto>> CrearAsync(Guid empresaId, ConceptoPorDefectoComando d, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(d);
        var comprobado = await ComprobarAsync(empresaId, d, null, ct).ConfigureAwait(false);
        if (comprobado.EsFallo)
        {
            return Resultado.Fallo<ConceptoPorDefectoDto>(comprobado.Error);
        }

        var creado = ConceptoPorDefecto.Crear(empresaId, comprobado.Valor.Datos, comprobado.Valor.CodigoIva, d.Orden, comprobado.Valor.Alcance, d.ConceptoEnIdiomas, _reloj);
        if (creado.EsFallo)
        {
            return Resultado.Fallo<ConceptoPorDefectoDto>(creado.Error);
        }

        _repositorio.Agregar(creado.Valor);
        await _unidad.GuardarCambiosAsync(ct).ConfigureAwait(false);
        return Resultado.Ok(await ConNombreAsync(creado.Valor, ct).ConfigureAwait(false));
    }

    public Task<Resultado<ConceptoPorDefectoDto>> CambiarAsync(Guid empresaId, Guid id, ConceptoPorDefectoComando d, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(d);
        return ConElAsync(empresaId, id, async concepto =>
        {
            var comprobado = await ComprobarAsync(empresaId, d, concepto, ct).ConfigureAwait(false);
            return comprobado.EsFallo ? Resultado.Fallo(comprobado.Error)
                : concepto.Cambiar(comprobado.Valor.Datos, comprobado.Valor.CodigoIva, d.Orden, comprobado.Valor.Alcance, d.ConceptoEnIdiomas, _reloj);
        }, ct);
    }

    public Task<Resultado<ConceptoPorDefectoDto>> ActivarAsync(Guid empresaId, Guid id, bool activo, CancellationToken ct = default) => ConElAsync(empresaId, id, concepto =>
    {
        concepto.Activar(activo, _reloj);
        return Task.FromResult(Resultado.Ok());
    }, ct);

    public async Task<Resultado> EliminarAsync(Guid empresaId, Guid id, CancellationToken ct = default)
    {
        if (await _repositorio.ObtenerAsync(empresaId, id, ct).ConfigureAwait(false) is not { } concepto)
        {
            return Resultado.Fallo(NoExiste());
        }

        _repositorio.Eliminar(concepto);
        await _unidad.GuardarCambiosAsync(ct).ConfigureAwait(false);
        return Resultado.Ok();
    }

    private async Task<Resultado<ConceptoPorDefectoDto>> ConElAsync(Guid empresaId, Guid id, Func<ConceptoPorDefecto, Task<Resultado>> hacer, CancellationToken ct)
    {
        if (await _repositorio.ObtenerAsync(empresaId, id, ct).ConfigureAwait(false) is not { } concepto)
        {
            return Resultado.Fallo<ConceptoPorDefectoDto>(NoExiste());
        }

        var hecho = await hacer(concepto).ConfigureAwait(false);
        if (hecho.EsFallo)
        {
            return Resultado.Fallo<ConceptoPorDefectoDto>(hecho.Error);
        }

        await _unidad.GuardarCambiosAsync(ct).ConfigureAwait(false);
        return Resultado.Ok(await ConNombreAsync(concepto, ct).ConfigureAwait(false));
    }

    /// <summary>Lo escrito, comprobado con los maestros. Lo que ya tenía y no cambia se acepta como está, aunque ahora esté de baja.</summary>
    private async Task<Resultado<(DatosCargo Datos, string? CodigoIva, AlcanceConceptoCompra Alcance)>> ComprobarAsync(Guid empresaId, ConceptoPorDefectoComando d, ConceptoPorDefecto? actual, CancellationToken ct)
    {
        var datos = new ConceptoCompraComando(d.Concepto, d.Valor, d.CodigoIva, d.EsAbono, d.Calculo, d.Destino, d.Reparto, d.Base, Cuenta: d.Cuenta, AcreedorId: d.AcreedorId, EnCoste: d.EnCoste).Datos([]);
        if (datos.EsFallo)
        {
            return No(datos.Error);
        }

        var comprobados = await _detalles.ComprobarAsync(empresaId, [datos.Valor], soloDeAlta: d.AcreedorId != actual?.AcreedorId, ct).ConfigureAwait(false);
        if (comprobados.EsFallo)
        {
            return No(comprobados.Error);
        }

        string? codigoIva = null;
        if (d.Destino == DestinoCargo.Aparte && !string.IsNullOrWhiteSpace(d.CodigoIva))
        {
            var regla = await _iva.ReglaAsync(empresaId, null, null, ct).ConfigureAwait(false);
            var iva = regla.EsFallo ? Resultado.Fallo<string>(regla.Error) : await _iva.CodigoAsync(empresaId, regla.Valor, d.CodigoIva, actual?.CodigoIva, null, d.Concepto, ct).ConfigureAwait(false);
            if (iva.EsFallo)
            {
                return No(iva.Error);
            }

            codigoIva = iva.Valor;
        }

        var tipo = d.TipoProveedorDestino?.Trim();
        if (d.Ambito == AmbitoConceptoCompra.TipoProveedor && !string.IsNullOrEmpty(tipo) && !string.Equals(tipo, actual?.TipoProveedorDestino, StringComparison.OrdinalIgnoreCase))
        {
            // Se guarda escrito como en el maestro, que es lo que se renombra si el tipo cambia de nombre.
            var suNombre = await _tipos.NombreAsync(tipo, deClientes: false, ct).ConfigureAwait(false);
            if (suNombre is null)
            {
                return No(Error.Validacion("cargo.tipo_proveedor_desconocido", $"El tipo de proveedor «{tipo}» no existe en el maestro de tipos de cliente/proveedor o no es de proveedores."));
            }

            tipo = suNombre;
        }

        if (d is { Ambito: AmbitoConceptoCompra.Proveedor, ProveedorDestinoId: { } proveedorId } && proveedorId != Guid.Empty && proveedorId != actual?.ProveedorDestinoId
            && await _cabeceras.ProveedorAsync(proveedorId, ct).ConfigureAwait(false) is null)
        {
            return No(Error.Validacion("cargo.proveedor_desconocido", "El proveedor indicado no existe."));
        }

        var articulos = ArticulosDeConcepto.Crear(d.ProductoId, d.FamiliaId, comprobados.Valor[0], aPeticion: d.Ambito == AmbitoConceptoCompra.AMano);
        if (articulos.EsFallo)
        {
            return No(articulos.Error);
        }

        if (await _articulos.ComprobarAsync(articulos.Valor, actual?.Articulos, ct).ConfigureAwait(false) is { } noValen)
        {
            return No(noValen);
        }

        return Resultado.Ok<(DatosCargo Datos, string? CodigoIva, AlcanceConceptoCompra Alcance)>((comprobados.Valor[0], codigoIva,
            new AlcanceConceptoCompra(d.Ambito, tipo, d.ProveedorDestinoId) { Articulos = articulos.Valor }));

        static Resultado<(DatosCargo, string?, AlcanceConceptoCompra)> No(Error error) => Resultado.Fallo<(DatosCargo, string?, AlcanceConceptoCompra)>(error);
    }

    private static Error NoExiste() => Error.NoEncontrado("cargo.no_encontrado", "El concepto adicional no existe.");
}
