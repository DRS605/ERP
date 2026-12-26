using System.Globalization;
using AlxorCore.Compras.Aplicacion;
using AlxorCore.Documentos.Aplicacion;
using AlxorCore.Facturacion.Aplicacion;
using AlxorCore.Gastos.Aplicacion;
using AlxorCore.Gastos.Dominio;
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

/// <summary>Qué conceptos se ven según lo que ya esté en una factura de su acreedor.</summary>
public enum LiquidacionConceptos
{
    Todos = 0,

    /// <summary>Con algo pendiente de liquidar.</summary>
    Pendientes = 1,

    /// <summary>Liquidados del todo.</summary>
    Liquidados = 2,
}

/// <summary>Lo que un documento de venta o de compra le deja a pagar a un acreedor por uno de sus conceptos adicionales.</summary>
/// <param name="Destino">En una venta, si se le cobró al cliente aparte, dentro del precio, o no se le cobró. En una compra es siempre coste de la mercancía.</param>
/// <param name="Tercero">El cliente de la venta o el proveedor de la mercancía.</param>
/// <param name="Importe">En euros y sin IVA. Negativo si es un descuento o una rectificativa que lo quita.</param>
public sealed record ConceptoDeAcreedorDto(OrigenConceptoAcreedor Origen, Guid DocumentoId, string Documento, DateOnly Fecha, string Concepto, DestinoCargo Destino, Guid? TerceroId, string Tercero, decimal Importe)
{
    /// <summary>Lo que no está aún en una factura del acreedor.</summary>
    public decimal Pendiente { get; init; }

    /// <summary>Las facturas del acreedor que lo liquidan.</summary>
    public IReadOnlyList<FacturaQueLiquida> Facturas { get; init; } = [];
}

/// <param name="Acreedores">Los que tienen algo entre esos días, por nombre, con lo suyo por fecha.</param>
public sealed record CargosAcreedorDto(DateOnly Desde, DateOnly Hasta, SituacionCargoAcreedor Situacion, LiquidacionConceptos Liquidacion, decimal Total, decimal Pendiente, IReadOnlyList<AcreedorConCargosDto> Acreedores);

public sealed record AcreedorConCargosDto(Guid AcreedorId, string Acreedor, decimal Total, decimal Pendiente, IReadOnlyList<ConceptoDeAcreedorDto> Cargos);

/// <summary>Lo que hay que pagar a transportistas, aseguradoras, agentes… por los conceptos adicionales de las ventas y de las compras, y las facturas suyas que lo liquidan.</summary>
public sealed class ConsultarCargosAcreedor : IConceptosDeAcreedor
{
    private readonly IConsultaCargosAcreedor _ventas;
    private readonly IConsultaConceptosDeTerceros _compras;
    private readonly IConsultaConceptosLiquidados _liquidados;
    private readonly IConsultaDuas _duas;

    public ConsultarCargosAcreedor(IConsultaCargosAcreedor ventas, IConsultaConceptosDeTerceros compras, IConsultaConceptosLiquidados liquidados, IConsultaDuas duas)
    {
        _duas = duas;
        _ventas = ventas;
        _compras = compras;
        _liquidados = liquidados;
    }

