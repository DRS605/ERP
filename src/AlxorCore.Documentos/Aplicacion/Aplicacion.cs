using AlxorCore.Documentos.Disenos;
using AlxorCore.Facturacion.Aplicacion;
using AlxorCore.Nucleo.Aplicacion;
using AlxorCore.Nucleo.Comun;
using AlxorCore.Nucleo.Resultados;
using AlxorCore.Organizacion.Aplicacion.Modelos;
using AlxorCore.Organizacion.Aplicacion.Puertos;
using AlxorCore.Organizacion.Dominio;
using AlxorCore.Terceros.Aplicacion;

namespace AlxorCore.Documentos.Aplicacion;

/// <summary>Un código QR impreso, con lo que se lee encima y debajo.</summary>
/// <param name="Imagen">PNG sin margen blanco: el margen lo da el papel.</param>
public sealed record QrImpreso(byte[] Imagen, string Encima, string? Destacado = null, string? Debajo = null);

/// <summary>Puerto de generación del PDF de una factura.</summary>
public interface IGeneradorPdfFactura
{
    /// <summary>Genera el PDF de la factura con los datos del emisor (la empresa), en el idioma de la factura.</summary>
    /// <param name="enRollo">Una factura hecha en el mostrador, en el papel de 80 mm y en español, como los tickets.</param>
    /// <param name="ajuste">El diseño con el que se imprime. Null = el estándar. El papel de 80 mm no lo usa.</param>
    byte[] Generar(FacturaDto factura, EmpresaDto emisor, bool enRollo = false, AjusteImpreso? ajuste = null);

    /// <summary>Un solo PDF con esas facturas, una detrás de otra. Cada una numera sus propias páginas.</summary>
    /// <param name="ajustes">El diseño de cada una, por su identificador. Las que no están salen con el estándar.</param>
    byte[] GenerarVarias(IReadOnlyList<FacturaDto> facturas, EmpresaDto emisor, IReadOnlyDictionary<Guid, AjusteImpreso>? ajustes = null);

    /// <summary>El papel de 80 mm de un ticket, o de una factura hecha en el mostrador, para mandarlo a la impresora desde el navegador sin pasar por un visor de PDF.</summary>
    string EnRollo(FacturaDto factura, EmpresaDto emisor);

    /// <summary>El QR tributario de la factura con su rótulo y, en VERI*FACTU, su leyenda. Null si no lo lleva (empresa del SII).</summary>
    QrImpreso? Qr(FacturaDto factura, EmpresaDto emisor);
}

/// <summary>Puerto de generación del PDF de un presupuesto.</summary>
public interface IGeneradorPdfPresupuesto
{
    /// <summary>Un solo PDF con esos presupuestos, uno detrás de otro, con los datos del emisor (la empresa). Cada uno numera sus propias páginas.</summary>
    byte[] Generar(IReadOnlyList<PresupuestoImpreso> presupuestos, EmpresaDto emisor);
}

/// <param name="FacturarA">El cliente al que se facturaría, si no es el que lo recibe.</param>
/// <param name="Idioma">En el que se imprime. Null = en español.</param>
public sealed record PresupuestoImpreso(PresupuestoDto Presupuesto, DestinatarioImpreso Cliente, DestinatarioImpreso? FacturarA = null, string? Idioma = null)
{
    /// <summary>El diseño con el que se imprime. Null = el estándar.</summary>
    public AjusteImpreso? Ajuste { get; init; }
}

/// <summary>Puerto de generación del impreso de un mandato SEPA (la orden de domiciliación que firma el deudor).</summary>
public interface IGeneradorPdfMandato
{
    /// <summary>Genera el impreso del mandato (CORE o B2B) con los datos del acreedor (la empresa).</summary>
    byte[] Generar(AlxorCore.Terceros.Aplicacion.MandatoImpresoDto mandato, EmpresaDto acreedor);
}

/// <summary>Datos del comercial en el impreso de su liquidación (los de su ficha al imprimir).</summary>
public sealed record ComercialImpresoDto(string Nombre, string? Nif, string? Domicilio, string? Email);

/// <summary>Puerto de generación del impreso de una liquidación de comisiones.</summary>
public interface IGeneradorPdfLiquidacionComisiones
{
    /// <summary>Genera la liquidación (facturas, comisión, lo ya liquidado y el importe) con los datos de la empresa.</summary>
    byte[] Generar(LiquidacionComisionesDto liquidacion, ComercialImpresoDto comercial, EmpresaDto emisor);
}

