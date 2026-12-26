using AlxorCore.Organizacion.Aplicacion.Puertos;
using System.Text;
using AlxorCore.Facturacion.Aplicacion;
using AlxorCore.Gastos.Aplicacion;
using AlxorCore.Gastos.Dominio;
using AlxorCore.Nucleo.Aplicacion;
using AlxorCore.Nucleo.Comun;

namespace AlxorCore.Informes.Aplicacion;

/// <summary>Tipo de libro de IVA.</summary>
public enum TipoLibroIva
{
    /// <summary>IVA repercutido (facturas emitidas).</summary>
    Repercutido = 1,

    /// <summary>IVA soportado (gastos / facturas recibidas).</summary>
    Soportado = 2,
}

/// <summary>Asiento (fila) de un libro de IVA.</summary>
/// <param name="Fecha">La de expedición de la factura. En el libro de recibidas, la de su registro, que es la del periodo en que se deduce.</param>
/// <param name="Cuota">En el libro de recibidas, la que cobra el proveedor o la que autoliquida la empresa.</param>
/// <param name="Porcentaje">Tipo de IVA o de compensación de la compra (libro de recibidas, con una fila por cada tipo de la factura); null en el de expedidas, donde una factura puede llevar varios.</param>
/// <param name="TipoDocumento">
/// Libro de recibidas: «DUA» (o su liquidación complementaria o su rectificación), «Factura», «Recibo REAGP» (expedido por la empresa al agricultor), «Autofactura», «Rectificativa» o «Sin factura». En el de expedidas, la clave con la que
/// se declara: F1, F2 (simplificada), F3 (a cambio de simplificadas) o de R1 a R5.
/// </param>
/// <param name="Compensacion">Compensación del REAGP pagada en lugar de IVA (entonces la cuota de IVA es 0).</param>
/// <param name="FechaOperacion">Cuándo se entregó, si no fue el día de la factura (art. 63.3 del Reglamento del IVA).</param>
/// <param name="Rectifica">
/// Las facturas que corrige: si ocupa su lugar, su base y su cuota son la diferencia con ellas. En una F3, los tickets a cambio de los que se hizo: su base y su cuota ya están en
/// ellos, y aquí van a cero.
/// </param>
public sealed record AsientoIva(
    DateOnly Fecha, string Documento, string Tercero, string? Nif, decimal Base, decimal Cuota,
    decimal? Porcentaje = null, string? TipoDocumento = null, decimal Compensacion = 0m, DateOnly? FechaOperacion = null, string? Rectifica = null)
{
    /// <summary>El número con el que la empresa registró la factura de compra.</summary>
    public string? Registro { get; init; }

    /// <summary>Cuándo expidió el proveedor su factura.</summary>
    public DateOnly? FechaExpedicion { get; init; }

    /// <summary>La parte de la cuota que se deduce, antes de la prorrata.</summary>
    public decimal CuotaDeducible { get; init; }

    /// <summary>El recargo de equivalencia que cobra el proveedor.</summary>
    public decimal Recargo { get; init; }

    /// <summary>«Intracomunitaria», «Inversión del sujeto pasivo», «Importación», «Exenta» o «No sujeta». Null en una compra interior.</summary>
    public string? Operacion { get; init; }
}

/// <summary>
/// Libro de IVA de un periodo, con sus asientos y totales (la compensación del REAGP, aparte del IVA). <paramref name="Impuesto"/>
/// es «IVA» o «IGIC»: cada impuesto tiene su libro.
/// </summary>
public sealed record LibroIvaDto(
    TipoLibroIva Tipo, DateOnly Desde, DateOnly Hasta, IReadOnlyList<AsientoIva> Asientos, decimal TotalBase, decimal TotalCuota,
    decimal TotalCompensacion = 0m, string Impuesto = "IVA")
{
    public decimal TotalDeducible { get; init; }

    public decimal TotalRecargo { get; init; }
}

