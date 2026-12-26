using AlxorCore.Catalogo.Aplicacion;
using AlxorCore.Compras.Aplicacion;
using AlxorCore.Compras.Dominio;
using AlxorCore.Documentos.Disenos;
using AlxorCore.Facturacion.Aplicacion;
using AlxorCore.Nucleo.Aplicacion;
using AlxorCore.Nucleo.Comun;
using AlxorCore.Nucleo.Resultados;
using AlxorCore.Organizacion.Aplicacion.Modelos;
using AlxorCore.Organizacion.Aplicacion.Puertos;
using AlxorCore.Terceros.Aplicacion;

namespace AlxorCore.Documentos.Aplicacion;

/// <summary>Puerto de generación del PDF de una devolución a proveedor.</summary>
public interface IGeneradorPdfDevolucionCompra
{
    /// <summary>Un solo PDF con esas devoluciones, una detrás de otra. Cada una numera sus propias páginas.</summary>
    byte[] Generar(IReadOnlyList<DevolucionCompraImpresa> devoluciones, EmpresaDto emisor);
}

/// <param name="Proveedor">Con el NIF y el domicilio que tenía al hacer la devolución.</param>
/// <param name="Valorada">Con los precios y el importe, sin IVA.</param>
/// <param name="Idioma">En el que se imprime. Null = en español.</param>
public sealed record DevolucionCompraImpresa(DevolucionCompraDto Devolucion, DestinatarioImpreso Proveedor, bool Valorada = true, string? Idioma = null)
{
    /// <summary>El diseño con el que se imprime. Null = el estándar.</summary>
    public AjusteImpreso? Ajuste { get; init; }
}

/// <summary>Caso de uso: generar el PDF de una devolución a proveedor. Acompaña a la mercancía y le sirve al proveedor para abonarla o reponerla.</summary>
public sealed class GenerarPdfDevolucionCompra(ObtenerDevolucionCompra devoluciones, IConsultaProveedores proveedores, IConsultaProductos articulos, IConsultaEmpresas empresas, IGeneradorPdfDevolucionCompra generador,
    TraduccionDocumentos traduccion, SelectorDeDisenos disenos)
{
    /// <summary>Cuántas caben en un solo PDF.</summary>
    public const int MaximoVarias = GenerarPdfAlbaranVenta.MaximoVarios;

    /// <param name="valorada">Con importes. Null = solo si se pide el abono: a quien la repone no le hacen falta.</param>
    /// <param name="idioma">En cuál. Null = en el del proveedor; «es» = en español.</param>
    /// <param name="diseno">Con cuál. Sin decirlo, con el que le corresponda.</param>
    public Task<Resultado<DocumentoPdf>> EjecutarAsync(Guid empresaId, Guid devolucionId, bool? valorada = null, string? idioma = null, DisenoPedido diseno = default, CancellationToken ct = default) =>
        VariasAsync(empresaId, [devolucionId], valorada, idioma, diseno, ct);

    /// <summary>La devolución como se imprime.</summary>
    public async Task<Resultado<DevolucionCompraImpresa>> LeerAsync(Guid empresaId, Guid devolucionId, bool? valorada = null, string? idioma = null, CancellationToken ct = default)
    {
        var leida = await devoluciones.EjecutarAsync(empresaId, devolucionId, ct).ConfigureAwait(false);
        if (leida.EsFallo)
        {
            return Resultado.Fallo<DevolucionCompraImpresa>(leida.Error);
        }

        var d = leida.Valor;
        var ficha = d.ProveedorId is { } proveedorId ? await proveedores.ObtenerAsync(proveedorId, ct).ConfigureAwait(false) : null;
        var elegido = Idiomas.Elegir(idioma, ficha?.Idioma);
        if (elegido.EsFallo)
        {
            return Resultado.Fallo<DevolucionCompraImpresa>(elegido.Error);
        }

        var g = await traduccion.GlosarioAsync(empresaId, elegido.Valor, d.Lineas.Select(l => l.ProductoId), d.Lineas.Select(l => l.Descripcion), [], ct).ConfigureAwait(false);

        // Sin unidad de compra, la cantidad está en la del artículo.
        var sinUnidad = d.Lineas.Where(l => l.Unidad is null).Select(l => l.ProductoId).OfType<Guid>().Distinct().ToList();
        var unidades = sinUnidad.Count == 0 ? [] : (await articulos.ObtenerVariosAsync(sinUnidad, ct).ConfigureAwait(false)).ToDictionary(a => a.Key, a => a.Value.Unidad);
        var traducida = d with
        {
            Lineas = d.Lineas.Select(l => l with
            {
                Descripcion = g.Descripcion(l.ProductoId, l.Descripcion), Unidad = l.Unidad ?? (l.ProductoId is { } articulo ? unidades.GetValueOrDefault(articulo) : null),
            }).ToList(),
        };
        var domicilio = string.IsNullOrWhiteSpace(d.ProveedorDomicilio) && ficha is not null
            ? DomicilioEnLineas.De(ficha.Calle, ficha.CodigoPostal, ficha.Poblacion, ficha.Provincia, ficha.Pais, elegido.Valor)
            : DomicilioEnLineas.En(elegido.Valor, (d.ProveedorDomicilio ?? string.Empty).Split('\n', StringSplitOptions.RemoveEmptyEntries));
        return Resultado.Ok(new DevolucionCompraImpresa(traducida, new DestinatarioImpreso(d.ProveedorTexto, d.ProveedorNif ?? ficha?.NifFiscal ?? ficha?.NifIva, domicilio),
            valorada ?? d.Compensacion == CompensacionDevolucion.Abono, elegido.Valor));
    }

    /// <summary>Un solo PDF con varias devoluciones, en el orden en que se piden.</summary>
    /// <param name="diseno">Con cuál, todas. Sin decirlo, cada una con el que le corresponda.</param>
    public async Task<Resultado<DocumentoPdf>> VariasAsync(Guid empresaId, IReadOnlyList<Guid>? devolucionIds, bool? valorada = null, string? idioma = null, DisenoPedido diseno = default, CancellationToken ct = default)
    {
        var ids = (devolucionIds ?? []).Distinct().ToList();
        if (ids.Count is 0 or > MaximoVarias)
        {
            return Resultado.Fallo<DocumentoPdf>(Error.Validacion("devolucion_compra.cuantas_imprimir", $"Selecciona entre 1 y {MaximoVarias} devoluciones para imprimirlas juntas."));
        }

        if (await empresas.ObtenerAsync(empresaId, ct).ConfigureAwait(false) is not { } empresa)
        {
            return Resultado.Fallo<DocumentoPdf>(Error.NoEncontrado("empresa.no_encontrada", "La empresa no existe."));
        }

        var leidas = new List<DevolucionCompraImpresa>(ids.Count);
        foreach (var id in ids)
        {
            var leida = await LeerAsync(empresaId, id, valorada, idioma, ct).ConfigureAwait(false);
            if (leida.EsFallo)
            {
                return Resultado.Fallo<DocumentoPdf>(leida.Error);
            }

            var ajuste = await disenos.ParaAsync(empresaId, leida.Valor.AImprimir(), diseno, ct).ConfigureAwait(false);
            if (ajuste.EsFallo)
            {
                return Resultado.Fallo<DocumentoPdf>(ajuste.Error);
            }

            leidas.Add(leida.Valor with { Ajuste = ajuste.Valor });
        }

        var pdf = generador.Generar(leidas, empresa);
        if (leidas is not [var una])
        {
            return Resultado.Ok(new DocumentoPdf($"devoluciones-a-proveedor-{leidas.Count}.pdf", pdf));
        }

        var t = TextosImpreso.De(una.Idioma);
        return Resultado.Ok(new DocumentoPdf(t.Fichero("Devolución a proveedor", una.Devolucion.NumeroCompleto), pdf, t.Con("Devolución a proveedor {0}", una.Devolucion.NumeroCompleto)) { Idioma = una.Idioma });
    }

    /// <summary>El motivo de una devolución, en español.</summary>
    public static string NombreDe(CausaDevolucionCompra causa) => causa switch
    {
        CausaDevolucionCompra.Defectuosa => "Mercancía defectuosa",
        CausaDevolucionCompra.Calidad => "Calidad no conforme",
        CausaDevolucionCompra.Deteriorada => "Mercancía deteriorada en el transporte",
        CausaDevolucionCompra.Caducada => "Mercancía caducada o próxima a caducar",
        CausaDevolucionCompra.ArticuloEquivocado => "Artículo distinto del pedido",
        CausaDevolucionCompra.Exceso => "Cantidad superior a la pedida",
        CausaDevolucionCompra.FueraDePlazo => "Entrega fuera de plazo",
        CausaDevolucionCompra.Retirada => "Retirada solicitada por el proveedor",
        CausaDevolucionCompra.Acordada => "Devolución acordada",
        CausaDevolucionCompra.Envases => "Devolución de envases",
        _ => "Otra causa",
    };
}

