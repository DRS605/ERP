using AlxorCore.Catalogo.Dominio;
using AlxorCore.Nucleo.Resultados;
using AlxorCore.Nucleo.Tiempo;

namespace AlxorCore.Catalogo.Aplicacion;

/// <summary>Los códigos y los códigos de barras que ya tienen los artículos del grupo.</summary>
public interface ICodigosDeArticulos
{
    /// <summary>Nombre del artículo del grupo que ya tiene ese código (sin distinguir mayúsculas), salvo <paramref name="excluir"/>; null si ninguno.</summary>
    Task<string?> NombreConCodigoAsync(Guid grupoId, string codigo, Guid? excluir, CancellationToken ct = default);

    /// <summary>Siguiente código libre del grupo con ese prefijo (véase <see cref="CodigosArticulo.Siguiente"/>).</summary>
    Task<string> SiguienteCodigoAsync(Guid grupoId, string prefijo, CancellationToken ct = default);

    /// <summary>Cuál de esas claves de código de barras ya la tiene otro artículo del grupo (también de baja) y cómo se llama; null si ninguna.</summary>
    Task<CodigoBarrasOcupado?> CodigoBarrasOcupadoAsync(IReadOnlyCollection<string> claves, Guid? excluir, CancellationToken ct = default);
}

/// <summary>Los códigos de todos los artículos, cargados de una vez, con los que se van poniendo al tratar muchos sin haberlos guardado aún.</summary>
public sealed class CodigosEnMemoria : ICodigosDeArticulos
{
    private readonly Dictionary<string, (Guid Id, string Nombre)> _codigos = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, (Guid Id, string Codigo, string Nombre)> _barras = new(StringComparer.Ordinal);
    private readonly Dictionary<Guid, (string? Codigo, IReadOnlyList<string> Claves)> _porArticulo = [];
    private readonly Dictionary<string, string> _siguientes = new(StringComparer.OrdinalIgnoreCase);

    public CodigosEnMemoria(IEnumerable<ProductoDto> articulos)
    {
        ArgumentNullException.ThrowIfNull(articulos);
        foreach (var a in articulos)
        {
            Poner(a.Id, a.Referencia, a.Nombre, (a.CodigosBarras ?? []).Select(c => (Clave(c.Codigo), c.Codigo)).ToList());
        }
    }

    /// <summary>El artículo con ese código, o con ese código de barras; null si ninguno.</summary>
    public Guid? Con(string? codigo, string? codigoBarras) =>
        codigo is not null ? _codigos.TryGetValue(codigo, out var a) ? a.Id : null
        : codigoBarras is not null && CodigosBarras.Claves(codigoBarras).Select(k => _barras.TryGetValue(k, out var b) ? b.Id : (Guid?)null).FirstOrDefault(id => id is not null) is { } id ? id
        : null;

    /// <summary>Lo que tiene el artículo desde ahora, en lugar de lo que tenía.</summary>
    public void Poner(Producto p)
    {
        ArgumentNullException.ThrowIfNull(p);
        Poner(p.Id, p.Referencia, p.Nombre, p.CodigosBarras.Select(c => (c.Clave, c.Codigo)).ToList());
    }

    public Task<string?> NombreConCodigoAsync(Guid grupoId, string codigo, Guid? excluir, CancellationToken ct = default) =>
        Task.FromResult(_codigos.TryGetValue(codigo, out var a) && a.Id != excluir ? a.Nombre : null);

    public Task<string> SiguienteCodigoAsync(Guid grupoId, string prefijo, CancellationToken ct = default)
    {
        var siguiente = _siguientes.TryGetValue(prefijo, out var ultimo) ? ultimo : CodigosArticulo.Siguiente(_codigos.Keys, prefijo);
        while (_codigos.ContainsKey(siguiente))
        {
            siguiente = CodigosArticulo.Incrementar(siguiente, prefijo);
        }

        return Task.FromResult(_siguientes[prefijo] = siguiente);
    }