/// <summary>Caso de uso: generar un libro de IVA o de IGIC (repercutido o soportado) de un periodo.</summary>
public sealed class GenerarLibroIva
{
    private readonly IConsultaFacturas _facturas;
    private readonly IConsultaGastos _gastos;
    private readonly IConsultaUsoIva? _usoIva;
    private readonly IConsultaEmpresas? _empresas;

    public GenerarLibroIva(IConsultaFacturas facturas, IConsultaGastos gastos, IConsultaUsoIva? usoIva = null, IConsultaEmpresas? empresas = null)
    {
        _empresas = empresas;
        _facturas = facturas;
        _gastos = gastos;
        _usoIva = usoIva;
    }

    public async Task<LibroIvaDto> EjecutarAsync(Guid empresaId, TipoLibroIva tipo, DateOnly desde, DateOnly hasta, bool igic = false, CancellationToken ct = default)
    {
        List<AsientoIva> asientos;

        if (tipo == TipoLibroIva.Repercutido)
        {
            var facturas = await _facturas.ListarAsync(empresaId, ct).ConfigureAwait(false);
            // Cada factura va en el periodo en que se devenga su impuesto, el mismo que en las declaraciones, y una rectificativa por la diferencia.
            // Las que se hicieron a cambio de tickets tienen que estar, pero no suman: su impuesto es el de los tickets.
            asientos = EfectoDeFacturas.Calcular(facturas).Concat((await _facturas.ListarCanjesAsync(empresaId, ct).ConfigureAwait(false)).Where(f => EstadosVenta.Cuenta(f.Estado)))
                .Where(f => f.FechaDevengo >= desde && f.FechaDevengo <= hasta && (igic ? ImpuestoIndirecto.LlevaIgic(f) : ImpuestoIndirecto.LlevaIva(f)))
                .OrderBy(f => f.FechaEmision).ThenBy(f => f.NumeroCompleto)
                .Select(f => new AsientoIva(f.FechaEmision, f.NumeroCompleto, f.ClienteNombre, f.ClienteNif,
                    f.Canjeados.Count > 0 ? 0m : igic ? f.BaseIgic : f.BaseSinIgic, f.Canjeados.Count > 0 ? 0m : igic ? f.CuotaIgic : f.CuotaSinIgic,
                    TipoDocumento: f.CodigoTipo,
                    FechaOperacion: f.FechaOperacion == f.FechaEmision ? null : f.FechaOperacion,
                    Rectifica: string.Join(", ", f.Rectificadas.Select(r => r.Numero).Concat(f.Canjeados.Select(t => t.Numero))) is { Length: > 0 } de ? de : null))
                .ToList();
        }
        else
        {
            var gastos = await _gastos.ListarAsync(empresaId, ct).ConfigureAwait(false);
            var compensaciones = await CompensacionesReagp.CargarAsync(empresaId, _usoIva, ct).ConfigureAwait(false);
            var empresa = _empresas is null ? null : await _empresas.ObtenerAsync(empresaId, ct).ConfigureAwait(false);
            asientos = ImportacionesEnLibros.Recibidas(gastos.Where(g => EstadosGasto.Computa(g.Estado)).ToList(), empresa)
                .Where(g => g.Fecha >= desde && g.Fecha <= hasta && ImpuestoIndirecto.EsIgic(g) == igic)
                .OrderBy(g => g.Fecha).ThenBy(g => g.NumeroCompleto, StringComparer.Ordinal)
                // Libro de recibidas: el nº con el que el proveedor expidió la factura y su NIF (el concepto
                // solo si el gasto no tiene factura, p. ej. un tique), con una fila por cada tipo. En una compra a un
                // agricultor del REAGP lo pagado es la compensación, que va en su columna y no como cuota de IVA.
                .SelectMany(g => ImpuestoRecibido.De([g], compensaciones))
                .Select(f => new AsientoIva(
                    f.Gasto.Fecha, string.IsNullOrWhiteSpace(f.Gasto.NumeroFacturaProveedor) ? f.Gasto.Concepto : f.Gasto.NumeroFacturaProveedor,
                    f.Gasto.ProveedorTexto ?? string.Empty, f.Gasto.ProveedorNif, f.Fila.Base, f.Compensacion ? 0m : f.Fila.Cuota,
                    f.Fila.PorcentajeIva, TipoDocumento(f.Gasto), f.Compensacion ? f.Fila.Cuota : 0m,
                    FechaOperacion: f.Gasto.FechaOperacion)
                {
                    Registro = f.Gasto.NumeroCompleto, FechaExpedicion = f.Gasto.FechaFactura ?? f.Gasto.Fecha,
                    CuotaDeducible = f.Compensacion ? 0m : f.Fila.CuotaDeducible, Recargo = f.Fila.Recargo,
                    Operacion = Operacion(ImportacionesEnLibros.SinDeclaracion(f.Gasto) && f.Fila.Operacion == OperacionCompra.NoSujeta ? OperacionCompra.Importacion : f.Fila.Operacion),
                    Rectifica = f.Gasto.Rectificacion is { Facturas.Count: > 0 } r ? string.Join(", ", r.Facturas.Select(x => x.Numero)) : f.Gasto.Dua?.Anterior?.Numero,
                })
                .ToList();
        }

        var totalBase = Redondeo.Dos(asientos.Sum(a => a.Base));
        var totalCuota = Redondeo.Dos(asientos.Sum(a => a.Cuota));
        var totalCompensacion = Redondeo.Dos(asientos.Sum(a => a.Compensacion));
        return new LibroIvaDto(tipo, desde, hasta, asientos, totalBase, totalCuota, totalCompensacion, igic ? "IGIC" : "IVA")
        {
            TotalDeducible = Redondeo.Dos(asientos.Sum(a => a.CuotaDeducible)), TotalRecargo = Redondeo.Dos(asientos.Sum(a => a.Recargo)),
        };
    }

