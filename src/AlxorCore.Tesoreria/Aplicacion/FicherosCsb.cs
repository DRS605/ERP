using System.Globalization;
using System.Text;
using AlxorCore.Facturacion.Aplicacion;
using AlxorCore.Gastos.Aplicacion;
using AlxorCore.Nucleo.Aplicacion;
using AlxorCore.Nucleo.Comun;
using AlxorCore.Nucleo.Resultados;
using AlxorCore.Nucleo.Tiempo;
using AlxorCore.Organizacion.Aplicacion.Puertos;
using AlxorCore.Terceros.Aplicacion;
using AlxorCore.Tesoreria.Dominio;

namespace AlxorCore.Tesoreria.Aplicacion;

/// <summary>
/// Constructor de registros de ancho fijo para los cuadernos AEB clásicos (texto plano). Cada línea
/// tiene una longitud exacta; los alfanuméricos se ajustan a la izquierda (rellenando con espacios) y
/// los numéricos a la derecha (rellenando con ceros). Se conserva la Ñ y se quitan los acentos.
/// </summary>
internal sealed class RegistroCsb
{
    private readonly StringBuilder _sb = new();

    public RegistroCsb Alfa(string? valor, int longitud)
    {
        var limpio = TextoAeat.Mayusculas(valor ?? string.Empty);
        limpio = limpio.Length > longitud ? limpio[..longitud] : limpio.PadRight(longitud);
        _sb.Append(limpio);
        return this;
    }

    /// <summary>Añade un importe en céntimos, sin signo, ajustado con ceros a la izquierda.</summary>
    public RegistroCsb Importe(decimal valor, int longitud)
    {
        var centimos = (long)Math.Round(valor * 100m, MidpointRounding.AwayFromZero);
        return Num(centimos, longitud);
    }

    public RegistroCsb Num(long valor, int longitud)
    {
        var s = valor.ToString(CultureInfo.InvariantCulture);
        s = s.Length > longitud ? s[^longitud..] : s.PadLeft(longitud, '0');
        _sb.Append(s);
        return this;
    }

    public RegistroCsb Ceros(int longitud) => Num(0, longitud);

    public RegistroCsb Espacios(int longitud)
    {
        _sb.Append(new string(' ', longitud));
        return this;
    }

    public string Construir(int longitud)
    {
        var s = _sb.ToString();
        return s.Length > longitud ? s[..longitud] : s.PadRight(longitud);
    }
}

/// <summary>Utilidades de texto para los ficheros AEB (mayúsculas sin acentos, conservando la Ñ).</summary>
internal static class TextoAeat
{
    public static string Mayusculas(string valor)
    {
        var sb = new StringBuilder(valor.Length);
        foreach (var c in valor.ToUpperInvariant())
        {
            sb.Append(c switch
            {
                'Á' => 'A', 'À' => 'A', 'Ä' => 'A', 'Â' => 'A',
                'É' => 'E', 'È' => 'E', 'Ë' => 'E', 'Ê' => 'E',
                'Í' => 'I', 'Ì' => 'I', 'Ï' => 'I', 'Î' => 'I',
                'Ó' => 'O', 'Ò' => 'O', 'Ö' => 'O', 'Ô' => 'O',
                'Ú' => 'U', 'Ù' => 'U', 'Ü' => 'U', 'Û' => 'U',
                'Ç' => 'C',
                _ => c,
            });
        }

        return sb.ToString();
    }
}

/// <summary>Resultado de generar un fichero bancario de ancho fijo (CSB/AEB).</summary>
/// <param name="RemesaId">Remesa de adeudos guardada (solo en el Cuaderno 19).</param>
public sealed record FicheroCsbDto(string Fichero, string NombreArchivo, int NumeroRegistros, decimal Total, IReadOnlyList<string> Omitidos, Guid? RemesaId = null, int? RemesaNumero = null,
    string? IbanCargo = null);

