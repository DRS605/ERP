using System.Net.Mail;
using AlxorCore.Catalogo.Aplicacion;
using AlxorCore.Compras.Aplicacion;
using AlxorCore.Compras.Dominio;
using AlxorCore.Documentos.Disenos;
using AlxorCore.Facturacion.Aplicacion;
using AlxorCore.Nucleo.Aplicacion;
using AlxorCore.Nucleo.Comun;
using AlxorCore.Nucleo.Resultados;
using AlxorCore.Nucleo.Tiempo;
using AlxorCore.Organizacion.Aplicacion.Modelos;
using AlxorCore.Organizacion.Aplicacion.Puertos;
using AlxorCore.Terceros.Aplicacion;

namespace AlxorCore.Documentos.Aplicacion;

/// <summary>Puerto de generación del PDF de un pedido de compra.</summary>
public interface IGeneradorPdfPedidoCompra
{
    /// <summary>Un solo PDF con esos pedidos, uno detrás de otro. Cada uno numera sus propias páginas.</summary>
    byte[] Generar(IReadOnlyList<PedidoCompraImpreso> pedidos, EmpresaDto emisor);
}

/// <summary>Dónde se entrega la mercancía.</summary>
/// <param name="Nombre">El del almacén o el de la empresa. Null = solo consta la dirección.</param>
/// <param name="Domicilio">En líneas, como se escribe en un sobre.</param>
public sealed record EntregaImpresa(string? Nombre, string? Domicilio);

/// <param name="Proveedor">Con el NIF y el domicilio que tenía al hacerle el pedido.</param>
/// <param name="Entrega">La del pedido.</param>
/// <param name="Idioma">En el que se imprime. Null = en español.</param>
public sealed record PedidoCompraImpreso(PedidoDto Pedido, DestinatarioImpreso Proveedor, EntregaImpresa Entrega, string? Idioma = null)
{
    /// <summary>La de las líneas que van a otro almacén, por el almacén.</summary>
    public IReadOnlyDictionary<Guid, EntregaImpresa> OtrasEntregas { get; init; } = new Dictionary<Guid, EntregaImpresa>();

    /// <summary>El día en el que se le mandó otro que ya no vale, porque el pedido ha cambiado después.</summary>
    public DateOnly? SustituyeAlDel { get; init; }

    /// <summary>El diseño con el que se imprime. Null = el estándar.</summary>
    public AjusteImpreso? Ajuste { get; init; }
}

