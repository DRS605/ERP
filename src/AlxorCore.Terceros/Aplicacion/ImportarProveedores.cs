using AlxorCore.Nucleo.Aplicacion;
using AlxorCore.Nucleo.Comun;
using AlxorCore.Nucleo.Multiempresa;
using AlxorCore.Nucleo.Tiempo;
using AlxorCore.Terceros.Dominio;

namespace AlxorCore.Terceros.Aplicacion;

/// <summary>Una fila de la importación de proveedores, con su número de línea en el CSV.</summary>
public sealed record FilaImportacionProveedor(int Fila, DatosProveedor Datos);

/// <summary>
/// Caso de uso: importar proveedores por lotes (desde CSV). Valida cada fila con las mismas reglas que el
/// alta manual (nombre, IRPF, NIF, código, condiciones de compra y datos fiscales); en previsualización no persiste, y al confirmar da de alta
/// las filas correctas en una sola transacción, cada una con su sujeto (el del mismo NIF si ya existe) y
/// su código (el indicado o el siguiente libre). Las filas con error se devuelven con su línea y motivo.
/// </summary>
public sealed class ImportarProveedores
{
    private readonly IRepositorioProveedores _proveedores;
    private readonly IdentidadTerceros _identidad;
    private readonly CuentasBancariasSujeto _cuentas;
    private readonly IUnidadDeTrabajoTerceros _unidadDeTrabajo;
    private readonly IReloj _reloj;
    private readonly IContextoEmpresa? _contexto;
    private readonly IResolverIvaBasico? _resolverIva;

    public ImportarProveedores(IRepositorioProveedores proveedores, IdentidadTerceros identidad, CuentasBancariasSujeto cuentas, IUnidadDeTrabajoTerceros unidadDeTrabajo, IReloj reloj,
        IContextoEmpresa? contexto = null, IResolverIvaBasico? resolverIva = null)
    {
        _proveedores = proveedores;
        _identidad = identidad;
        _cuentas = cuentas;
        _unidadDeTrabajo = unidadDeTrabajo;
        _reloj = reloj;
        _contexto = contexto;
        _resolverIva = resolverIva;
    }

    public async Task<ResultadoImportacion> EjecutarAsync(
        Guid grupoId, IReadOnlyList<FilaImportacionProveedor> filas, bool previsualizar, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(filas);

        var errores = new List<ErrorFila>();
        var validos = new List<(Proveedor Proveedor, DatosProveedor Datos, string? Codigo)>();
        var codigosDelLote = new HashSet<string>(StringComparer.Ordinal);

        foreach (var fila in filas)
        {
            var d = fila.Datos;
            var direccion = Direccion.Crear(d.Calle, d.CodigoPostal, d.Poblacion, d.Provincia, d.Pais);
            var proveedor = Proveedor.Crear(grupoId, d.Nombre, d.NifFiscal, d.Email, direccion, d.PorcentajeIrpfDefecto, d.FormaPago, _reloj, d.NifIva);
            if (proveedor.EsFallo)
            {
                errores.Add(new ErrorFila(fila.Fila, proveedor.Error.Mensaje));
                continue;
            }

            // Acreedor y su tipo, y clave de retención (la del tipo de acreedor si la fila no la trae).
            var acreedor = proveedor.Valor.EstablecerAcreedor(d.EsAcreedor, d.TipoAcreedor);
            if (acreedor.EsFallo)
            {
                errores.Add(new ErrorFila(fila.Fila, acreedor.Error.Mensaje));
                continue;
            }

            var clave = proveedor.Valor.EstablecerClaveRetencion(d.ClaveRetencion);
            if (clave.EsFallo)
            {
                errores.Add(new ErrorFila(fila.Fila, clave.Error.Mensaje));
                continue;
            }

            // Condiciones de compra, notas y datos fiscales, con las mismas reglas que la ficha.
            var condiciones = await CondicionesProveedor.AplicarAsync(proveedor.Valor, d, _contexto, _resolverIva, ct).ConfigureAwait(false);
            if (condiciones.EsFallo)
            {
                errores.Add(new ErrorFila(fila.Fila, condiciones.Error.Mensaje));
                continue;
            }

            // El IBAN importado será la cuenta de pago del proveedor: se comprueba ya.
            var iban = CuentaIban.Revisar(d.Iban);
            if (iban.EsFallo)
            {
                errores.Add(new ErrorFila(fila.Fila, iban.Error.Mensaje));
                continue;
            }

            var identificacion = IdentificacionFiscal.Clasificar(d.NifFiscal, d.NifIva, d.Pais);
            if (identificacion.EsFallo)
            {
                errores.Add(new ErrorFila(fila.Fila, identificacion.Error.Mensaje));
                continue;
            }

            var codigo = Cliente.NormalizarCodigo(d.Codigo);
            if (codigo is not null && (!codigosDelLote.Add(codigo) || await _proveedores.ExisteCodigoAsync(grupoId, codigo, null, ct).ConfigureAwait(false)))
            {
                errores.Add(new ErrorFila(fila.Fila, $"Ya existe un proveedor con el código «{codigo}»."));
                continue;
            }

            validos.Add((proveedor.Valor, d, codigo));
        }

        if (!previsualizar && validos.Count > 0)
        {
            // Un sujeto con dos filas en el lote toma la cuenta de la primera.
            var conCuenta = new HashSet<Guid>();
            foreach (var (proveedor, d, codigo) in validos)
            {
                proveedor.EstablecerNombreComercial(d.NombreComercial);
                var identidad = await _identidad.AsignarAsync(proveedor, esAlta: true, null, proveedor.NifIva, proveedor.Direccion.Pais, ct).ConfigureAwait(false);
                if (identidad.EsFallo)
                {
                    throw new InvalidOperationException(identidad.Error.Mensaje); // ya validado arriba
                }

                if (!string.IsNullOrWhiteSpace(d.Iban) && proveedor.SujetoId is { } sujetoId && conCuenta.Add(sujetoId))
                {
                    var cuenta = await _cuentas.AplicarIbanDeFichaAsync(grupoId, sujetoId, d.Iban, UsoCuentaBancaria.Pagos, ct).ConfigureAwait(false);
                    if (cuenta.EsFallo)
                    {
                        throw new InvalidOperationException(cuenta.Error.Mensaje); // ya validado arriba
                    }
                }

                proveedor.EstablecerCodigoExacto(codigo ?? await _proveedores.SiguienteCodigoAsync(grupoId, ct).ConfigureAwait(false));
                _proveedores.Agregar(proveedor);
            }

            await _unidadDeTrabajo.GuardarCambiosAsync(ct).ConfigureAwait(false);
        }

        return new ResultadoImportacion(filas.Count, validos.Count, previsualizar ? 0 : validos.Count, previsualizar, errores);
    }
}