/// <summary>Puerto de generación del PDF de una carta de porte.</summary>
public interface IGeneradorPdfCartaPorte
{
    /// <summary>Genera el PDF de la carta de porte con los datos del emisor (la empresa/remitente).</summary>
    byte[] Generar(CartaPorteDto cartaPorte, EmpresaDto emisor);
}

/// <summary>
/// Datos del recibo de compensación del REAGP o de la autofactura que la empresa expide por una compra.
/// <paramref name="Autofactura"/> distingue los dos; el titular es el agricultor o el proveedor (con su domicilio en
/// una línea), y <paramref name="FirmadoEn"/>, la fecha en que constó su firma o aceptación.
/// </summary>
public sealed record DocumentoCompraImpresoDto(
    bool Autofactura, string Numero, DateOnly Fecha, string? LugarOperacion, string Concepto,
    string TitularNombre, string? TitularNif, string? TitularDomicilio, string? NumeroSocio,
    decimal BaseImponible, string CodigoIva, decimal PorcentajeIva, decimal CuotaIva,
    decimal PorcentajeIrpf, decimal RetencionIrpf, string? ClaveRetencion, decimal Total,
    bool Anulado, DateOnly? FirmadoEn)
{
    /// <summary>Sus líneas, si no es una sola por el importe entero.</summary>
    public IReadOnlyList<LineaDocumentoCompra> Lineas { get; init; } = [];

    /// <summary>Lo que suma cada tipo: (porcentaje, base, cuota).</summary>
    public IReadOnlyList<(decimal Porcentaje, decimal Base, decimal Cuota)> Impuestos { get; init; } = [];

    /// <summary>Qué rectifica. Null si no es una rectificativa.</summary>
    public RectificacionImpresa? Rectificacion { get; init; }
}

/// <summary>Lo que tiene que decir de sus rectificadas una factura rectificativa que expide la empresa (RD 1619/2012 art. 15).</summary>
/// <param name="Base">La base de las que sustituye. Null si va por diferencias.</param>
public sealed record RectificacionImpresa(bool Sustituye, string Causa, IReadOnlyList<(string Numero, DateOnly Fecha)> Facturas, DateOnly? Desde, DateOnly? Hasta, decimal? Base, decimal? Cuota);

/// <summary>Una línea del recibo de compensación o de la autofactura. Los importes, en euros y sin impuestos.</summary>
public sealed record LineaDocumentoCompra(string Descripcion, decimal Cantidad, string? Unidad, decimal Precio, decimal Porcentaje, decimal Importe);

/// <summary>Puerto de generación del recibo de compensación del REAGP o de la autofactura.</summary>
public interface IGeneradorPdfDocumentoCompra
{
    /// <summary>Genera el documento (original y duplicado) con los datos de la empresa que lo expide.</summary>
    byte[] Generar(DocumentoCompraImpresoDto documento, EmpresaDto empresa);
}

/// <summary>
/// Mensaje de correo con un adjunto. <see cref="NombreRemitente"/> y <see cref="ResponderA"/> son overrides
/// opcionales por empresa; si son nulos, el transporte usa su configuración (appsettings).
/// </summary>
public sealed record MensajeCorreo(string Para, string Asunto, string Cuerpo, byte[] Adjunto, string NombreAdjunto,
    string? NombreRemitente = null, string? ResponderA = null);

/// <summary>Puerto de envío de correo. En el MVP la implementación es un stub.</summary>
public interface IServicioCorreo
{
    /// <summary>Si hay un servidor de correo saliente configurado.</summary>
    bool Disponible => true;

    Task EnviarAsync(MensajeCorreo mensaje, CancellationToken ct = default);
}

/// <summary>Composición pura del cuerpo de un correo (añadir firma al pie). Sin dependencias, testeable.</summary>
public static class ComposicionCorreo
{
    /// <summary>Añade la firma al pie del cuerpo (separada por una línea en blanco). Firma vacía = sin cambios.</summary>
    public static string AplicarFirma(string cuerpoBase, string? firma) =>
        string.IsNullOrWhiteSpace(firma) ? cuerpoBase : cuerpoBase.TrimEnd() + "\n\n" + firma.Trim();

    /// <summary>Devuelve el texto o <c>null</c> si está vacío (para overrides opcionales).</summary>
    public static string? OpcionalONulo(string? valor) => string.IsNullOrWhiteSpace(valor) ? null : valor.Trim();
}