/// <summary>Caso de uso: generar el PDF de un pedido de compra, en el idioma de su proveedor.</summary>
public sealed class GenerarPdfPedidoCompra(ObtenerPedido pedidos, IConsultaProveedores proveedores, IConsultaProductos articulos, IConsultaAlmacenes almacenes, IConsultaEmpresas empresas,
    IGeneradorPdfPedidoCompra generador, TraduccionDocumentos traduccion, IRepositorioConceptosPorDefecto conceptos, SelectorDeDisenos disenos, IReloj reloj)
{
    /// <summary>Cuántos pedidos caben en un solo PDF.</summary>
    public const int MaximoVarios = GenerarPdfAlbaranVenta.MaximoVarios;

    /// <param name="idioma">En cuál. Null = en el del proveedor; «es» = en español.</param>
    /// <param name="diseno">Con cuál. Sin decirlo, con el que le corresponda.</param>
    public Task<Resultado<DocumentoPdf>> EjecutarAsync(Guid empresaId, Guid pedidoId, string? idioma = null, DisenoPedido diseno = default, CancellationToken ct = default) =>
        VariosAsync(empresaId, [pedidoId], idioma, diseno, ct);

    /// <summary>El pedido como se imprime.</summary>
    public async Task<Resultado<PedidoCompraImpreso>> LeerAsync(Guid empresaId, Guid pedidoId, string? idioma = null, CancellationToken ct = default)
    {
        if (await pedidos.EjecutarAsync(empresaId, pedidoId, ct).ConfigureAwait(false) is not { } pedido)
        {
            return Resultado.Fallo<PedidoCompraImpreso>(Error.NoEncontrado("pedido.no_encontrado", "El pedido no existe."));
        }

        if (await empresas.ObtenerAsync(empresaId, ct).ConfigureAwait(false) is not { } empresa)
        {
            return Resultado.Fallo<PedidoCompraImpreso>(Error.NoEncontrado("empresa.no_encontrada", "La empresa no existe."));
        }

        var elegido = Idiomas.Elegir(idioma, pedido.Idioma);
        if (elegido.EsFallo)
        {
            return Resultado.Fallo<PedidoCompraImpreso>(elegido.Error);
        }

        var g = await traduccion.GlosarioAsync(empresaId, elegido.Valor, pedido.Lineas.Select(l => l.ProductoId),
            [pedido.FormaPagoNombre, pedido.FormaPagoProveedor, .. pedido.Lineas.Select(l => l.Descripcion), .. pedido.Conceptos.Select(c => c.Concepto)],
            Idiomas.Posicion(elegido.Valor) == 0 || pedido.Conceptos.Count == 0 ? [] : (await conceptos.ListarAsync(empresaId, ct).ConfigureAwait(false)).Select(c => (c.Concepto, c.ConceptoEnIdiomas)), ct).ConfigureAwait(false);

        // Sin unidad de compra, la cantidad está en la del artículo: el proveedor tiene que saber de qué son las 500.
        var sinUnidad = pedido.Lineas.Where(l => l.Unidad is null).Select(l => l.ProductoId).OfType<Guid>().Distinct().ToList();
        var unidades = sinUnidad.Count == 0 ? [] : (await articulos.ObtenerVariosAsync(sinUnidad, ct).ConfigureAwait(false)).ToDictionary(a => a.Key, a => a.Value.Unidad);
        var traducido = pedido with
        {
            FormaPagoNombre = g.Texto(pedido.FormaPagoNombre),
            FormaPagoProveedor = g.Texto(pedido.FormaPagoProveedor),
            Lineas = pedido.Lineas.Select(l => l with
            {
                Descripcion = g.Descripcion(l.ProductoId, l.Descripcion), Unidad = l.Unidad ?? (l.ProductoId is { } articulo ? unidades.GetValueOrDefault(articulo) : null),
            }).ToList(),
            Conceptos = pedido.Conceptos.Select(c => c with { Concepto = g.Texto(c.Concepto)! }).ToList(),
        };

        // Los pedidos anteriores a que se guardaran su NIF y su domicilio llevan los de la ficha.
        var ficha = pedido.ProveedorId is { } proveedorId ? await proveedores.ObtenerAsync(proveedorId, ct).ConfigureAwait(false) : null;
        var domicilio = string.IsNullOrWhiteSpace(pedido.ProveedorDomicilio) && ficha is not null
            ? DomicilioEnLineas.De(ficha.Calle, ficha.CodigoPostal, ficha.Poblacion, ficha.Provincia, ficha.Pais, elegido.Valor)
            : DomicilioEnLineas.En(elegido.Valor, (pedido.ProveedorDomicilio ?? string.Empty).Split('\n', StringSplitOptions.RemoveEmptyEntries));
        var esDeFuera = ficha is not null && !string.IsNullOrWhiteSpace(ficha.Pais) && !DomicilioEnLineas.EsEspana(ficha.Pais);
        var otras = new Dictionary<Guid, EntregaImpresa>();
        foreach (var (almacenId, nombre) in pedido.Lineas.Where(l => l.AlmacenId is not null && l.AlmacenId != pedido.AlmacenId).Select(l => (l.AlmacenId!.Value, l.AlmacenNombre)).Distinct())
        {
            otras[almacenId] = await LugarDeEntrega.EnAlmacenAsync(almacenes, almacenId, nombre, empresa, esDeFuera, ct).ConfigureAwait(false);
        }

        var entrega = !string.IsNullOrWhiteSpace(pedido.DireccionEntrega) ? new EntregaImpresa(null, pedido.DireccionEntrega)
            : pedido.AlmacenId is { } suyo ? await LugarDeEntrega.EnAlmacenAsync(almacenes, suyo, pedido.AlmacenNombre, empresa, esDeFuera, ct).ConfigureAwait(false)
            : LugarDeEntrega.EnLaEmpresa(empresa, empresa.RazonSocial, esDeFuera);

        // Todas las líneas al mismo almacén, aunque el pedido diga otro: no hay más lugar que ese.
        if (pedido.Lineas.Select(l => l.AlmacenId is { } suyo && otras.ContainsKey(suyo) ? suyo : (Guid?)null).Distinct().ToList() is [{ } unico])
        {
            (entrega, otras) = (otras[unico], []);
        }

        return Resultado.Ok(new PedidoCompraImpreso(traducido, new DestinatarioImpreso(pedido.ProveedorTexto, pedido.ProveedorNif ?? ficha?.NifFiscal ?? ficha?.NifIva, domicilio), entrega, elegido.Valor)
        {
            OtrasEntregas = otras,
            SustituyeAlDel = pedido is { CambiadoTrasEnviar: true, EnviadoEn: { } antes } ? reloj.Zona.Dia(antes) : null,
        });
    }

    /// <summary>Un solo PDF con varios pedidos, en el orden en que se piden.</summary>
    /// <param name="idioma">En cuál. Null = cada uno en el de su proveedor; «es» = en español.</param>
    /// <param name="diseno">Con cuál, todos. Sin decirlo, cada uno con el que le corresponda.</param>
    public async Task<Resultado<DocumentoPdf>> VariosAsync(Guid empresaId, IReadOnlyList<Guid>? pedidoIds, string? idioma = null, DisenoPedido diseno = default, CancellationToken ct = default)
    {
        var ids = (pedidoIds ?? []).Distinct().ToList();
        if (ids.Count is 0 or > MaximoVarios)
        {
            return Resultado.Fallo<DocumentoPdf>(Error.Validacion("pedido.cuantos_imprimir", $"Selecciona entre 1 y {MaximoVarios} pedidos para imprimirlos juntos."));
        }

        if (await empresas.ObtenerAsync(empresaId, ct).ConfigureAwait(false) is not { } empresa)
        {
            return Resultado.Fallo<DocumentoPdf>(Error.NoEncontrado("empresa.no_encontrada", "La empresa no existe."));
        }

        var leidos = new List<PedidoCompraImpreso>(ids.Count);
        foreach (var id in ids)
        {
            var leido = await LeerAsync(empresaId, id, idioma, ct).ConfigureAwait(false);
            if (leido.EsFallo)
            {
                return Resultado.Fallo<DocumentoPdf>(leido.Error);
            }

            var ajuste = await disenos.ParaAsync(empresaId, leido.Valor.AImprimir(), diseno, ct).ConfigureAwait(false);
            if (ajuste.EsFallo)
            {
                return Resultado.Fallo<DocumentoPdf>(ajuste.Error);
            }

            leidos.Add(leido.Valor with { Ajuste = ajuste.Valor });
        }

        var pdf = generador.Generar(leidos, empresa);
        if (leidos is not [var uno])
        {
            return Resultado.Ok(new DocumentoPdf($"pedidos-de-compra-{leidos.Count}.pdf", pdf));
        }

        var t = TextosImpreso.De(uno.Idioma);
        return Resultado.Ok(new DocumentoPdf(t.Fichero("Pedido de compra", uno.Pedido.NumeroCompleto), pdf, t.Con("Pedido de compra {0}", uno.Pedido.NumeroCompleto)) { Idioma = uno.Idioma });
    }
}

