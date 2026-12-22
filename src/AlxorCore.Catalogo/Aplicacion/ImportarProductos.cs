using AlxorCore.Catalogo.Dominio;
using AlxorCore.Nucleo.Aplicacion;
using AlxorCore.Nucleo.Resultados;
using AlxorCore.Nucleo.Tiempo;

namespace AlxorCore.Catalogo.Aplicacion;

/// <summary>Una fila de la importación de productos, con su número de línea en el CSV.</summary>
/// <param name="NumeroOnu">Si es mercancía peligrosa, su número ONU y, si hace falta para saber cuál, el grupo de embalaje: «1263 II».</param>
public sealed record FilaImportacionProducto(int Fila, DatosProducto Datos, string? NumeroOnu = null);

/// <summary>
/// Caso de uso: importar productos/artículos por lotes (desde CSV). Valida cada fila con las reglas
/// del dominio; en previsualización no persiste, y al confirmar da de alta las filas correctas en
/// una sola transacción. Las filas con error se devuelven con su número de línea y motivo.
/// </summary>
public sealed class ImportarProductos
{
    private readonly IRepositorioProductos _productos;
    private readonly IRepositorioHistoricoPrecios _historico;
    private readonly IConsultaFamilias _familias;
    private readonly MaestroUnidades _unidades;
    private readonly MaestroMarcas _marcas;
    private readonly MaestroMercancias _mercancias;
    private readonly MaestroPeligrosas _peligrosas;
    private readonly ICatalogoIvaEmpresa _iva;
    private readonly IUnidadDeTrabajoCatalogo _unidadDeTrabajo;
    private readonly IReloj _reloj;

    public ImportarProductos(IRepositorioProductos productos, IRepositorioHistoricoPrecios historico, IConsultaFamilias familias, MaestroUnidades unidades, MaestroMarcas marcas, MaestroMercancias mercancias, MaestroPeligrosas peligrosas, ICatalogoIvaEmpresa iva, IUnidadDeTrabajoCatalogo unidadDeTrabajo, IReloj reloj)
    {
        _iva = iva;
        _familias = familias;
        _unidades = unidades;
        _marcas = marcas;
        _mercancias = mercancias;
        _peligrosas = peligrosas;
        _productos = productos;
        _historico = historico;
        _unidadDeTrabajo = unidadDeTrabajo;
        _reloj = reloj;
    }

