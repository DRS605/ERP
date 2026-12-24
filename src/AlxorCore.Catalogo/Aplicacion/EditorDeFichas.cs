using AlxorCore.Catalogo.Dominio;
using AlxorCore.Nucleo.Aplicacion;
using AlxorCore.Nucleo.Resultados;
using AlxorCore.Nucleo.Tiempo;

namespace AlxorCore.Catalogo.Aplicacion;

/// <summary>Lo que se escribe en una ficha: el valor de cada dato por su clave (<see cref="CampoArticulo.Clave"/>), vacío o null para quitarlo.</summary>
/// <param name="Fila">De dónde sale, para decir en cuál hay un error.</param>
/// <param name="ProductoId">El artículo que se cambia; null = uno nuevo.</param>
public sealed record FichaEscrita(int Fila, Guid? ProductoId, IReadOnlyDictionary<string, string?> Valores);

/// <param name="VaciosBorran">Un dato que viene vacío se quita. Si no, se queda como estaba.</param>
/// <param name="Detalle">Cómo queda en el histórico de precios: el nombre del fichero.</param>
public sealed record OpcionesDeEscritura(bool Previsualizar, bool VaciosBorran = false, bool PuntoDeMillares = false, ProcesoPrecio Proceso = ProcesoPrecio.Importacion, string? Detalle = null);

/// <summary>Qué pasa con cada ficha.</summary>
public enum EstadoFicha
{
    /// <summary>Se da de alta.</summary>
    Nueva = 1,
    Cambia = 2,

    /// <summary>Ya estaba así.</summary>
    Igual = 3,

    /// <summary>No se ha querido tocar.</summary>
    Omitida = 4,
    Error = 5,
}

/// <summary>Un dato que cambia, como se le enseña a una persona.</summary>
public sealed record CambioDeCampo(string Campo, string? Antes, string? Despues);

/// <param name="Cambios">En una ficha nueva, lo que trae.</param>
/// <param name="Error">Por qué no se puede; la ficha se queda como estaba.</param>
public sealed record FichaTratada(int Fila, EstadoFicha Estado, Guid? ProductoId, string? Codigo, string Nombre, IReadOnlyList<CambioDeCampo> Cambios, IReadOnlyList<string> Avisos, string? Error);

/// <summary>El catálogo entero cargado, para leer o cambiar muchas fichas a la vez.</summary>
public sealed class LibroDeFichas
{
    private readonly ILookup<Guid, CuentaArticulo> _cuentas;
    private readonly Dictionary<Guid, CentroCosteArticulo> _centros;

    internal LibroDeFichas(MaestrosDeFicha maestros, IReadOnlyList<ProductoDto> articulos, CaracteristicasDeMuchos caracteristicas, IReadOnlyList<CuentaArticulo> cuentas,
        IReadOnlyList<CentroCosteArticulo> centros, Func<DatosProducto, Error?> exigencias)
    {
        Maestros = maestros;
        Articulos = articulos.ToDictionary(a => a.Id);
        Caracteristicas = caracteristicas;
        Exigencias = exigencias;
        Campos = CamposArticulo.Con(caracteristicas.PorId.Values.ToList());
        _cuentas = cuentas.ToLookup(c => c.ProductoId!.Value);
        _centros = centros.ToDictionary(c => c.ProductoId!.Value);
    }

    public MaestrosDeFicha Maestros { get; }

    /// <summary>Todos los del grupo, también los de baja.</summary>
    public IReadOnlyDictionary<Guid, ProductoDto> Articulos { get; }

    /// <summary>Lo que se puede leer y escribir, en el orden de la ficha.</summary>
    public IReadOnlyList<CampoArticulo> Campos { get; }

    internal CaracteristicasDeMuchos Caracteristicas { get; }

    internal Func<DatosProducto, Error?> Exigencias { get; }

    internal IEnumerable<CuentaArticulo> CuentasDe(Guid articulo) => _cuentas[articulo];

    internal CentroCosteArticulo? CentroDe(Guid articulo) => _centros.GetValueOrDefault(articulo);

    public FichaDeArticulo Ficha(ProductoDto articulo)
    {
        ArgumentNullException.ThrowIfNull(articulo);
        return new FichaDeArticulo(articulo, Caracteristicas.DeHoy(articulo), CuentasDe(articulo.Id).Where(c => c.TipoTercero.Length == 0).ToDictionary(c => c.Uso, c => c.Cuenta), CentroDe(articulo.Id)?.CentroCosteId);
    }
}