/// <summary>Caso de uso: mandar una devolución al proveedor por correo, con su PDF.</summary>
public sealed class EnviarDevolucionCompraPorEmail(GenerarPdfDevolucionCompra generarPdf, ObtenerDevolucionCompra devoluciones, CompositorCorreo compositor, DestinatariosDocumento destinatarios)
{
    /// <param name="email">A quién. Null = a las direcciones del proveedor para albaranes.</param>
    public async Task<Resultado> EjecutarAsync(Guid empresaId, Guid devolucionId, string? email, CancellationToken ct = default)
    {
        var devolucion = await devoluciones.EjecutarAsync(empresaId, devolucionId, ct).ConfigureAwait(false);
        if (devolucion.EsFallo)
        {
            return Resultado.Fallo(devolucion.Error);
        }

        if (devolucion.Valor.Estado == EstadoDevolucionCompra.Anulada)
        {
            return Resultado.Fallo(Error.Conflicto("devolucion_compra.anulada", $"La devolución {devolucion.Valor.NumeroCompleto} está anulada."));
        }

        var para = await destinatarios.ParaEnviarAsync(empresaId, DocumentoCorreo.DevolucionCompra, devolucionId, email, ct).ConfigureAwait(false);
        if (para.EsFallo)
        {
            return Resultado.Fallo(para.Error);
        }

        var pdf = await generarPdf.EjecutarAsync(empresaId, devolucionId, ct: ct).ConfigureAwait(false);
        if (pdf.EsFallo)
        {
            return Resultado.Fallo(pdf.Error);
        }

        var t = TextosImpreso.De(pdf.Valor.Idioma);
        var cuerpo = devolucion.Valor.Compensacion == CompensacionDevolucion.Reposicion
            ? t["Adjuntamos el documento de nuestra devolución de mercancía. Rogamos su reposición."]
            : t["Adjuntamos el documento de nuestra devolución de mercancía. Rogamos nos remitan la factura rectificativa correspondiente."];
        await compositor.EnviarAsync(empresaId, para.Valor, pdf.Valor.Titulo!, cuerpo, pdf.Valor.Contenido, pdf.Valor.NombreArchivo, ct).ConfigureAwait(false);
        return Resultado.Ok();
    }
}
