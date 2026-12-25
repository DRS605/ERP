using AlxorCore.Documentos.Aplicacion;
using AlxorCore.Documentos.Disenos;
using AlxorCore.Nucleo.Formulas;

namespace AlxorCore.Documentos.Infraestructura.Impresos;

/// <summary>Escribe los textos y calcula las fórmulas de un diseño con los datos de un documento, en su idioma.</summary>
internal sealed class LectorDeDiseno
{
    private readonly DocumentoVisto _documento;
    private readonly IDiccionarioFormula _campos;
    private readonly IReadOnlyDictionary<string, IReadOnlyDictionary<string, string>> _traducciones;
    private readonly SesionFormulas _sesion;
    private readonly Dictionary<(string Texto, string? Fila), Plantilla?> _plantillas = [];
    private readonly Dictionary<(string Texto, string? Fila), Formula?> _formulas = [];

    public LectorDeDiseno(DocumentoVisto documento, IReadOnlyList<CampoPropio> propios, IReadOnlyDictionary<string, IReadOnlyDictionary<string, string>> traducciones, DateOnly hoy)
    {
        _documento = documento;
        _campos = CamposDeImpreso.Diccionario(documento.Tipo, propios);
        _traducciones = traducciones;
        _sesion = new SesionFormulas(new IdiomaImpreso(documento.Textos, documento.Divisa, hoy));
    }

    /// <summary>El texto con sus valores. Uno mal escrito sale como está, para que se vea.</summary>
    /// <param name="fila">Con los datos de esa fila. Null = con los del documento.</param>
    /// <param name="tabla">De qué tabla es la fila.</param>
    /// <param name="formato">Si es un solo campo o una sola fórmula, cómo se escribe. Null = el suyo.</param>
    public string Escribir(string? texto, FilaVista? fila = null, string? tabla = null, FormatoValor? formato = null)
    {
        if (string.IsNullOrWhiteSpace(texto))
        {
            return string.Empty;
        }

        if (Leida(texto, tabla) is not { } plantilla)
        {
            return texto;
        }

        IDatosFormula datos = fila is null ? _documento : fila;
        return (formato is not null && plantilla.Unica is { } sola ? sola.Escribir(datos, _sesion, formato) : plantilla.Escribir(datos, _sesion)).Trim('\n');
    }

    /// <summary>Si se cumple. Sin condición, o con una mal escrita, sí.</summary>
    public bool Cumple(string? condicion, FilaVista? fila = null, string? tabla = null)
    {
        if (string.IsNullOrWhiteSpace(condicion))
        {
            return true;
        }

        var clave = (condicion, tabla);
        if (!_formulas.TryGetValue(clave, out var formula))
        {
            _formulas[clave] = formula = Formula.Leer(condicion, _campos, tabla) is { EsFallo: false } leida ? leida.Valor : null;
        }

        return formula is null || formula.Calcular(fila is null ? _documento : fila, _sesion) is not false;
    }

    /// <summary>El número que da un valor de una tabla. Null si no es un solo número.</summary>
    public decimal? Numero(string texto, FilaVista fila, string tabla) => Leida(texto, tabla)?.Unica is { Tipo: TipoValor.Numero } sola ? sola.Calcular(fila, _sesion) as decimal? : null;

    /// <summary>Un número con el formato que tiene ese valor.</summary>
    public string Con(string texto, string tabla, FormatoValor? formato, decimal numero) =>
        Leida(texto, tabla)?.Unica is { } sola ? _sesion.Idioma.Escribir(numero, formato ?? sola.Formato) : string.Empty;

    private Plantilla? Leida(string texto, string? tabla)
    {
        var clave = (texto, tabla);
        if (!_plantillas.TryGetValue(clave, out var plantilla))
        {
            _plantillas[clave] = plantilla = Plantilla.Leer(Traducir(texto), _campos, tabla) is { EsFallo: false } leida ? leida.Valor : null;
        }

        return plantilla;
    }

    /// <summary>
    /// Lo escrito en el diseño, en el idioma del documento: con la traducción que tenga puesta en él o, si no, con la de los textos del programa. Se hace renglón a renglón, con sus
    /// campos en su sitio.
    /// </summary>
    private string Traducir(string texto) => _documento.Textos.EsEspanol ? texto : string.Join('\n', texto.Split('\n').Select(TraducirRenglon));

    private string TraducirRenglon(string renglon)
    {
        var limpio = renglon.Trim();
        if (limpio.Length == 0)
        {
            return renglon;
        }

        if (_traducciones.TryGetValue(limpio, out var suyas) && suyas.TryGetValue(_documento.Textos.Codigo, out var suya) && !string.IsNullOrWhiteSpace(suya))
        {
            return suya;
        }

        return Plantilla.ConHuecos(limpio) is var (frase, huecos) && _documento.Textos.Buscar(frase) is { } traducida ? Rellenar(traducida, huecos) : renglon;
    }

    private static string Rellenar(string frase, IReadOnlyList<string> huecos)
    {
        for (var i = 0; i < huecos.Count; i++)
        {
            frase = frase.Replace($"{{{i}}}", $"\u0001{i}\u0001", StringComparison.Ordinal);
        }

        for (var i = 0; i < huecos.Count; i++)
        {
            frase = frase.Replace($"\u0001{i}\u0001", huecos[i], StringComparison.Ordinal);
        }

        return frase;
    }
}