/// <summary>
/// Escribe muchas fichas a la vez, nuevas o que ya existen, con lo que pone una persona en cada dato y con las mismas comprobaciones que la
/// ficha. Las que tienen algún error se quedan como están y se dice por qué; las demás se guardan juntas.
/// </summary>
public sealed class EditorDeFichas
{
    private readonly IConsultaProductos _articulos;
    private readonly IRepositorioProductos _productos;
    private readonly IConsultaFamilias _familias;
    private readonly IRepositorioPeligrosas _mercancias;
    private readonly IRepositorioCuentasArticulo _cuentas;
    private readonly IConsultaPlanContable _plan;
    private readonly IConsultaCentrosCoste _centros;
    private readonly IMaestrosDeFicha _maestros;
    private readonly ICatalogoIvaEmpresa _iva;
    private readonly PreparadorArticulos _preparador;
    private readonly CaracteristicasDeArticulo _caracteristicas;
    private readonly MaestroPeligrosas _peligrosas;
    private readonly IUnidadDeTrabajoCatalogo _unidad;
    private readonly IReloj _reloj;
    private readonly Dictionary<string, bool> _cuentasAdmitidas = new(StringComparer.Ordinal);

    public EditorDeFichas(IConsultaProductos articulos, IRepositorioProductos productos, IConsultaFamilias familias, IRepositorioPeligrosas mercancias, IRepositorioCuentasArticulo cuentas, IConsultaPlanContable plan,
        IConsultaCentrosCoste centros, IMaestrosDeFicha maestros, ICatalogoIvaEmpresa iva, PreparadorArticulos preparador, CaracteristicasDeArticulo caracteristicas, MaestroPeligrosas peligrosas, IUnidadDeTrabajoCatalogo unidad,
        IReloj reloj)
    {
        _articulos = articulos;
        _productos = productos;
        _familias = familias;
        _mercancias = mercancias;
        _cuentas = cuentas;
        _plan = plan;
        _centros = centros;
        _maestros = maestros;
        _iva = iva;
        _preparador = preparador;
        _caracteristicas = caracteristicas;
        _peligrosas = peligrosas;
        _unidad = unidad;
        _reloj = reloj;
    }

    /// <summary>Carga el catálogo y los maestros que hacen falta para leer sus fichas.</summary>
    /// <param name="paraEscribir">Se van a guardar: nadie más da de alta artículos ni cambia sus códigos mientras tanto.</param>
    public async Task<LibroDeFichas> AbrirAsync(Guid grupoId, Guid empresaId, bool paraEscribir = false, CancellationToken ct = default)
    {
        if (paraEscribir)
        {
            await _unidad.BloquearAsync(Turnos.Articulos(grupoId), ct).ConfigureAwait(false);
        }

        var articulos = await _articulos.ListarAsync(grupoId, incluirInactivos: true, ct: ct).ConfigureAwait(false);
        var peligrosas = articulos.Select(a => a.MercanciaPeligrosaId).OfType<Guid>().Distinct().ToList();
        var maestros = new MaestrosDeFicha(await _iva.ObtenerAsync(ct).ConfigureAwait(false), new IndiceDeFamilias(await _familias.ListarAsync(ct).ConfigureAwait(false)),
            new IndiceDeMaestro(await _maestros.ProveedoresAsync(grupoId, ct).ConfigureAwait(false)), new IndiceDeMaestro(await _maestros.ActividadesAsync(grupoId, ct).ConfigureAwait(false)),
            await _centros.ListarAsync(empresaId, ct).ConfigureAwait(false), (await _mercancias.PorIdsAsync(peligrosas, ct).ConfigureAwait(false)).ToDictionary(m => m.Id));
        return new LibroDeFichas(maestros, articulos, await _caracteristicas.DeMuchosAsync(grupoId, articulos, ct).ConfigureAwait(false),
            await _cuentas.DeArticulosAsync(empresaId, ct).ConfigureAwait(false), await _cuentas.CentrosDeArticulosAsync(empresaId, ct).ConfigureAwait(false),
            await _maestros.ExigenciasAsync(empresaId, ct).ConfigureAwait(false));
    }

