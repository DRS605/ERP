using AlxorCore.Catalogo.Aplicacion;
using AlxorCore.Compras.Aplicacion;
using AlxorCore.Documentos.Disenos;
using AlxorCore.Facturacion.Aplicacion;
using AlxorCore.Nucleo.Aplicacion;
using AlxorCore.Nucleo.Comun;
using AlxorCore.Nucleo.Resultados;
using AlxorCore.Organizacion.Aplicacion.Modelos;
using AlxorCore.Organizacion.Aplicacion.Puertos;
using AlxorCore.Terceros.Aplicacion;

namespace AlxorCore.Documentos.Aplicacion;

/// <summary>Puerto de generación del PDF de un albarán de compra.</summary>
public interface IGeneradorPdfAlbaranCompra
{
    /// <summary>Un solo PDF con esos albaranes, uno detrás de otro. Cada uno numera sus propias páginas.</summary>
    byte[] Generar(IReadOnlyList<AlbaranCompraImpreso> albaranes, EmpresaDto emisor);
}

/// <param name="Proveedor">Con el NIF y el domicilio que tenía al recibir la mercancía.</param>
/// <param name="Valorado">Con los precios y los totales.</param>
/// <param name="Idioma">En el que se imprime. Null = en español.</param>
public sealed record AlbaranCompraImpreso(AlbaranDto Albaran, DestinatarioImpreso Proveedor, bool Valorado = true, string? Idioma = null)
{
    /// <summary>El diseño con el que se imprime. Null = el estándar.</summary>
    public AjusteImpreso? Ajuste { get; init; }
}

