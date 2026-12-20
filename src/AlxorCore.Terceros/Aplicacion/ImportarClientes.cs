using AlxorCore.Nucleo.Aplicacion;
using AlxorCore.Nucleo.Autorizacion;
using AlxorCore.Nucleo.Comun;
using AlxorCore.Nucleo.Tiempo;
using AlxorCore.Terceros.Dominio;

namespace AlxorCore.Terceros.Aplicacion;

/// <summary>Una fila de la importación de clientes, con su número de línea en el CSV.</summary>
public sealed record FilaImportacionCliente(int Fila, DatosCliente Datos);

/// <summary>
/// Caso de uso: importar clientes por lotes (desde CSV). Valida cada fila con las mismas reglas que el
/// alta manual (nombre, IRPF, NIF y código); en previsualización no persiste, y al confirmar da de alta
/// las filas correctas en una sola transacción, cada una con su sujeto (el del mismo NIF si ya existe) y
/// su código (el indicado o el siguiente libre). Las filas con error se devuelven con su línea y motivo.
/// </summary>
public sealed class ImportarClientes
{
    private readonly IRepositorioClientes _clientes;
    private readonly IdentidadTerceros _identidad;
    private readonly CuentasBancariasSujeto _cuentas;
    private readonly IUnidadDeTrabajoTerceros _unidadDeTrabajo;
    private readonly IReloj _reloj;
    private readonly IPermisosUsuario? _permisos;

    public ImportarClientes(IRepositorioClientes clientes, IdentidadTerceros identidad, CuentasBancariasSujeto cuentas, IUnidadDeTrabajoTerceros unidadDeTrabajo, IReloj reloj,
        IPermisosUsuario? permisos = null)
    {
        _clientes = clientes;
        _identidad = identidad;
        _cuentas = cuentas;
        _unidadDeTrabajo = unidadDeTrabajo;
        _reloj = reloj;
        _permisos = permisos;
    }

    public async Task<ResultadoImportacion> EjecutarAsync(
        Guid grupoId, IReadOnlyList<FilaImportacionCliente> filas, bool previsualizar, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(filas);

        var errores = new List<ErrorFila>();
        var validos = new List<(Cliente Cliente, DatosCliente Datos, string? Codigo)>();
        var codigosDelLote = new HashSet<string>(StringComparer.Ordinal);

        foreach (var fila in filas)
        {
            var d = fila.Datos;
            var direccion = Direccion.Crear(d.Calle, d.CodigoPostal, d.Poblacion, d.Provincia, d.Pais);
            var cliente = Cliente.Crear(grupoId, d.Nombre, d.NifFiscal, d.Email, direccion, d.PorcentajeIrpfDefecto, _reloj, nifIva: d.NifIva);
            if (cliente.EsFallo)
            {
                errores.Add(new ErrorFila(fila.Fila, cliente.Error.Mensaje));
                continue;
            }

            // El límite de riesgo importado queda en el historial con su origen.
            var limite = PermisoRiesgo.CambiarLimite(cliente.Valor, d.LimiteRiesgo, d.MotivoCambioLimite ?? "Importación de clientes", _permisos, _reloj);
            if (limite.EsFallo)
            {
                errores.Add(new ErrorFila(fila.Fila, limite.Error.Mensaje));
                continue;
            }

            // Condiciones de venta, notas y potencial: se validan ya para que la previsualización avise.
            var condiciones = CrearCliente.AplicarComercialYFiscal(cliente.Valor, d);
            if (condiciones.EsFallo)
            {
                errores.Add(new ErrorFila(fila.Fila, condiciones.Error.Mensaje));
                continue;
            }

            // El IBAN importado será la cuenta de domiciliación del cliente: se comprueba ya.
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
            if (codigo is not null && (!codigosDelLote.Add(codigo) || await _clientes.ExisteCodigoAsync(grupoId, codigo, null, ct).ConfigureAwait(false)))
            {
                errores.Add(new ErrorFila(fila.Fila, $"Ya existe un cliente con el código «{codigo}»."));
                continue;
            }

            validos.Add((cliente.Valor, d, codigo));
        }

        if (!previsualizar && validos.Count > 0)
        {
            // Un sujeto con dos filas en el lote toma la cuenta de la primera.
            var conCuenta = new HashSet<Guid>();
            foreach (var (cliente, d, codigo) in validos)
            {
                cliente.EstablecerNombreComercial(d.NombreComercial);
                var identidad = await _identidad.AsignarAsync(cliente, esAlta: true, null, cliente.NifIva, cliente.Direccion.Pais, ct).ConfigureAwait(false);
                if (identidad.EsFallo)
                {
                    throw new InvalidOperationException(identidad.Error.Mensaje); // ya validado arriba
                }

                if (!string.IsNullOrWhiteSpace(d.Iban) && cliente.SujetoId is { } sujetoId && conCuenta.Add(sujetoId))
                {
                    var cuenta = await _cuentas.AplicarIbanDeFichaAsync(grupoId, sujetoId, d.Iban, UsoCuentaBancaria.Cobros, ct).ConfigureAwait(false);
                    if (cuenta.EsFallo)
                    {
                        throw new InvalidOperationException(cuenta.Error.Mensaje); // ya validado arriba
                    }
                }

                cliente.EstablecerCodigoExacto(codigo ?? await _clientes.SiguienteCodigoAsync(grupoId, ct).ConfigureAwait(false));
                _clientes.Agregar(cliente);
            }

            await _unidadDeTrabajo.GuardarCambiosAsync(ct).ConfigureAwait(false);
        }

        return new ResultadoImportacion(filas.Count, validos.Count, previsualizar ? 0 : validos.Count, previsualizar, errores);
    }
}