    public async Task<ResultadoImportacion> EjecutarAsync(
        Guid grupoId, IReadOnlyList<FilaImportacionProducto> filas, bool previsualizar, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(filas);

        var errores = new List<ErrorFila>();
        var validos = new List<Producto>();
        // Códigos ya tomados por filas anteriores del mismo fichero (sin distinguir mayúsculas).
        var reservados = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var clavesBarras = new HashSet<string>(StringComparer.Ordinal);

        IReadOnlyList<FamiliaDto> familias = filas.Any(f => !string.IsNullOrWhiteSpace(f.Datos.Familia)) ? await _familias.ListarAsync(ct).ConfigureAwait(false) : [];

        foreach (var fila in filas)
        {
            // La familia escrita en el fichero tiene que existir: una errata crearía otra o dejaría el artículo sin sus valores.
            var familia = ArbolFamilias.Buscar(familias, fila.Datos.Familia);
            if (familia is null or { Activo: false } && !string.IsNullOrWhiteSpace(fila.Datos.Familia))
            {
                errores.Add(new ErrorFila(fila.Fila, familia is null
                    ? $"La familia «{fila.Datos.Familia.Trim()}» no existe o hay varias con ese nombre: indica su código o dala de alta."
                    : $"La familia «{familia.Nombre}» está de baja."));
                continue;
            }

            // Sin columna «tipo» ni clase en la familia, el artículo es un bien.
            var datos = ResolverFamilia.Completar(fila.Datos, familia?.Efectivos, TipoProducto.Bien);
            var conUnidades = await _unidades.ResolverAsync(grupoId, datos, null, ct).ConfigureAwait(false);
            if (conUnidades.EsFallo)
            {
                errores.Add(new ErrorFila(fila.Fila, conUnidades.Error.Mensaje));
                continue;
            }

            var fiscal = await FiscalidadArticulo.ResolverAsync(_iva, familia?.Efectivos, conUnidades.Valor, null, ct).ConfigureAwait(false);
            if (fiscal.EsFallo)
            {
                errores.Add(new ErrorFila(fila.Fila, fiscal.Error.Mensaje));
                continue;
            }

            var d = fiscal.Valor;
            var producto = Producto.Crear(grupoId, d.Referencia, d.Nombre, d.Tipo!.Value, d.PrecioUnitario, d.PrecioCompra, d.CodigoIva, d.Unidad, _reloj,
                proveedorHabitualId: d.ProveedorHabitualId, controlarStock: d.ControlarStock!.Value, seguimiento: d.Seguimiento!.Value,
                unidadCompra: d.UnidadCompra, factorCompra: d.FactorCompra, unidadVenta: d.UnidadVenta, factorVenta: d.FactorVenta, unidades: d.Unidades);
            if (producto.EsFallo)
            {
                errores.Add(new ErrorFila(fila.Fila, producto.Error.Mensaje));
                continue;
            }

            var lotes = producto.Valor.EstablecerReglasLote(d.ReglasLote, _reloj);
            if (lotes.EsFallo)
            {
                errores.Add(new ErrorFila(fila.Fila, lotes.Error.Mensaje));
                continue;
            }

            producto.Valor.EstablecerFiscalidadAdicional(d.CodigoIvaCompra, d.SinRecargo);
            producto.Valor.EstablecerFichaLogistica(d.PesoNeto, d.PesoBruto, d.Alto, d.Ancho, d.Fondo, d.PaisOrigen, d.CodigoIntrastat, d.FactorSuplementario, d.Volumen);
            var marca = await _marcas.AplicarAsync(producto.Valor, d, ct).ConfigureAwait(false);
            if (marca.EsFallo)
            {
                errores.Add(new ErrorFila(fila.Fila, marca.Error.Mensaje));
                continue;
            }

            var mercancia = await _mercancias.AplicarAsync(producto.Valor, familia?.Efectivos.CodigoIntrastat, ct: ct).ConfigureAwait(false);
            if (mercancia.EsFallo)
            {
                errores.Add(new ErrorFila(fila.Fila, mercancia.Error.Mensaje));
                continue;
            }

            var peligrosa = await _peligrosas.BuscarOnuAsync(fila.NumeroOnu, ct).ConfigureAwait(false);
            var transporte = peligrosa.EsFallo ? Resultado.Fallo(peligrosa.Error)
                : await _peligrosas.AplicarTransporteAsync(producto.Valor, d with { MercanciaPeligrosaId = peligrosa.Valor ?? d.MercanciaPeligrosaId }, ct).ConfigureAwait(false);
            if (transporte.EsFallo)
            {
                errores.Add(new ErrorFila(fila.Fila, transporte.Error.Mensaje));
                continue;
            }

            var plastico = producto.Valor.EstablecerPlastico(d.Plastico);
            if (plastico.EsFallo)
            {
                errores.Add(new ErrorFila(fila.Fila, plastico.Error.Mensaje));
                continue;
            }

            ResolverFamilia.Aplicar(producto.Valor, familia, null);
            var identificacion = IdentificacionArticulo.Aplicar(producto.Valor, d, _reloj, nuevo: true);
            if (identificacion.EsFallo)
            {
                errores.Add(new ErrorFila(fila.Fila, identificacion.Error.Mensaje));
                continue;
            }

            var barras = producto.Valor.EstablecerCodigosBarras(d.CodigoBarras, d.CodigosBarras, _reloj);
            if (barras.EsCorrecto && producto.Valor.CodigosBarras.FirstOrDefault(c => clavesBarras.Contains(c.Clave)) is { } repetido)
            {
                barras = Resultado.Fallo(CodigosBarrasDelGrupo.Duplicado(repetido.Codigo, null));
            }

            if (barras.EsCorrecto)
            {
                barras = await CodigosBarrasDelGrupo.ComprobarAsync(_productos, producto.Valor, ct).ConfigureAwait(false);
            }

            if (barras.EsFallo)
            {
                errores.Add(new ErrorFila(fila.Fila, barras.Error.Mensaje));
                continue;
            }

            var codigo = await CodigosArticulo.ResolverAsync(_productos, grupoId, d.Referencia, null, reservados, familia?.Efectivos.PrefijoArticulos, ct).ConfigureAwait(false);
            if (codigo.EsFallo)
            {
                errores.Add(new ErrorFila(fila.Fila, codigo.Error.Mensaje));
                continue;
            }

            _ = producto.Valor.AsignarCodigo(codigo.Valor, _reloj);
            clavesBarras.UnionWith(producto.Valor.CodigosBarras.Select(c => c.Clave));
            validos.Add(producto.Valor);
        }

        if (!previsualizar && validos.Count > 0)
        {
            await _unidades.GuardarNuevasAsync(validos, ct).ConfigureAwait(false);
            await _marcas.GuardarNuevasAsync(validos, ct).ConfigureAwait(false);
            await _mercancias.GuardarNuevosAsync(validos.Select(p => p.CodigoIntrastat), ct).ConfigureAwait(false);
            foreach (var producto in validos)
            {
                _productos.Agregar(producto);
                _historico.Agregar(HistoricoPrecio.Registrar(grupoId, producto.Id, producto.PrecioUnitario, producto.PrecioCompra, _reloj.AhoraUtc));
            }

            await _unidadDeTrabajo.GuardarCambiosAsync(ct).ConfigureAwait(false);
        }

        return new ResultadoImportacion(filas.Count, validos.Count, previsualizar ? 0 : validos.Count, previsualizar, errores);
    }
}
