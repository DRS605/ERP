using System.Globalization;
using System.Text;
using AlxorCore.Nucleo.Comun;
using AlxorCore.Organizacion.Aplicacion.Modelos;
using AlxorCore.Terceros.Aplicacion;
using AlxorCore.Tesoreria.Dominio;

namespace AlxorCore.Tesoreria.Aplicacion;

/// <summary>Los datos del proveedor que pide el banco para gestionar sus pagos por confirming.</summary>
internal sealed record ProveedorDeConfirming(string Nombre, string? Nif, string Domicilio, string CodigoPostal, string Poblacion, string Provincia, string Pais, string? Email)
{
    public bool Nacional => string.Equals(Pais, "ES", StringComparison.OrdinalIgnoreCase);

    /// <summary>Lo que la norma da por obligatorio y no está en su ficha.</summary>
    public IReadOnlyList<string> Falta =>
        new[] { (Nif, "NIF"), (Domicilio, "domicilio"), (Nacional ? CodigoPostal : "-", "código postal"), (Poblacion, "población"), (Email, "correo electrónico") }
            .Where(d => string.IsNullOrWhiteSpace(d.Item1)).Select(d => d.Item2).ToList();

    public static ProveedorDeConfirming De(ProveedorDto p, string? email) =>
        new(p.Nombre, string.IsNullOrWhiteSpace(p.NifFiscal) ? p.NifIva : p.NifFiscal, p.Calle, p.CodigoPostal, p.Poblacion, p.Provincia, string.IsNullOrWhiteSpace(p.Pais) ? "ES" : p.Pais, email);
}

/// <summary>
/// El fichero de confirming: las órdenes de pago a proveedores que gestiona la entidad, en el formato que admita. El estándar de la Asociación Española de Factoring (registros de 250 posiciones) o el
/// del Cuaderno 68 (registros de 100).
/// </summary>
internal static class FicheroConfirming
{
    /// <summary>Con el Cuaderno 68, cada pago tiene un número de siete cifras: cuatro son de la remesa y tres, del pago.</summary>
    public const int PagosMaximosCuaderno68 = 999;

    private const int LineasPorPago = 29;

    /// <param name="proveedores">Por su identificador. De los que no están se usan los datos de la propia remesa.</param>
    public static string Construir(RemesaPago remesa, EmpresaDto empresa, CuentaCargoPago cargo, IReadOnlyDictionary<Guid, ProveedorDeConfirming> proveedores)
    {
        var lineas = cargo.Confirming == FormatoConfirming.Cuaderno68 ? Cuaderno68(remesa, empresa, cargo, proveedores) : Estandar(remesa, empresa, cargo, proveedores);
        return string.Join("\r\n", lineas) + "\r\n";
    }

    /// <summary>Los pagos que lleva con el Cuaderno 68, en el que ninguno puede detallar más de 29 facturas.</summary>
    public static int PagosCuaderno68(RemesaPago remesa) => remesa.Transferencias.Where(Va).Sum(t => (t.Lineas.Count + LineasPorPago - 1) / LineasPorPago);

    private static bool Va(TransferenciaDeRemesa t) => t.Primera.Estado == EstadoLineaPago.Incluida;

    private static ProveedorDeConfirming ProveedorDe(LineaRemesaPago l, IReadOnlyDictionary<Guid, ProveedorDeConfirming> proveedores) =>
        l.ProveedorId is { } id && proveedores.TryGetValue(id, out var suyo) ? suyo : new ProveedorDeConfirming(l.ProveedorNombre, null, string.Empty, string.Empty, string.Empty, string.Empty, "ES", null);

    /// <summary>El número de la factura del proveedor, con el de su vencimiento si tiene varios.</summary>
    private static string Factura(LineaRemesaPago l, int longitud)
    {
        var vencimiento = l.TotalVencimientos > 1 ? string.Create(CultureInfo.InvariantCulture, $"/{l.NumeroVencimiento}") : string.Empty;
        var numero = l.Referencia.Trim();
        return (numero.Length + vencimiento.Length <= longitud ? numero : numero[^(longitud - vencimiento.Length)..]) + vencimiento;
    }

