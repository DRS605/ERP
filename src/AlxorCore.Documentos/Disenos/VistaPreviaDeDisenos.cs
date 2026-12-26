using AlxorCore.Documentos.Aplicacion;
using AlxorCore.Nucleo.Formulas;
using AlxorCore.Nucleo.Resultados;
using AlxorCore.Organizacion.Aplicacion.Puertos;

namespace AlxorCore.Documentos.Disenos;

/// <summary>Con qué se diseña un documento: lo que admite, sus datos y el diseño del que se parte.</summary>
/// <param name="Tablas">Las que tiene el documento: «Linea», «Impuesto»…</param>
public sealed record DefinicionImpreso(TipoImpreso Tipo, IReadOnlyList<TipoElemento> Elementos, IReadOnlyList<CampoImpreso> Campos, IReadOnlyList<string> Tablas, IReadOnlyList<FuncionFormula> Funciones,
    Diseno Estandar, IReadOnlyDictionary<string, IReadOnlyDictionary<string, string>> Textos);

/// <summary>Con qué documento se ve un diseño. Sin decir ninguno, con uno de datos ficticios.</summary>
/// <param name="Idioma">Null = el del documento.</param>
/// <param name="Valorado">Un albarán, con precios. Null = según el cliente.</param>
public sealed record MuestraImpreso(TipoImpreso Tipo, Diseno Contenido, Guid? DocumentoId = null, string? Idioma = null, bool? Valorado = null);

/// <param name="Paginas">Ninguna si con lo que hay que corregir no se puede dibujar.</param>
/// <param name="EsEjemplo">Los datos son ficticios.</param>
public sealed record VistaDiseno(IReadOnlyList<PaginaPrevia> Paginas, IReadOnlyList<ReparoDiseno> Reparos, bool EsEjemplo);

