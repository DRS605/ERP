using AlxorCore.Catalogo.Dominio;
using AlxorCore.Nucleo.Resultados;
using AlxorCore.Nucleo.Tiempo;

namespace AlxorCore.Catalogo.Aplicacion;

/// <summary>
/// Un eje de la variante (p. ej. Talla=M): la característica, por su id o por su nombre, y uno de sus valores. Un nombre que no
/// está en el catálogo da de alta la característica, abierta a valores nuevos.
/// </summary>
public sealed record AtributoComando(string? Nombre, string? Valor, Guid? CaracteristicaId = null);

/// <summary>Datos para crear una variante de un artículo plantilla.</summary>
public sealed record DatosVariante(IReadOnlyList<AtributoComando> Atributos, string? Referencia = null, decimal? PrecioUnitario = null, decimal? PrecioCompra = null);

/// <summary>Una característica y los valores que se combinan.</summary>
public sealed record EjeVariantes(Guid CaracteristicaId, IReadOnlyList<string> Valores);

/// <summary>Combinaciones que se crean de una vez: todos los valores de cada eje con todos los de los demás.</summary>
public sealed record DatosVariantes(IReadOnlyList<EjeVariantes> Ejes, decimal? PrecioUnitario = null, decimal? PrecioCompra = null);

/// <summary>Las variantes creadas y las combinaciones que ya existían, que se dejan como estaban.</summary>
public sealed record VariantesCreadasDto(IReadOnlyList<ProductoDto> Creadas, IReadOnlyList<string> YaExistian);

/// <summary>
/// Lee los atributos de una variante contra el catálogo de características: solo valen las de tipo lista, con uno de sus valores.
/// </summary>
internal sealed class LectorEjes
{
    private readonly IRepositorioCaracteristicas _repositorio;
    private readonly Guid _grupoId;
    private readonly IReloj _reloj;
    private readonly List<Caracteristica> _todas;

    private LectorEjes(IRepositorioCaracteristicas repositorio, Guid grupoId, List<Caracteristica> todas, IReloj reloj)
    {
        _repositorio = repositorio;
        _grupoId = grupoId;
        _todas = todas;
        _reloj = reloj;
    }

    public static async Task<LectorEjes> CrearAsync(IRepositorioCaracteristicas repositorio, Guid grupoId, IReloj reloj, CancellationToken ct) =>
        new(repositorio, grupoId, (await repositorio.ListarAsync(grupoId, ct).ConfigureAwait(false)).ToList(), reloj);

    public Resultado<IReadOnlyList<AtributoArticulo>> Leer(IEnumerable<AtributoComando> pedidos)
    {
        var atributos = new List<AtributoArticulo>();
        foreach (var pedido in pedidos)
        {
            var c = pedido.CaracteristicaId is { } id ? _todas.Find(x => x.Id == id) : _todas.Find(x => x.SeLlama(pedido.Nombre));
            if (c is null && pedido.CaracteristicaId is not null)
            {
                return Fallo(ReglasCaracteristica.NoEncontrada);
            }

            if (c is null)
            {
                var nueva = Caracteristica.Crear(_grupoId, new DefinicionCaracteristica(pedido.Nombre, AdmiteValoresNuevos: true), _reloj);
                if (nueva.EsFallo)
                {
                    return Fallo(nueva.Error);
                }

                c = nueva.Valor;
                _todas.Add(c);
                _repositorio.Agregar(c);
            }

            if (c.Tipo != TipoCaracteristica.Lista)
            {
                return Fallo(Error.Validacion("variante.no_es_lista", $"«{c.Nombre}» no es una lista de valores: las variantes solo se distinguen por características de lista."));
            }

            if (!c.Activa)
            {
                return Fallo(Error.Validacion("variante.caracteristica_de_baja", $"La característica «{c.Nombre}» está de baja: reactívala para usarla."));
            }

            if (atributos.Exists(a => a.CaracteristicaId == c.Id))
            {
                return Fallo(Error.Validacion("variante.atributo_repetido", $"«{c.Nombre}» está dos veces en la misma variante."));
            }

            var valor = c.Leer(pedido.Valor);
            if (valor.EsFallo)
            {
                return Fallo(valor.Error);
            }

            c.AnadirValor(valor.Valor.Valor, _reloj);
            atributos.Add(new AtributoArticulo(c.Nombre, valor.Valor.Valor, c.Id));
        }

        return Resultado.Ok<IReadOnlyList<AtributoArticulo>>(atributos);
    }