    private static string? Operacion(OperacionCompra operacion) => operacion switch
    {
        OperacionCompra.Intracomunitaria => "Intracomunitaria",
        OperacionCompra.InversionSujetoPasivo => "Inversión del sujeto pasivo",
        OperacionCompra.Importacion => "Importación",
        OperacionCompra.Exenta => "Exenta",
        OperacionCompra.NoSujeta => "No sujeta",
        _ => null,
    };

    /// <summary>Qué documento respalda el gasto en el libro de recibidas.</summary>
    public static string TipoDocumento(GastoDto gasto)
    {
        ArgumentNullException.ThrowIfNull(gasto);
        return gasto.DocumentoExpedido switch
        {
            _ when gasto.Dua is { } dua => ImportacionesEnLibros.Documento(dua),
            nameof(DocumentoExpedido.ReciboCompensacion) => gasto.Rectificacion is null ? "Recibo REAGP" : "Recibo REAGP rectificativo",
            nameof(DocumentoExpedido.Autofactura) => gasto.Rectificacion is null ? "Autofactura" : "Autofactura rectificativa",
            _ when gasto.Rectificacion is not null => "Rectificativa",
            _ => string.IsNullOrWhiteSpace(gasto.NumeroFacturaProveedor) ? "Sin factura" : "Factura",
        };
    }
}