/// <summary>
/// Compone y envía un correo aplicando la <b>identidad y firma por empresa</b> (ajustes
/// <c>correo.remitente_nombre</c>, <c>correo.responder_a</c>, <c>correo.firma</c>, resueltos en cascada
/// empresa → grupo → defecto). El transporte (host/credenciales) sigue en la configuración del servidor.
/// </summary>
public sealed class CompositorCorreo
{
    /// <summary>El servidor de correo no lo ha admitido.</summary>
    public static readonly Error NoEnviado = Error.Conflicto("correo.no_enviado", "El servidor de correo no ha admitido el envío. Comprueba la dirección y la configuración del correo saliente.");

    private readonly IServicioCorreo _correo;
    private readonly AlxorCore.Nucleo.Aplicacion.IAjustes _ajustes;
    private readonly IConsultaEmpresas _empresas;

    public CompositorCorreo(IServicioCorreo correo, AlxorCore.Nucleo.Aplicacion.IAjustes ajustes, IConsultaEmpresas empresas)
    {
        _correo = correo;
        _ajustes = ajustes;
        _empresas = empresas;
    }

    public async Task EnviarAsync(Guid empresaId, string para, string asunto, string cuerpoBase, byte[] adjunto, string nombreAdjunto, CancellationToken ct = default)
    {
        var cuerpo = cuerpoBase;
        string? nombreRemitente = null;
        string? responderA = null;

        var empresa = await _empresas.ObtenerAsync(empresaId, ct).ConfigureAwait(false);
        if (empresa is { GrupoId: var grupoId } && grupoId != Guid.Empty)
        {
            var firma = await _ajustes.ObtenerTextoAsync(grupoId, empresaId, CatalogoAjustes.CorreoFirma, ct).ConfigureAwait(false);
            cuerpo = ComposicionCorreo.AplicarFirma(cuerpoBase, firma);
            nombreRemitente = ComposicionCorreo.OpcionalONulo(await _ajustes.ObtenerTextoAsync(grupoId, empresaId, CatalogoAjustes.CorreoRemitenteNombre, ct).ConfigureAwait(false));
            responderA = ComposicionCorreo.OpcionalONulo(await _ajustes.ObtenerTextoAsync(grupoId, empresaId, CatalogoAjustes.CorreoResponderA, ct).ConfigureAwait(false));
        }

        await _correo.EnviarAsync(new MensajeCorreo(para, asunto, cuerpo, adjunto, nombreAdjunto, nombreRemitente, responderA), ct).ConfigureAwait(false);
    }
}

/// <summary>Caso de uso: generar el PDF de una factura.</summary>
public sealed class GenerarPdfFactura
{
    private readonly IConsultaFacturas _facturas;
    private readonly IConsultaEmpresas _empresas;
    private readonly IGeneradorPdfFactura _generador;
    private readonly TraduccionDocumentos _traduccion;
    private readonly IConsultaCuentasPropias _cuentas;
    private readonly IEntidadesBancarias _bancos;
    private readonly SelectorDeDisenos _disenos;

    public GenerarPdfFactura(IConsultaFacturas facturas, IConsultaEmpresas empresas, IGeneradorPdfFactura generador, TraduccionDocumentos traduccion, IConsultaCuentasPropias cuentas,
        IEntidadesBancarias bancos, SelectorDeDisenos disenos)
    {
        _disenos = disenos;
        _cuentas = cuentas;
        _bancos = bancos;
        _traduccion = traduccion;
        _facturas = facturas;
        _empresas = empresas;
        _generador = generador;
    }

    public Task<Resultado<DocumentoPdf>> EjecutarAsync(Guid empresaId, Guid facturaId, CancellationToken ct = default) => EjecutarAsync(empresaId, facturaId, null, ct: ct);

    /// <param name="idioma">En cuál. Null = en el de la factura; «es» = en español.</param>
    /// <param name="enRollo">En el papel de 80 mm del mostrador, siempre en español.</param>
    /// <param name="diseno">Con cuál. Sin decirlo, con el que le corresponda. El papel de mostrador no lleva diseño.</param>
    public async Task<Resultado<DocumentoPdf>> EjecutarAsync(Guid empresaId, Guid facturaId, string? idioma, bool enRollo = false, DisenoPedido diseno = default, CancellationToken ct = default)
    {
        var leida = await LeerAsync(empresaId, facturaId, enRollo ? Idiomas.Espanol : idioma, ct).ConfigureAwait(false);
        if (leida.EsFallo)
        {
            return Resultado.Fallo<DocumentoPdf>(leida.Error);
        }

        var (factura, empresa) = leida.Valor;
        var ajuste = await _disenos.ParaAsync(empresaId, factura.AImprimir(), enRollo ? DisenoPedido.Estandar : diseno, ct).ConfigureAwait(false);
        return ajuste.EsFallo ? Resultado.Fallo<DocumentoPdf>(ajuste.Error)
            : Resultado.Ok(new DocumentoPdf($"{factura.NumeroCompleto.Replace('/', '-')}.pdf", _generador.Generar(factura, empresa, enRollo, ajuste.Valor),
                TextosImpreso.De(factura.Idioma).Con("Factura {0}", factura.NumeroCompleto)) { Idioma = factura.Idioma });
    }