    // Formato estándar de confirming de la Asociación Española de Factoring (febrero de 2017).
    private static List<string> Estandar(RemesaPago remesa, EmpresaDto empresa, CuentaCargoPago cargo, IReadOnlyDictionary<Guid, ProveedorDeConfirming> proveedores)
    {
        const int Longitud = 250;
        var lineas = new List<string>
        {
            new RegistroCsb().Alfa("1", 1).Alfa(empresa.RazonSocial, 50).Alfa(empresa.Nif, 15).Espacios(8).Alfa(Fecha(remesa.FechaEjecucion), 8).Alfa(cargo.ContratoConfirming ?? cargo.Sufijo ?? "000", 20)
                .Alfa(remesa.IbanCargo, 34).Alfa("EUR", 3).Alfa("1", 1).Alfa(string.Create(CultureInfo.InvariantCulture, $"REMESA {remesa.Numero}"), 30).Alfa("FU", 2).Construir(Longitud),
            new RegistroCsb().Alfa("2", 1).Alfa(empresa.Calle, 65).Alfa(empresa.Poblacion, 40).Alfa(empresa.CodigoPostal, 10).Construir(Longitud),
        };
        var porProveedor = remesa.Transferencias.Where(Va).SelectMany(t => t.Lineas.Select(l => (Transferencia: t.Identificador, Linea: l)))
            .GroupBy(l => (l.Linea.ProveedorId, l.Linea.ProveedorNombre, l.Linea.Iban)).ToList();
        foreach (var grupo in porProveedor)
        {
            var p = ProveedorDe(grupo.First().Linea, proveedores);
            var iban = grupo.Key.Iban;
            var fuera = iban is not null && !iban.StartsWith("ES", StringComparison.OrdinalIgnoreCase);
            lineas.Add(new RegistroCsb().Alfa("3", 1).Alfa(p.Nombre, 70).Alfa(p.Nif, 20).Alfa(p.Domicilio, 65).Alfa(p.Poblacion, 40).Alfa(p.CodigoPostal, 10).Alfa(p.Pais, 2).Construir(Longitud));
            lineas.Add(new RegistroCsb().Alfa("4", 1).Tal(p.Email, 50).Construir(Longitud));
            lineas.Add(new RegistroCsb().Alfa("5", 1).Alfa(iban is null ? "C" : "T", 1).Alfa(iban, 34).Alfa(iban is null ? null : grupo.First().Linea.Bic ?? EntidadesBancarias.DeIban(iban)?.Bic, 11).Espacios(34)
                .Alfa(fuera ? iban![..2] : null, 2).Construir(Longitud));
            lineas.AddRange(grupo.Select(l => new RegistroCsb().Alfa("6", 1).Alfa(Factura(l.Linea, 20), 20).Alfa(l.Linea.Importe < 0m ? "-" : "+", 1).Importe(Math.Abs(l.Linea.Importe), 15)
                .Alfa(Fecha(l.Linea.FechaDocumento), 8).Alfa(Fecha(l.Linea.FechaCargo), 8).Espacios(8).Alfa(l.Transferencia, 16).Construir(Longitud)));
        }

        lineas.Add(new RegistroCsb().Alfa("7", 1).Num(porProveedor.Count, 12).Importe(porProveedor.Sum(g => g.Sum(l => l.Linea.Importe)), 15).Construir(Longitud));
        return lineas;

        static string Fecha(DateOnly dia) => dia.ToString("yyyyMMdd", CultureInfo.InvariantCulture);
    }