/// <summary>Dónde se entrega lo que se compra: la dirección de un almacén o el domicilio de la empresa.</summary>
internal static class LugarDeEntrega
{
    public static async Task<EntregaImpresa> EnAlmacenAsync(IConsultaAlmacenes almacenes, Guid almacenId, string? nombre, EmpresaDto empresa, bool esDeFuera, CancellationToken ct) =>
        await almacenes.DireccionAsync(almacenId, ct).ConfigureAwait(false) is { Calle.Length: > 0 } d
            ? new EntregaImpresa(nombre, EnLineas(d.Calle, d.CodigoPostal, d.Poblacion, d.Provincia, d.Pais, esDeFuera)) : EnLaEmpresa(empresa, nombre, esDeFuera);

    /// <summary>Un almacén sin dirección en su ficha está en el domicilio de la empresa.</summary>
    public static EntregaImpresa EnLaEmpresa(EmpresaDto e, string? nombre, bool esDeFuera) => new(nombre, EnLineas(e.Calle, e.CodigoPostal, e.Poblacion, e.Provincia, e.Pais, esDeFuera));

    /// <summary>A un proveedor de fuera se le dice también que es en España.</summary>
    private static string EnLineas(string? calle, string? codigoPostal, string? poblacion, string? provincia, string? pais, bool esDeFuera)
    {
        var lineas = DomicilioEnLineas.De(calle, codigoPostal, poblacion, provincia, pais);
        return string.Join('\n', esDeFuera && lineas.Count > 0 && (string.IsNullOrWhiteSpace(pais) || DomicilioEnLineas.EsEspana(pais)) ? [.. lineas, "ES"] : lineas);
    }
}

