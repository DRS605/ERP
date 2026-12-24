using AlxorCore.Nucleo.Resultados;
using AlxorCore.Organizacion.Aplicacion.Modelos;
using AlxorCore.Organizacion.Aplicacion.Puertos;

namespace AlxorCore.Documentos.Aplicacion;

/// <summary>Cómo se reparten los artículos de un catálogo en la hoja.</summary>
public enum FormatoCatalogo
{
    /// <summary>De dos en dos, con la foto grande.</summary>
    DosColumnas = 1,

    /// <summary>De tres en tres.</summary>
    TresColumnas = 2,

    /// <summary>Uno por línea, con la foto pequeña a la izquierda y el precio a la derecha.</summary>
    Lista = 3,
}

/// <summary>Un catálogo con fotos para dar a los clientes.</summary>
/// <param name="Subtitulo">De qué son los precios y hasta cuándo valen.</param>
/// <param name="Portada">Con una primera página con el logotipo, el título y cómo ponerse en contacto.</param>
/// <param name="PaginaPorGrupo">Cada familia empieza en una página.</param>
public sealed record CatalogoPdf(string Titulo, string? Subtitulo, FormatoCatalogo Formato, IReadOnlyList<GrupoCatalogoPdf> Grupos, bool Portada = false, bool PaginaPorGrupo = false);

/// <param name="Nombre">Vacío = no se dice.</param>
public sealed record GrupoCatalogoPdf(string Nombre, IReadOnlyList<ArticuloCatalogoPdf> Articulos);

/// <summary>Un artículo del catálogo; lo que no se enseña, null o vacío.</summary>
/// <param name="Datos">Lo que se dice de él: «Caja de 12 unidades», «Color: Azul marino».</param>
/// <param name="Precios">El primero, el que se ve grande.</param>
/// <param name="Oferta">Hasta cuándo vale el precio, si es una oferta.</param>
public sealed record ArticuloCatalogoPdf(string Nombre, string? Codigo, string? Marca, string? Descripcion, byte[]? Foto, IReadOnlyList<string> Datos, IReadOnlyList<PrecioCatalogoPdf> Precios, string? Oferta = null,
    CodigoDeBarrasPdf? Barras = null);

/// <param name="Desde">«10 o más». Null = el de una unidad.</param>
/// <param name="Precio">«12,95 €».</param>
/// <param name="Por">«por caja».</param>
public sealed record PrecioCatalogoPdf(string? Desde, string Precio, string? Por);

/// <summary>Puerto de generación del PDF de un catálogo.</summary>
public interface IGeneradorPdfCatalogo
{
    byte[] Generar(CatalogoPdf catalogo, EmpresaDto emisor);
}

/// <summary>Caso de uso: imprimir un catálogo con la identidad de la empresa, o mandarlo por correo.</summary>
public sealed class GenerarPdfCatalogo(IConsultaEmpresas empresas, IGeneradorPdfCatalogo generador, CompositorCorreo compositor)
{
    /// <summary>Artículos que caben en un catálogo: con sus fotos ocupa bastante.</summary>
    public const int MaximoArticulos = 1_500;

    public async Task<Resultado<byte[]>> EjecutarAsync(Guid empresaId, CatalogoPdf catalogo, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(catalogo);
        var cuantos = catalogo.Grupos.Sum(g => g.Articulos.Count);
        if (cuantos == 0)
        {
            return Resultado.Fallo<byte[]>(Error.Validacion("catalogo.vacio", "Sin artículos con los filtros aplicados."));
        }

        if (cuantos > MaximoArticulos)
        {
            return Resultado.Fallo<byte[]>(Error.Validacion("catalogo.demasiados", $"Son {cuantos} artículos y un catálogo admite {MaximoArticulos} como máximo: crea uno por familia."));
        }

        var empresa = await empresas.ObtenerAsync(empresaId, ct).ConfigureAwait(false);
        return empresa is null ? Resultado.Fallo<byte[]>(Error.NoEncontrado("empresa.no_encontrada", "La empresa no existe.")) : Resultado.Ok(generador.Generar(catalogo, empresa));
    }

    public async Task<Resultado> EnviarAsync(Guid empresaId, CatalogoPdf catalogo, string? email, string? asunto, string? cuerpo, string nombreArchivo, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(catalogo);
        if (string.IsNullOrWhiteSpace(email))
        {
            return Resultado.Fallo(Error.Validacion("correo.destinatario", "El correo del destinatario es obligatorio."));
        }

        var pdf = await EjecutarAsync(empresaId, catalogo, ct).ConfigureAwait(false);
        if (pdf.EsFallo)
        {
            return Resultado.Fallo(pdf.Error);
        }

        await compositor.EnviarAsync(empresaId, email.Trim(), string.IsNullOrWhiteSpace(asunto) ? catalogo.Titulo : asunto.Trim(), string.IsNullOrWhiteSpace(cuerpo) ? "Te enviamos nuestro catálogo." : cuerpo.Trim(),
            pdf.Valor, nombreArchivo, ct).ConfigureAwait(false);
        return Resultado.Ok();
    }
}