    // Órdenes para la emisión de pagos a proveedores basadas en el Cuaderno 68 (Grupo Cooperativo Cajamar, marzo de 2016).
    private static List<string> Cuaderno68(RemesaPago remesa, EmpresaDto empresa, CuentaCargoPago cargo, IReadOnlyDictionary<Guid, ProveedorDeConfirming> proveedores)
    {
        const int Longitud = 100;
        var (nif, sufijo) = (empresa.Nif.Trim().PadLeft(9), cargo.Sufijo ?? "000");
        var lineas = new List<string>
        {
            Comun("03", null, "001").Alfa(remesa.FechaEjecucion.ToString("ddMMyy", CultureInfo.InvariantCulture), 6).Espacios(9).Alfa(remesa.IbanCargo, 24).Construir(Longitud),
        };
        var pagos = remesa.Transferencias.Where(Va).SelectMany(t => t.Lineas.Chunk(LineasPorPago))
            .Select(p => (Lineas: p, Proveedor: ProveedorDe(p[0], proveedores))).OrderBy(p => p.Proveedor.Nif, StringComparer.Ordinal).ToList();
        var orden = 0;
        foreach (var (detalle, p) in pagos)
        {
            var iban = detalle[0].Iban;
            var pago = NumeroDePago(remesa.Numero, ++orden, p.Nacional);
            lineas.Add(Suyo("010").Alfa(p.Nombre, 40).Construir(Longitud));
            lineas.Add(Suyo("011").Alfa(p.Domicilio, 45).Construir(Longitud));
            lineas.Add(Suyo("012").Alfa(p.Nacional ? p.CodigoPostal : null, 5).Alfa(p.Poblacion, 40).Construir(Longitud));
            lineas.Add(Suyo("013").Alfa(p.Nacional ? null : p.CodigoPostal, 9).Alfa(p.Provincia, 30).Alfa(NombresDePais.En(null, p.Pais), 20).Construir(Longitud));
            lineas.Add(Suyo("014").Alfa(pago, 8).Alfa(Fecha(detalle[0].FechaCargo), 8).Importe(detalle.Sum(l => l.Importe), 12).Alfa("0", 1).Construir(Longitud));
            lineas.AddRange(detalle.Select((l, i) => Suyo(string.Create(CultureInfo.InvariantCulture, $"{15 + i:D3}")).Alfa(pago, 8).Alfa(Factura(l, 12), 12).Alfa(Fecha(l.FechaDocumento), 8).Importe(Math.Abs(l.Importe), 12)
                .Alfa(l.Importe < 0m ? "D" : "H", 1).Alfa((l.Importe < 0m ? "ABONO " : "FACTURA ") + Factura(l, 18), 26).Construir(Longitud)));
            if (iban is not null)
            {
                lineas.Add(Suyo("044").Alfa(iban, 34).Alfa(detalle[0].Bic ?? EntidadesBancarias.DeIban(iban)?.Bic, 35).Construir(Longitud));
            }

            if (!string.IsNullOrWhiteSpace(p.Email))
            {
                lineas.Add(Suyo("045").Tal(p.Email, 69).Construir(Longitud));
            }

            RegistroCsb Suyo(string dato) => Comun("06", p.Nif, dato);
        }

        lineas.Add(Comun("08", null, null).Importe(pagos.Sum(p => p.Lineas.Sum(l => l.Importe)), 12).Num(lineas.Count + 1, 10).Construir(Longitud));
        return lineas;

        RegistroCsb Comun(string registro, string? beneficiario, string? dato) => new RegistroCsb().Alfa(registro, 2).Alfa("59", 2).Alfa(nif, 9).Alfa(sufijo, 3).Alfa(beneficiario, 12).Alfa(dato, 3);

        static string Fecha(DateOnly dia) => dia.ToString("ddMMyyyy", CultureInfo.InvariantCulture);
    }

    /// <summary>
    /// El número de pago del Cuaderno 68: siete cifras y una de control, el resto de dividir entre 7 el código de identificación (9000 si el beneficiario es residente y 9100 si no) seguido del número.
    /// </summary>
    internal static string NumeroDePago(int remesa, int orden, bool residente)
    {
        var numero = (remesa % 10_000 * 1_000) + orden;
        var control = (((residente ? 9000L : 9100L) * 10_000_000L) + numero) % 7L;
        return string.Create(CultureInfo.InvariantCulture, $"{numero:D7}{control}");
    }
}