    /// <summary>La factura como se imprime: en su idioma o en el que se pida, y con lo que necesita quien la paga desde otro país.</summary>
    public async Task<Resultado<(FacturaDto Factura, EmpresaDto Empresa)>> LeerAsync(Guid empresaId, Guid facturaId, string? idioma = null, CancellationToken ct = default)
    {
        var datos = await DatosAsync(empresaId, facturaId, ct).ConfigureAwait(false);
        if (datos.EsFallo)
        {
            return datos;
        }

        var elegido = Idiomas.Elegir(idioma, datos.Valor.Factura.Idioma);
        return elegido.EsFallo ? Resultado.Fallo<(FacturaDto, EmpresaDto)>(elegido.Error)
            : Resultado.Ok((await ParaPagarAsync(await _traduccion.EnAsync(empresaId, datos.Valor.Factura, elegido.Valor, ct).ConfigureAwait(false), ct).ConfigureAwait(false), datos.Valor.Empresa));
    }

    /// <summary>El papel de 80 mm de lo que se ha vendido en el mostrador, en SVG.</summary>
    public async Task<Resultado<string>> RolloAsync(Guid empresaId, Guid facturaId, CancellationToken ct = default)
    {
        var datos = await DatosAsync(empresaId, facturaId, ct).ConfigureAwait(false);
        if (datos.EsFallo)
        {
            return Resultado.Fallo<string>(datos.Error);
        }

        var factura = datos.Valor.Factura;
        return !ContenidoLegalFactura.CabeEnRollo(factura)
            ? Resultado.Fallo<string>(Error.Validacion("factura.no_es_de_mostrador", "La impresión en rollo solo está disponible para ventas de mostrador."))
            : Resultado.Ok(_generador.EnRollo(await _traduccion.EnAsync(empresaId, factura, Idiomas.Espanol, ct).ConfigureAwait(false), datos.Valor.Empresa));
    }

    /// <summary>
    /// A quien paga desde otro país o en otra moneda no le basta el IBAN: su banco le pide el BIC y el nombre del nuestro. Se toman de la cuenta de la empresa y, si no los tiene
    /// puestos, del maestro de entidades bancarias.
    /// </summary>
    private async Task<FacturaDto> ParaPagarAsync(FacturaDto factura, CancellationToken ct)
    {
        if (factura.CuentaCobro is not { } cuenta || (DivisasConocidas.EsEuro(factura.Divisa) && (string.IsNullOrWhiteSpace(factura.ClientePais) || DomicilioEnLineas.EsEspana(factura.ClientePais))))
        {
            return factura;
        }

        var suya = cuenta.CuentaId is { } id ? (await _cuentas.ListarAsync(ct).ConfigureAwait(false)).FirstOrDefault(c => c.Id == id) : null;
        var entidad = (await _bancos.DirectorioAsync(ct).ConfigureAwait(false)).DeIban(cuenta.Iban);
        var bic = string.IsNullOrWhiteSpace(suya?.Bic) ? entidad?.Bic : suya.Bic;
        return factura with { CuentaCobro = cuenta with { Banco = cuenta.Banco ?? entidad?.Nombre, Bic = string.IsNullOrWhiteSpace(bic) ? null : bic } };
    }

    /// <summary>El QR tributario de una factura, para quien la imprime sin su PDF (el ticket de la caja). Null dentro del resultado = no lleva.</summary>
    public async Task<Resultado<QrImpreso?>> QrAsync(Guid empresaId, Guid facturaId, CancellationToken ct = default)
    {
        var datos = await DatosAsync(empresaId, facturaId, ct).ConfigureAwait(false);
        return datos.EsFallo ? Resultado.Fallo<QrImpreso?>(datos.Error) : Resultado.Ok(_generador.Qr(datos.Valor.Factura, datos.Valor.Empresa));
    }

    private async Task<Resultado<(FacturaDto Factura, EmpresaDto Empresa)>> DatosAsync(Guid empresaId, Guid facturaId, CancellationToken ct)
    {
        if (await _facturas.ObtenerAsync(facturaId, ct).ConfigureAwait(false) is not { } factura)
        {
            return Resultado.Fallo<(FacturaDto, EmpresaDto)>(Error.NoEncontrado("factura.no_encontrada", "La factura no existe."));
        }

        return await _empresas.ObtenerAsync(empresaId, ct).ConfigureAwait(false) is { } empresa
            ? Resultado.Ok((factura, empresa))
            : Resultado.Fallo<(FacturaDto, EmpresaDto)>(Error.NoEncontrado("empresa.no_encontrada", "La empresa no existe."));
    }

