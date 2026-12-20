using AlxorCore.Gastos.Aplicacion;
using AlxorCore.Nucleo.Comun;
using AlxorCore.Nucleo.Resultados;
using AlxorCore.Organizacion.Aplicacion.Modelos;
using AlxorCore.Organizacion.Aplicacion.Puertos;
using AlxorCore.Terceros.Aplicacion;
using AlxorCore.Terceros.Dominio;
using AlxorCore.Tesoreria.Dominio;

namespace AlxorCore.Tesoreria.Aplicacion;

/// <summary>
/// Un pago a un proveedor (línea de una remesa de transferencias o de confirming). La cuenta es la
/// predeterminada para pagos de su sujeto; <paramref name="Titular"/> es el nombre que figura como
/// beneficiario (el titular de la cuenta o, si no lo tiene, el del proveedor).
/// </summary>
public sealed record PagoProveedor(string Referencia, string ProveedorNombre, string? Iban, decimal Importe, string Concepto, string? Bic = null, string? Titular = null)
{
    /// <summary>Nombre del beneficiario en el fichero.</summary>
    public string Beneficiario => string.IsNullOrWhiteSpace(Titular) ? ProveedorNombre : Titular;
}

/// <summary>Recopila los pagos pendientes a proveedores para las remesas de pago. Compartido.</summary>
internal static class Pagos
{
    public static async Task<Resultado<(EmpresaDto Empresa, List<PagoProveedor> Lista, List<string> Omitidos)>> RecopilarAsync(
        Guid empresaId, GenerarPagosComando comando, IConsultaGastos gastos, IConsultaProveedores proveedores,
        IConsultaEmpresas empresas, IRepositorioMovimientos movimientos, IConsultaCuentasTerceros cuentas, bool exigeIban, CancellationToken ct,
        ControlBloqueosTercero? bloqueos = null)
    {
        if (comando.GastoIds is null || comando.GastoIds.Count == 0)
        {
            return Resultado.Fallo<(EmpresaDto, List<PagoProveedor>, List<string>)>(Error.Validacion("pagos.sin_gastos", "Selecciona al menos un gasto para pagar."));
        }

        var empresa = await empresas.ObtenerAsync(empresaId, ct).ConfigureAwait(false);
        if (empresa is null)
        {
            return Resultado.Fallo<(EmpresaDto, List<PagoProveedor>, List<string>)>(Error.NoEncontrado("empresa.no_encontrada", "La empresa no existe."));
        }

        if (string.IsNullOrWhiteSpace(empresa.Iban))
        {
            return Resultado.Fallo<(EmpresaDto, List<PagoProveedor>, List<string>)>(Error.Validacion("pagos.empresa_sin_iban", "Configura el IBAN de la empresa (Ajustes → Datos de cobro)."));
        }

        var lista = new List<PagoProveedor>();
        var omitidos = new List<string>();
        foreach (var gastoId in comando.GastoIds)
        {
            var gasto = await gastos.ObtenerAsync(gastoId, ct).ConfigureAwait(false);
            if (gasto is null)
            {
                omitidos.Add($"{gastoId}: gasto no encontrado.");
                continue;
            }

            var liquidado = await movimientos.SumaAsync(TipoDocumentoTesoreria.Gasto, gastoId, ct).ConfigureAwait(false);
            var pendiente = Redondeo.Dos(gasto.Total - liquidado);
            if (pendiente <= 0m)
            {
                omitidos.Add($"{gasto.Concepto}: ya está pagado.");
                continue;
            }

            var proveedor = gasto.ProveedorId is { } pid ? await proveedores.ObtenerAsync(pid, ct).ConfigureAwait(false) : null;
            var cuenta = proveedor?.SujetoId is { } sujetoId
                ? (await cuentas.PredeterminadasAsync([sujetoId], UsoCuentaBancaria.Pagos, ct).ConfigureAwait(false)).GetValueOrDefault(sujetoId)
                : null;
            var nombre = proveedor?.Nombre ?? gasto.ProveedorTexto ?? gasto.Concepto;

            // Proveedor con los pagos bloqueados (o bloqueado para todo): no entra en la remesa.
            if (proveedor is not null && bloqueos is not null
                && await bloqueos.ProveedorAsync(proveedor, ProcesoBloqueado.Pagos, comando.FechaPago, ct).ConfigureAwait(false) is { } bloqueo)
            {
                omitidos.Add($"{gasto.Concepto}: {bloqueo.Mensaje}");
                continue;
            }
            if (exigeIban)
            {
                var motivo = cuenta is null ? "el proveedor no tiene cuenta para pagarle (pestaña Bancos)."
                    : !CuentaIban.EsValido(cuenta.Iban) ? $"el IBAN {CuentaIban.Formatear(cuenta.Iban)} de {nombre} no es válido; corrígelo en su pestaña Bancos."
                    : !CuentaIban.EsSepa(cuenta.Iban) ? $"la cuenta {CuentaIban.Formatear(cuenta.Iban)} de {nombre} no es de la zona SEPA."
                    : null;
                if (motivo is not null)
                {
                    omitidos.Add($"{gasto.Concepto}: {motivo}");
                    continue;
                }
            }

            lista.Add(new PagoProveedor(gastoId.ToString("N")[..12], nombre, cuenta?.Iban, pendiente, gasto.Concepto, cuenta?.Bic, cuenta?.Titular));
        }

        if (lista.Count == 0)
        {
            return Resultado.Fallo<(EmpresaDto, List<PagoProveedor>, List<string>)>(Error.Validacion("pagos.sin_pagos", "Ninguno de los gastos seleccionados se puede pagar. " + string.Join(" ", omitidos)));
        }

        return Resultado.Ok((empresa, lista, omitidos));
    }
}
