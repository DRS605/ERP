using AlxorCore.Documentos.Disenos;
using AlxorCore.Facturacion.Aplicacion;
using AlxorCore.Nucleo.Comun;
using AlxorCore.Nucleo.Resultados;
using AlxorCore.Organizacion.Aplicacion.Modelos;
using AlxorCore.Organizacion.Aplicacion.Puertos;
using AlxorCore.Terceros.Aplicacion;

namespace AlxorCore.Documentos.Aplicacion;

/// <summary>Puerto de generación del PDF de un pedido de venta (confirmación de pedido).</summary>
public interface IGeneradorPdfPedidoVenta
{
    /// <summary>Un solo PDF con esos pedidos, uno detrás de otro. Cada uno numera sus propias páginas.</summary>
    byte[] Generar(IReadOnlyList<PedidoImpreso> pedidos, EmpresaDto emisor);
}

/// <param name="FacturarA">El cliente al que se factura, si no es el que lo recibe.</param>
/// <param name="Idioma">En el que se imprime. Null = en español.</param>
public sealed record PedidoImpreso(PedidoVentaDto Pedido, DestinatarioImpreso Cliente, DestinatarioImpreso? FacturarA = null, string? Idioma = null)
{
    /// <summary>El diseño con el que se imprime. Null = el estándar.</summary>
    public AjusteImpreso? Ajuste { get; init; }
}

/// <summary>A quién va un documento, tal como se imprime.</summary>
public sealed record DestinatarioImpreso(string Nombre, string? Nif, IReadOnlyList<string> Domicilio)
{
    /// <summary>El cliente de un documento de venta: el nombre que se guardó en él y el NIF y el domicilio de su ficha.</summary>
    /// <param name="idioma">En el que se escribe su país. Null = en español.</param>
    public static DestinatarioImpreso De(string nombre, ClienteDto? ficha, string? idioma)
    {
        return ficha is null ? new(nombre, null, [])
            : new(nombre, ficha.NifEnDocumentos(), DomicilioEnLineas.De(ficha.Calle, ficha.CodigoPostal, ficha.Poblacion, ficha.Provincia, ficha.Pais, idioma));
    }

    /// <summary>El cliente al que se factura un documento de venta. Null si es el mismo que lo recibe.</summary>
    public static async Task<DestinatarioImpreso?> DelPagadorAsync(Guid? facturarAId, string? nombre, IConsultaClientes clientes, string? idioma, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(clientes);
        return facturarAId is { } id ? De(nombre ?? string.Empty, await clientes.ObtenerAsync(id, ct).ConfigureAwait(false), idioma) : null;
    }
}

/// <summary>Puerto de generación del PDF de un albarán de venta (nota de entrega).</summary>
public interface IGeneradorPdfAlbaranVenta
{
    /// <summary>Un solo PDF con esos albaranes, uno detrás de otro. Cada uno numera sus propias páginas.</summary>
    byte[] Generar(IReadOnlyList<AlbaranImpreso> albaranes, EmpresaDto emisor);
}

/// <param name="Valorado">Con precios y totales.</param>
/// <param name="FacturarA">El cliente al que se factura, si no es el que lo recibe.</param>
/// <param name="Idioma">En el que se imprime. Null = en español.</param>
public sealed record AlbaranImpreso(AlbaranVentaDto Albaran, DestinatarioImpreso Cliente, bool Valorado, DestinatarioImpreso? FacturarA = null, string? Idioma = null)
{
    /// <summary>El diseño con el que se imprime. Null = el estándar.</summary>
    public AjusteImpreso? Ajuste { get; init; }
}

/// <summary>Caso de uso: generar el PDF de un pedido de venta.</summary>
public sealed class GenerarPdfPedidoVenta
{
    private readonly ObtenerPedidoVenta _pedidos;
    private readonly IConsultaClientes _clientes;
    private readonly IConsultaEmpresas _empresas;
    private readonly IGeneradorPdfPedidoVenta _generador;
    private readonly TraduccionDocumentos _traduccion;
    private readonly SelectorDeDisenos _disenos;

    public GenerarPdfPedidoVenta(ObtenerPedidoVenta pedidos, IConsultaClientes clientes, IConsultaEmpresas empresas, IGeneradorPdfPedidoVenta generador, TraduccionDocumentos traduccion,
        SelectorDeDisenos disenos)
    {
        _disenos = disenos;
        _traduccion = traduccion;
        _pedidos = pedidos;
        _clientes = clientes;
        _empresas = empresas;
        _generador = generador;
    }