    /// <summary>Cuántas facturas caben en un solo PDF.</summary>
    public const int MaximoVarias = 300;

    /// <summary>Un solo PDF con varias facturas, en el orden en que se piden, cada una con su diseño o todas con el que se diga.</summary>
    public async Task<Resultado<DocumentoPdf>> VariasAsync(Guid empresaId, IReadOnlyList<Guid>? facturaIds, DisenoPedido diseno = default, CancellationToken ct = default)
    {
        var ids = (facturaIds ?? []).Distinct().ToList();
        if (ids.Count is 0 or > MaximoVarias)
        {
            return Resultado.Fallo<DocumentoPdf>(Error.Validacion("factura.cuantas_imprimir", $"Selecciona entre 1 y {MaximoVarias} facturas para imprimirlas juntas."));
        }

        var empresa = await _empresas.ObtenerAsync(empresaId, ct).ConfigureAwait(false);
        if (empresa is null)
        {
            return Resultado.Fallo<DocumentoPdf>(Error.NoEncontrado("empresa.no_encontrada", "La empresa no existe."));
        }

        var facturas = new List<FacturaDto>(ids.Count);
        var ajustes = new Dictionary<Guid, AjusteImpreso>();
        foreach (var id in ids)
        {
            if (await _facturas.ObtenerAsync(id, ct).ConfigureAwait(false) is not { } factura)
            {
                return Resultado.Fallo<DocumentoPdf>(Error.NoEncontrado("factura.no_encontrada", "Una de las facturas no existe."));
            }

            facturas.Add(await ParaPagarAsync(await _traduccion.EnAsync(empresaId, factura, factura.Idioma, ct).ConfigureAwait(false), ct).ConfigureAwait(false));
            var ajuste = await _disenos.ParaAsync(empresaId, factura.AImprimir(), diseno, ct).ConfigureAwait(false);
            if (ajuste.EsFallo)
            {
                return Resultado.Fallo<DocumentoPdf>(ajuste.Error);
            }

            if (ajuste.Valor is { } suyo)
            {
                ajustes[factura.Id] = suyo;
            }
        }

        return Resultado.Ok(new DocumentoPdf(facturas.Count == 1 ? $"{facturas[0].NumeroCompleto.Replace('/', '-')}.pdf" : $"facturas-{facturas.Count}.pdf", _generador.GenerarVarias(facturas, empresa, ajustes)));
    }
}

/// <summary>PDF generado (nombre de archivo y contenido).</summary>
/// <param name="Titulo">Cómo se llama al enviarlo por correo: «Factura F2026/00012». Null = no se envía con su nombre.</param>
public sealed record DocumentoPdf(string NombreArchivo, byte[] Contenido, string? Titulo = null)
{
    /// <summary>En qué idioma está. Null = en español.</summary>
    public string? Idioma { get; init; }
}

/// <summary>Caso de uso: generar el PDF de un presupuesto.</summary>
public sealed class GenerarPdfPresupuesto
{
    private readonly ObtenerPresupuesto _presupuestos;
    private readonly IConsultaClientes _clientes;
    private readonly IConsultaEmpresas _empresas;
    private readonly IGeneradorPdfPresupuesto _generador;
    private readonly TraduccionDocumentos _traduccion;
    private readonly SelectorDeDisenos _disenos;

    public GenerarPdfPresupuesto(ObtenerPresupuesto presupuestos, IConsultaClientes clientes, IConsultaEmpresas empresas, IGeneradorPdfPresupuesto generador, TraduccionDocumentos traduccion,
        SelectorDeDisenos disenos)
    {
        _disenos = disenos;
        _traduccion = traduccion;
        _presupuestos = presupuestos;
        _clientes = clientes;
        _empresas = empresas;
        _generador = generador;
    }

    public Task<Resultado<DocumentoPdf>> EjecutarAsync(Guid empresaId, Guid presupuestoId, CancellationToken ct = default) => EjecutarAsync(empresaId, presupuestoId, null, ct: ct);

    /// <param name="idioma">En cuál. Null = en el del cliente; «es» = en español.</param>
    /// <param name="diseno">Con cuál. Sin decirlo, con el que le corresponda.</param>
    public Task<Resultado<DocumentoPdf>> EjecutarAsync(Guid empresaId, Guid presupuestoId, string? idioma, DisenoPedido diseno = default, CancellationToken ct = default) =>
        VariosAsync(empresaId, [presupuestoId], idioma, diseno, ct);

