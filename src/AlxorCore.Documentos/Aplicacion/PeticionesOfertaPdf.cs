using AlxorCore.Facturacion.Aplicacion;
using System.Net.Mail;
using AlxorCore.Catalogo.Aplicacion;
using AlxorCore.Compras.Aplicacion;
using AlxorCore.Compras.Dominio;
using AlxorCore.Documentos.Disenos;
using AlxorCore.Nucleo.Aplicacion;
using AlxorCore.Nucleo.Comun;
using AlxorCore.Nucleo.Resultados;
using AlxorCore.Nucleo.Tiempo;
using AlxorCore.Organizacion.Aplicacion.Modelos;
using AlxorCore.Organizacion.Aplicacion.Puertos;
using AlxorCore.Terceros.Aplicacion;

namespace AlxorCore.Documentos.Aplicacion;

/// <summary>Puerto de generación del PDF de una petición de oferta.</summary>
public interface IGeneradorPdfPeticionOferta
{
    /// <summary>Un solo PDF con la de cada proveedor, una detrás de otra. Cada una numera sus propias páginas.</summary>
    byte[] Generar(IReadOnlyList<PeticionOfertaImpresa> peticiones, EmpresaDto emisor);
}

/// <summary>La petición de oferta para uno de sus proveedores.</summary>
/// <param name="Idioma">En el que se imprime. Null = en español.</param>
public sealed record PeticionOfertaImpresa(PeticionOfertaDto Peticion, Guid? ProveedorId, DestinatarioImpreso Proveedor, EntregaImpresa Entrega, string? Idioma = null)
{
    /// <summary>Los códigos con los que el proveedor conoce los artículos.</summary>
    public IReadOnlyDictionary<Guid, string> Referencias { get; init; } = new Dictionary<Guid, string>();

    /// <summary>El día en el que se le mandó otra que ya no vale, porque la petición ha cambiado después.</summary>
    public DateOnly? SustituyeALaDel { get; init; }

    /// <summary>El diseño con el que se imprime. Null = el estándar.</summary>
    public AjusteImpreso? Ajuste { get; init; }
}

