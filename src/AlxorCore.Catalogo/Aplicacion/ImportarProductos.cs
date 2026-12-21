using AlxorCore.Catalogo.Dominio;
using AlxorCore.Nucleo.Aplicacion;
using AlxorCore.Nucleo.Resultados;
using AlxorCore.Nucleo.Tiempo;

namespace AlxorCore.Catalogo.Aplicacion;

/// <summary>Una fila de la importación de productos, con su número de línea en el CSV.</summary>
public sealed record FilaImportacionProducto(int Fila, DatosProducto Datos);

/// <summary>
/// Caso de uso: importar productos/artículos por lotes (desde CSV). Valida cada fila con las reglas
/// del dominio; en previsualización no persiste, y al confirmar da de alta las filas correctas en
/// una sola transacción. Las filas con error se devuelven con su número de línea y motivo.
/// </summary>
public sealed class ImportarProductos
{
    private readonly IRepositorioProductos _productos;
    private readonly IRepositorioHistoricoPrecios _historico;
    private readonly MaestroUnidades _unidades;
    private readonly ICatalogoIvaEmpresa _iva;
    private readonly IUnidadDeTrabajoCatalogo _unidadDeTrabajo;
    private readonly IReloj _reloj;

    public ImportarProductos(IRepositorioProductos productos, IRepositorioHistoricoPrecios historico, MaestroUnidades unidades, ICatalogoIvaEmpresa iva, IUnidadDeTrabajoCatalogo unidadDeTrabajo, IReloj reloj)
    {
        _iva = iva;
        _unidades = unidades;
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

        foreach (var fila in filas)
        {
            var conUnidades = await _unidades.ResolverAsync(grupoId, fila.Datos, null, ct).ConfigureAwait(false);
            if (conUnidades.EsFallo)
            {
                errores.Add(new ErrorFila(fila.Fila, conUnidades.Error.Mensaje));
                continue;
            }

            var fiscal = await FiscalidadArticulo.ResolverAsync(_iva, null, conUnidades.Valor, null, ct).ConfigureAwait(false);
            if (fiscal.EsFallo)
            {
                errores.Add(new ErrorFila(fila.Fila, fiscal.Error.Mensaje));
                continue;
            }

            var d = fiscal.Valor;
            var producto = Producto.Crear(grupoId, d.Referencia, d.Nombre, d.Tipo, d.PrecioUnitario, d.PrecioCompra, d.CodigoIva, d.Unidad, _reloj,
                unidadCompra: d.UnidadCompra, factorCompra: d.FactorCompra, unidadVenta: d.UnidadVenta, factorVenta: d.FactorVenta, unidades: d.Unidades);
            if (producto.EsFallo)
            {
                errores.Add(new ErrorFila(fila.Fila, producto.Error.Mensaje));
                continue;
            }

            producto.Valor.EstablecerFiscalidadAdicional(d.CodigoIvaCompra, d.SinRecargo);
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

            var codigo = await CodigosArticulo.ResolverAsync(_productos, grupoId, d.Referencia, null, reservados, ct: ct).ConfigureAwait(false);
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