    public async Task<Resultado<CargosAcreedorDto>> EjecutarAsync(Guid empresaId, DateOnly desde, DateOnly hasta, Guid? acreedorId, SituacionCargoAcreedor situacion,
        LiquidacionConceptos liquidacion = LiquidacionConceptos.Todos, CancellationToken ct = default)
    {
        if (hasta < desde)
        {
            return Resultado.Fallo<CargosAcreedorDto>(Error.Validacion("informe.fechas", "El día final no puede ser anterior al inicial."));
        }

        var filas = (await LeerAsync(empresaId, desde, hasta, acreedorId, situacion, null, ct).ConfigureAwait(false))
            .Where(f => liquidacion == LiquidacionConceptos.Todos || (f.Pendiente == 0m) == (liquidacion == LiquidacionConceptos.Liquidados));

        // Si le cambiaron el nombre, el del último documento.
        var acreedores = filas.GroupBy(f => f.Acreedor.Id)
            .Select(g => new AcreedorConCargosDto(g.Key, g.MaxBy(f => f.Fecha)!.Acreedor.Nombre, g.Sum(f => f.Importe), g.Sum(f => f.Pendiente),
                g.OrderBy(f => f.Fecha).ThenBy(f => f.Documento, StringComparer.Ordinal)
                    .Select(f => new ConceptoDeAcreedorDto(f.Origen, f.DocumentoId, f.Documento, f.Fecha, f.Concepto, f.Destino, f.TerceroId, f.Tercero, f.Importe) { Pendiente = f.Pendiente, Facturas = f.Suyas }).ToList()))
            .OrderBy(a => Plano(a.Acreedor), StringComparer.Ordinal).ToList();
        return Resultado.Ok(new CargosAcreedorDto(desde, hasta, situacion, liquidacion, acreedores.Sum(a => a.Total), acreedores.Sum(a => a.Pendiente), acreedores));
    }

    public async Task<IReadOnlyList<ConceptoDeAcreedor>> ListarAsync(Guid empresaId, Guid acreedorId, DateOnly desde, DateOnly hasta, Guid? sinContar = null, CancellationToken ct = default) =>
        (await LeerAsync(empresaId, desde, hasta, acreedorId, SituacionCargoAcreedor.Todo, sinContar, ct).ConfigureAwait(false)).OrderBy(f => f.Fecha).ThenBy(f => f.Documento, StringComparer.Ordinal)
            .Select(f => new ConceptoDeAcreedor(f.Origen, f.DocumentoId, f.Documento, f.Fecha, f.Concepto, f.Destino, f.Tercero, f.Importe, f.Pendiente, f.Suyas) { Albaranes = f.Albaranes }).ToList();

    private async Task<List<Fila>> LeerAsync(Guid empresaId, DateOnly desde, DateOnly hasta, Guid? acreedorId, SituacionCargoAcreedor situacion, Guid? sinContar, CancellationToken ct)
    {
        var filas = new List<Fila>();
        if (situacion != SituacionCargoAcreedor.Compras)
        {
            var ventas = await _ventas.ListarAsync(empresaId, desde, hasta, acreedorId, situacion != SituacionCargoAcreedor.SinFacturar, situacion != SituacionCargoAcreedor.Facturado, ct).ConfigureAwait(false);
            filas.AddRange(ventas.Select(c => new Fila(new AcreedorCargo(c.AcreedorId, c.Acreedor), c.EsAlbaran ? OrigenConceptoAcreedor.Albaran : OrigenConceptoAcreedor.Factura, c.DocumentoId, c.Documento, c.Fecha,
                c.Concepto, c.Destino, c.ClienteId, c.Cliente, c.Importe) { Albaranes = c.Albaranes, Facturas = c.Facturas, SustituyeA = c.SustituyeA, CreadoEn = c.CreadoEn }));
        }

        if (situacion is SituacionCargoAcreedor.Todo or SituacionCargoAcreedor.Compras)
        {
            // Uno de su pedido y otro del albarán pueden llamarse igual: se pagan juntos.
            var compras = await _compras.ListarAsync(empresaId, desde, hasta, acreedorId, ct).ConfigureAwait(false);
            filas.AddRange(compras.GroupBy(c => (c.AlbaranId, c.Acreedor.Id, c.Concepto)).Select(g => (Uno: g.First(), Importe: g.Sum(c => c.Importe))).Where(x => x.Importe != 0m)
                .Select(x => new Fila(x.Uno.Acreedor, OrigenConceptoAcreedor.Recepcion, x.Uno.AlbaranId, x.Uno.Recepcion, x.Uno.Fecha, x.Uno.Concepto, DestinoCargo.SoloCoste, x.Uno.ProveedorId, x.Uno.Proveedor, x.Importe)));

            // Lo que un representante aduanero ha pagado en la aduana por la empresa: lo pide en su factura como suplido.
            filas.AddRange((await _duas.AnticipadosAsync(empresaId, desde, hasta, acreedorId, ct).ConfigureAwait(false)).Select(d => new Fila(new AcreedorCargo(d.RepresentanteId, d.Representante), OrigenConceptoAcreedor.Dua,
                d.DuaId, d.Mrn, d.FechaAdmision, DatosDua.ConceptoAnticipado, DestinoCargo.Suplido, null, d.Proveedores, d.Importe)));
        }

        var documentos = filas.SelectMany(f => f.Documentos).Distinct().ToList();
        foreach (var l in (await _liquidados.ListarAsync(empresaId, acreedorId, documentos, ct).ConfigureAwait(false)).Where(l => l.Factura.Id != sinContar).OrderBy(l => l.Concepto.En))
        {
            Liquidar(l, filas.Where(f => f.EsDe(l)).ToList());
        }

        return filas;
    }