    private static Resultado<IReadOnlyList<AtributoArticulo>> Fallo(Error error) => Resultado.Fallo<IReadOnlyList<AtributoArticulo>>(error);
}

/// <summary>
/// Caso de uso: crear variantes (talla, color…) de un artículo, que pasa a ser plantilla. De una en una o todas las combinaciones
/// de unos valores.
/// </summary>
public sealed class CrearVariante
{
    /// <summary>Combinaciones que se pueden crear de una vez.</summary>
    public const int MaximoCombinaciones = 200;

    private readonly IRepositorioProductos _productos;
    private readonly IRepositorioCaracteristicas _caracteristicas;
    private readonly IRepositorioHistoricoPrecios _historico;
    private readonly IRepositorioProveedoresArticulo _proveedores;
    private readonly ICatalogoIvaEmpresa _iva;
    private readonly IUnidadDeTrabajoCatalogo _unidadDeTrabajo;
    private readonly IReloj _reloj;

    public CrearVariante(IRepositorioProductos productos, IRepositorioCaracteristicas caracteristicas, IRepositorioHistoricoPrecios historico, IRepositorioProveedoresArticulo proveedores,
        ICatalogoIvaEmpresa iva, IUnidadDeTrabajoCatalogo unidadDeTrabajo, IReloj reloj)
    {
        _iva = iva;
        _proveedores = proveedores;
        _productos = productos;
        _caracteristicas = caracteristicas;
        _historico = historico;
        _unidadDeTrabajo = unidadDeTrabajo;
        _reloj = reloj;
    }

    public async Task<Resultado<ProductoDto>> EjecutarAsync(Guid padreId, DatosVariante datos, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(datos);
        var padre = await PlantillaAsync(padreId, ct).ConfigureAwait(false);
        if (padre.EsFallo)
        {
            return Resultado.Fallo<ProductoDto>(padre.Error);
        }

        var pedidos = (datos.Atributos ?? [])
            .Where(a => (a.CaracteristicaId is not null || !string.IsNullOrWhiteSpace(a.Nombre)) && !string.IsNullOrWhiteSpace(a.Valor)).ToList();
        if (pedidos.Count == 0)
        {
            return Resultado.Fallo<ProductoDto>(SinAtributos);
        }

        var lector = await LectorEjes.CrearAsync(_caracteristicas, padre.Valor.GrupoId, _reloj, ct).ConfigureAwait(false);
        var atributos = lector.Leer(pedidos);
        if (atributos.EsFallo)
        {
            return Resultado.Fallo<ProductoDto>(atributos.Error);
        }

        var hermanas = await _productos.VariantesDeAsync(padreId, ct).ConfigureAwait(false);
        if (hermanas.FirstOrDefault(h => h.EsLaVariante(atributos.Valor)) is { } igual)
        {
            return Resultado.Fallo<ProductoDto>(Error.Conflicto("variante.repetida", $"Ya existe esa variante: «{igual.Nombre}» ({igual.Referencia})."));
        }

        var valores = await ValoresDePlantillaAsync(padreId, ct).ConfigureAwait(false);
        var proveedores = await _proveedores.DeArticulosAsync([padreId], ct).ConfigureAwait(false);
        var variante = await ConstruirAsync(padre.Valor, atributos.Valor, valores, proveedores, datos.Referencia, null, datos.PrecioUnitario, datos.PrecioCompra, ct).ConfigureAwait(false);
        if (variante.EsFallo)
        {
            return Resultado.Fallo<ProductoDto>(variante.Error);
        }

        await _unidadDeTrabajo.GuardarCambiosAsync(ct).ConfigureAwait(false);
        return Resultado.Ok(ProductoDto.Desde(variante.Valor, await _iva.ObtenerAsync(ct).ConfigureAwait(false)));
    }

