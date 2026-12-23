using System.Globalization;
using System.Text;

namespace AlxorCore.Nucleo.Comun;

/// <summary>
/// Texto donde escribir un XML que se guardará o enviará en UTF-8, para que su cabecera lo diga. Escribiendo en un <see cref="StringBuilder"/>,
/// .NET pone siempre «utf-16», y quien lo lee en serio lo rechaza porque no es verdad.
/// </summary>
public sealed class TextoXmlUtf8 : StringWriter
{
    public TextoXmlUtf8()
        : base(CultureInfo.InvariantCulture)
    {
    }

    public override Encoding Encoding => Encoding.UTF8;
}