    public Task<CodigoBarrasOcupado?> CodigoBarrasOcupadoAsync(IReadOnlyCollection<string> claves, Guid? excluir, CancellationToken ct = default) =>
        Task.FromResult(claves.Select(k => _barras.TryGetValue(k, out var b) && b.Id != excluir ? new CodigoBarrasOcupado(b.Codigo, b.Nombre) : null).FirstOrDefault(o => o is not null));

    private void Poner(Guid id, string? codigo, string nombre, IReadOnlyList<(string Clave, string Codigo)> barras)
    {
        if (_porArticulo.TryGetValue(id, out var antes))
        {
            if (antes.Codigo is not null)
            {
                _codigos.Remove(antes.Codigo);
            }

            foreach (var clave in antes.Claves)
            {
                _barras.Remove(clave);
            }
        }

        _porArticulo[id] = (codigo, barras.Select(b => b.Clave).ToList());
        if (codigo is not null)
        {
            _codigos[codigo] = (id, nombre);
        }

        foreach (var (clave, valor) in barras)
        {
            _barras[clave] = (id, valor, nombre);
        }
    }

    private static string Clave(string codigo) => CodigosBarras.Claves(codigo) is { Count: > 0 } claves ? claves[0] : codigo;
}

/// <summary>Un artículo con todos los datos de su ficha puestos y comprobados, sin guardar.</summary>
/// <param name="OtroPrecio">Es nuevo o ha cambiado su precio de venta o de compra.</param>
/// <param name="Factores">Lo que contenía cada una de sus unidades antes del cambio; null si es nuevo o no han cambiado.</param>
public sealed record ArticuloPreparado(Producto Producto, bool OtroPrecio, IReadOnlyDictionary<string, decimal>? Factores = null);

/// <summary>
/// Pone los datos de una ficha en un artículo, nuevo o existente, con todas sus comprobaciones: lo hacen igual la ficha, la importación y
/// la modificación de muchos a la vez. No guarda: quien lo llama decide si lo hace, después de <see cref="AntesDeGuardarAsync"/>.
/// </summary>
public sealed class PreparadorArticulos
{
    private readonly IRepositorioProductos _productos;
    private readonly IRepositorioHistoricoPrecios _historico;
    private readonly IRepositorioProveedoresArticulo _proveedores;
    private readonly IRepositorioTarifas _tarifas;
    private readonly MaestroUnidades _unidades;
    private readonly MaestroMarcas _marcas;
    private readonly MaestroMercancias _mercancias;
    private readonly MaestroPeligrosas _peligrosas;
    private readonly ICatalogoIvaEmpresa _iva;
    private readonly IReloj _reloj;

    public PreparadorArticulos(IRepositorioProductos productos, IRepositorioHistoricoPrecios historico, IRepositorioProveedoresArticulo proveedores, IRepositorioTarifas tarifas,
        MaestroUnidades unidades, MaestroMarcas marcas, MaestroMercancias mercancias, MaestroPeligrosas peligrosas, ICatalogoIvaEmpresa iva, IReloj reloj)
    {
        _productos = productos;
        _historico = historico;
        _proveedores = proveedores;
        _tarifas = tarifas;
        _unidades = unidades;
        _marcas = marcas;
        _mercancias = mercancias;
        _peligrosas = peligrosas;
        _iva = iva;
        _reloj = reloj;
    }

