using System.Security.Cryptography;
using AlxorCore.Nucleo.Aplicacion;
using Microsoft.AspNetCore.DataProtection;

namespace AlxorCore.Api.Comun;

/// <summary>
/// Cifra con las claves de la instalación, que no están en la base de datos: quien tenga una copia de seguridad no puede leer los certificados. Si se cambia de
/// servidor sin llevarse la carpeta de claves, los certificados se vuelven a cargar.
/// </summary>
public sealed class CifradorSecretos(IDataProtectionProvider proveedor) : ICifradorSecretos
{
    private readonly IDataProtector _protector = proveedor.CreateProtector("CoreEvolution.Secretos.v1");

    public byte[] Cifrar(byte[] secreto) => _protector.Protect(secreto);

    public byte[]? Descifrar(byte[] cifrado)
    {
        try
        {
            return _protector.Unprotect(cifrado);
        }
        catch (CryptographicException)
        {
            return null;
        }
    }
}