    /// <summary>Escribe esas fichas. En previsualización no guarda nada: dice qué cambiaría en cada una.</summary>
    /// <param name="libro">El catálogo tal como está (<see cref="AbrirAsync"/>): de él se ha sabido qué artículo es cada ficha.</param>
    public async Task<IReadOnlyList<FichaTratada>> EscribirAsync(Guid grupoId, Guid empresaId, LibroDeFichas libro, IReadOnlyList<FichaEscrita> fichas, OpcionesDeEscritura opciones, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(libro);
        ArgumentNullException.ThrowIfNull(fichas);
        ArgumentNullException.ThrowIfNull(opciones);
        var conError = new Dictionary<int, FichaTratada>();
        while (true)
        {
            var tratadas = new List<FichaTratada>();
            var preparados = new List<ArticuloPreparado>();
            var codigos = new CodigosEnMemoria(libro.Articulos.Values);
            var pendientes = fichas.Where(f => !conError.ContainsKey(f.Fila)).ToList();
            var productos = (await _productos.PorVariosIdsAsync(pendientes.Select(f => f.ProductoId).OfType<Guid>().ToList(), ct).ConfigureAwait(false)).ToDictionary(p => p.Id);
            foreach (var ficha in pendientes)
            {
                var (tratada, preparado) = await EscribirAsync(grupoId, empresaId, libro, ficha, ficha.ProductoId is { } id ? productos.GetValueOrDefault(id) : null, codigos, opciones, ct).ConfigureAwait(false);
                tratadas.Add(tratada);
                if (preparado is not null)
                {
                    preparados.Add(preparado);
                    codigos.Poner(preparado.Producto);
                    if (tratada.Estado == EstadoFicha.Nueva && !opciones.Previsualizar)
                    {
                        _productos.Agregar(preparado.Producto);
                    }
                }
            }

            var malas = tratadas.Where(t => t.Estado == EstadoFicha.Error).ToList();
            if (opciones.Previsualizar || malas.Count == 0)
            {
                if (!opciones.Previsualizar && preparados.Count > 0)
                {
                    await _preparador.AntesDeGuardarAsync(preparados, opciones.Proceso, opciones.Detalle, ct).ConfigureAwait(false);
                    await _unidad.GuardarCambiosAsync(ct).ConfigureAwait(false);
                }

                return [.. conError.Values.Concat(tratadas).OrderBy(t => t.Fila)];
            }

            // Una ficha con error puede haberse quedado a medias: se olvida todo y se escriben solo las buenas.
            malas.ForEach(m => conError[m.Fila] = m);
            _unidad.Olvidar();
            libro = await AbrirAsync(grupoId, empresaId, paraEscribir: true, ct).ConfigureAwait(false);
        }
    }