    /// <summary>Crea las combinaciones que faltan de los valores dados. Si alguna no se puede, no crea ninguna.</summary>
    public async Task<Resultado<VariantesCreadasDto>> CombinarAsync(Guid padreId, DatosVariantes datos, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(datos);
        var padre = await PlantillaAsync(padreId, ct).ConfigureAwait(false);
        if (padre.EsFallo)
        {
            return Resultado.Fallo<VariantesCreadasDto>(padre.Error);
        }

        var ejes = (datos.Ejes ?? []).Where(e => e.Valores is { Count: > 0 }).ToList();
        if (ejes.Count == 0)
        {
            return Resultado.Fallo<VariantesCreadasDto>(SinAtributos);
        }

        var cuantas = ejes.Aggregate(1L, (n, e) => n * e.Valores.Count);
        if (cuantas > MaximoCombinaciones)
        {
            return Resultado.Fallo<VariantesCreadasDto>(Error.Validacion("variante.demasiadas", $"Son {cuantas} combinaciones y se pueden crear {MaximoCombinaciones} como máximo: selecciona menos valores."));
        }

        IEnumerable<IReadOnlyList<AtributoComando>> combinaciones = [[]];
        foreach (var eje in ejes)
        {
            combinaciones = combinaciones.SelectMany(c => eje.Valores, (c, v) => (IReadOnlyList<AtributoComando>)[.. c, new AtributoComando(null, v, eje.CaracteristicaId)]);
        }

        var lector = await LectorEjes.CrearAsync(_caracteristicas, padre.Valor.GrupoId, _reloj, ct).ConfigureAwait(false);
        var hermanas = (await _productos.VariantesDeAsync(padreId, ct).ConfigureAwait(false)).ToList();
        var valores = await ValoresDePlantillaAsync(padreId, ct).ConfigureAwait(false);
        var proveedores = await _proveedores.DeArticulosAsync([padreId], ct).ConfigureAwait(false);
        var reservados = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var creadas = new List<Producto>();
        var existian = new List<string>();
        foreach (var combinacion in combinaciones)
        {
            var atributos = lector.Leer(combinacion);
            if (atributos.EsFallo)
            {
                return Resultado.Fallo<VariantesCreadasDto>(atributos.Error);
            }

            if (hermanas.Exists(h => h.EsLaVariante(atributos.Valor)))
            {
                existian.Add(string.Join(" · ", atributos.Valor.Select(a => a.Valor)));
                continue;
            }

            var variante = await ConstruirAsync(padre.Valor, atributos.Valor, valores, proveedores, null, reservados, datos.PrecioUnitario, datos.PrecioCompra, ct).ConfigureAwait(false);
            if (variante.EsFallo)
            {
                return Resultado.Fallo<VariantesCreadasDto>(variante.Error);
            }

            hermanas.Add(variante.Valor);
            creadas.Add(variante.Valor);
        }

        await _unidadDeTrabajo.GuardarCambiosAsync(ct).ConfigureAwait(false);
        var iva = await _iva.ObtenerAsync(ct).ConfigureAwait(false);
        return Resultado.Ok(new VariantesCreadasDto(creadas.Select(v => ProductoDto.Desde(v, iva)).ToList(), existian.Distinct().ToList()));
    }

    private static Error SinAtributos => Error.Validacion("variante.sin_atributos", "Indica al menos un atributo (p. ej. Talla o Color).");

    private async Task<Resultado<Producto>> PlantillaAsync(Guid padreId, CancellationToken ct)
    {
        var padre = await _productos.ObtenerPorIdAsync(padreId, ct).ConfigureAwait(false);
        return padre is null ? Resultado.Fallo<Producto>(Error.NoEncontrado("producto.no_encontrado", "El artículo no existe."))
            : padre.EsVariante ? Resultado.Fallo<Producto>(Error.Validacion("variante.padre_es_variante", "No se pueden crear variantes de otra variante."))
            : Resultado.Ok(padre);
    }

    // Lo que vale hoy en la plantilla (el material, la temporada) también vale en sus variantes nuevas.
    private async Task<IReadOnlyList<CaracteristicaArticulo>> ValoresDePlantillaAsync(Guid padreId, CancellationToken ct)
    {
        var hoy = ReglasCaracteristica.Hoy(_reloj);
        return (await _caracteristicas.ValoresDeArticuloAsync(padreId, ct).ConfigureAwait(false))
            .Where(v => v.Desde <= hoy).GroupBy(v => v.CaracteristicaId).Select(g => g.MaxBy(v => v.Desde)!)
            .Where(v => v.Valor is not null).ToList();
    }

