namespace AlxorCore.Nucleo.Comun;

/// <summary>De quién es el identificador fiscal de quien está en un documento.</summary>
public enum TipoIdentificacion
{
    /// <summary>NIF español.</summary>
    Nif = 1,

    /// <summary>NIF-IVA de otro Estado de la Unión Europea.</summary>
    NifIva = 2,

    /// <summary>El que le da su propio país.</summary>
    DelPais = 3,
}

/// <summary>
/// Cómo se identifica ante Hacienda a quien está en un documento. En la factura va un solo número; con él y con el país del domicilio
/// se sabe de qué tipo es, que es lo que piden los registros de facturación y el SII.
/// </summary>
/// <param name="Pais">El que lo ha dado (código ISO). Null si es un NIF español.</param>
public sealed record IdentificacionDocumento(string Numero, string? Pais, TipoIdentificacion Tipo)
{
    /// <summary>Lo que pone la AEAT en «IDType»: 02, NIF-IVA; 04, documento oficial de su país. Null si es un NIF español.</summary>
    public string? ClaveAeat => Tipo switch { TipoIdentificacion.NifIva => "02", TipoIdentificacion.DelPais => "04", _ => null };

    /// <summary>
    /// El número de los de una ficha que lleva el documento. A quien está en otro Estado de la Unión se le pone su NIF-IVA, que es
    /// obligatorio en una entrega intracomunitaria (Reglamento de facturación, art. 6.1.d); si además tiene NIF español, ese, salvo en
    /// una entrega intracomunitaria. A los demás, su NIF o el de su país.
    /// </summary>
    public static string? Elegir(string? nif, string? nifIva, string? pais, bool entregaIntracomunitaria)
    {
        var fiscal = string.IsNullOrWhiteSpace(nif) ? null : nif.Trim();
        if (PaisesUe.NifIvaDeOtroEstado(nifIva, pais) is { } operador && (entregaIntracomunitaria || De(fiscal, pais)?.Tipo != TipoIdentificacion.Nif))
        {
            return operador;
        }

        return fiscal ?? De(nifIva, pais)?.Numero;
    }

    /// <summary>De qué tipo es un número. <paramref name="pais"/> es el del domicilio; vacío, España. Null si no hay número.</summary>
    public static IdentificacionDocumento? De(string? numero, string? pais = null)
    {
        var limpio = Nif.Compactar(numero);
        if (limpio.Length == 0)
        {
            return null;
        }

        var prefijo = limpio.Length > 2 && char.IsAsciiLetter(limpio[0]) && char.IsAsciiLetter(limpio[1]) ? limpio[..2] : null;
        if (prefijo == "ES")
        {
            return new(limpio[2..], null, TipoIdentificacion.Nif);
        }

        if (Nif.Clasificar(limpio) is not null)
        {
            return new(limpio, null, TipoIdentificacion.Nif);
        }

        if (prefijo is not null && PaisesUe.Contiene(prefijo))
        {
            return new(limpio, PaisesUe.Iso(prefijo), TipoIdentificacion.NifIva);
        }

        var domicilio = pais is null || DomicilioEnLineas.EsEspana(pais) ? string.Empty : PaisesUe.Iso(pais);
        return domicilio.Length == 2 ? new(limpio, domicilio, TipoIdentificacion.DelPais)
            : prefijo is not null ? new(limpio, prefijo, TipoIdentificacion.DelPais) // sin domicilio, lo dice el prefijo
            : new(limpio, null, TipoIdentificacion.Nif);
    }
}