    private async Task<(FichaTratada Tratada, ArticuloPreparado? Preparado)> EscribirAsync(Guid grupoId, Guid empresaId, LibroDeFichas libro, FichaEscrita ficha, Producto? producto, CodigosEnMemoria codigos,
        OpcionesDeEscritura opciones, CancellationToken ct)
    {
        var actual = ficha.ProductoId is { } id ? libro.Articulos.GetValueOrDefault(id) : null;
        (FichaTratada, ArticuloPreparado?) Mal(string motivo) =>
            (new FichaTratada(ficha.Fila, EstadoFicha.Error, actual?.Id, actual?.Referencia ?? Escrito(CamposArticulo.Codigo), actual?.Nombre ?? Escrito("nombre") ?? "", [], [], motivo), null);
        string? Escrito(string clave) => ficha.Valores.GetValueOrDefault(clave)?.Trim() is { Length: > 0 } v ? v : null;

        if (ficha.ProductoId is not null && (actual is null || producto is null))
        {
            return Mal("El artículo no existe.");
        }

        var antes = actual is null ? null : libro.Ficha(actual);
        var edicion = new EdicionArticulo(actual, libro.Maestros, opciones.PuntoDeMillares);
        var escritos = new HashSet<string>(StringComparer.Ordinal);
        foreach (var campo in libro.Campos.Where(c => ficha.Valores.ContainsKey(c.Clave)))
        {
            var texto = Escrito(campo.Clave);
            if ((texto is null && (actual is null || !opciones.VaciosBorran)) || (antes is not null && campo.EsIgual(antes, libro.Maestros, texto, opciones.PuntoDeMillares)))
            {
                continue;
            }

            if (campo.Poner(edicion, texto) is { } error)
            {
                return Mal($"{campo.Nombre}: {error}");
            }

            escritos.Add(campo.Clave);
        }

        if (actual is not null && escritos.Count == 0)
        {
            return (new FichaTratada(ficha.Fila, EstadoFicha.Igual, actual.Id, actual.Referencia, actual.Nombre, [], [], null), null);
        }

        edicion.Cerrar();
        if (actual is null && !ficha.Valores.ContainsKey(CamposArticulo.Codigo) && edicion.Datos.CodigoBarras is { } barras)
        {
            // Un fichero que solo trae el código de barras lo usa también como código del artículo; si no es un EAN válido, solo como código.
            edicion.Datos = edicion.Datos with { Referencia = edicion.Datos.Referencia ?? barras, CodigoBarras = CodigosBarras.EsGtin(barras) ? barras : null };
        }

        if (await PonerPeligrosaAsync(edicion, libro, ct).ConfigureAwait(false) is { } sinMercancia)
        {
            return Mal(sinMercancia);
        }

        // A un artículo al que ya le faltaba se le puede cambiar lo demás.
        if (libro.Exigencias(edicion.Datos) is { } exigencia && (actual is null || libro.Exigencias(DatosProducto.Desde(actual)) is null))
        {
            return Mal(exigencia.Mensaje);
        }

        var familia = libro.Maestros.Familias.Con(edicion.Datos.FamiliaId);
        var preparado = producto is null
            ? await _preparador.NuevoAsync(grupoId, edicion.Datos, familia, codigos, TipoProducto.Bien, ct).ConfigureAwait(false)
            : await _preparador.CambiarAsync(producto, edicion.Datos, familia, codigos, ct).ConfigureAwait(false);
        if (preparado.EsFallo)
        {
            return Mal(preparado.Error.Mensaje);
        }

        var p = preparado.Valor.Producto;
        var resto = edicion.ConNiveles
            ? p.EstablecerNiveles(edicion.StockMinimo ?? p.StockMinimo, edicion.StockMaximo ?? p.StockMaximo, edicion.PlazoEntregaDias ?? p.PlazoEntregaDias, edicion.StockSeguridad ?? p.StockSeguridad, _reloj)
            : Resultado.Ok();
        if (resto.EsCorrecto && edicion.Caracteristicas.Count > 0)
        {
            resto = _caracteristicas.Poner(libro.Caracteristicas, p, edicion.Caracteristicas);
        }

        var (cuentas, centro) = (antes?.Cuentas ?? new Dictionary<UsoCuentaArticulo, string>(), antes?.CentroCosteId);
        if (resto.EsCorrecto)
        {
            var puestas = await PonerCuentasAsync(empresaId, libro, p.Id, edicion, cuentas, ct).ConfigureAwait(false);
            (resto, cuentas, centro) = (puestas.Resultado, puestas.Cuentas, puestas.Centro);
        }

        if (resto.EsFallo)
        {
            return Mal(resto.Error.Mensaje);
        }

        if (edicion.Activo is { } activo && activo != p.Activo)
        {
            if (activo)
            {
                p.Reactivar(_reloj);
            }
            else
            {
                p.Desactivar(_reloj);
            }
        }

        var dto = ProductoDto.Desde(p, libro.Maestros.Iva);
        var despues = new FichaDeArticulo(dto, libro.Caracteristicas.DeHoy(dto), cuentas, centro);
        var maestros = await ConMercanciaAsync(libro.Maestros, dto.MercanciaPeligrosaId, ct).ConfigureAwait(false);
        string? Ver(CampoArticulo c, FichaDeArticulo f) => CamposArticulo.Mostrado((c.Mostrar ?? c.Leer)(f, maestros));
        var cambios = libro.Campos.Where(c => c.Exportable && (antes is not null || escritos.Contains(c.Clave) || (c.Clave == CamposArticulo.PrecioVenta && escritos.Contains(CamposArticulo.PrecioConIva))))
            .Select(c => new CambioDeCampo(c.Nombre, antes is null ? null : Ver(c, antes), Ver(c, despues))).Where(c => c.Antes != c.Despues).ToList();
        List<string> avisos = [];
        if ((p.PrecioSegunComponentes && edicion.Datos.PrecioUnitario != p.PrecioUnitario) || (p.CosteSegunComponentes && edicion.Datos.PrecioCompra != p.PrecioCompra))
        {
            avisos.Add("El precio se calcula a partir de sus componentes: no se modifica.");
        }

        return (new FichaTratada(ficha.Fila, antes is null ? EstadoFicha.Nueva : cambios.Count > 0 ? EstadoFicha.Cambia : EstadoFicha.Igual, producto is null ? null : p.Id, p.Referencia, p.Nombre, cambios, avisos, null), preparado.Valor);
    }