/// <summary>
/// Genera el <b>Cuaderno 19 clásico</b> (adeudos por domiciliación, texto AEB de 162 posiciones). Es un
/// formato heredado y sus offsets pueden variar por entidad: valídalo con el servicio de pruebas de tu
/// banco antes de usarlo en producción (para la mayoría de bancos el formato vigente es el SEPA XML
/// pain.008 / Norma 19.14, disponible en «Remesas SEPA»). Comparte con la remesa SEPA la elección de
/// vencimientos (un adeudo por vencimiento, sin repetir los que ya van en otra remesa) y queda guardado
/// como remesa con su número; los adeudos se agrupan en un bloque de ordenante por fecha de cargo.
/// </summary>
public sealed class GenerarCuaderno19
{
    private const int Longitud = 162;

    private readonly GenerarRemesaAdeudos _generar;
    private readonly IReloj _reloj;

    public GenerarCuaderno19(GenerarRemesaAdeudos generar, IReloj reloj)
    {
        _generar = generar;
        _reloj = reloj;
    }

    public async Task<Resultado<FicheroCsbDto>> EjecutarAsync(Guid empresaId, GenerarRemesaComando comando, CancellationToken ct = default)
    {
        var preparada = await _generar.PrepararAsync(empresaId, comando, FormatoRemesa.Cuaderno19, ct).ConfigureAwait(false);
        if (preparada.EsFallo)
        {
            return Resultado.Fallo<FicheroCsbDto>(preparada.Error);
        }

        var p = preparada.Valor;
        var hoy = DateOnly.FromDateTime(_reloj.AhoraUtc.UtcDateTime);
        var confeccion = hoy.ToString("ddMMyy", CultureInfo.InvariantCulture);
        var total = Redondeo.Dos(p.Adeudos.Sum(a => a.Adeudo.Importe));
        var nif = p.Acreedor.NifSufijo;

        var lineas = new List<string>
        {
            // Cabecera de presentador (código 51 · dato 80), con la fecha de confección.
            new RegistroCsb().Alfa("5180", 4).Alfa(nif, 12).Espacios(6).Alfa(p.Acreedor.RazonSocial, 40).Espacios(20).Alfa(confeccion, 6).Espacios(74).Construir(Longitud),
        };

        var orden = 1;
        var bloques = p.Adeudos.GroupBy(a => a.Adeudo.FechaCargo).OrderBy(g => g.Key).ToList();
        foreach (var bloque in bloques)
        {
            // Cabecera de ordenante (código 51 · dato 70), con la fecha de cargo del bloque.
            var cargo = bloque.Key.ToString("ddMMyy", CultureInfo.InvariantCulture);
            lineas.Add(new RegistroCsb().Alfa("5170", 4).Alfa(nif, 12).Espacios(6).Alfa(p.Acreedor.RazonSocial, 40).Alfa(cargo, 6).Espacios(4).Alfa(p.Acreedor.Iban, 34).Espacios(56).Construir(Longitud));
            foreach (var a in bloque)
            {
                // Registro individual de adeudo (código 56 · dato 70).
                lineas.Add(new RegistroCsb()
                    .Alfa("5670", 4).Alfa(nif, 12)
                    .Alfa(orden.ToString("D12", CultureInfo.InvariantCulture), 12)
                    .Alfa(a.Adeudo.ClienteNombre, 40).Alfa(a.Iban, 34)
                    .Importe(a.Adeudo.Importe, 10)
                    .Alfa(a.Adeudo.IdentificadorAdeudo, 16)
                    .Espacios(34).Construir(Longitud));
                orden++;
            }

            // Total de ordenante (código 58).
            var totalBloque = Redondeo.Dos(bloque.Sum(a => a.Adeudo.Importe));
            lineas.Add(new RegistroCsb().Alfa("5870", 4).Alfa(nif, 12).Espacios(72).Importe(totalBloque, 10).Num(bloque.Count(), 10).Espacios(54).Construir(Longitud));
        }

        // Total general (código 59): registros sin contar este.
        lineas.Add(new RegistroCsb().Alfa("5980", 4).Alfa(nif, 12).Espacios(72).Importe(total, 10).Num(p.Adeudos.Count, 10).Num(lineas.Count, 10).Espacios(44).Construir(Longitud));

        var fichero = string.Join("\r\n", lineas) + "\r\n";
        var nombre = string.Create(CultureInfo.InvariantCulture, $"cuaderno19-{p.Remesa.Numero:D4}-{hoy:yyyyMMdd}.txt");
        await _generar.GuardarAsync(p.Remesa, nombre, fichero, ct).ConfigureAwait(false);
        return Resultado.Ok(new FicheroCsbDto(fichero, nombre, p.Adeudos.Count, p.Remesa.Total, p.Omitidas, p.Remesa.Id, p.Remesa.Numero));
    }
}

