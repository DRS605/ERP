using AlxorCore.Catalogo.Aplicacion;
using AlxorCore.Catalogo.Dominio;
using AlxorCore.Nucleo.Resultados;
using AlxorCore.Terceros.Aplicacion;
using AlxorCore.Terceros.Dominio;

namespace AlxorCore.Gastos.Aplicacion;

/// <summary>
/// IVA que se propone en un gasto de un proveedor cuando no se indica uno: con régimen general, su IVA por
/// defecto (o el general de la empresa si no tiene); con otro régimen, el tipo de esa clase del catálogo de la
/// empresa (INTRA, NOSUJETO, IVA0, ISP, REAGP…), o su IVA por defecto si es de esa misma clase.
/// </summary>
public static class IvaDeCompra
{
    /// <summary>Clase de IVA del catálogo que corresponde a cada régimen de proveedor (null = general).</summary>
    public static ClaseIva? Clase(RegimenIvaProveedor regimen) => regimen switch
    {
        RegimenIvaProveedor.Intracomunitario => ClaseIva.Intracomunitario,
        RegimenIvaProveedor.Importacion => ClaseIva.NoSujeto,
        RegimenIvaProveedor.Exento => ClaseIva.Exento,
        RegimenIvaProveedor.InversionSujetoPasivo => ClaseIva.InversionSujetoPasivo,
        RegimenIvaProveedor.Agricultura => ClaseIva.AgriculturaCompensacion,
        _ => null,
    };

    /// <summary>Nombre del régimen tal como lo ve el usuario en la ficha.</summary>
    public static string Nombre(RegimenIvaProveedor regimen) => regimen switch
    {
        RegimenIvaProveedor.Intracomunitario => "adquisición intracomunitaria",
        RegimenIvaProveedor.Importacion => "importación",
        RegimenIvaProveedor.Exento => "exento",
        RegimenIvaProveedor.InversionSujetoPasivo => "inversión del sujeto pasivo",
        RegimenIvaProveedor.Agricultura => "agricultura (REAGP)",
        _ => "general",
    };

    /// <summary>
    /// Código de IVA propuesto para un gasto del proveedor (null = el general de la empresa). Falla si su régimen
    /// pide una clase de IVA de la que la empresa no tiene ningún tipo activo.
    /// </summary>
    public static async Task<Resultado<string?>> ProponerAsync(Guid empresaId, ProveedorDto proveedor, IIvaPorClase? porClase, IResolverIvaEmpresa? ivaEmpresa,
        CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(proveedor);
        if (Clase(proveedor.RegimenIva) is not { } clase)
        {
            return Resultado.Ok(proveedor.CodigoIvaDefecto);
        }

        // Su IVA por defecto manda si es de la clase de su régimen (p. ej. REAGP12 frente a REAGP105).
        if (proveedor.CodigoIvaDefecto is { } codigo && ivaEmpresa is not null
            && await ivaEmpresa.ResolverAsync(empresaId, codigo, ct).ConfigureAwait(false) is { } propio && propio.Clase == clase)
        {
            return Resultado.Ok<string?>(propio.Codigo);
        }

        if (porClase is null)
        {
            return Resultado.Ok(proveedor.CodigoIvaDefecto);
        }

        var iva = await porClase.PorClaseAsync(empresaId, clase, ct).ConfigureAwait(false);
        return iva is null
            ? Resultado.Fallo<string?>(Error.Validacion("gasto.regimen_iva_sin_tipo",
                $"«{proveedor.Nombre}» tiene régimen de IVA {Nombre(proveedor.RegimenIva)} y la empresa no tiene ningún tipo de IVA activo de esa clase. Créalo o reactívalo en Tipos de IVA."))
            : Resultado.Ok<string?>(iva.Codigo);
    }
}