    /// <summary>Un artículo nuevo con esos datos y lo que le toca por su familia.</summary>
    /// <param name="familia">Su familia, ya comprobada; null = ninguna del catálogo.</param>
    /// <param name="codigos">Dónde se mira si un código está cogido: el catálogo o los que ya se han cargado.</param>
    /// <param name="tipoDefecto">Qué es si no lo dicen los datos ni la familia.</param>
    public async Task<Resultado<ArticuloPreparado>> NuevoAsync(Guid grupoId, DatosProducto datos, FamiliaDto? familia, ICodigosDeArticulos codigos,
        TipoProducto tipoDefecto = TipoProducto.Servicio, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(datos);
        var efectivos = familia?.Efectivos;
        var conUnidades = await _unidades.ResolverAsync(grupoId, ResolverFamilia.Completar(datos, efectivos, tipoDefecto), null, ct).ConfigureAwait(false);
        if (conUnidades.EsFallo)
        {
            return No(conUnidades.Error);
        }

        var fiscal = await FiscalidadArticulo.ResolverAsync(_iva, efectivos, conUnidades.Valor, null, ct).ConfigureAwait(false);
        if (fiscal.EsFallo)
        {
            return No(fiscal.Error);
        }

        var d = fiscal.Valor;
        var codigo = await CodigosArticulo.ResolverAsync(codigos, grupoId, d.Referencia, null, prefijo: efectivos?.PrefijoArticulos, ct: ct).ConfigureAwait(false);
        if (codigo.EsFallo)
        {
            return No(codigo.Error);
        }

        var creado = Producto.Crear(grupoId, codigo.Valor, d.Nombre, d.Tipo!.Value, d.PrecioUnitario, d.PrecioCompra, d.CodigoIva, d.Unidad, _reloj, d.ProveedorHabitualId, d.ControlarStock!.Value,
            d.UnidadCompra, d.FactorCompra, d.UnidadVenta, d.FactorVenta, d.Seguimiento!.Value, d.Unidades);
        if (creado.EsFallo)
        {
            return No(creado.Error);
        }

        var producto = creado.Valor;
        var r = IdentificacionArticulo.Aplicar(producto, d, _reloj, nuevo: true);
        if (r.EsCorrecto)
        {
            r = producto.EstablecerReglasLote(d.ReglasLote, _reloj);
        }

        if (r.EsCorrecto)
        {
            ResolverFamilia.Aplicar(producto, familia, d.Familia);
            r = await PonerRestoAsync(producto, d, codigos, () => _mercancias.AplicarAsync(producto, efectivos?.CodigoIntrastat, ct: ct), ct).ConfigureAwait(false);
        }

        return r.EsFallo ? No(r.Error) : Resultado.Ok(new ArticuloPreparado(producto, true));
    }

    /// <summary>Esos datos en un artículo que ya existe. Si es una plantilla, los toman también sus variantes que iban con ella.</summary>
    public async Task<Resultado<ArticuloPreparado>> CambiarAsync(Producto producto, DatosProducto datos, FamiliaDto? familia, ICodigosDeArticulos codigos, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(producto);
        ArgumentNullException.ThrowIfNull(datos);
        var conUnidades = await _unidades.ResolverAsync(producto.GrupoId, ResolverFamilia.Completar(datos, producto), producto, ct).ConfigureAwait(false);
        if (conUnidades.EsFallo)
        {
            return No(conUnidades.Error);
        }

        var fiscal = await FiscalidadArticulo.ResolverAsync(_iva, null, conUnidades.Valor, producto, ct).ConfigureAwait(false);
        if (fiscal.EsFallo)
        {
            return No(fiscal.Error);
        }

        var d = fiscal.Valor;
        var antes = DeVariantes.Desde(producto);
        var (precioVenta, precioCompra) = (producto.PrecioUnitario, producto.PrecioCompra);
        var (claseAnterior, tipoAnterior) = (producto.Clase, producto.Tipo);
        var (unidad, factores) = (producto.Unidad, Factores(producto));
        var tipo = d.Tipo!.Value;

        var codigo = await CodigosArticulo.ResolverAsync(codigos, producto.GrupoId, d.Referencia ?? producto.Referencia, producto.Id, ct: ct).ConfigureAwait(false);
        if (codigo.EsFallo)
        {
            return No(codigo.Error);
        }

        var r = producto.Actualizar(codigo.Valor, d.Nombre, tipo, d.PrecioUnitario, d.PrecioCompra, d.CodigoIva, d.Unidad, _reloj, d.ProveedorHabitualId, d.ControlarStock!.Value,
            d.UnidadCompra, d.FactorCompra, d.UnidadVenta, d.FactorVenta, d.Seguimiento!.Value, d.Unidades);
        if (r.EsCorrecto)
        {
            r = producto.EstablecerReglasLote(d.ReglasLote, _reloj);
        }

        if (r.EsFallo)
        {
            return No(r.Error);
        }

        ResolverFamilia.Aplicar(producto, familia, d.Familia);

        // La clase manda sobre la naturaleza fiscal; si solo cambia el tipo (clientes antiguos), la clase lo sigue.
        var clase = d.Clase is { } c && c != claseAnterior ? c
            : tipo != tipoAnterior && Producto.TipoPorClase(claseAnterior) != tipo ? Producto.ClasePorTipo(tipo)
            : claseAnterior;
        r = IdentificacionArticulo.Aplicar(producto, d with { Clase = clase }, _reloj, nuevo: false);
        if (r.EsCorrecto)
        {
            r = await PonerRestoAsync(producto, d, codigos, () => _mercancias.AplicarAsync(producto, null, antes.CodigoIntrastat, antes.FactorSuplementario, ct), ct).ConfigureAwait(false);
        }

        if (r.EsFallo)
        {
            return No(r.Error);
        }

        // Las variantes van con su plantilla.
        if (producto.EsPlantilla && DeVariantes.Desde(producto) != antes)
        {
            foreach (var variante in await _productos.VariantesDeAsync(producto.Id, ct).ConfigureAwait(false))
            {
                antes.Cambiar(variante, producto, familia);
            }
        }

        var ahora = Factores(producto);
        var mismasUnidades = producto.Unidad == unidad && ahora.Count == factores.Count && factores.All(f => ahora.TryGetValue(f.Key, out var factor) && factor == f.Value);
        return Resultado.Ok(new ArticuloPreparado(producto, producto.PrecioUnitario != precioVenta || producto.PrecioCompra != precioCompra, mismasUnidades ? null : factores));
    }

