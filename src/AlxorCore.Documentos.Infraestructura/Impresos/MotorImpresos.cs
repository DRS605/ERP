using AlxorCore.Documentos.Aplicacion;
using AlxorCore.Documentos.Disenos;
using AlxorCore.Facturacion.Aplicacion;
using AlxorCore.Nucleo.Formulas;
using AlxorCore.Nucleo.Resultados;
using AlxorCore.Nucleo.Tiempo;
using AlxorCore.Organizacion.Aplicacion.Modelos;
using QuestPDF.Drawing.Exceptions;
using QuestPDF.Fluent;
using QuestPDF.Infrastructure;

namespace AlxorCore.Documentos.Infraestructura.Impresos;

/// <summary>El motor de impresos sobre QuestPDF.</summary>
internal sealed class MotorImpresos(ImpresorDeDocumentos impresor, IReloj reloj) : IMotorImpresos
{
    public Diseno Estandar(TipoImpreso tipo) => DisenosEstandar.De(tipo);

    public IReadOnlyList<CampoImpreso> Campos(TipoImpreso tipo, IReadOnlyList<CampoPropio> propios) => CamposDeImpreso.De(tipo, propios);

    public DocumentoParaVer Ejemplo(TipoImpreso tipo, EmpresaDto emisor) => EjemplosDeImpreso.De(tipo, emisor);

    public IReadOnlyList<TipoElemento> Elementos(TipoImpreso tipo) => Enum.GetValues<TipoElemento>().Where(e => RevisorDeDisenos.Admite(tipo, e)).ToList();

    public IReadOnlyList<ReparoDiseno> Revisar(TipoImpreso tipo, Diseno diseno, IReadOnlyList<CampoPropio> propios, IReadOnlyDictionary<Guid, byte[]> imagenes, bool comoQueda = true)
    {
        ArgumentNullException.ThrowIfNull(diseno);
        ArgumentNullException.ThrowIfNull(imagenes);
        var reparos = RevisorDeDisenos.Revisar(tipo, diseno, propios, imagenes.Keys.ToList());

        // Con las fórmulas y las medidas bien, falta ver que cabe en la hoja: se dibuja uno de ejemplo, corto y largo.
        return !comoQueda || reparos.Any(r => r.Impide) || SeDibuja(tipo, new AjusteImpreso(string.Empty, diseno, imagenes, DatosDeApoyo.Ninguno with { CamposPropios = propios })) ? reparos
            : [.. reparos, new(null, "El contenido no cabe en la hoja: hay elementos más anchos o más altos que el hueco que tienen.")];
    }

    public IReadOnlyList<PaginaPrevia> VistaPrevia(DocumentoParaVer documento, AjusteImpreso ajuste, int maximoPaginas = 5)
    {
        ArgumentNullException.ThrowIfNull(ajuste);
        var visto = Ver(documento, ajuste);
        var (papel, marcas) = (DibujanteDeImpreso.Papel(ajuste.Diseno.Hoja), new MarcasDeZona());
        try
        {
            return Paginas(visto, ajuste, marcas).Take(maximoPaginas).Select(svg =>
            {
                var (limpio, zonas) = marcas.Leer(svg);
                return new PaginaPrevia(GeneradorPdfFacturaQuestPdf.ConMedidas(limpio[limpio.IndexOf("<svg", StringComparison.Ordinal)..]), decimal.Round((decimal)papel.Width, 2), decimal.Round((decimal)papel.Height, 2), zonas);
            }).ToList();
        }
        catch (DocumentLayoutException)
        {
            return [];
        }
    }

