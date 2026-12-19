using AlxorCore.Catalogo.Aplicacion;
using AlxorCore.Facturacion.Dominio;
using AlxorCore.Nucleo.Aplicacion;
using AlxorCore.Nucleo.Resultados;
using AlxorCore.Nucleo.Tiempo;
using AlxorCore.Organizacion.Aplicacion.Puertos;

namespace AlxorCore.Facturacion.Aplicacion;

/// <summary>Datos para anular una factura.</summary>
public sealed record AnularFacturaComando(string Motivo);

/// <summary>
/// Caso de uso: <b>anular</b> una factura emitida conforme a la ley antifraude. La factura no se
/// borra ni se modifica en sus importes: cambia a estado <c>Anulada</c>, se guarda el motivo y se
/// genera un <b>registro de anulación</b> VeriFactu con su huella encadenada. Y deshace lo que la
/// emisión hizo fuera de la factura: revierte su <b>contabilización</b> (contrasiento, o cancela el
/// pendiente), devuelve al <b>stock</b> lo que descontó y la saca de la <b>cartera</b> (una factura anulada
/// no se cobra ni se remesa). No se anula una factura con cobros (hay que deshacerlos antes) ni una
/// rectificativa (se corrige con otra rectificativa).
/// </summary>
public sealed class AnularFactura
{
    private readonly IRepositorioFacturas _facturas;
    private readonly IConsultaEmpresas _empresas;
    private readonly IUnidadDeTrabajoFacturacion _unidadDeTrabajo;
    private readonly IReversionContable _reversion;
    private readonly IConsultaPagosDocumento _cobros;
    private readonly IStockVentas _stock;
    private readonly IReloj _reloj;

    public AnularFactura(
        IRepositorioFacturas facturas,
        IConsultaEmpresas empresas,
        IUnidadDeTrabajoFacturacion unidadDeTrabajo,
        IReversionContable reversion,
        IConsultaPagosDocumento cobros,
        IStockVentas stock,
        IReloj reloj)
    {
        _facturas = facturas;
        _empresas = empresas;
        _unidadDeTrabajo = unidadDeTrabajo;
        _reversion = reversion;
        _cobros = cobros;
        _stock = stock;
        _reloj = reloj;
    }

    /// <summary>Tipo de documento de origen con el que se encoló la contabilización de la factura.</summary>
    public static string OrigenContable(Factura factura)
    {
        ArgumentNullException.ThrowIfNull(factura);
        return factura.TipoFactura == TipoFactura.Simplificada ? "Ticket" : OrigenesContabilizacion.FacturaVenta;
    }

    public async Task<Resultado<FacturaDto>> EjecutarAsync(Guid empresaId, Guid facturaId, AnularFacturaComando comando, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(comando);

        var factura = await _facturas.ObtenerPorIdAsync(facturaId, ct).ConfigureAwait(false);
        if (factura is null)
        {
            return Resultado.Fallo<FacturaDto>(Error.NoEncontrado("factura.no_encontrada", "La factura no existe."));
        }

        if (factura.TipoFactura == TipoFactura.Rectificativa && factura.Estado == EstadoFactura.Emitida)
        {
            return Resultado.Fallo<FacturaDto>(Error.Conflicto("factura.rectificativa_no_anulable",
                "Una rectificativa no se anula: emite otra rectificativa que la corrija."));
        }

        if (factura.Estado == EstadoFactura.Emitida)
        {
            var cobrado = await _cobros.TotalCobradoFacturaAsync(empresaId, facturaId, ct).ConfigureAwait(false);
            if (cobrado > 0m)
            {
                return Resultado.Fallo<FacturaDto>(Error.Conflicto("factura.con_cobros",
                    $"La factura tiene cobros registrados ({cobrado:F2} €). Deshaz los cobros antes de anularla, o emite una rectificativa."));
            }
        }

        var emisor = await _empresas.ObtenerAsync(empresaId, ct).ConfigureAwait(false);
        var huellaAnterior = await _facturas.UltimaHuellaAsync(empresaId, ct).ConfigureAwait(false);

        var r = factura.Anular(comando.Motivo, emisor?.Nif ?? string.Empty, huellaAnterior, _reloj.AhoraUtc);
        if (r.EsFallo)
        {
            return Resultado.Fallo<FacturaDto>(r.Error);
        }

        await _unidadDeTrabajo.GuardarCambiosAsync(ct).ConfigureAwait(false);

        // Contabilidad: contrasiento si ya estaba contabilizada; si seguía pendiente, se cancela.
        await _reversion.RevertirAsync(empresaId, OrigenContable(factura), factura.Id, ct).ConfigureAwait(false);

        // Existencias: vuelve a donde salió lo que la factura sacó del almacén (mejor esfuerzo, como al
        // emitir). Lo entregado antes con albarán no lo sacó la factura y sigue entregado.
        var lineas = factura.Lineas
            .Where(l => l.CantidadQueMueveStock > 0m)
            .Select(l => new LineaVenta(l.ProductoId!.Value, l.CantidadQueMueveStock))
            .ToList();
        if (lineas.Count > 0)
        {
            await _stock.ReponerVentaAsync(empresaId, lineas, $"Anulación de {factura.NumeroCompleto}", factura.AlmacenId, factura.NumeroCompleto, ct).ConfigureAwait(false);
        }

        return Resultado.Ok(FacturaDto.Desde(factura));
    }
}