    private async Task<Resultado<Producto>> ConstruirAsync(Producto padre, IReadOnlyList<AtributoArticulo> atributos, IReadOnlyList<CaracteristicaArticulo> valores,
        IReadOnlyList<ProveedorArticulo> proveedores, string? referencia, ISet<string>? reservados, decimal? precioUnitario, decimal? precioDeCompra, CancellationToken ct)
    {
        var nombre = Producto.NombreVariante(padre.Nombre, atributos.Select(a => a.Valor));
        var precio = precioUnitario ?? padre.PrecioUnitario;
        var precioCompra = precioDeCompra ?? padre.PrecioCompra;

        // Sin código, el del padre con un sufijo correlativo («CAM-01» → «CAM-01-0001»).
        var codigo = await CodigosArticulo.ResolverAsync(_productos, padre.GrupoId, referencia, null, reservados, $"{padre.Referencia}-", ct).ConfigureAwait(false);
        if (codigo.EsFallo)
        {
            return Resultado.Fallo<Producto>(codigo.Error);
        }

        var variante = Producto.Crear(padre.GrupoId, codigo.Valor, nombre, padre.Tipo, precio, precioCompra, padre.CodigoIva, padre.Unidad, _reloj,
            padre.ProveedorHabitualId, padre.ControlarStock, padre.UnidadCompra, padre.FactorCompra, padre.UnidadVenta, padre.FactorVenta, padre.Seguimiento,
            padre.Unidades.Select(u => new DatosUnidadArticulo(u.Unidad, u.Cantidad, u.EnUnidad, u.Tara, u.Volumen)).ToList());
        if (variante.EsFallo)
        {
            return variante;
        }

        // Hereda la clase, los usos, el IVA, las unidades, la familia, la actividad y la logística del padre; los códigos de
        // barras son de cada variante.
        variante.Valor.EstablecerFamiliaId(padre.FamiliaId, padre.Familia);
        if (padre.FamiliaId is null)
        {
            variante.Valor.EstablecerFamilia(padre.Familia);
        }

        _ = variante.Valor.EstablecerActividades(padre.ActividadNegocioId, padre.OtrasActividades);
        variante.Valor.EstablecerFichaLogistica(padre.PesoNeto, padre.PesoBruto, padre.Alto, padre.Ancho, padre.Fondo, padre.PaisOrigen, padre.CodigoIntrastat, padre.FactorSuplementario, padre.Volumen);
        _ = variante.Valor.EstablecerBulto(padre.UnidadBulto);
        _ = variante.Valor.EstablecerAdr(padre.Adr);
        _ = variante.Valor.EstablecerPlastico(padre.Plastico);
        variante.Valor.EstablecerMarca(padre.MarcaId, padre.Marca);
        variante.Valor.EstablecerFabricante(padre.FabricanteId, padre.Fabricante);
        variante.Valor.EstablecerFiscalidadAdicional(padre.CodigoIvaCompra, padre.SinRecargo);
        _ = variante.Valor.EstablecerComision(padre.ComisionVenta);
        var identificacion = variante.Valor.EstablecerClase(padre.Clase, _reloj);
        if (identificacion.EsCorrecto)
        {
            identificacion = variante.Valor.EstablecerReglasLote(new ReglasLote(padre.VidaUtilDias, padre.DiasMinimosVida, padre.SalidaLotes), _reloj);
        }

        if (identificacion.EsCorrecto)
        {
            identificacion = variante.Valor.EstablecerIdentificacion(null, null, null, null, padre.SeVende, padre.SeCompra, _reloj);
        }

        if (identificacion.EsFallo)
        {
            return Resultado.Fallo<Producto>(identificacion.Error);
        }

        variante.Valor.AsignarComoVariante(padre.Id, atributos);
        padre.MarcarPlantilla(true, _reloj);

        _productos.Agregar(variante.Valor);
        _historico.Agregar(HistoricoPrecio.De(variante.Valor, _reloj.AhoraUtc));
        foreach (var v in valores.Where(v => atributos.All(a => a.CaracteristicaId != v.CaracteristicaId)))
        {
            _caracteristicas.AgregarValor(new CaracteristicaArticulo(padre.GrupoId, variante.Valor.Id, v.CaracteristicaId, v.Desde, new ValorCaracteristica(v.Valor!, v.Numero), _reloj.AhoraUtc));
        }

        foreach (var p in proveedores)
        {
            _proveedores.Agregar(p.ParaVariante(variante.Valor, _reloj));
        }

        return variante;
    }
}

/// <summary>Caso de uso: listar las variantes de un artículo plantilla.</summary>
public sealed class ListarVariantes
{
    private readonly IConsultaProductos _consulta;

    public ListarVariantes(IConsultaProductos consulta) => _consulta = consulta;

    public Task<IReadOnlyList<ProductoDto>> EjecutarAsync(Guid padreId, CancellationToken ct = default) =>
        _consulta.ListarVariantesAsync(padreId, ct);
}