    /// <summary>Busca la mercancía peligrosa por su número ONU y su grupo de embalaje. Devuelve por qué no se puede, o null.</summary>
    private async Task<string?> PonerPeligrosaAsync(EdicionArticulo e, LibroDeFichas libro, CancellationToken ct)
    {
        if (e.NumeroOnu is null && e.GrupoEmbalaje is null)
        {
            return null;
        }

        var numero = e.NumeroOnu ?? (e.Actual?.MercanciaPeligrosaId is { } id ? libro.Maestros.Peligrosas.GetValueOrDefault(id)?.NumeroOnu : null);
        if (string.IsNullOrEmpty(numero))
        {
            e.Datos = e.Datos with { MercanciaPeligrosaId = null };
            return null;
        }

        var mercancia = await _peligrosas.BuscarOnuAsync(MercanciaPeligrosa.LeerGrupo(e.GrupoEmbalaje) is { } grupo ? $"{numero} {grupo}" : numero, ct).ConfigureAwait(false);
        if (mercancia.EsFallo)
        {
            return mercancia.Error.Mensaje;
        }

        e.Datos = e.Datos with { MercanciaPeligrosaId = mercancia.Valor };
        return null;
    }

    private async Task<MaestrosDeFicha> ConMercanciaAsync(MaestrosDeFicha maestros, Guid? mercancia, CancellationToken ct) =>
        mercancia is not { } id || maestros.Peligrosas.ContainsKey(id) || await _mercancias.ObtenerAsync(id, ct).ConfigureAwait(false) is not { } m ? maestros
            : maestros with { Peligrosas = new Dictionary<Guid, MercanciaPeligrosa> { [id] = m } };

    /// <summary>Las cuentas para todos los terceros y el centro de coste; las que solo son para un tipo de cliente o de proveedor no se tocan.</summary>
    private async Task<(Resultado Resultado, IReadOnlyDictionary<UsoCuentaArticulo, string> Cuentas, Guid? Centro)> PonerCuentasAsync(Guid empresaId, LibroDeFichas libro, Guid articulo, EdicionArticulo e,
        IReadOnlyDictionary<UsoCuentaArticulo, string> actuales, CancellationToken ct)
    {
        var cuentas = new Dictionary<UsoCuentaArticulo, string>(actuales);
        foreach (var (uso, texto) in e.Cuentas)
        {
            var guardada = libro.CuentasDe(articulo).FirstOrDefault(c => c.Uso == uso && c.TipoTercero.Length == 0);
            if (texto is null)
            {
                cuentas.Remove(uso);
                if (guardada is not null)
                {
                    _cuentas.Eliminar(guardada);
                }

                continue;
            }

            var nueva = CuentaArticulo.DeArticulo(empresaId, articulo, uso, null, texto);
            if (nueva.EsFallo)
            {
                return (Resultado.Fallo(nueva.Error), cuentas, null);
            }

            var cuenta = nueva.Valor.Cuenta;
            if (!_cuentasAdmitidas.TryGetValue(cuenta, out var admitida))
            {
                _cuentasAdmitidas[cuenta] = admitida = (await _plan.NoAdmitidasAsync(empresaId, [cuenta], ct).ConfigureAwait(false)).Count == 0;
            }

            if (!admitida)
            {
                return (Resultado.Fallo(Error.Validacion("cuenta_articulo.cuenta_inexistente", $"La cuenta «{cuenta}» no existe en el plan contable ni cuelga de ninguna de sus cuentas.")), cuentas, null);
            }

            cuentas[uso] = cuenta;
            if (guardada is not null)
            {
                guardada.Tomar(nueva.Valor);
            }
            else
            {
                _cuentas.Agregar(nueva.Valor);
            }
        }

        var centro = libro.CentroDe(articulo);
        if (!e.CentroCoste.Escrito)
        {
            return (Resultado.Ok(), cuentas, centro?.CentroCosteId);
        }

        switch (centro, e.CentroCoste.Centro)
        {
            case ({ } c, null):
                _cuentas.Eliminar(c);
                break;
            case ({ } c, { } otro):
                c.Cambiar(otro);
                break;
            case (null, { } nuevo):
                _cuentas.Agregar(CentroCosteArticulo.DeArticulo(empresaId, articulo, nuevo));
                break;
        }

        return (Resultado.Ok(), cuentas, e.CentroCoste.Centro);
    }
}
