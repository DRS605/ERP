using System.Globalization;
using AlxorCore.Organizacion.Aplicacion.Modelos;
using AlxorCore.Tesoreria.Dominio;

namespace AlxorCore.Tesoreria.Aplicacion;

/// <summary>El fichero de confirming: las órdenes de pago a proveedores que gestiona la entidad.</summary>
internal static class FicheroConfirming
{
    private const int Longitud = 100;

    public static string Construir(RemesaPago remesa, EmpresaDto empresa, CuentaCargoPago cargo)
    {
        var nif = cargo.Sufijo is null ? empresa.Nif : cargo.NifSufijo(empresa.Nif);
        var transferencias = remesa.Transferencias.Where(t => t.Primera.Estado == EstadoLineaPago.Incluida).ToList();
        var lineas = new List<string>
        {
            new RegistroCsb().Alfa("01", 2).Alfa("68", 2).Alfa(nif, 12).Alfa(empresa.RazonSocial, 40).Alfa(remesa.FechaEjecucion.ToString("ddMMyy", CultureInfo.InvariantCulture), 6).Alfa(remesa.IbanCargo, 34).Construir(Longitud),
        };
        lineas.AddRange(transferencias.Select(t => new RegistroCsb().Alfa("02", 2).Alfa(nif, 12).Alfa(t.Primera.Beneficiario, 40).Alfa(t.Primera.Iban, 24).Importe(t.Importe, 12).Alfa(t.Primera.Referencia, 10).Construir(Longitud)));
        lineas.Add(new RegistroCsb().Alfa("09", 2).Alfa("68", 2).Importe(transferencias.Sum(t => t.Importe), 14).Num(transferencias.Count, 8).Espacios(74).Construir(Longitud));
        return string.Join("\r\n", lineas) + "\r\n";
    }
}
