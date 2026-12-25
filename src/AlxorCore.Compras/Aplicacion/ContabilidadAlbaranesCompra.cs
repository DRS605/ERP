using AlxorCore.Compras.Dominio;
using AlxorCore.Nucleo.Aplicacion;
using AlxorCore.Nucleo.Comun;
using AlxorCore.Nucleo.Tiempo;
using AlxorCore.Terceros.Aplicacion;

namespace AlxorCore.Compras.Aplicacion;

/// <summary>
/// El asiento de un albarán de compra: el gasto que ya se sabe aunque falte la factura (4009). Se encola siempre con el albarán, y Contabilidad decide si lo contabiliza según
/// el ajuste de la empresa. Si el albarán cambia, se deshace y se hace otro.
/// </summary>
public sealed class ContabilidadAlbaranesCompra
{
    private readonly EncolarSalidaCompras _encolar;
    private readonly DespacharSalidaCompras _despachar;
    private readonly IReversionContable _reversion;
    private readonly ICondicionesTerceros _condiciones;
    private readonly IConsultaProveedores _proveedores;
    private readonly IReloj _reloj;

    public ContabilidadAlbaranesCompra(EncolarSalidaCompras encolar, DespacharSalidaCompras despachar, IReversionContable reversion, ICondicionesTerceros condiciones, IConsultaProveedores proveedores, IReloj reloj)
    {
        _encolar = encolar;
        _despachar = despachar;
        _reversion = reversion;
        _condiciones = condiciones;
        _proveedores = proveedores;
        _reloj = reloj;
    }

    /// <summary>Prepara el asiento de un albarán nuevo, que se guarda con él.</summary>
    internal async Task PrepararAsync(AlbaranCompra albaran, CancellationToken ct)
    {
        if (await DocumentoAsync(albaran, ct).ConfigureAwait(false) is { } documento)
        {
            _encolar.Contabilizacion(albaran.EmpresaId, documento);
        }
    }

    /// <summary>
    /// Prepara el asiento con lo que el albarán vale ahora. Si ya tenía asiento, el nuevo lleva la fecha de hoy, como el que deshace el anterior: así no cambian los meses pasados.
    /// </summary>
    /// <returns>Lo que hay que deshacer después de guardar, con <see cref="DespacharAsync"/>.</returns>
    internal async Task<Guid> RenovarAsync(AlbaranCompra albaran, CancellationToken ct)
    {
        var conAsiento = await _reversion.TieneAsientoAsync(albaran.EmpresaId, OrigenesContabilizacion.AlbaranCompra, albaran.ContableId, ct).ConfigureAwait(false);
        var anterior = albaran.RenovarContable();
        if (await DocumentoAsync(albaran, ct).ConfigureAwait(false) is { } documento)
        {
            _encolar.Contabilizacion(albaran.EmpresaId, conAsiento ? documento with { FechaDocumento = _reloj.Hoy } : documento);
        }

        return anterior;
    }

    /// <summary>Con el albarán ya guardado: manda a contabilizar lo preparado y deshace lo anterior.</summary>
    internal async Task DespacharAsync(Guid empresaId, IEnumerable<Guid> anteriores, CancellationToken ct)
    {
        await _despachar.EjecutarAsync(ct: ct).ConfigureAwait(false);
        foreach (var anterior in anteriores)
        {
            await _reversion.RevertirAsync(empresaId, OrigenesContabilizacion.AlbaranCompra, anterior, ct).ConfigureAwait(false);
        }
    }

    /// <summary>Lo que se contabiliza de un albarán, escrito: si no cambia, su asiento sigue valiendo.</summary>
    internal static string QueSeContabiliza(AlbaranCompra a) => $"{a.Fecha:yyyyMMdd}|{string.Join('|', Lineas(a).Select(l => $"{l.ProductoId}:{l.Base}"))}|{CodigoIva(a)}";

    // Cada línea se redondea como lo hará la factura, para que esta regularice el mismo importe. Lo que la factura ya llevaba antes de llegar no se vuelve a reconocer.
    private static List<LineaContabilizable> Lineas(AlbaranCompra a) =>
        a.Estado == EstadoAlbaranCompra.Anulado ? []
            : a.Lineas.Select(l => new LineaContabilizable(l.ProductoId, a.Moneda.AEuros(l.ImporteDe((a.Estado == EstadoAlbaranCompra.SinFactura ? l.CantidadFacturada : l.Cantidad) - a.Anticipado(l)))))
                .Where(l => l.Base > 0m).ToList();

    private static string CodigoIva(AlbaranCompra a) => a.Lineas.Select(l => l.CodigoIva).Distinct(StringComparer.OrdinalIgnoreCase).ToList() is [{ } unico] ? unico : Impuesto.IvaGeneral.Codigo;

    private async Task<DocumentoContabilizable?> DocumentoAsync(AlbaranCompra a, CancellationToken ct)
    {
        var lineas = Lineas(a);
        if (lineas.Count == 0)
        {
            return null;
        }

        // Con el tipo del proveedor y la cuenta de gasto de sus condiciones en la empresa: las mismas que usará su factura.
        var cuenta = a.ProveedorId is { } id ? (await _condiciones.ProveedorAsync(a.EmpresaId, id, ct).ConfigureAwait(false))?.CuentaGasto : null;
        var tipo = a.ProveedorId is { } suFicha ? (await _proveedores.ObtenerAsync(suFicha, ct).ConfigureAwait(false))?.Tipo : null;
        var total = lineas.Sum(l => l.Base);
        return new DocumentoContabilizable(SentidoContable.Compra, OrigenesContabilizacion.AlbaranCompra, a.ContableId, a.NumeroCompleto, a.ProveedorId, a.ProveedorTexto, a.Fecha, total, CodigoIva(a), 0m, 0m, 0m, total,
            TipoTercero: tipo, CuentaResultado: cuenta, Lineas: RepartoContable.Agrupar(lineas));
    }
}