/// <summary>Lo que ha pasado con cada pedido al mandar varios a la vez.</summary>
/// <param name="Para">A qué direcciones se ha mandado.</param>
/// <param name="Problema">Por qué no se ha mandado.</param>
public sealed record EnvioDePedidoCompra(Guid Id, string NumeroCompleto, string Proveedor, string? Para, string? Problema);

/// <summary>Caso de uso: mandar un pedido de compra al proveedor por correo, con su PDF, y anotar que lo tiene.</summary>
public sealed class EnviarPedidoCompraPorEmail(GenerarPdfPedidoCompra generarPdf, IRepositorioPedidos pedidos, SeguimientoPedidos seguimiento, CompositorCorreo compositor, DestinatariosDocumento destinatarios, IReloj reloj)
{
    /// <summary>Cuántos se pueden mandar de una vez.</summary>
    public const int MaximoVarios = 100;

    /// <param name="email">A quién. Null = a las direcciones del proveedor para pedidos.</param>
    /// <returns>El pedido, ya anotado como enviado.</returns>
    public async Task<Resultado<PedidoDto>> EjecutarAsync(Guid empresaId, Guid pedidoId, string? email, CancellationToken ct = default)
    {
        // Lo que cambie en el pedido desde este momento ya no va en el correo.
        var ahora = reloj.AhoraUtc;
        if (await pedidos.ObtenerDtoAsync(empresaId, pedidoId, ct).ConfigureAwait(false) is not { } pedido)
        {
            return Resultado.Fallo<PedidoDto>(Error.NoEncontrado("pedido.no_encontrado", "El pedido no existe."));
        }

        if (PedidoCompra.PorQueNoSeEnvia(Enum.Parse<EstadoPedido>(pedido.Estado)) is { } no)
        {
            return Resultado.Fallo<PedidoDto>(no);
        }

        var para = await destinatarios.ParaEnviarAsync(empresaId, DocumentoCorreo.PedidoCompra, pedidoId, email, ct).ConfigureAwait(false);
        if (para.EsFallo)
        {
            return Resultado.Fallo<PedidoDto>(para.Error);
        }

        var pdf = await generarPdf.EjecutarAsync(empresaId, pedidoId, ct: ct).ConfigureAwait(false);
        if (pdf.EsFallo)
        {
            return Resultado.Fallo<PedidoDto>(pdf.Error);
        }

        var t = TextosImpreso.De(pdf.Valor.Idioma);
        var cuerpo = pedido is { CambiadoTrasEnviar: true, EnviadoEn: { } antes }
            ? t.Con("Adjuntamos nuestro pedido modificado, que sustituye al enviado el {0}. Rogamos confirmen su recepción y la fecha de entrega.", t.Dia(reloj.Zona.Dia(antes)))
            : t["Adjuntamos nuestro pedido. Rogamos confirmen su recepción y la fecha de entrega."];
        await compositor.EnviarAsync(empresaId, para.Valor, pdf.Valor.Titulo!, cuerpo, pdf.Valor.Contenido, pdf.Valor.NombreArchivo, ct).ConfigureAwait(false);
        return await seguimiento.EnviadoPorCorreoAsync(empresaId, pedidoId, para.Valor, ahora, ct).ConfigureAwait(false);
    }

    /// <summary>Cada uno a su proveedor. El que no se puede mandar no detiene a los demás.</summary>
    public async Task<Resultado<IReadOnlyList<EnvioDePedidoCompra>>> VariosAsync(Guid empresaId, IReadOnlyList<Guid>? pedidoIds, CancellationToken ct = default)
    {
        var ids = (pedidoIds ?? []).Distinct().ToList();
        if (ids.Count is 0 or > MaximoVarios)
        {
            return Resultado.Fallo<IReadOnlyList<EnvioDePedidoCompra>>(Error.Validacion("pedido.cuantos_enviar", $"Selecciona entre 1 y {MaximoVarios} pedidos para enviarlos juntos."));
        }

        var hechos = new List<EnvioDePedidoCompra>(ids.Count);
        foreach (var id in ids)
        {
            var pedido = await pedidos.ObtenerDtoAsync(empresaId, id, ct).ConfigureAwait(false);
            var (para, problema) = await UnoAsync(empresaId, id, ct).ConfigureAwait(false);
            hechos.Add(new EnvioDePedidoCompra(id, pedido?.NumeroCompleto ?? string.Empty, pedido?.ProveedorTexto ?? string.Empty, para, problema));
        }

        return Resultado.Ok<IReadOnlyList<EnvioDePedidoCompra>>(hechos);
    }

