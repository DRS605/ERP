using AlxorCore.Nucleo.Comun;
using AlxorCore.Nucleo.Resultados;

namespace AlxorCore.Terceros.Dominio;

/// <summary>
/// Reglas del email y el domicilio propios de una ficha (cliente, proveedor, agricultor): el email ha de
/// estar bien formado y el código postal español ha de existir (la provincia se completa sola). Como con
/// el NIF, solo se valida lo que se da de alta o se cambia: una ficha antigua con un dato incorrecto se
/// puede seguir editando sin tocarlo.
/// </summary>
internal static class ContactoFicha
{
    public static Resultado<(string? Email, Direccion Direccion)> Revisar(
        string? email, Direccion direccion, bool alta, string? emailAnterior, Direccion? direccionAnterior, string etiquetaEmail)
    {
        var e = CorreoElectronico.Normalizar(email);
        var cambiaEmail = alta || !string.Equals(e, CorreoElectronico.Normalizar(emailAnterior), StringComparison.OrdinalIgnoreCase);
        if (cambiaEmail && e is not null && !CorreoElectronico.EsValido(e))
        {
            return Resultado.Fallo<(string?, Direccion)>(CorreoElectronico.Revisar(e, etiquetaEmail).Error);
        }

        var d = direccion.Completar(alta || direccion.CambiaCodigoPostal(direccionAnterior));
        return d.EsFallo
            ? Resultado.Fallo<(string?, Direccion)>(d.Error)
            : Resultado.Ok<(string?, Direccion)>((e, d.Valor));
    }
}