    /// <summary>Primero, el documento con el que se liquidó; si queda algo, los que han ocupado su lugar.</summary>
    private static void Liquidar(LiquidacionDeConcepto l, List<Fila> filas)
    {
        var queda = l.Concepto.Previsto;
        foreach (var fila in filas.Where(f => f.EsElMismo(l.Concepto)).Concat(filas.Where(f => !f.EsElMismo(l.Concepto) && f.OcupaElLugarDe(l.Concepto)).OrderBy(f => f.CreadoEn)))
        {
            if (Math.Sign(queda) == 0 || Math.Sign(queda) != Math.Sign(fila.Pendiente))
            {
                continue;
            }

            var toma = Math.Abs(queda) < Math.Abs(fila.Pendiente) ? queda : fila.Pendiente;
            queda -= toma;
            fila.Pendiente -= toma;
            if (!fila.Suyas.Contains(l.Factura))
            {
                fila.Suyas.Add(l.Factura);
            }
        }
    }

    /// <summary>Un concepto, con lo que va quedando pendiente.</summary>
    private sealed record Fila(AcreedorCargo Acreedor, OrigenConceptoAcreedor Origen, Guid DocumentoId, string Documento, DateOnly Fecha, string Concepto, DestinoCargo Destino, Guid? TerceroId, string Tercero,
        decimal Importe)
    {
        public IReadOnlyList<Guid> Albaranes { get; init; } = [];

        public IReadOnlyList<Guid> Facturas { get; init; } = [];

        public Guid? SustituyeA { get; init; }

        public DateTimeOffset CreadoEn { get; init; }

        public decimal Pendiente { get; set; } = Importe;

        public List<FacturaQueLiquida> Suyas { get; } = [];

        /// <summary>Con los que se ha podido liquidar.</summary>
        public IEnumerable<Guid> Documentos => SustituyeA is { } original ? [DocumentoId, .. Albaranes, original] : [DocumentoId, .. Albaranes];

        public bool EsDe(LiquidacionDeConcepto l) => l.AcreedorId == Acreedor.Id && l.Concepto.Concepto == Concepto && l.Concepto.Destino == Destino;

        public bool EsElMismo(ConceptoLiquidado c) => c.Origen == Origen && c.DocumentoId == DocumentoId;

        /// <summary>
        /// Lo que se liquidó con un albarán vale para la factura que se hizo después de él, y lo que se liquidó con una factura que ya no está en vigor, para la que la sustituye o para lo
        /// que vuelve a estar sin facturar.
        /// </summary>
        public bool OcupaElLugarDe(ConceptoLiquidado c) => c.Origen switch
        {
            OrigenConceptoAcreedor.Albaran => Origen == OrigenConceptoAcreedor.Factura && Albaranes.Contains(c.DocumentoId) && CreadoEn > c.En,
            OrigenConceptoAcreedor.Factura => SustituyeA == c.DocumentoId
                || (!Facturas.Contains(c.DocumentoId) && (Origen == OrigenConceptoAcreedor.Factura ? Albaranes.Any(c.Albaranes.Contains) : c.Albaranes.Contains(DocumentoId))),
            _ => false,
        };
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
            filas.Add([a.Acreedor, "", "", "", "", "", "", ""]);
            estilos.Add(EstiloFilaInforme.Grupo);
            foreach (var c in a.Cargos)
            {
                filas.Add([Fecha(c.Fecha), Documento(c), c.Tercero, c.Concepto, Repercusion(c), Facturas(c), Redondeo.Formatear(c.Importe), Redondeo.Formatear(c.Pendiente)]);
                estilos.Add("");
            }

            // En la columna más ancha, que en la de la fecha un nombre largo se partiría.
            filas.Add(["", "", $"Total de {a.Acreedor}", "", "", "", Redondeo.Formatear(a.Total), Redondeo.Formatear(a.Pendiente)]);
            estilos.Add(EstiloFilaInforme.Subtotal);
        }