    /// <summary>El presupuesto como se imprime, en el idioma de su cliente o en el que se pida.</summary>
    public async Task<Resultado<PresupuestoImpreso>> LeerAsync(Guid empresaId, Guid presupuestoId, string? idioma = null, CancellationToken ct = default)
    {
        var consulta = await _presupuestos.EjecutarAsync(empresaId, presupuestoId, ct).ConfigureAwait(false);
        if (consulta.EsFallo)
        {
            return Resultado.Fallo<PresupuestoImpreso>(consulta.Error);
        }

        var elegido = Idiomas.Elegir(idioma, consulta.Valor.Idioma);
        if (elegido.EsFallo)
        {
            return Resultado.Fallo<PresupuestoImpreso>(elegido.Error);
        }

        var p = await _traduccion.EnAsync(empresaId, consulta.Valor, elegido.Valor, ct).ConfigureAwait(false);
        var cliente = await _clientes.ObtenerAsync(p.ClienteId, ct).ConfigureAwait(false);
        return Resultado.Ok(new PresupuestoImpreso(p, DestinatarioImpreso.De(p.ClienteNombre, cliente, elegido.Valor),
            await DestinatarioImpreso.DelPagadorAsync(p.FacturarAId, p.FacturarANombre, _clientes, elegido.Valor, ct).ConfigureAwait(false), elegido.Valor));
    }

    /// <summary>Un solo PDF con varios presupuestos, en el orden en que se piden.</summary>
    /// <param name="idioma">En cuál. Null = cada uno en el de su cliente; «es» = en español.</param>
    /// <param name="diseno">Con cuál, todos. Sin decirlo, cada uno con el que le corresponda.</param>
    public async Task<Resultado<DocumentoPdf>> VariosAsync(Guid empresaId, IReadOnlyList<Guid>? presupuestoIds, string? idioma = null, DisenoPedido diseno = default, CancellationToken ct = default)
    {
        var ids = (presupuestoIds ?? []).Distinct().ToList();
        if (ids.Count is 0 or > GenerarPdfAlbaranVenta.MaximoVarios)
        {
            return Resultado.Fallo<DocumentoPdf>(Error.Validacion("presupuesto.cuantos_imprimir", $"Selecciona entre 1 y {GenerarPdfAlbaranVenta.MaximoVarios} presupuestos para imprimirlos juntos."));
        }

        var empresa = await _empresas.ObtenerAsync(empresaId, ct).ConfigureAwait(false);
        if (empresa is null)
        {
            return Resultado.Fallo<DocumentoPdf>(Error.NoEncontrado("empresa.no_encontrada", "La empresa no existe."));
        }

        var presupuestos = new List<PresupuestoImpreso>(ids.Count);
        foreach (var id in ids)
        {
            var leido = await LeerAsync(empresaId, id, idioma, ct).ConfigureAwait(false);
            if (leido.EsFallo)
            {
                return Resultado.Fallo<DocumentoPdf>(leido.Error);
            }

            var ajuste = await _disenos.ParaAsync(empresaId, leido.Valor.AImprimir(), diseno, ct).ConfigureAwait(false);
            if (ajuste.EsFallo)
            {
                return Resultado.Fallo<DocumentoPdf>(ajuste.Error);
            }

            presupuestos.Add(leido.Valor with { Ajuste = ajuste.Valor });
        }

        var pdf = _generador.Generar(presupuestos, empresa);
        if (presupuestos is not [var uno])
        {
            return Resultado.Ok(new DocumentoPdf($"presupuestos-{presupuestos.Count}.pdf", pdf));
        }

        var t = TextosImpreso.De(uno.Idioma);
        return Resultado.Ok(new DocumentoPdf($"{uno.Presupuesto.NumeroCompleto.Replace('/', '-')}.pdf", pdf, t.Con("Presupuesto {0}", uno.Presupuesto.NumeroCompleto)) { Idioma = uno.Idioma });
    }
}

/// <summary>Datos para enviar un presupuesto por correo.</summary>
public sealed record EnviarPresupuestoComando(Guid PresupuestoId, string? Email);

/// <summary>Caso de uso: enviar un presupuesto por correo con su PDF adjunto. Desde ese momento el cliente lo tiene, y queda anotado.</summary>
public sealed class EnviarPresupuestoPorEmail
{
    private readonly GenerarPdfPresupuesto _generarPdf;
    private readonly CompositorCorreo _compositor;
    private readonly DestinatariosDocumento _destinatarios;
    private readonly ObtenerPresupuesto _presupuestos;
    private readonly DecidirPresupuesto _decidir;