/// <summary>Caso de uso: generar el PDF de un albarán de compra. Es un documento de la empresa: si no se pide otro idioma, sale en español.</summary>
public sealed class GenerarPdfAlbaranCompra(ObtenerAlbaranCompra albaranes, IConsultaProveedores proveedores, IConsultaProductos articulos, IConsultaEmpresas empresas, IGeneradorPdfAlbaranCompra generador,
    TraduccionDocumentos traduccion, IRepositorioConceptosPorDefecto conceptos, SelectorDeDisenos disenos)
{
    /// <summary>Cuántos albaranes caben en un solo PDF.</summary>
    public const int MaximoVarios = GenerarPdfAlbaranVenta.MaximoVarios;

    /// <param name="valorado">Con los precios y los totales.</param>
    /// <param name="idioma">En cuál. Null = en español.</param>
    /// <param name="diseno">Con cuál. Sin decirlo, con el que le corresponda.</param>
    public Task<Resultado<DocumentoPdf>> EjecutarAsync(Guid empresaId, Guid albaranId, bool valorado = true, string? idioma = null, DisenoPedido diseno = default, CancellationToken ct = default) =>
        VariosAsync(empresaId, [albaranId], valorado, idioma, diseno, ct);

    /// <summary>El albarán como se imprime.</summary>
    public async Task<Resultado<AlbaranCompraImpreso>> LeerAsync(Guid empresaId, Guid albaranId, bool valorado = true, string? idioma = null, CancellationToken ct = default)
    {
        var leido = await albaranes.EjecutarAsync(empresaId, albaranId, ct).ConfigureAwait(false);
        if (leido.EsFallo)
        {
            return Resultado.Fallo<AlbaranCompraImpreso>(leido.Error);
        }

        var elegido = Idiomas.Elegir(idioma, null);
        if (elegido.EsFallo)
        {
            return Resultado.Fallo<AlbaranCompraImpreso>(elegido.Error);
        }

        var albaran = leido.Valor;
        var g = await traduccion.GlosarioAsync(empresaId, elegido.Valor, albaran.Lineas.Select(l => l.ProductoId),
            [albaran.FormaPagoNombre, albaran.FormaPagoProveedor, .. albaran.Lineas.Select(l => l.Descripcion), .. albaran.Conceptos.Select(c => c.Concepto)],
            Idiomas.Posicion(elegido.Valor) == 0 || albaran.Conceptos.Count == 0 ? [] : (await conceptos.ListarAsync(empresaId, ct).ConfigureAwait(false)).Select(c => (c.Concepto, c.ConceptoEnIdiomas)), ct).ConfigureAwait(false);

        // Sin unidad de compra, la cantidad está en la del artículo.
        var sinUnidad = albaran.Lineas.Where(l => l.Unidad is null).Select(l => l.ProductoId).OfType<Guid>().Distinct().ToList();
        var unidades = sinUnidad.Count == 0 ? [] : (await articulos.ObtenerVariosAsync(sinUnidad, ct).ConfigureAwait(false)).ToDictionary(a => a.Key, a => a.Value.Unidad);
        var traducido = albaran with
        {
            FormaPagoNombre = g.Texto(albaran.FormaPagoNombre),
            FormaPagoProveedor = g.Texto(albaran.FormaPagoProveedor),
            Lineas = albaran.Lineas.Select(l => l with
            {
                Descripcion = g.Descripcion(l.ProductoId, l.Descripcion), Unidad = l.Unidad ?? (l.ProductoId is { } articulo ? unidades.GetValueOrDefault(articulo) : null),
            }).ToList(),
            Conceptos = albaran.Conceptos.Select(c => c with { Concepto = g.Texto(c.Concepto)! }).ToList(),
        };

        // Los albaranes anteriores a que se guardaran su NIF y su domicilio llevan los de la ficha.
        var ficha = albaran.ProveedorId is { } proveedorId ? await proveedores.ObtenerAsync(proveedorId, ct).ConfigureAwait(false) : null;
        var domicilio = string.IsNullOrWhiteSpace(albaran.ProveedorDomicilio) && ficha is not null
            ? DomicilioEnLineas.De(ficha.Calle, ficha.CodigoPostal, ficha.Poblacion, ficha.Provincia, ficha.Pais, elegido.Valor)
            : DomicilioEnLineas.En(elegido.Valor, (albaran.ProveedorDomicilio ?? string.Empty).Split('\n', StringSplitOptions.RemoveEmptyEntries));
        return Resultado.Ok(new AlbaranCompraImpreso(traducido, new DestinatarioImpreso(albaran.ProveedorTexto, albaran.ProveedorNif ?? ficha?.NifFiscal ?? ficha?.NifIva, domicilio), valorado, elegido.Valor));
    }

    /// <summary>Un solo PDF con varios albaranes, en el orden en que se piden.</summary>
    /// <param name="diseno">Con cuál, todos. Sin decirlo, cada uno con el que le corresponda.</param>
    public async Task<Resultado<DocumentoPdf>> VariosAsync(Guid empresaId, IReadOnlyList<Guid>? albaranIds, bool valorado = true, string? idioma = null, DisenoPedido diseno = default, CancellationToken ct = default)
    {
        var ids = (albaranIds ?? []).Distinct().ToList();
        if (ids.Count is 0 or > MaximoVarios)
        {
            return Resultado.Fallo<DocumentoPdf>(Error.Validacion("albaran.cuantos_imprimir", $"Selecciona entre 1 y {MaximoVarios} albaranes para imprimirlos juntos."));
        }

        if (await empresas.ObtenerAsync(empresaId, ct).ConfigureAwait(false) is not { } empresa)
        {
            return Resultado.Fallo<DocumentoPdf>(Error.NoEncontrado("empresa.no_encontrada", "La empresa no existe."));
        }

        var leidos = new List<AlbaranCompraImpreso>(ids.Count);
        foreach (var id in ids)
        {
            var leido = await LeerAsync(empresaId, id, valorado, idioma, ct).ConfigureAwait(false);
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
            return Resultado.Ok(new DocumentoPdf($"albaranes-de-compra-{leidos.Count}.pdf", pdf));
        }

        var t = TextosImpreso.De(uno.Idioma);
        return Resultado.Ok(new DocumentoPdf(t.Fichero("Albarán de compra", uno.Albaran.NumeroCompleto), pdf, t.Con("Albarán de compra {0}", uno.Albaran.NumeroCompleto)) { Idioma = uno.Idioma });
    }
}