    /// <summary>
    /// Lo que va con los artículos preparados que se van a guardar: las unidades, las marcas y los códigos de mercancía nuevos que llevan, su
    /// histórico de precios y, donde se compran o se venden en una unidad que ya no usan, la base. Después hay que guardar.
    /// </summary>
    public async Task AntesDeGuardarAsync(IReadOnlyCollection<ArticuloPreparado> preparados, ProcesoPrecio proceso = ProcesoPrecio.Manual, string? detalle = null, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(preparados);
        var productos = preparados.Select(p => p.Producto).ToList();
        foreach (var p in preparados.Where(p => p.OtroPrecio))
        {
            _historico.Agregar(HistoricoPrecio.De(p.Producto, _reloj.AhoraUtc, proceso, detalle));
        }

        var conOtrasUnidades = preparados.Where(p => p.Factores is not null).ToDictionary(p => p.Producto.Id);
        if (conOtrasUnidades.Count > 0)
        {
            decimal? FactorAnterior(Guid articulo, string unidad) => conOtrasUnidades[articulo].Factores!.TryGetValue(unidad, out var factor) ? factor : null;
            foreach (var condiciones in await _proveedores.DeArticulosAsync(conOtrasUnidades.Keys, ct).ConfigureAwait(false))
            {
                condiciones.AdaptarUnidades(conOtrasUnidades[condiciones.ProductoId].Producto, u => FactorAnterior(condiciones.ProductoId, u), _reloj);
            }

            foreach (var linea in await _tarifas.LineasDeArticulosAsync(conOtrasUnidades.Keys, ct).ConfigureAwait(false))
            {
                if (linea.ProductoId is { } articulo)
                {
                    linea.AdaptarUnidad(conOtrasUnidades[articulo].Producto, u => FactorAnterior(articulo, u), _reloj);
                }
            }
        }

        await _unidades.GuardarNuevasAsync(productos, ct).ConfigureAwait(false);
        await _marcas.GuardarNuevasAsync(productos, ct).ConfigureAwait(false);
        await _mercancias.GuardarNuevosAsync(productos.Select(p => p.CodigoIntrastat).Distinct(), ct).ConfigureAwait(false);
    }