/// <summary>Genera el CSV de un libro de IVA para la gestoría (separador «;», decimales con coma).</summary>
public static class ExportadorLibroIvaCsv
{
    public static string Generar(LibroIvaDto libro)
    {
        ArgumentNullException.ThrowIfNull(libro);

        if (libro.Tipo == TipoLibroIva.Soportado)
        {
            return GenerarRecibidas(libro);
        }

        var sb = new StringBuilder();
        sb.AppendLine($"Fecha;Fecha de operación;Documento;Tipo;Rectifica a;Tercero;NIF;Base;Cuota {libro.Impuesto}");

        foreach (var a in libro.Asientos)
        {
            sb.Append(a.Fecha.ToString("dd/MM/yyyy")).Append(';')
                .Append(a.FechaOperacion?.ToString("dd/MM/yyyy")).Append(';')
                .Append(Escapar(a.Documento)).Append(';')
                .Append(a.TipoDocumento).Append(';')
                .Append(Escapar(a.Rectifica ?? string.Empty)).Append(';')
                .Append(Escapar(a.Tercero)).Append(';')
                .Append(Escapar(a.Nif ?? string.Empty)).Append(';')
                .Append(Redondeo.Formatear(a.Base)).Append(';')
                .Append(Redondeo.Formatear(a.Cuota)).Append('\n');
        }

        sb.Append("TOTALES;;;;;;;")
            .Append(Redondeo.Formatear(libro.TotalBase)).Append(';')
            .Append(Redondeo.Formatear(libro.TotalCuota)).Append('\n');

        return sb.ToString();
    }

    /// <summary>Libro de recibidas: con el tipo de documento, el porcentaje y la compensación del REAGP en su columna.</summary>
    private static string GenerarRecibidas(LibroIvaDto libro)
    {
        var sb = new StringBuilder();
        sb.AppendLine($"Registro;Fecha de registro;Fecha de expedición;Fecha de operación;Documento;Tipo de documento;Rectifica a;Tercero;NIF;Operación;Base;% {libro.Impuesto} o compensación;Cuota {libro.Impuesto};Cuota deducible;Recargo de equivalencia;Compensación REAGP");

        foreach (var a in libro.Asientos)
        {
            sb.Append(Escapar(a.Registro ?? string.Empty)).Append(';')
                .Append(a.Fecha.ToString("dd/MM/yyyy")).Append(';')
                .Append((a.FechaExpedicion ?? a.Fecha).ToString("dd/MM/yyyy")).Append(';')
                .Append(a.FechaOperacion?.ToString("dd/MM/yyyy")).Append(';')
                .Append(Escapar(a.Documento)).Append(';')
                .Append(Escapar(a.TipoDocumento ?? string.Empty)).Append(';')
                .Append(Escapar(a.Rectifica ?? string.Empty)).Append(';')
                .Append(Escapar(a.Tercero)).Append(';')
                .Append(Escapar(a.Nif ?? string.Empty)).Append(';')
                .Append(a.Operacion).Append(';')
                .Append(Redondeo.Formatear(a.Base)).Append(';')
                .Append(a.Porcentaje is { } p ? Redondeo.FormatearCompacto(p) : string.Empty).Append(';')
                .Append(Redondeo.Formatear(a.Cuota)).Append(';')
                .Append(Redondeo.Formatear(a.CuotaDeducible)).Append(';')
                .Append(Redondeo.Formatear(a.Recargo)).Append(';')
                .Append(Redondeo.Formatear(a.Compensacion)).Append('\n');
        }

        sb.Append("TOTALES;;;;;;;;;;")
            .Append(Redondeo.Formatear(libro.TotalBase)).Append(";;")
            .Append(Redondeo.Formatear(libro.TotalCuota)).Append(';')
            .Append(Redondeo.Formatear(libro.TotalDeducible)).Append(';')
            .Append(Redondeo.Formatear(libro.TotalRecargo)).Append(';')
            .Append(Redondeo.Formatear(libro.TotalCompensacion)).Append('\n');

        return sb.ToString();
    }

    private static string Escapar(string valor) =>
        valor.Contains(';', StringComparison.Ordinal) || valor.Contains('"', StringComparison.Ordinal)
            ? "\"" + valor.Replace("\"", "\"\"", StringComparison.Ordinal) + "\""
            : valor;
}
