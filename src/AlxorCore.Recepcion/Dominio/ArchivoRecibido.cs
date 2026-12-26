using System.Security.Cryptography;
using AlxorCore.Nucleo.Dominio;

namespace AlxorCore.Recepcion.Dominio;

/// <summary>Otro fichero de la misma factura, además del principal: el PDF que acompaña a una factura electrónica.</summary>
public sealed class ArchivoRecibido : EntidadBase<Guid>
{
    private ArchivoRecibido(Guid id)
        : base(id)
    {
        Nombre = null!;
        Tipo = null!;
        Contenido = [];
    }

    internal ArchivoRecibido(string nombre, string tipo, byte[] contenido)
        : base(Guid.NewGuid()) => (Nombre, Tipo, Contenido, Tamano) = (nombre, tipo, contenido, contenido.Length);

    public string Nombre { get; private set; }

    public string Tipo { get; private set; }

    public byte[] Contenido { get; private set; }

    public int Tamano { get; private set; }

    /// <summary>Identifica un contenido: el mismo fichero recibido dos veces tiene la misma.</summary>
    /// <param name="orden">Cuál es de las facturas que trae el fichero, desde cero.</param>
    public static string HuellaDe(byte[] contenido, int orden = 0)
    {
        ArgumentNullException.ThrowIfNull(contenido);
#pragma warning disable CA1308 // En hexadecimal, como la calcula PostgreSQL.
        var huella = Convert.ToHexString(SHA256.HashData(contenido)).ToLowerInvariant();
#pragma warning restore CA1308
        return orden == 0 ? huella : $"{huella}#{orden + 1}";
    }
}