    private async Task<Resultado> PonerRestoAsync(Producto producto, DatosProducto d, ICodigosDeArticulos codigos, Func<Task<Resultado>> mercancia, CancellationToken ct)
    {
        producto.EstablecerFiscalidadAdicional(d.CodigoIvaCompra, d.SinRecargo);
        var r = producto.EstablecerActividades(d.ActividadNegocioId, d.OtrasActividades);
        if (r.EsCorrecto)
        {
            r = producto.EstablecerComision(d.ComisionVenta);
        }

        if (r.EsCorrecto)
        {
            producto.EstablecerFichaLogistica(d.PesoNeto, d.PesoBruto, d.Alto, d.Ancho, d.Fondo, d.PaisOrigen, d.CodigoIntrastat, d.FactorSuplementario, d.Volumen);
            r = await _marcas.AplicarAsync(producto, d, ct).ConfigureAwait(false);
        }

        if (r.EsCorrecto)
        {
            r = await mercancia().ConfigureAwait(false);
        }

        if (r.EsCorrecto)
        {
            r = await _peligrosas.AplicarTransporteAsync(producto, d, ct).ConfigureAwait(false);
        }

        if (r.EsCorrecto)
        {
            r = producto.EstablecerPlastico(d.Plastico);
        }

        if (r.EsCorrecto)
        {
            r = producto.EstablecerCodigosBarras(d.CodigoBarras, d.CodigosBarras, _reloj);
        }

        return r.EsFallo ? r : await CodigosBarrasDelGrupo.ComprobarAsync(codigos, producto, ct).ConfigureAwait(false);
    }

    private static Dictionary<string, decimal> Factores(Producto p) => p.Unidades.ToDictionary(u => u.Unidad, u => u.Factor, StringComparer.OrdinalIgnoreCase);

    private static Resultado<ArticuloPreparado> No(Error error) => Resultado.Fallo<ArticuloPreparado>(error);

    /// <summary>Lo que una variante toma de su plantilla mientras tenga lo mismo que ella.</summary>
    private sealed record DeVariantes(Guid? FamiliaId, Guid? MarcaId, Guid? FabricanteId, string? CodigoIntrastat, decimal? FactorSuplementario, string? PaisOrigen, DatosAdrArticulo? Adr,
        DatosPlastico? Plastico, decimal? Comision)
    {
        public static DeVariantes Desde(Producto p) =>
            new(p.FamiliaId, p.MarcaId, p.FabricanteId, p.CodigoIntrastat, p.FactorSuplementario, p.PaisOrigen, p.Adr, p.Plastico, p.ComisionVenta);

        /// <summary>Pone a la variante lo de la plantilla en lo que tenía como ella antes del cambio.</summary>
        public void Cambiar(Producto variante, Producto plantilla, FamiliaDto? familia)
        {
            var suyo = Desde(variante);
            if (suyo.FamiliaId == FamiliaId)
            {
                ResolverFamilia.Aplicar(variante, familia, null);
            }

            if (suyo.MarcaId == MarcaId)
            {
                variante.EstablecerMarca(plantilla.MarcaId, plantilla.Marca);
            }

            if (suyo.FabricanteId == FabricanteId)
            {
                variante.EstablecerFabricante(plantilla.FabricanteId, plantilla.Fabricante);
            }

            if ((suyo.CodigoIntrastat, suyo.FactorSuplementario, suyo.PaisOrigen) == (CodigoIntrastat, FactorSuplementario, PaisOrigen))
            {
                variante.TomarComercioExterior(plantilla);
            }

            if (suyo.Adr == Adr)
            {
                _ = variante.EstablecerAdr(plantilla.Adr);
            }

            if (suyo.Plastico == Plastico)
            {
                _ = variante.EstablecerPlastico(plantilla.Plastico);
            }

            if (suyo.Comision == Comision)
            {
                _ = variante.EstablecerComision(plantilla.ComisionVenta);
            }
        }
    }
}
