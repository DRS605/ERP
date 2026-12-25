namespace AlxorCore.Nucleo.Aplicacion;

/// <summary>Cifra lo que se guarda en la base de datos y no puede leer quien solo tenga una copia de ella, como un certificado con su clave.</summary>
public interface ICifradorSecretos
{
    byte[] Cifrar(byte[] secreto);

    /// <summary>Null si se cifró con unas claves que esta instalación no tiene.</summary>
    byte[]? Descifrar(byte[] cifrado);
}
