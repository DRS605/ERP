using System.Globalization;
using AlxorCore.Compras.Aplicacion;
using AlxorCore.Documentos.Aplicacion;
using AlxorCore.Facturacion.Aplicacion;
using AlxorCore.Facturacion.Dominio;
using AlxorCore.Nucleo.Comun;
using AlxorCore.Nucleo.Resultados;
using static AlxorCore.Informes.Aplicacion.FormatoPrecios;

namespace AlxorCore.Informes.Aplicacion;

/// <summary>Qué documentos cuentan en los conceptos por acreedor.</summary>
public enum SituacionCargoAcreedor
{
    Todo = 0,

    /// <summary>Las ventas ya facturadas.</summary>
    Facturado = 1,

    /// <summary>Lo entregado con un albarán que aún no se ha facturado, o que se cerró sin factura.</summary>
    SinFacturar = 2,

    /// <summary>La mercancía comprada que se ha recibido.</summary>
    Compras = 3,
}

/// <summary>De qué documento es un concepto con acreedor.</summary>
public enum OrigenConceptoAcreedor
{
    /// <summary>Una factura emitida.</summary>
    Factura = 1,

    /// <summary>Un albarán de venta sin facturar.</summary>
    Albaran = 2,

    /// <summary>Una recepción de un pedido de compra.</summary>
    Recepcion = 3,
}

/// <summary>Lo que un documento de venta o de compra le deja a pagar a un acreedor por uno de sus conceptos adicionales.</summary>
/// <param name="Destino">En una venta, si se le cobró al cliente aparte, dentro del precio, o no se le cobró. En una compra es siempre coste de la mercancía.</param>
/// <param name="DocumentoId">En una recepción, el de su pedido.</param>
/// <param name="Tercero">El cliente de la venta o el proveedor de la mercancía.</param>
/// <param name="Importe">En euros y sin IVA. Negativo si es un descuento o una rectificativa que lo quita.</param>
public sealed record ConceptoDeAcreedorDto(OrigenConceptoAcreedor Origen, Guid DocumentoId, string Documento, DateOnly Fecha, string Concepto, DestinoCargo Destino, Guid? TerceroId, string Tercero, decimal Importe);

/// <param name="Acreedores">Los que tienen algo entre esos días, por nombre, con lo suyo por fecha.</param>
public sealed record CargosAcreedorDto(DateOnly Desde, DateOnly Hasta, SituacionCargoAcreedor Situacion, decimal Total, IReadOnlyList<AcreedorConCargosDto> Acreedores);

public sealed record AcreedorConCargosDto(Guid AcreedorId, string Acreedor, decimal Total, IReadOnlyList<ConceptoDeAcreedorDto> Cargos);

/// <summary>Lo que hay que pagar a transportistas, aseguradoras, agentes… por los conceptos adicionales de las ventas y de las compras, para casarlo con sus facturas.</summary>
public sealed class ConsultarCargosAcreedor
{
    private readonly IConsultaCargosAcreedor _ventas;
    private readonly IConsultaConceptosDeTerceros _compras;

    public ConsultarCargosAcreedor(IConsultaCargosAcreedor ventas, IConsultaConceptosDeTerceros compras)
    {
        _ventas = ventas;
        _compras = compras;
    }