    public EnviarPresupuestoPorEmail(GenerarPdfPresupuesto generarPdf, CompositorCorreo compositor, DestinatariosDocumento destinatarios, ObtenerPresupuesto presupuestos, DecidirPresupuesto decidir)
    {
        _presupuestos = presupuestos;
        _decidir = decidir;
        _generarPdf = generarPdf;
        _compositor = compositor;
        _destinatarios = destinatarios;
    }

    public async Task<Resultado> EjecutarAsync(Guid empresaId, EnviarPresupuestoComando comando, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(comando);

        var para = await _destinatarios.ParaEnviarAsync(empresaId, DocumentoCorreo.Presupuesto, comando.PresupuestoId, comando.Email, ct).ConfigureAwait(false);
        if (para.EsFallo)
        {
            return Resultado.Fallo(para.Error);
        }

        var pdf = await _generarPdf.EjecutarAsync(empresaId, comando.PresupuestoId, ct).ConfigureAwait(false);
        if (pdf.EsFallo)
        {
            return Resultado.Fallo(pdf.Error);
        }

        var presupuesto = await _presupuestos.EjecutarAsync(empresaId, comando.PresupuestoId, ct).ConfigureAwait(false);
        if (presupuesto.EsFallo)
        {
            return Resultado.Fallo(presupuesto.Error);
        }

        var t = TextosImpreso.De(pdf.Valor.Idioma);
        await _compositor.EnviarAsync(empresaId, para.Valor,
            pdf.Valor.Titulo!,
            t.Con("Adjuntamos nuestro presupuesto {0}, válido hasta el {1}. Quedamos a su disposición para cualquier duda.", presupuesto.Valor.NumeroCompleto, t.Dia(presupuesto.Valor.Validez)),
            pdf.Valor.Contenido, pdf.Valor.NombreArchivo, ct).ConfigureAwait(false);
        return await _decidir.AnotarEnvioAsync(empresaId, comando.PresupuestoId, para.Valor, ct).ConfigureAwait(false);
    }
}

/// <summary>Datos para enviar una factura por correo.</summary>
public sealed record EnviarFacturaComando(Guid FacturaId, string? Email);

/// <summary>Caso de uso: enviar una factura por correo con su PDF adjunto.</summary>
public sealed class EnviarFacturaPorEmail
{
    private readonly GenerarPdfFactura _generarPdf;
    private readonly CompositorCorreo _compositor;
    private readonly DestinatariosDocumento _destinatarios;
    private readonly GestionFacturas _gestion;

    public EnviarFacturaPorEmail(GenerarPdfFactura generarPdf, CompositorCorreo compositor, DestinatariosDocumento destinatarios, GestionFacturas gestion)
    {
        _generarPdf = generarPdf;
        _compositor = compositor;
        _destinatarios = destinatarios;
        _gestion = gestion;
    }

    public async Task<Resultado> EjecutarAsync(Guid empresaId, EnviarFacturaComando comando, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(comando);

        var para = await _destinatarios.ParaEnviarAsync(empresaId, DocumentoCorreo.Factura, comando.FacturaId, comando.Email, ct).ConfigureAwait(false);
        if (para.EsFallo)
        {
            return Resultado.Fallo(para.Error);
        }

        var pdf = await _generarPdf.EjecutarAsync(empresaId, comando.FacturaId, ct).ConfigureAwait(false);
        if (pdf.EsFallo)
        {
            return Resultado.Fallo(pdf.Error);
        }

        await _compositor.EnviarAsync(empresaId, para.Valor,
            pdf.Valor.Titulo!,
            TextosImpreso.De(pdf.Valor.Idioma)["Adjuntamos su factura. Gracias por su confianza."],
            pdf.Valor.Contenido, pdf.Valor.NombreArchivo, ct).ConfigureAwait(false);
        return await _gestion.AnotarEnvioAsync(empresaId, comando.FacturaId, para.Valor, ct).ConfigureAwait(false);
    }
}

/// <summary>Caso de uso: el PDF de una carta de porte. Con el DeCA emitido, es su fichero tal como está guardado.</summary>
public sealed class GenerarPdfCartaPorte
{
    private readonly IConsultaCartasPorte _cartas;
    private readonly IConsultaEmpresas _empresas;
    private readonly IGeneradorPdfCartaPorte _generador;