/// <summary>Enseña cómo queda un diseño, con un documento de la empresa o con uno de ejemplo, antes de guardarlo.</summary>
public sealed class VistaPreviaDeDisenos(IMotorImpresos motor, ICamposPropios campos, IConsultaEmpresas empresas, SelectorDeDisenos selector, GenerarPdfPresupuesto presupuestos, GenerarPdfPedidoVenta pedidos,
    GenerarPdfAlbaranVenta albaranes, GenerarPdfFactura facturas, GenerarPdfDevolucionVenta devoluciones, GenerarPdfPedidoCompra pedidosDeCompra, GenerarPdfAlbaranCompra albaranesDeCompra,
    GenerarPdfDevolucionCompra devolucionesDeCompra, GenerarPdfPeticionOferta peticionesDeOferta)
{
    private const string NoCabe = "El contenido no cabe en la hoja: hay elementos más anchos o más altos que el hueco que tienen.";

    public async Task<DefinicionImpreso> DefinirAsync(Guid empresaId, TipoImpreso tipo, CancellationToken ct = default)
    {
        var datos = motor.Campos(tipo, await campos.ListarAsync(empresaId, ct).ConfigureAwait(false));
        return new DefinicionImpreso(tipo, motor.Elementos(tipo), datos, datos.Select(c => c.Campo.Fila).OfType<string>().Distinct().ToList(), Funciones.Fichas, motor.Estandar(tipo), TextosImpreso.Traducidos);
    }

    /// <summary>Las primeras páginas, con el sitio de cada elemento, y lo que hay que corregir.</summary>
    public async Task<Resultado<VistaDiseno>> VerAsync(Guid empresaId, MuestraImpreso muestra, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(muestra);
        var preparada = await PrepararAsync(empresaId, muestra, ct).ConfigureAwait(false);
        if (preparada.EsFallo)
        {
            return Resultado.Fallo<VistaDiseno>(preparada.Error);
        }

        var (documento, ajuste) = preparada.Valor;
        var reparos = await RevisarAsync(empresaId, muestra.Tipo, ajuste, ct).ConfigureAwait(false);
        if (reparos.Any(r => r.SinDibujo))
        {
            return Resultado.Ok(new VistaDiseno([], reparos, documento.EsEjemplo));
        }

        var paginas = motor.VistaPrevia(documento, ajuste);
        return Resultado.Ok(new VistaDiseno(paginas, paginas.Count > 0 ? reparos : [.. reparos, new ReparoDiseno(null, NoCabe) { SinDibujo = true }], documento.EsEjemplo));
    }

    /// <summary>El PDF que saldría.</summary>
    public async Task<Resultado<byte[]>> PdfAsync(Guid empresaId, MuestraImpreso muestra, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(muestra);
        var preparada = await PrepararAsync(empresaId, muestra, ct).ConfigureAwait(false);
        if (preparada.EsFallo)
        {
            return Resultado.Fallo<byte[]>(preparada.Error);
        }

        var (documento, ajuste) = preparada.Valor;
        return (await RevisarAsync(empresaId, muestra.Tipo, ajuste, ct).ConfigureAwait(false)).FirstOrDefault(r => r.SinDibujo) is { } mal
            ? Resultado.Fallo<byte[]>(Error.Validacion("diseno.con_errores", mal.Mensaje))
            : Resultado.Ok(motor.Pdf(documento, ajuste));
    }

    /// <summary>Qué da una fórmula, o un texto con campos, con los datos de ese documento.</summary>
    public async Task<Resultado<PruebaFormula>> ProbarAsync(Guid empresaId, MuestraImpreso muestra, string? texto, bool esCondicion, string? tabla, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(muestra);
        if (texto is { Length: > Plantilla.LongitudMaxima })
        {
            return Resultado.Ok(new PruebaFormula($"El texto no puede superar {Plantilla.LongitudMaxima} caracteres.", []));
        }

        // Los datos de las fichas se leen según lo que nombra el diseño: aquí, según lo que nombra la fórmula.
        var conTexto = muestra with { Contenido = new Diseno { Cuerpo = [Franja.De(new Elemento { Tipo = TipoElemento.Texto, Texto = texto })], Traducciones = muestra.Contenido.SinNulos().Traducciones } };
        var preparada = await PrepararAsync(empresaId, conTexto, ct).ConfigureAwait(false);
        return preparada.EsFallo ? Resultado.Fallo<PruebaFormula>(preparada.Error)
            : Resultado.Ok(motor.Probar(preparada.Valor.Documento, preparada.Valor.Ajuste, texto ?? string.Empty, esCondicion, string.IsNullOrWhiteSpace(tabla) ? null : tabla));
    }

    private async Task<IReadOnlyList<ReparoDiseno>> RevisarAsync(Guid empresaId, TipoImpreso tipo, AjusteImpreso ajuste, CancellationToken ct) =>
        motor.Revisar(tipo, ajuste.Diseno, await campos.ListarAsync(empresaId, ct).ConfigureAwait(false), ajuste.Imagenes, comoQueda: false);

    private async Task<Resultado<(DocumentoParaVer Documento, AjusteImpreso Ajuste)>> PrepararAsync(Guid empresaId, MuestraImpreso muestra, CancellationToken ct)
    {
        if (!Enum.IsDefined(muestra.Tipo))
        {
            return No(Error.Validacion("diseno.documento", "El documento no admite diseños propios."));
        }

        if (await empresas.ObtenerAsync(empresaId, ct).ConfigureAwait(false) is not { } emisor)
        {
            return No(Error.NoEncontrado("empresa.no_encontrada", "La empresa no existe."));
        }

        var contenido = muestra.Contenido.SinNulos();
        if (muestra.DocumentoId is not { } id)
        {
            var ejemplo = motor.Ejemplo(muestra.Tipo, emisor);
            return Resultado.Ok((ejemplo, await selector.ProvisionalAsync(empresaId, contenido, new DocumentoAImprimir(muestra.Tipo, Guid.Empty, string.Empty, null, []), ct).ConfigureAwait(false)));
        }

        switch (muestra.Tipo)
        {
            case TipoImpreso.Presupuesto:
                var presupuesto = await presupuestos.LeerAsync(empresaId, id, muestra.Idioma, ct).ConfigureAwait(false);
                return presupuesto.EsFallo ? No(presupuesto.Error) : await ConAsync(DocumentoParaVer.De(presupuesto.Valor, emisor), presupuesto.Valor.AImprimir()).ConfigureAwait(false);
            case TipoImpreso.PedidoVenta:
                var pedido = await pedidos.LeerAsync(empresaId, id, muestra.Idioma, ct).ConfigureAwait(false);
                return pedido.EsFallo ? No(pedido.Error) : await ConAsync(DocumentoParaVer.De(pedido.Valor, emisor), pedido.Valor.AImprimir()).ConfigureAwait(false);
            case TipoImpreso.AlbaranVenta:
                var albaran = await albaranes.LeerAsync(empresaId, id, muestra.Valorado, muestra.Idioma, ct).ConfigureAwait(false);
                return albaran.EsFallo ? No(albaran.Error) : await ConAsync(DocumentoParaVer.De(albaran.Valor, emisor), albaran.Valor.AImprimir()).ConfigureAwait(false);
            case TipoImpreso.Factura:
                var factura = await facturas.LeerAsync(empresaId, id, muestra.Idioma, ct).ConfigureAwait(false);
                return factura.EsFallo ? No(factura.Error) : await ConAsync(DocumentoParaVer.De(factura.Valor.Factura, emisor), factura.Valor.Factura.AImprimir()).ConfigureAwait(false);
            case TipoImpreso.PedidoCompra:
                var compra = await pedidosDeCompra.LeerAsync(empresaId, id, muestra.Idioma, ct).ConfigureAwait(false);
                return compra.EsFallo ? No(compra.Error) : await ConAsync(DocumentoParaVer.De(compra.Valor, emisor), compra.Valor.AImprimir()).ConfigureAwait(false);
            case TipoImpreso.AlbaranCompra:
                var recibido = await albaranesDeCompra.LeerAsync(empresaId, id, muestra.Valorado ?? true, muestra.Idioma, ct).ConfigureAwait(false);
                return recibido.EsFallo ? No(recibido.Error) : await ConAsync(DocumentoParaVer.De(recibido.Valor, emisor), recibido.Valor.AImprimir()).ConfigureAwait(false);
            case TipoImpreso.DevolucionCompra:
                var alProveedor = await devolucionesDeCompra.LeerAsync(empresaId, id, muestra.Valorado, muestra.Idioma, ct).ConfigureAwait(false);
                return alProveedor.EsFallo ? No(alProveedor.Error) : await ConAsync(DocumentoParaVer.De(alProveedor.Valor, emisor), alProveedor.Valor.AImprimir()).ConfigureAwait(false);
            case TipoImpreso.PeticionOferta:
                var solicitada = await peticionesDeOferta.LeerAsync(empresaId, id, muestra.Idioma, ct).ConfigureAwait(false);
                return solicitada.EsFallo ? No(solicitada.Error) : await ConAsync(DocumentoParaVer.De(solicitada.Valor, emisor), solicitada.Valor.AImprimir()).ConfigureAwait(false);
            default:
                var devolucion = await devoluciones.LeerAsync(empresaId, id, muestra.Idioma, ct).ConfigureAwait(false);
                return devolucion.EsFallo ? No(devolucion.Error) : await ConAsync(DocumentoParaVer.De(devolucion.Valor, emisor), devolucion.Valor.AImprimir()).ConfigureAwait(false);
        }

        async Task<Resultado<(DocumentoParaVer, AjusteImpreso)>> ConAsync(DocumentoParaVer documento, DocumentoAImprimir suyo) =>
            Resultado.Ok((documento, await selector.ProvisionalAsync(empresaId, contenido, suyo, ct).ConfigureAwait(false)));

        static Resultado<(DocumentoParaVer, AjusteImpreso)> No(Error e) => Resultado.Fallo<(DocumentoParaVer, AjusteImpreso)>(e);
    }
}