        var situacion = datos.Situacion switch
        {
            SituacionCargoAcreedor.Facturado => "Ventas facturadas",
            SituacionCargoAcreedor.SinFacturar => "Ventas entregadas sin facturar",
            SituacionCargoAcreedor.Compras => "Compras recibidas",
            _ => "Ventas y compras",
        } + datos.Liquidacion switch { LiquidacionConceptos.Pendientes => " · Pendientes de liquidar", LiquidacionConceptos.Liquidados => " · Liquidados", _ => string.Empty };
        return new InformePdf("CONCEPTOS POR ACREEDOR", $"Del {Fecha(datos.Desde)} al {Fecha(datos.Hasta)} · {situacion} · Importes sin IVA",
            [Col("Fecha", 1.3f), Col("Documento", 2.1f), Col("Cliente o proveedor", 2.8f), Col("Concepto", 2.4f), Col("Repercusión", 1.7f), Col("Factura", 1.8f), Cifra("Importe", 1.3f), Cifra("Pendiente", 1.3f)],
            filas, datos.Acreedores.Count > 0 ? ["Total", "", "", "", "", "", Redondeo.Formatear(datos.Total), Redondeo.Formatear(datos.Pendiente)] : null, estilos);
    }

    public static string Csv(CargosAcreedorDto datos)
    {
        ArgumentNullException.ThrowIfNull(datos);
        return FormatoPrecios.Csv(["Acreedor", "Fecha", "Tipo de documento", "Documento", "Cliente o proveedor", "Concepto", "Repercusión", "Importe", "Factura", "Pendiente"],
            datos.Acreedores.SelectMany(a => a.Cargos.Select(c => new string?[]
                { a.Acreedor, Fecha(c.Fecha), Tipo(c.Origen), c.Documento, c.Tercero, c.Concepto, Repercusion(c), Num(c.Importe), Facturas(c), Num(c.Pendiente) })));
    }

    /// <summary>«conceptos-acreedor-20261201-20261224.pdf».</summary>
    public static string NombreArchivo(CargosAcreedorDto datos, string extension)
    {
        ArgumentNullException.ThrowIfNull(datos);
        return string.Create(CultureInfo.InvariantCulture, $"conceptos-acreedor-{datos.Desde:yyyyMMdd}-{datos.Hasta:yyyyMMdd}.{extension}");
    }

    private static string Documento(ConceptoDeAcreedorDto c) => c.Origen == OrigenConceptoAcreedor.Factura ? c.Documento : $"{Tipo(c.Origen)} {c.Documento}";

    private static string Facturas(ConceptoDeAcreedorDto c) => string.Join(", ", c.Facturas.Select(f => f.Numero));

    private static string Tipo(OrigenConceptoAcreedor origen) => origen switch { OrigenConceptoAcreedor.Albaran => "Albarán", OrigenConceptoAcreedor.Recepcion => "Recepción", OrigenConceptoAcreedor.Dua => "DUA", _ => "Factura" };

    /// <summary>Cómo se le ha cobrado al cliente. En una compra, que está en el coste de la mercancía.</summary>
    private static string Repercusion(ConceptoDeAcreedorDto c) => c.Origen == OrigenConceptoAcreedor.Recepcion ? "Coste de la compra" : c.Destino switch
    {
        DestinoCargo.EnElPrecio => "Incluido en el precio",
        DestinoCargo.SoloCoste => "Solo coste interno",
        DestinoCargo.Suplido => "Suplido",
        _ => "Línea aparte",
    };
}