    public Task<Resultado<DocumentoPdf>> EjecutarAsync(Guid empresaId, Guid pedidoId, CancellationToken ct = default) => EjecutarAsync(empresaId, pedidoId, null, ct: ct);

    /// <param name="idioma">En cuál. Null = en el del cliente; «es» = en español.</param>
    /// <param name="diseno">Con cuál. Sin decirlo, con el que le corresponda.</param>
    public Task<Resultado<DocumentoPdf>> EjecutarAsync(Guid empresaId, Guid pedidoId, string? idioma, DisenoPedido diseno = default, CancellationToken ct = default) =>
        VariosAsync(empresaId, [pedidoId], idioma, diseno, ct);

    /// <summary>El pedido como se imprime, en el idioma de su cliente o en el que se pida.</summary>
    public async Task<Resultado<PedidoImpreso>> LeerAsync(Guid empresaId, Guid pedidoId, string? idioma = null, CancellationToken ct = default)
    {
        if (await _pedidos.EjecutarAsync(empresaId, pedidoId, ct).ConfigureAwait(false) is not { } leido)
        {
            return Resultado.Fallo<PedidoImpreso>(Error.NoEncontrado("pedidoventa.no_encontrado", "El pedido de venta no existe."));
        }

        var elegido = Idiomas.Elegir(idioma, leido.Idioma);
        if (elegido.EsFallo)
        {
            return Resultado.Fallo<PedidoImpreso>(elegido.Error);
        }

        var p = await _traduccion.EnAsync(empresaId, leido, elegido.Valor, ct).ConfigureAwait(false);
        var cliente = await _clientes.ObtenerAsync(p.ClienteId, ct).ConfigureAwait(false);
        return Resultado.Ok(new PedidoImpreso(p, DestinatarioImpreso.De(p.ClienteNombre, cliente, elegido.Valor),
            await DestinatarioImpreso.DelPagadorAsync(p.FacturarAId, p.FacturarANombre, _clientes, elegido.Valor, ct).ConfigureAwait(false), elegido.Valor));
    }

    /// <summary>Un solo PDF con varios pedidos, en el orden en que se piden.</summary>
    /// <param name="idioma">En cuál. Null = cada uno en el de su cliente; «es» = en español.</param>
    /// <param name="diseno">Con cuál, todos. Sin decirlo, cada uno con el que le corresponda.</param>
    public async Task<Resultado<DocumentoPdf>> VariosAsync(Guid empresaId, IReadOnlyList<Guid>? pedidoIds, string? idioma = null, DisenoPedido diseno = default, CancellationToken ct = default)
    {
        var ids = (pedidoIds ?? []).Distinct().ToList();
        if (ids.Count is 0 or > GenerarPdfAlbaranVenta.MaximoVarios)
        {
            return Resultado.Fallo<DocumentoPdf>(Error.Validacion("pedidoventa.cuantos_imprimir", $"Selecciona entre 1 y {GenerarPdfAlbaranVenta.MaximoVarios} pedidos para imprimirlos juntos."));
        }

        var empresa = await _empresas.ObtenerAsync(empresaId, ct).ConfigureAwait(false);
        if (empresa is null)
        {
            return Resultado.Fallo<DocumentoPdf>(Error.NoEncontrado("empresa.no_encontrada", "La empresa no existe."));
        }

        var pedidos = new List<PedidoImpreso>(ids.Count);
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

            pedidos.Add(leido.Valor with { Ajuste = ajuste.Valor });
        }

        var pdf = _generador.Generar(pedidos, empresa);
        if (pedidos is not [var uno])
        {
            return Resultado.Ok(new DocumentoPdf($"pedidos-{pedidos.Count}.pdf", pdf));
        }

        var t = TextosImpreso.De(uno.Idioma);
        return Resultado.Ok(new DocumentoPdf(t.Fichero("Pedido", uno.Pedido.NumeroCompleto), pdf, t.Con("Pedido {0}", uno.Pedido.NumeroCompleto)) { Idioma = uno.Idioma });
    }
}

/// <summary>Caso de uso: generar el PDF de un albarán de venta, con precios o sin ellos.</summary>
public sealed class GenerarPdfAlbaranVenta
{
    private readonly ObtenerAlbaranVenta _albaranes;
    private readonly IConsultaClientes _clientes;
    private readonly IConsultaEmpresas _empresas;
    private readonly IGeneradorPdfAlbaranVenta _generador;
    private readonly TraduccionDocumentos _traduccion;
    private readonly SelectorDeDisenos _disenos;