    private async Task<(string? Para, string? Problema)> UnoAsync(Guid empresaId, Guid id, CancellationToken ct)
    {
        try
        {
            var enviado = await EjecutarAsync(empresaId, id, null, ct).ConfigureAwait(false);
            return enviado.EsFallo ? (null, enviado.Error.Mensaje) : (enviado.Valor.EnviadoA, null);
        }
        catch (SmtpException)
        {
            return (null, CompositorCorreo.NoEnviado.Mensaje);
        }
    }
}

/// <summary>Caso de uso: reclamar al proveedor por correo la entrega de lo que falta de un pedido, con la relación de artículos en el mensaje y el pedido adjunto, y anotar cuándo.</summary>
public sealed class ReclamarPedidoCompraPorEmail(GenerarPdfPedidoCompra generarPdf, SeguimientoPedidos seguimiento, CompositorCorreo compositor, DestinatariosDocumento destinatarios)
{
    /// <param name="email">A quién. Null = a las direcciones del proveedor para pedidos.</param>
    public async Task<Resultado<PedidoDto>> EjecutarAsync(Guid empresaId, Guid pedidoId, string? email, CancellationToken ct = default)
    {
        var leido = await generarPdf.LeerAsync(empresaId, pedidoId, ct: ct).ConfigureAwait(false);
        if (leido.EsFallo)
        {
            return Resultado.Fallo<PedidoDto>(leido.Error);
        }

        var (pedido, t) = (leido.Valor.Pedido, TextosImpreso.De(leido.Valor.Idioma));
        if (PedidoCompra.PorQueNoSeEnvia(Enum.Parse<EstadoPedido>(pedido.Estado)) is { } no)
        {
            return Resultado.Fallo<PedidoDto>(no);
        }

        var pendientes = pedido.Lineas.Where(l => l.PendienteRecibir > 0m).ToList();
        if (pendientes.Count == 0)
        {
            return Resultado.Fallo<PedidoDto>(PedidoCompra.SinPendiente(pedido.NumeroCompleto));
        }

        var para = await destinatarios.ParaEnviarAsync(empresaId, DocumentoCorreo.PedidoCompra, pedidoId, email, ct).ConfigureAwait(false);
        if (para.EsFallo)
        {
            return Resultado.Fallo<PedidoDto>(para.Error);
        }

        var pdf = await generarPdf.EjecutarAsync(empresaId, pedidoId, ct: ct).ConfigureAwait(false);
        if (pdf.EsFallo)
        {
            return Resultado.Fallo<PedidoDto>(pdf.Error);
        }

        var cuerpo = $"{t.Con("Los siguientes artículos de nuestro pedido {0} están pendientes de entrega. Rogamos nos confirmen la fecha en la que los recibiremos.", pedido.NumeroCompleto)}\n\n"
            + string.Join('\n', pendientes.Select(l => EnTexto(l, l.FechaPrevista ?? pedido.FechaPrevista, t)));
        await compositor.EnviarAsync(empresaId, para.Valor, t.Con("Entrega pendiente del pedido {0}", pedido.NumeroCompleto), cuerpo, pdf.Valor.Contenido, pdf.Valor.NombreArchivo, ct).ConfigureAwait(false);
        return await seguimiento.ReclamadoAsync(empresaId, pedidoId, ct).ConfigureAwait(false);
    }

    /// <summary>«- FILM-500 · Film estirable: 12 rollos (fecha prevista: 05/12/2026)». Con la referencia del proveedor, si la tiene.</summary>
    private static string EnTexto(LineaPedidoDto l, DateOnly? prevista, TextosImpreso t)
    {
        var articulo = string.IsNullOrWhiteSpace(l.ReferenciaProveedor) ? l.Descripcion : $"{l.ReferenciaProveedor} · {l.Descripcion}";
        var unidad = l.Unidad is null ? string.Empty : $" {(t.EsEspanol ? CantidadEscrita.Unidad(l.PendienteRecibir, l.Unidad) : t[l.Unidad])}";
        return $"- {articulo}: {t.Cantidad(l.PendienteRecibir)}{unidad}{(prevista is { } dia ? $" ({t.Con("fecha prevista: {0}", t.Dia(dia))})" : string.Empty)}";
    }
}
