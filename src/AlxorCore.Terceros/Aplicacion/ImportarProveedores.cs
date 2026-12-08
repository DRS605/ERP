using AlxorCore.Nucleo.Aplicacion;
using AlxorCore.Nucleo.Comun;
using AlxorCore.Nucleo.Tiempo;
using AlxorCore.Terceros.Dominio;

namespace AlxorCore.Terceros.Aplicacion;

/// <summary>Una fila de la importación de proveedores, con su número de línea en el CSV.</summary>
public sealed record FilaImportacionProveedor(int Fila, DatosProveedor Datos);

/// <summary>
/// Caso de uso: importar proveedores por lotes (desde CSV). Valida cada fila con las reglas del
/// dominio; en previsualización no persiste, y al confirmar da de alta las filas correctas en una sola
/// transacción. Las filas con error se devuelven con su número de línea y motivo.
/// </summary>
public sealed class ImportarProveedores
{
    private readonly IRepositorioProveedores _proveedores;
    private readonly IUnidadDeTrabajoTerceros _unidadDeTrabajo;
    private readonly IReloj _reloj;

    public ImportarProveedores(IRepositorioProveedores proveedores, IUnidadDeTrabajoTerceros unidadDeTrabajo, IReloj reloj)
    {
        _proveedores = proveedores;
        _unidadDeTrabajo = unidadDeTrabajo;
        _reloj = reloj;
    }

    public async Task<ResultadoImportacion> EjecutarAsync(
        Guid grupoId, IReadOnlyList<FilaImportacionProveedor> filas, bool previsualizar, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(filas);

        var errores = new List<ErrorFila>();
        var validos = new List<Proveedor>();

        foreach (var fila in filas)
        {
            var d = fila.Datos;
            var direccion = Direccion.Crear(d.Calle, d.CodigoPostal, d.Poblacion, d.Provincia, d.Pais);
            var proveedor = Proveedor.Crear(grupoId, d.Nombre, d.NifFiscal, d.Email, direccion, d.PorcentajeIrpfDefecto, d.FormaPago, _reloj, d.NifIva);
            if (proveedor.EsFallo)
            {
                errores.Add(new ErrorFila(fila.Fila, proveedor.Error.Mensaje));
            }
            else
            {
                validos.Add(proveedor.Valor);
            }
        }

        if (!previsualizar && validos.Count > 0)
        {
            foreach (var proveedor in validos)
            {
                _proveedores.Agregar(proveedor);
            }

            await _unidadDeTrabajo.GuardarCambiosAsync(ct).ConfigureAwait(false);
        }

        return new ResultadoImportacion(filas.Count, validos.Count, previsualizar ? 0 : validos.Count, previsualizar, errores);
    }
}