/// <summary>
/// Genera un fichero de <b>Confirming (Cuaderno 68)</b> para que el banco gestione el pago a los
/// proveedores de los gastos indicados (texto AEB de 100 posiciones), con cargo en el banco propio elegido
/// (o el IBAN de los datos de cobro) y a la cuenta de las condiciones de cada proveedor o su predeterminada
/// para pagos. Formato heredado y dependiente de la entidad: valídalo con el servicio de pruebas de tu banco
/// antes de usarlo en producción.
/// </summary>
public sealed class GenerarConfirming
{
    private const int Longitud = 100;

    private readonly IConsultaGastos _gastos;
    private readonly IConsultaEmpresas _empresas;
    private readonly IRepositorioMovimientos _movimientos;
    private readonly DependenciasPago _dependencias;
    private readonly IReloj _reloj;

    public GenerarConfirming(IConsultaGastos gastos, IConsultaProveedores proveedores, IConsultaEmpresas empresas, IRepositorioMovimientos movimientos,
        IConsultaCuentasTerceros cuentas, ControlBloqueosTercero bloqueos, IReloj reloj, ICondicionesTerceros? condiciones = null,
        IRepositorioCuentasBancarias? bancos = null, IConsultaFormasPago? formasPago = null)
    {
        _gastos = gastos;
        _empresas = empresas;
        _movimientos = movimientos;
        _dependencias = new DependenciasPago(proveedores, cuentas, bloqueos, condiciones, bancos, formasPago);
        _reloj = reloj;
    }

    public async Task<Resultado<FicheroCsbDto>> EjecutarAsync(Guid empresaId, GenerarPagosComando comando, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(comando);
        var recogida = await Pagos.RecopilarAsync(empresaId, comando, _gastos, _empresas, _movimientos, _dependencias, transferencia: false, ct).ConfigureAwait(false);
        if (recogida.EsFallo)
        {
            return Resultado.Fallo<FicheroCsbDto>(recogida.Error);
        }

        var (empresa, cargo, pagos, omitidos) = recogida.Valor;
        var hoy = DateOnly.FromDateTime(_reloj.AhoraUtc.UtcDateTime);
        var fecha = (comando.FechaPago ?? hoy.AddDays(1)).ToString("ddMMyy", CultureInfo.InvariantCulture);
        var total = Redondeo.Dos(pagos.Sum(p => p.Importe));
        var nif = empresa.Nif;

        var lineas = new List<string>
        {
            // Registro de cabecera (tipo 01).
            new RegistroCsb().Alfa("01", 2).Alfa("68", 2).Alfa(nif, 12).Alfa(empresa.RazonSocial, 40).Alfa(fecha, 6).Alfa(cargo.Iban, 34).Construir(Longitud),
        };

        foreach (var p in pagos)
        {
            // Registro de detalle de proveedor/factura (tipo 02).
            lineas.Add(new RegistroCsb()
                .Alfa("02", 2).Alfa(nif, 12)
                .Alfa(p.Beneficiario, 40)
                .Alfa(p.Iban, 24)
                .Importe(p.Importe, 12)
                .Alfa(p.Concepto, 10).Construir(Longitud));
        }

        // Registro de totales (tipo 09).
        lineas.Add(new RegistroCsb().Alfa("09", 2).Alfa("68", 2).Importe(total, 14).Num(pagos.Count, 8).Espacios(74).Construir(Longitud));

        var fichero = string.Join("\r\n", lineas) + "\r\n";
        return Resultado.Ok(new FicheroCsbDto(fichero, $"confirming-{hoy:yyyyMMdd}.txt", pagos.Count, total, omitidos, IbanCargo: CuentaIban.Formatear(cargo.Iban)));
    }
}
