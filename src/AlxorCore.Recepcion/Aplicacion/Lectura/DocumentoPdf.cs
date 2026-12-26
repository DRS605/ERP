namespace AlxorCore.Recepcion.Aplicacion.Lectura;

/// <summary>Un texto seguido de una línea de un PDF, con su posición: lo separan de los demás huecos más anchos que un espacio.</summary>
public sealed record TrozoPdf(string Texto, double Izquierda, double Derecha);

public sealed record LineaPdf(IReadOnlyList<TrozoPdf> Trozos)
{
    public string Texto => string.Join("  ", Trozos.Select(t => t.Texto));
}

/// <param name="Lineas">De arriba abajo, una página tras otra.</param>
/// <param name="Enlaces">Las direcciones a las que enlaza, entre ellas la de la comprobación de la factura en la AEAT.</param>
/// <param name="Xml">Los ficheros XML que lleva dentro: la factura electrónica de un PDF Factur-X.</param>
public sealed record DocumentoPdf(IReadOnlyList<LineaPdf> Lineas, IReadOnlyList<string> Enlaces, IReadOnlyList<byte[]> Xml)
{
    public string Texto => string.Join('\n', Lineas.Select(l => l.Texto));
}

/// <summary>Extrae el contenido de un PDF.</summary>
public interface ILectorPdf
{
    /// <summary>Null si no se puede abrir: está dañado o protegido.</summary>
    DocumentoPdf? Leer(byte[] contenido);
}