/// <summary>Caso de uso: generar el PDF de una petición de oferta, en el idioma de cada proveedor. No lleva los precios de los demás ni los de referencia.</summary>
public sealed class GenerarPdfPeticionOferta(ConsultarPeticionesOferta peticiones, IConsultaProveedores proveedores, IConsultaProductos articulos, IConsultaAlmacenes almacenes, IConsultaEmpresas empresas,
    PreciosDeCompra precios, IGeneradorPdfPeticionOferta generador, TraduccionDocumentos traduccion, SelectorDeDisenos disenos, IReloj reloj)
{
    /// <param name="ofertaIds">Para qué proveedores. Null = para todos.</param>
    /// <param name="idioma">En cuál. Null = cada una en el de su proveedor; «es» = en español.</param>
    /// <param name="diseno">Con cuál. Sin decirlo, cada una con el que le corresponda.</param>
    public async Task<Resultado<DocumentoPdf>> EjecutarAsync(Guid empresaId, Guid peticionId, IReadOnlyCollection<Guid>? ofertaIds = null, string? idioma = null, DisenoPedido diseno = default, CancellationToken ct = default)
    {
        var peticion = await peticiones.ObtenerAsync(empresaId, peticionId, ct).ConfigureAwait(false);
        if (peticion.EsFallo)
        {
            return Resultado.Fallo<DocumentoPdf>(peticion.Error);
        }

        if (await empresas.ObtenerAsync(empresaId, ct).ConfigureAwait(false) is not { } empresa)
        {
            return Resultado.Fallo<DocumentoPdf>(Error.NoEncontrado("empresa.no_encontrada", "La empresa no existe."));
        }

        var suyas = peticion.Valor.Ofertas.Where(o => ofertaIds is null || ofertaIds.Contains(o.Id)).ToList();
        if (suyas.Count == 0)
        {
            return Resultado.Fallo<DocumentoPdf>(Error.Validacion("peticion_oferta.sin_proveedores", "Añade a la petición los proveedores a los que se dirige."));
        }

        var leidas = new List<PeticionOfertaImpresa>(suyas.Count);
        foreach (var oferta in suyas)
        {
            var leida = await ParaAsync(peticion.Valor, oferta, empresa, idioma, ct).ConfigureAwait(false);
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
        var (numero, t) = (peticion.Valor.Numero, TextosImpreso.De(leidas.Count == 1 ? leidas[0].Idioma : null));
        return Resultado.Ok(new DocumentoPdf(t.Fichero("Petición de oferta", numero), pdf, t.Con("Petición de oferta {0}", numero)) { Idioma = leidas.Count == 1 ? leidas[0].Idioma : null });
    }

    /// <summary>La petición como se imprime para el primero de sus proveedores.</summary>
    public async Task<Resultado<PeticionOfertaImpresa>> LeerAsync(Guid empresaId, Guid peticionId, string? idioma = null, CancellationToken ct = default)
    {
        var peticion = await peticiones.ObtenerAsync(empresaId, peticionId, ct).ConfigureAwait(false);
        return peticion.EsFallo ? Resultado.Fallo<PeticionOfertaImpresa>(peticion.Error)
            : peticion.Valor.Ofertas.Count == 0 ? Resultado.Fallo<PeticionOfertaImpresa>(Error.Validacion("peticion_oferta.sin_proveedores", "Añade a la petición los proveedores a los que se dirige."))
            : await empresas.ObtenerAsync(empresaId, ct).ConfigureAwait(false) is not { } empresa ? Resultado.Fallo<PeticionOfertaImpresa>(Error.NoEncontrado("empresa.no_encontrada", "La empresa no existe."))
            : await ParaAsync(peticion.Valor, peticion.Valor.Ofertas[0], empresa, idioma, ct).ConfigureAwait(false);
    }

    private async Task<Resultado<PeticionOfertaImpresa>> ParaAsync(PeticionOfertaDto p, OfertaDto oferta, EmpresaDto empresa, string? idioma, CancellationToken ct)
    {
        var ficha = oferta.ProveedorId is { } proveedorId ? await proveedores.ObtenerAsync(proveedorId, ct).ConfigureAwait(false) : null;
        var elegido = Idiomas.Elegir(idioma, ficha?.Idioma);
        if (elegido.EsFallo)
        {
            return Resultado.Fallo<PeticionOfertaImpresa>(elegido.Error);
        }

        var productos = p.Lineas.Select(l => l.ProductoId).OfType<Guid>().Distinct().ToList();
        var g = await traduccion.GlosarioAsync(empresa.Id, elegido.Valor, p.Lineas.Select(l => l.ProductoId), p.Lineas.Select(l => l.Descripcion), [], ct).ConfigureAwait(false);
        var unidades = p.Lineas.All(l => l.Unidad is not null) ? [] : (await articulos.ObtenerVariosAsync(productos, ct).ConfigureAwait(false)).ToDictionary(a => a.Key, a => a.Value.Unidad);
        var traducida = p with
        {
            Lineas = p.Lineas.Select(l => l with { Descripcion = g.Descripcion(l.ProductoId, l.Descripcion), Unidad = l.Unidad ?? (l.ProductoId is { } articulo ? unidades.GetValueOrDefault(articulo) : null) }).ToList(),
        };
        var domicilio = ficha is null ? [] : DomicilioEnLineas.De(ficha.Calle, ficha.CodigoPostal, ficha.Poblacion, ficha.Provincia, ficha.Pais, elegido.Valor);
        var esDeFuera = ficha is not null && !string.IsNullOrWhiteSpace(ficha.Pais) && !DomicilioEnLineas.EsEspana(ficha.Pais);
        var entrega = !string.IsNullOrWhiteSpace(p.DireccionEntrega) ? new EntregaImpresa(null, p.DireccionEntrega)
            : p.AlmacenId is { } almacen ? await LugarDeEntrega.EnAlmacenAsync(almacenes, almacen, p.Almacen, empresa, esDeFuera, ct).ConfigureAwait(false)
            : LugarDeEntrega.EnLaEmpresa(empresa, empresa.RazonSocial, esDeFuera);
        return Resultado.Ok(new PeticionOfertaImpresa(traducida, oferta.ProveedorId, new DestinatarioImpreso(oferta.Proveedor, ficha?.NifFiscal ?? ficha?.NifIva, domicilio), entrega, elegido.Valor)
        {
            Referencias = oferta.ProveedorId is { } suyo ? await precios.ReferenciasAsync(suyo, productos, ct).ConfigureAwait(false) : new Dictionary<Guid, string>(),
            SustituyeALaDel = oferta is { Desactualizada: true, EnviadaEn: { } antes } ? reloj.Zona.Dia(antes) : null,
        });
    }
}

/// <summary>Lo que ha pasado con cada proveedor al mandar una petición de oferta.</summary>
/// <param name="Para">A qué direcciones se ha mandado.</param>
/// <param name="Problema">Por qué no se ha mandado.</param>
public sealed record EnvioDePeticion(Guid OfertaId, string Proveedor, string? Para, string? Problema);

/// <summary>Caso de uso: mandar una petición de oferta a sus proveedores por correo, a cada uno la suya, y anotarlo.</summary>
public sealed class EnviarPeticionOfertaPorEmail(GenerarPdfPeticionOferta generarPdf, ConsultarPeticionesOferta peticiones, SeguirPeticionOferta seguimiento, CompositorCorreo compositor, DestinatariosDocumento destinatarios,
    IReloj reloj)
{
    /// <param name="email">A quién. Null = a las direcciones que se indicaron o a las del proveedor para pedidos.</param>
    public async Task<Resultado<PeticionOfertaDto>> EjecutarAsync(Guid empresaId, Guid peticionId, Guid ofertaId, string? email, CancellationToken ct = default)
    {
        // Lo que cambie en la petición desde este momento ya no va en el correo.
        var ahora = reloj.AhoraUtc;
        var leida = await peticiones.ObtenerAsync(empresaId, peticionId, ct).ConfigureAwait(false);
        if (leida.EsFallo)
        {
            return leida;
        }

        var peticion = leida.Valor;
        if (peticion.Situacion is SituacionPeticion.Anulada or SituacionPeticion.Cerrada)
        {
            return No(Error.Conflicto("peticion_oferta.estado", $"La petición de oferta {peticion.Numero} está {(peticion.Situacion is SituacionPeticion.Anulada ? "anulada" : "cerrada")}."));
        }

        if (peticion.Ofertas.FirstOrDefault(o => o.Id == ofertaId) is not { } oferta)
        {
            return No(Error.Validacion("peticion_oferta.proveedor_desconocido", "El proveedor no está en esta petición de oferta."));
        }

        var para = await destinatarios.ParaEnviarAsync(empresaId, DocumentoCorreo.PeticionOferta, ofertaId, email, ct).ConfigureAwait(false);
        if (para.EsFallo)
        {
            return No(para.Error);
        }

        var pdf = await generarPdf.EjecutarAsync(empresaId, peticionId, [ofertaId], ct: ct).ConfigureAwait(false);
        if (pdf.EsFallo)
        {
            return No(pdf.Error);
        }

        var t = TextosImpreso.De(pdf.Valor.Idioma);
        var cuerpo = oferta is { Desactualizada: true, EnviadaEn: { } antes }
            ? t.Con("Adjuntamos nuestra petición de oferta modificada, que sustituye a la enviada el {0}.", t.Dia(reloj.Zona.Dia(antes)))
            : t["Adjuntamos nuestra petición de oferta."];
        cuerpo += " " + (peticion.FechaLimite is { } limite ? t.Con("Rogamos nos remitan su oferta antes del {0}.", t.Dia(limite)) : t["Rogamos nos remitan su oferta."]);
        await compositor.EnviarAsync(empresaId, para.Valor, pdf.Valor.Titulo!, cuerpo, pdf.Valor.Contenido, pdf.Valor.NombreArchivo, ct).ConfigureAwait(false);
        return await seguimiento.EnviadaPorCorreoAsync(empresaId, peticionId, ofertaId, para.Valor, ahora, ct).ConfigureAwait(false);
    }

    /// <summary>A cada uno la suya. La que no se puede mandar no detiene a las demás.</summary>
    /// <param name="ofertaIds">A qué proveedores. Null = a los que no se les haya mandado o tengan una que ya no vale.</param>
    public async Task<Resultado<IReadOnlyList<EnvioDePeticion>>> VariasAsync(Guid empresaId, Guid peticionId, IReadOnlyCollection<Guid>? ofertaIds, CancellationToken ct = default)
    {
        var leida = await peticiones.ObtenerAsync(empresaId, peticionId, ct).ConfigureAwait(false);
        if (leida.EsFallo)
        {
            return Resultado.Fallo<IReadOnlyList<EnvioDePeticion>>(leida.Error);
        }

        var suyas = leida.Valor.Ofertas.Where(o => ofertaIds is { Count: > 0 } ? ofertaIds.Contains(o.Id) : o.EnviadaEn is null || o.Desactualizada).ToList();
        if (suyas.Count == 0)
        {
            return Resultado.Fallo<IReadOnlyList<EnvioDePeticion>>(Error.Validacion("peticion_oferta.sin_proveedores", "La petición ya está enviada a todos sus proveedores."));
        }

        var hechos = new List<EnvioDePeticion>(suyas.Count);
        foreach (var oferta in suyas)
        {
            var (para, problema) = await UnaAsync(empresaId, peticionId, oferta.Id, ct).ConfigureAwait(false);
            hechos.Add(new EnvioDePeticion(oferta.Id, oferta.Proveedor, para, problema));
        }

        return Resultado.Ok<IReadOnlyList<EnvioDePeticion>>(hechos);
    }

    private async Task<(string? Para, string? Problema)> UnaAsync(Guid empresaId, Guid peticionId, Guid ofertaId, CancellationToken ct)
    {
        try
        {
            var enviada = await EjecutarAsync(empresaId, peticionId, ofertaId, null, ct).ConfigureAwait(false);
            return enviada.EsFallo ? (null, enviada.Error.Mensaje) : (enviada.Valor.Ofertas.First(o => o.Id == ofertaId).EnviadaA, null);
        }
        catch (SmtpException)
        {
            return (null, CompositorCorreo.NoEnviado.Mensaje);
        }
    }

    private static Resultado<PeticionOfertaDto> No(Error error) => Resultado.Fallo<PeticionOfertaDto>(error);
}
