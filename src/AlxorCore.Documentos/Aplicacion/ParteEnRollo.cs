using AlxorCore.Nucleo.Resultados;
using AlxorCore.Organizacion.Aplicacion.Modelos;
using AlxorCore.Organizacion.Aplicacion.Puertos;

namespace AlxorCore.Documentos.Aplicacion;

/// <summary>Una hoja con datos en bloques, como el cierre de una caja: en A4 o en el papel de 80 mm del mostrador.</summary>
/// <param name="Titulo">Qué es: «Cierre de caja».</param>
/// <param name="Numero">Va destacado.</param>
/// <param name="Datos">De quién es, cuándo…</param>
public sealed record ParteImpreso(string Titulo, string Numero, IReadOnlyList<(string Que, string Valor)> Datos, IReadOnlyList<BloqueParte> Bloques)
{
    /// <summary>Cómo se llama el fichero, sin extensión.</summary>
    public string Fichero { get; init; } = "documento";
}

/// <summary>Una tabla pequeña con su título.</summary>
/// <param name="Columnas">Los títulos de las columnas. La primera es la del texto; las demás, cifras. Vacíos si no hacen falta.</param>
/// <param name="SoloEnHoja">En el papel de 80 mm no sale, porque es largo o no cabe.</param>
public sealed record BloqueParte(string Titulo, IReadOnlyList<string> Columnas, IReadOnlyList<FilaParte> Filas, bool SoloEnHoja = false);

/// <param name="Destacada">En negrita: un total.</param>
public sealed record FilaParte(IReadOnlyList<string> Celdas, bool Destacada = false);

/// <summary>Puerto: dibuja un parte.</summary>
public interface IGeneradorParte
{
    byte[] Pdf(ParteImpreso parte, EmpresaDto emisor, bool enRollo);

    /// <summary>En el papel de 80 mm, como un dibujo SVG que el navegador imprime tal cual.</summary>
    string EnRollo(ParteImpreso parte, EmpresaDto emisor);
}

/// <summary>Caso de uso: sacar un parte con los datos de la empresa.</summary>
public sealed class ImprimirParte
{
    private readonly IConsultaEmpresas _empresas;
    private readonly IGeneradorParte _generador;

    public ImprimirParte(IConsultaEmpresas empresas, IGeneradorParte generador)
    {
        _empresas = empresas;
        _generador = generador;
    }

    public async Task<Resultado<DocumentoPdf>> PdfAsync(Guid empresaId, ParteImpreso parte, bool enRollo, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(parte);
        return await _empresas.ObtenerAsync(empresaId, ct).ConfigureAwait(false) is { } empresa
            ? Resultado.Ok(new DocumentoPdf($"{parte.Fichero}.pdf", _generador.Pdf(parte, empresa, enRollo))) : Resultado.Fallo<DocumentoPdf>(SinEmpresa());
    }

    public async Task<Resultado<string>> EnRolloAsync(Guid empresaId, ParteImpreso parte, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(parte);
        return await _empresas.ObtenerAsync(empresaId, ct).ConfigureAwait(false) is { } empresa ? Resultado.Ok(_generador.EnRollo(parte, empresa)) : Resultado.Fallo<string>(SinEmpresa());
    }

    private static Error SinEmpresa() => Error.NoEncontrado("empresa.no_encontrada", "La empresa no existe.");
}