    public PruebaFormula Probar(DocumentoParaVer documento, AjusteImpreso ajuste, string texto, bool esCondicion, string? tabla)
    {
        ArgumentNullException.ThrowIfNull(ajuste);
        if (string.IsNullOrWhiteSpace(texto))
        {
            return new PruebaFormula(null, []);
        }

        var campos = CamposDeImpreso.Diccionario(documento.Tipo, ajuste.Apoyo.CamposPropios);
        var error = esCondicion ? DeCondicion(Formula.Leer(texto, campos, tabla)) : Plantilla.Leer(texto, campos, tabla) is { EsFallo: true } mala ? mala.Error.Mensaje : null;
        if (error is not null)
        {
            return new PruebaFormula(error, []);
        }

        var visto = Ver(documento, ajuste);
        var lector = new LectorDeDiseno(visto, ajuste.Apoyo.CamposPropios, ajuste.Diseno.Traducciones, reloj.Hoy);
        var filas = tabla is null ? new FilaVista?[] { null } : visto.FilasDe(tabla).Take(3).ToArray();
        return new PruebaFormula(null, filas.Select(f => esCondicion ? visto.Textos[lector.Cumple(texto, f, tabla) ? "Sí" : "No"] : Limpio(lector.Escribir(texto, f, tabla))).ToList());

        static string? DeCondicion(Resultado<Formula> leida) => leida.EsFallo ? leida.Error.Mensaje : leida.Valor.Tipo != TipoValor.Logico ? "La condición tiene que dar sí o no." : null;

        static string Limpio(string escrito) => escrito.Replace(CamposDeImpreso.MarcaPagina, '1').Replace(CamposDeImpreso.MarcaPaginas, '1');
    }

    public bool SePuedeImprimir(byte[] imagen)
    {
        try
        {
            return Image.FromBinaryData(imagen) is not null;
        }
        catch (DocumentComposeException)
        {
            return false;
        }
    }

    public byte[] Pdf(DocumentoParaVer documento, AjusteImpreso ajuste) => impresor.Pdf([(Ver(documento, ajuste), ajuste)]);

    private IEnumerable<string> Paginas(DocumentoVisto visto, AjusteImpreso ajuste, MarcasDeZona marcas)
    {
        try
        {
            return impresor.Dibujar(visto, ajuste, marcas).GenerateSvg();
        }
        catch (DocumentLayoutException)
        {
            return impresor.Dibujar(visto, ajuste, marcas, sinJuntar: true).GenerateSvg();
        }
    }

    private bool SeDibuja(TipoImpreso tipo, AjusteImpreso ajuste)
    {
        try
        {
            foreach (var veces in new[] { 1, 25 })
            {
                impresor.Dibujar(Ver(EjemplosDeImpreso.De(tipo, EjemplosDeImpreso.Empresa, veces), ajuste), ajuste).GeneratePdf();
            }

            return true;
        }
        catch (DocumentLayoutException)
        {
            return false;
        }
    }

    internal static DocumentoVisto Ver(DocumentoParaVer d, AjusteImpreso? ajuste)
    {
        // Los datos de las fichas, ficticios como los del documento.
        ajuste = d.EsEjemplo && ajuste is not null ? ajuste with { Apoyo = EjemplosDeImpreso.Fichas(ajuste.Apoyo.CamposPropios) } : ajuste;
        return d.Documento switch
        {
            PresupuestoImpreso presupuesto => VistasDeDocumentos.De(presupuesto with { Ajuste = ajuste }, d.Emisor),
            PedidoImpreso pedido => VistasDeDocumentos.De(pedido with { Ajuste = ajuste }, d.Emisor),
            AlbaranImpreso albaran => VistasDeDocumentos.De(albaran with { Ajuste = ajuste }, d.Emisor),
            FacturaDto factura => VistasDeDocumentos.De(factura, d.Emisor, ajuste),
            DevolucionImpresa devolucion => VistasDeDocumentos.De(devolucion with { Ajuste = ajuste }, d.Emisor),
            PedidoCompraImpreso compra => VistasDeDocumentos.De(compra with { Ajuste = ajuste }, d.Emisor),
            AlbaranCompraImpreso recibido => VistasDeDocumentos.De(recibido with { Ajuste = ajuste }, d.Emisor),
            PeticionOfertaImpresa pedida => VistasDeDocumentos.De(pedida with { Ajuste = ajuste }, d.Emisor),
            DevolucionCompraImpresa devuelta => VistasDeDocumentos.De(devuelta with { Ajuste = ajuste }, d.Emisor),
            _ => throw new ArgumentOutOfRangeException(nameof(d), d.Tipo, null),
        };
    }
}