    public async Task<Resultado<CargosAcreedorDto>> EjecutarAsync(Guid empresaId, DateOnly desde, DateOnly hasta, Guid? acreedorId, SituacionCargoAcreedor situacion, CancellationToken ct = default)
    {
        if (hasta < desde)
        {
            return Resultado.Fallo<CargosAcreedorDto>(Error.Validacion("informe.fechas", "El día final no puede ser anterior al inicial."));
        }

        var conceptos = new List<(AcreedorCargo Acreedor, ConceptoDeAcreedorDto Suyo)>();
        if (situacion != SituacionCargoAcreedor.Compras)
        {
            var ventas = await _ventas.ListarAsync(empresaId, desde, hasta, acreedorId, situacion != SituacionCargoAcreedor.SinFacturar, situacion != SituacionCargoAcreedor.Facturado, ct).ConfigureAwait(false);
            conceptos.AddRange(ventas.Select(c => (new AcreedorCargo(c.AcreedorId, c.Acreedor), new ConceptoDeAcreedorDto(c.EsAlbaran ? OrigenConceptoAcreedor.Albaran : OrigenConceptoAcreedor.Factura, c.DocumentoId, c.Documento,
                c.Fecha, c.Concepto, c.Destino, c.ClienteId, c.Cliente, c.Importe))));
        }

        if (situacion is SituacionCargoAcreedor.Todo or SituacionCargoAcreedor.Compras)
        {
            var compras = await _compras.ListarAsync(empresaId, desde, hasta, acreedorId, ct).ConfigureAwait(false);
            conceptos.AddRange(compras.Select(c => (c.Acreedor, new ConceptoDeAcreedorDto(OrigenConceptoAcreedor.Recepcion, c.PedidoId ?? c.AlbaranId, c.Recepcion, c.Fecha, c.Concepto, DestinoCargo.SoloCoste, c.ProveedorId, c.Proveedor, c.Importe))));
        }

        // Si le cambiaron el nombre, el del último documento.
        var acreedores = conceptos.GroupBy(c => c.Acreedor.Id)
            .Select(g => new AcreedorConCargosDto(g.Key, g.MaxBy(c => c.Suyo.Fecha).Acreedor.Nombre, g.Sum(c => c.Suyo.Importe),
                g.Select(c => c.Suyo).OrderBy(c => c.Fecha).ThenBy(c => c.Documento, StringComparer.Ordinal).ToList()))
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
                filas.Add([Fecha(c.Fecha), Documento(c), c.Tercero, c.Concepto, Repercusion(c), Redondeo.Formatear(c.Importe)]);
                estilos.Add("");
            }

            // En la columna más ancha, que en la de la fecha un nombre largo se partiría.
            filas.Add(["", "", $"Total de {a.Acreedor}", "", "", Redondeo.Formatear(a.Total)]);
            estilos.Add(EstiloFilaInforme.Subtotal);
        }

        var situacion = datos.Situacion switch
        {
            SituacionCargoAcreedor.Facturado => "Ventas facturadas",
            SituacionCargoAcreedor.SinFacturar => "Ventas entregadas sin facturar",
            SituacionCargoAcreedor.Compras => "Compras recibidas",
            _ => "Ventas y compras",
        };
        return new InformePdf("CONCEPTOS POR ACREEDOR", $"Del {Fecha(datos.Desde)} al {Fecha(datos.Hasta)} · {situacion} · Importes sin IVA",
            [Col("Fecha", 1.3f), Col("Documento", 2.1f), Col("Cliente o proveedor", 2.8f), Col("Concepto", 2.4f), Col("Repercusión", 1.7f), Cifra("Importe", 1.3f)],
            filas, datos.Acreedores.Count > 0 ? ["Total", "", "", "", "", Redondeo.Formatear(datos.Total)] : null, estilos);
    }

    public static string Csv(CargosAcreedorDto datos)
    {
        ArgumentNullException.ThrowIfNull(datos);
        return FormatoPrecios.Csv(["Acreedor", "Fecha", "Tipo de documento", "Documento", "Cliente o proveedor", "Concepto", "Repercusión", "Importe"],
            datos.Acreedores.SelectMany(a => a.Cargos.Select(c => new string?[]
                { a.Acreedor, Fecha(c.Fecha), Tipo(c.Origen), c.Documento, c.Tercero, c.Concepto, Repercusion(c), Num(c.Importe) })));
    }

    /// <summary>«conceptos-acreedor-20261201-20261224.pdf».</summary>
    public static string NombreArchivo(CargosAcreedorDto datos, string extension)
    {
        ArgumentNullException.ThrowIfNull(datos);
        return string.Create(CultureInfo.InvariantCulture, $"conceptos-acreedor-{datos.Desde:yyyyMMdd}-{datos.Hasta:yyyyMMdd}.{extension}");
    }

    private static string Documento(ConceptoDeAcreedorDto c) => c.Origen == OrigenConceptoAcreedor.Factura ? c.Documento : $"{Tipo(c.Origen)} {c.Documento}";

    private static string Tipo(OrigenConceptoAcreedor origen) => origen switch { OrigenConceptoAcreedor.Albaran => "Albarán", OrigenConceptoAcreedor.Recepcion => "Recepción", _ => "Factura" };

    /// <summary>Cómo se le ha cobrado al cliente. En una compra, que está en el coste de la mercancía.</summary>
    private static string Repercusion(ConceptoDeAcreedorDto c) => c.Origen == OrigenConceptoAcreedor.Recepcion ? "Coste de la compra" : c.Destino switch
    {
        DestinoCargo.EnElPrecio => "Incluido en el precio",
        DestinoCargo.SoloCoste => "Solo coste interno",
        DestinoCargo.Suplido => "Suplido",
        _ => "Línea aparte",
    };
}