    public GenerarPdfAlbaranVenta(ObtenerAlbaranVenta albaranes, IConsultaClientes clientes, IConsultaEmpresas empresas, IGeneradorPdfAlbaranVenta generador, TraduccionDocumentos traduccion,
        SelectorDeDisenos disenos)
    {
        _disenos = disenos;
        _traduccion = traduccion;
        _albaranes = albaranes;
        _clientes = clientes;
        _empresas = empresas;
        _generador = generador;
    }

    /// <summary>Cuántos albaranes caben en un solo PDF.</summary>
    public const int MaximoVarios = 300;

    // Al imprimir muchos, los de un mismo cliente leen su ficha una vez.
    private readonly Dictionary<Guid, ClienteDto?> _fichas = [];

    /// <param name="valorado">Con precios y totales. Null = como diga la ficha del cliente.</param>
    /// <param name="idioma">En cuál. Null = en el del cliente; «es» = en español.</param>
    /// <param name="diseno">Con cuál. Sin decirlo, con el que le corresponda.</param>
    public Task<Resultado<DocumentoPdf>> EjecutarAsync(Guid empresaId, Guid albaranId, bool? valorado = null, string? idioma = null, DisenoPedido diseno = default, CancellationToken ct = default) =>
        VariosAsync(empresaId, [albaranId], valorado, idioma, diseno, ct);

    /// <summary>El albarán como se imprime, en el idioma de su cliente o en el que se pida.</summary>
    /// <param name="valorado">Con precios y totales. Null = como diga la ficha del cliente.</param>
    public async Task<Resultado<AlbaranImpreso>> LeerAsync(Guid empresaId, Guid albaranId, bool? valorado = null, string? idioma = null, CancellationToken ct = default)
    {
        var albaran = await _albaranes.EjecutarAsync(empresaId, albaranId, ct).ConfigureAwait(false);
        if (albaran.EsFallo)
        {
            return Resultado.Fallo<AlbaranImpreso>(albaran.Error);
        }

        var elegido = Idiomas.Elegir(idioma, albaran.Valor.Idioma);
        if (elegido.EsFallo)
        {
            return Resultado.Fallo<AlbaranImpreso>(elegido.Error);
        }

        var a = await _traduccion.EnAsync(empresaId, albaran.Valor, elegido.Valor, ct).ConfigureAwait(false);
        if (!_fichas.TryGetValue(a.ClienteId, out var cliente))
        {
            _fichas[a.ClienteId] = cliente = await _clientes.ObtenerAsync(a.ClienteId, ct).ConfigureAwait(false);
        }

        return Resultado.Ok(new AlbaranImpreso(a, DestinatarioImpreso.De(a.ClienteNombre, cliente, elegido.Valor), valorado ?? cliente?.AlbaranValorado ?? false,
            await DestinatarioImpreso.DelPagadorAsync(a.FacturarAId, a.FacturarANombre, _clientes, elegido.Valor, ct).ConfigureAwait(false), elegido.Valor));
    }

    /// <summary>Un solo PDF con varios albaranes, en el orden en que se piden.</summary>
    /// <param name="valorado">Con precios y totales. Null = como diga la ficha de cada cliente.</param>
    /// <param name="idioma">En cuál. Null = cada uno en el de su cliente; «es» = en español.</param>
    /// <param name="diseno">Con cuál, todos. Sin decirlo, cada uno con el que le corresponda.</param>
    public async Task<Resultado<DocumentoPdf>> VariosAsync(Guid empresaId, IReadOnlyList<Guid>? albaranIds, bool? valorado = null, string? idioma = null, DisenoPedido diseno = default,
        CancellationToken ct = default)
    {
        var ids = (albaranIds ?? []).Distinct().ToList();
        if (ids.Count is 0 or > MaximoVarios)
        {
            return Resultado.Fallo<DocumentoPdf>(Error.Validacion("albaranventa.cuantos_imprimir", $"Selecciona entre 1 y {MaximoVarios} albaranes para imprimirlos juntos."));
        }

        var empresa = await _empresas.ObtenerAsync(empresaId, ct).ConfigureAwait(false);
        if (empresa is null)
        {
            return Resultado.Fallo<DocumentoPdf>(Error.NoEncontrado("empresa.no_encontrada", "La empresa no existe."));
        }

        var albaranes = new List<AlbaranImpreso>(ids.Count);
        foreach (var id in ids)
        {
            var leido = await LeerAsync(empresaId, id, valorado, idioma, ct).ConfigureAwait(false);
            if (leido.EsFallo)
            {
                return Resultado.Fallo<DocumentoPdf>(leido.Error);
            }

            var ajuste = await _disenos.ParaAsync(empresaId, leido.Valor.AImprimir(), diseno, ct).ConfigureAwait(false);
            if (ajuste.EsFallo)
            {
                return Resultado.Fallo<DocumentoPdf>(ajuste.Error);
            }

            albaranes.Add(leido.Valor with { Ajuste = ajuste.Valor });
        }

        var pdf = _generador.Generar(albaranes, empresa);
        if (albaranes is not [var uno])
        {
            return Resultado.Ok(new DocumentoPdf($"albaranes-{albaranes.Count}.pdf", pdf));
        }

        var t = TextosImpreso.De(uno.Idioma);
        return Resultado.Ok(new DocumentoPdf(t.Fichero("Albarán", uno.Albaran.NumeroCompleto), pdf, t.Con("Albarán {0}", uno.Albaran.NumeroCompleto)) { Idioma = uno.Idioma });
    }
}

