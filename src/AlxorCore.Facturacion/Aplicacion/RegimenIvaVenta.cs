using AlxorCore.Catalogo.Aplicacion;
using AlxorCore.Catalogo.Dominio;
using AlxorCore.Nucleo.Comun;
using AlxorCore.Nucleo.Resultados;
using AlxorCore.Terceros.Aplicacion;
using AlxorCore.Terceros.Dominio;

namespace AlxorCore.Facturacion.Aplicacion;

/// <summary>
/// Tipo de IVA que impone el régimen de IVA de la ficha del cliente a sus documentos de venta
/// (presupuesto, pedido, factura y los que salen de ellos). Con régimen general no impone nada.
/// </summary>
internal static class RegimenIvaVenta
{
    /// <summary>Clase de IVA del catálogo de la empresa que corresponde a cada régimen especial.</summary>
    public static ClaseIva? Clase(RegimenIvaCliente regimen) => regimen switch
    {
        RegimenIvaCliente.Intracomunitario => ClaseIva.Intracomunitario,
        RegimenIvaCliente.Exportacion => ClaseIva.Exportacion,
        RegimenIvaCliente.Exento => ClaseIva.Exento,
        RegimenIvaCliente.InversionSujetoPasivo => ClaseIva.InversionSujetoPasivo,
        _ => null,
    };

    /// <summary>Nombre del régimen tal como lo ve el usuario en la ficha.</summary>
    public static string Nombre(RegimenIvaCliente regimen) => regimen switch
    {
        RegimenIvaCliente.Intracomunitario => "entrega intracomunitaria",
        RegimenIvaCliente.Exportacion => "exportación",
        RegimenIvaCliente.Exento => "exento",
        RegimenIvaCliente.InversionSujetoPasivo => "inversión del sujeto pasivo",
        _ => "general",
    };

    /// <summary>
    /// El tipo de IVA de la empresa que el régimen del cliente impone a sus líneas sujetas, o null si
    /// el cliente va por el régimen general. Falla si la empresa no tiene ningún tipo activo de esa clase
    /// (p. ej. desactivó INTRA sin crear otro): mejor parar que facturar con un IVA que no corresponde.
    /// </summary>
    public static async Task<Resultado<IvaResuelto?>> ResolverAsync(Guid empresaId, ClienteDto cliente, IIvaPorClase ivaPorClase, CancellationToken ct)
    {
        if (Clase(cliente.RegimenIva) is not { } clase)
        {
            return Resultado.Ok<IvaResuelto?>(null);
        }

        var iva = await ivaPorClase.PorClaseAsync(empresaId, clase, ct).ConfigureAwait(false);
        return iva is null
            ? Resultado.Fallo<IvaResuelto?>(Error.Validacion("venta.regimen_iva_sin_tipo",
                $"«{cliente.Nombre}» tiene régimen de IVA {Nombre(cliente.RegimenIva)} y la empresa no tiene ningún tipo de IVA activo de esa clase. Créalo o reactívalo en Tipos de IVA."))
            : Resultado.Ok<IvaResuelto?>(iva);
    }

    /// <summary>
    /// Código de IVA que se guarda en una línea (o cargo) de un documento sin cálculo de IVA propio, como
    /// el pedido: el del régimen si la línea llevaría cuota; si no, el que traía.
    /// </summary>
    public static async Task<string> CodigoLineaAsync(Guid empresaId, string codigo, IvaResuelto? ivaRegimen, IResolverIvaEmpresa resolverIva, CancellationToken ct)
    {
        if (ivaRegimen is null)
        {
            return codigo;
        }

        var iva = await resolverIva.ResolverAsync(empresaId, codigo, ct).ConfigureAwait(false);
        var porcentaje = iva?.PorcentajeRepercutido
            ?? (Impuesto.PorCodigoImpuesto(codigo) is { EsCorrecto: true } estatal ? estatal.Valor.Porcentaje : 0m);
        return porcentaje > 0m ? ivaRegimen.Codigo : codigo;
    }
}