    public GenerarPdfCartaPorte(IConsultaCartasPorte cartas, IConsultaEmpresas empresas, IGeneradorPdfCartaPorte generador)
    {
        _cartas = cartas;
        _empresas = empresas;
        _generador = generador;
    }

    public async Task<Resultado<DocumentoPdf>> EjecutarAsync(Guid empresaId, Guid cartaPorteId, CancellationToken ct = default)
    {
        var carta = await _cartas.ObtenerAsync(cartaPorteId, ct).ConfigureAwait(false);
        if (carta is null)
        {
            return Resultado.Fallo<DocumentoPdf>(Error.NoEncontrado("cartaporte.no_encontrada", "La carta de porte no existe."));
        }

        if (carta.Deca is not null && await _cartas.FicheroDecaAsync(cartaPorteId, null, ct).ConfigureAwait(false) is { } deca)
        {
            return Resultado.Ok(new DocumentoPdf(DescargarDeca.Nombre(carta), deca));
        }

        var empresa = await _empresas.ObtenerAsync(empresaId, ct).ConfigureAwait(false);
        if (empresa is null)
        {
            return Resultado.Fallo<DocumentoPdf>(Error.NoEncontrado("empresa.no_encontrada", "La empresa no existe."));
        }

        var bytes = _generador.Generar(carta, empresa);
        return Resultado.Ok(new DocumentoPdf($"carta-porte-{carta.NumeroCompleto.Replace('/', '-')}.pdf", bytes));
    }
}

/// <summary>
/// Caso de uso: imprimir una <b>liquidación de comisiones</b> para entregarla al comercial (o al agente, que factura
/// con ella sus comisiones).
/// </summary>
public sealed class GenerarPdfLiquidacionComisiones
{
    private readonly IConsultaEmpresas _empresas;
    private readonly IGeneradorPdfLiquidacionComisiones _generador;

    public GenerarPdfLiquidacionComisiones(IConsultaEmpresas empresas, IGeneradorPdfLiquidacionComisiones generador)
    {
        _empresas = empresas;
        _generador = generador;
    }

    public async Task<Resultado<DocumentoPdf>> EjecutarAsync(Guid empresaId, LiquidacionComisionesDto liquidacion, ComercialImpresoDto comercial, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(liquidacion);
        ArgumentNullException.ThrowIfNull(comercial);
        var empresa = await _empresas.ObtenerAsync(empresaId, ct).ConfigureAwait(false);
        if (empresa is null)
        {
            return Resultado.Fallo<DocumentoPdf>(Error.NoEncontrado("empresa.no_encontrada", "La empresa no existe."));
        }

        var bytes = _generador.Generar(liquidacion, comercial, empresa);
        return Resultado.Ok(new DocumentoPdf($"liquidacion-comisiones-{liquidacion.Numero}.pdf", bytes));
    }
}

/// <summary>
/// Caso de uso: imprimir un <b>mandato SEPA</b> para que lo firme el deudor (orden de domiciliación CORE o B2B
/// con el texto legal, los datos del acreedor —con su identificador— y los del deudor y su cuenta).
/// </summary>
public sealed class GenerarPdfMandato
{
    private readonly AlxorCore.Terceros.Aplicacion.MandatosSepa _mandatos;
    private readonly IConsultaEmpresas _empresas;
    private readonly IGeneradorPdfMandato _generador;

    public GenerarPdfMandato(AlxorCore.Terceros.Aplicacion.MandatosSepa mandatos, IConsultaEmpresas empresas, IGeneradorPdfMandato generador)
    {
        _mandatos = mandatos;
        _empresas = empresas;
        _generador = generador;
    }

    public async Task<Resultado<DocumentoPdf>> EjecutarAsync(Guid empresaId, Guid mandatoId, CancellationToken ct = default)
    {
        var mandato = await _mandatos.ImpresoAsync(mandatoId, ct).ConfigureAwait(false);
        if (mandato.EsFallo)
        {
            return Resultado.Fallo<DocumentoPdf>(mandato.Error);
        }

        var empresa = await _empresas.ObtenerAsync(empresaId, ct).ConfigureAwait(false);
        if (empresa is null)
        {
            return Resultado.Fallo<DocumentoPdf>(Error.NoEncontrado("empresa.no_encontrada", "La empresa no existe."));
        }

        var bytes = _generador.Generar(mandato.Valor, empresa);
        var nombre = new string(mandato.Valor.Mandato.Referencia.Select(c => char.IsAsciiLetterOrDigit(c) || c == '-' ? c : '-').ToArray());
        return Resultado.Ok(new DocumentoPdf($"mandato-sepa-{nombre}.pdf", bytes));
    }
}