/// <summary>Datos para enviar un pedido de venta por correo.</summary>
public sealed record EnviarPedidoVentaComando(Guid PedidoVentaId, string? Email);

/// <summary>Caso de uso: enviar un pedido de venta por correo con su PDF adjunto.</summary>
public sealed class EnviarPedidoVentaPorEmail
{
    private readonly GenerarPdfPedidoVenta _generarPdf;
    private readonly CompositorCorreo _compositor;
    private readonly DestinatariosDocumento _destinatarios;

    public EnviarPedidoVentaPorEmail(GenerarPdfPedidoVenta generarPdf, CompositorCorreo compositor, DestinatariosDocumento destinatarios)
    {
        _generarPdf = generarPdf;
        _compositor = compositor;
        _destinatarios = destinatarios;
    }

    public async Task<Resultado> EjecutarAsync(Guid empresaId, EnviarPedidoVentaComando comando, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(comando);
        var para = await _destinatarios.ParaEnviarAsync(empresaId, DocumentoCorreo.PedidoVenta, comando.PedidoVentaId, comando.Email, ct).ConfigureAwait(false);
        if (para.EsFallo)
        {
            return Resultado.Fallo(para.Error);
        }

        var pdf = await _generarPdf.EjecutarAsync(empresaId, comando.PedidoVentaId, ct).ConfigureAwait(false);
        if (pdf.EsFallo)
        {
            return Resultado.Fallo(pdf.Error);
        }

        await _compositor.EnviarAsync(empresaId, para.Valor,
            pdf.Valor.Titulo!,
            TextosImpreso.De(pdf.Valor.Idioma)["Adjuntamos su pedido. Quedamos a su disposición."],
            pdf.Valor.Contenido, pdf.Valor.NombreArchivo, ct).ConfigureAwait(false);
        return Resultado.Ok();
    }
}

/// <summary>Datos para enviar un albarán de venta por correo.</summary>
public sealed record EnviarAlbaranVentaComando(Guid AlbaranId, string? Email);

/// <summary>Caso de uso: enviar un albarán de venta por correo con su PDF adjunto.</summary>
public sealed class EnviarAlbaranVentaPorEmail
{
    private readonly GenerarPdfAlbaranVenta _generarPdf;
    private readonly CompositorCorreo _compositor;
    private readonly DestinatariosDocumento _destinatarios;

    public EnviarAlbaranVentaPorEmail(GenerarPdfAlbaranVenta generarPdf, CompositorCorreo compositor, DestinatariosDocumento destinatarios)
    {
        _generarPdf = generarPdf;
        _compositor = compositor;
        _destinatarios = destinatarios;
    }

    public async Task<Resultado> EjecutarAsync(Guid empresaId, EnviarAlbaranVentaComando comando, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(comando);
        var para = await _destinatarios.ParaEnviarAsync(empresaId, DocumentoCorreo.AlbaranVenta, comando.AlbaranId, comando.Email, ct).ConfigureAwait(false);
        if (para.EsFallo)
        {
            return Resultado.Fallo(para.Error);
        }

        var pdf = await _generarPdf.EjecutarAsync(empresaId, comando.AlbaranId, ct: ct).ConfigureAwait(false);
        if (pdf.EsFallo)
        {
            return Resultado.Fallo(pdf.Error);
        }

        await _compositor.EnviarAsync(empresaId, para.Valor,
            pdf.Valor.Titulo!,
            TextosImpreso.De(pdf.Valor.Idioma)["Adjuntamos el albarán de entrega de su pedido."],
            pdf.Valor.Contenido, pdf.Valor.NombreArchivo, ct).ConfigureAwait(false);
        return Resultado.Ok();
    }
}
