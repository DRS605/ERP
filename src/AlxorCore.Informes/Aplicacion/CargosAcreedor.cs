using System.Globalization;
using AlxorCore.Documentos.Aplicacion;
using AlxorCore.Facturacion.Aplicacion;
using AlxorCore.Facturacion.Dominio;
using AlxorCore.Nucleo.Comun;
using AlxorCore.Nucleo.Resultados;
using static AlxorCore.Informes.Aplicacion.FormatoPrecios;

namespace AlxorCore.Informes.Aplicacion;

/// <summary>Qué documentos cuentan en los cargos por acreedor.</summary>
public enum SituacionCargoAcreedor
{
    Todo = 0,
    Facturado = 1,

    /// <summary>Lo entregado con un albarán que aún no se ha facturado, o que se cerró sin factura.</summary>
    SinFacturar = 2,
}

/// <param name="Acreedores">Los que tienen algo entre esos días, por nombre, con lo suyo por fecha.</param>
public sealed record CargosAcreedorDto(DateOnly Desde, DateOnly Hasta, SituacionCargoAcreedor Situacion, decimal Total, IReadOnlyList<AcreedorConCargosDto> Acreedores);

public sealed record AcreedorConCargosDto(Guid AcreedorId, string Acreedor, decimal Total, IReadOnlyList<CargoDeAcreedor> Cargos);

/// <summary>Lo que hay que pagar a transportistas, aseguradoras, agentes… por los cargos de los documentos de venta, para casarlo con sus facturas.</summary>
public sealed class ConsultarCargosAcreedor
{
    private readonly IConsultaCargosAcreedor _consulta;

    public ConsultarCargosAcreedor(IConsultaCargosAcreedor consulta) => _consulta = consulta;

    public async Task<Resultado<CargosAcreedorDto>> EjecutarAsync(Guid empresaId, DateOnly desde, DateOnly hasta, Guid? acreedorId, SituacionCargoAcreedor situacion, CancellationToken ct = default)
    {
        if (hasta < desde)
        {
            return Resultado.Fallo<CargosAcreedorDto>(Error.Validacion("informe.fechas", "El día final no puede ser anterior al inicial."));
        }

        var cargos = await _consulta.ListarAsync(empresaId, desde, hasta, acreedorId, situacion != SituacionCargoAcreedor.SinFacturar, situacion != SituacionCargoAcreedor.Facturado, ct).ConfigureAwait(false);

        // Si le cambiaron el nombre, el del último documento.
        var acreedores = cargos.GroupBy(c => c.AcreedorId)
            .Select(g => new AcreedorConCargosDto(g.Key, g.MaxBy(c => c.Fecha)!.Acreedor, g.Sum(c => c.Importe), g.OrderBy(c => c.Fecha).ThenBy(c => c.Documento, StringComparer.Ordinal).ToList()))
            .OrderBy(a => Plano(a.Acreedor), StringComparer.Ordinal).ToList();
        return Resultado.Ok(new CargosAcreedorDto(desde, hasta, situacion, acreedores.Sum(a => a.Total), acreedores));
    }
}

/// <summary>Los conceptos por acreedor en papel y en hoja de cálculo.</summary>
public static class ImpresoCargosAcreedor
{
    public static InformePdf Pdf(CargosAcreedorDto datos)
    {
        ArgumentNullException.ThrowIfNull(datos);
        var filas = new List<IReadOnlyList<string>>();
        var estilos = new List<string>();
        foreach (var a in datos.Acreedores)
        {
            filas.Add([a.Acreedor, "", "", "", "", ""]);
            estilos.Add(EstiloFilaInforme.Grupo);
            foreach (var c in a.Cargos)
            {
                filas.Add([Fecha(c.Fecha), Documento(c), c.Cliente, c.Concepto, Cobrado(c.Destino), Redondeo.Formatear(c.Importe)]);
                estilos.Add("");
            }

            // En la columna más ancha, que en la de la fecha un nombre largo se partiría.
            filas.Add(["", "", $"Total de {a.Acreedor}", "", "", Redondeo.Formatear(a.Total)]);
            estilos.Add(EstiloFilaInforme.Subtotal);
        }

        var situacion = datos.Situacion switch { SituacionCargoAcreedor.Facturado => "Facturado", SituacionCargoAcreedor.SinFacturar => "Entregado sin facturar", _ => "Facturado y entregado sin facturar" };
        return new InformePdf("CONCEPTOS POR ACREEDOR", $"Del {Fecha(datos.Desde)} al {Fecha(datos.Hasta)} · {situacion} · Importes sin IVA",
            [Col("Fecha", 1.3f), Col("Documento", 2.1f), Col("Cliente", 2.8f), Col("Concepto", 2.4f), Col("Repercusión", 1.7f), Cifra("Importe", 1.3f)],
            filas, datos.Acreedores.Count > 0 ? ["Total", "", "", "", "", Redondeo.Formatear(datos.Total)] : null, estilos);
    }

    public static string Csv(CargosAcreedorDto datos)
    {
        ArgumentNullException.ThrowIfNull(datos);
        return FormatoPrecios.Csv(["Acreedor", "Fecha", "Tipo de documento", "Documento", "Cliente", "Concepto", "Repercusión", "Importe"],
            datos.Acreedores.SelectMany(a => a.Cargos.Select(c => new string?[]
                { a.Acreedor, Fecha(c.Fecha), c.EsAlbaran ? "Albarán" : "Factura", c.Documento, c.Cliente, c.Concepto, Cobrado(c.Destino), Num(c.Importe) })));
    }

    /// <summary>«conceptos-acreedor-20261201-20261224.pdf».</summary>
    public static string NombreArchivo(CargosAcreedorDto datos, string extension)
    {
        ArgumentNullException.ThrowIfNull(datos);
        return string.Create(CultureInfo.InvariantCulture, $"conceptos-acreedor-{datos.Desde:yyyyMMdd}-{datos.Hasta:yyyyMMdd}.{extension}");
    }

    private static string Documento(CargoDeAcreedor c) => c.EsAlbaran ? $"Albarán {c.Documento}" : c.Documento;

    /// <summary>Cómo se le ha cobrado al cliente.</summary>
    private static string Cobrado(DestinoCargo destino) => destino switch
    {
        DestinoCargo.EnElPrecio => "Incluido en el precio",
        DestinoCargo.SoloCoste => "Solo coste interno",
        DestinoCargo.Suplido => "Suplido",
        _ => "Línea aparte",
    };
}
