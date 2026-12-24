using AlxorCore.Facturacion.Aplicacion;
using AlxorCore.Nucleo.Comun;

namespace AlxorCore.Informes.Aplicacion;

/// <summary>Una etapa del embudo comercial: recuento, importe (base) y conversión respecto a la etapa anterior.</summary>
public sealed record EtapaEmbudoDto(string Etapa, int Numero, decimal Importe, decimal? ConversionPorcentaje);

/// <summary>
/// Cuadro de mando comercial del periodo: KPIs de venta (facturado, margen, ticket medio, clientes), el
/// embudo presupuesto → pedido → albarán → factura y los rankings de clientes y artículos.
/// </summary>
public sealed record CuadroMandoComercialDto(
    DateOnly Desde, DateOnly Hasta,
    decimal Facturado, decimal MargenBruto, decimal MargenPorcentaje,
    int NumFacturas, decimal TicketMedio, int NumClientes,
    IReadOnlyList<EtapaEmbudoDto> Embudo,
    IReadOnlyList<VentaClienteDto> TopClientes,
    IReadOnlyList<VentaArticuloDto> TopArticulos);

/// <summary>
/// Compone el cuadro de mando comercial reutilizando los informes existentes (ventas por cliente/artículo,
/// beneficio) y las etapas previas del embudo (presupuestos, pedidos, albaranes). La etapa de facturas se
/// deduce de las ventas reales del periodo.
/// </summary>
public sealed class GenerarCuadroMandoComercial
{
    private readonly GenerarVentasPorCliente _porCliente;
    private readonly GenerarVentasPorArticulo _porArticulo;
    private readonly GenerarBeneficio _beneficio;
    private readonly IConsultaEmbudoVentas _embudo;

    public GenerarCuadroMandoComercial(GenerarVentasPorCliente porCliente, GenerarVentasPorArticulo porArticulo,
        GenerarBeneficio beneficio, IConsultaEmbudoVentas embudo)
    {
        _porCliente = porCliente;
        _porArticulo = porArticulo;
        _beneficio = beneficio;
        _embudo = embudo;
    }

    public async Task<CuadroMandoComercialDto> EjecutarAsync(Guid empresaId, DateOnly desde, DateOnly hasta, CancellationToken ct = default)
    {
        var clientes = await _porCliente.EjecutarAsync(empresaId, desde, hasta, ct).ConfigureAwait(false);
        var articulos = await _porArticulo.EjecutarAsync(empresaId, desde, hasta, ct).ConfigureAwait(false);
        var beneficio = await _beneficio.EjecutarAsync(empresaId, desde, hasta, ct).ConfigureAwait(false);
        var previas = await _embudo.ObtenerAsync(empresaId, desde, hasta, ct).ConfigureAwait(false);

        var numFacturas = clientes.Clientes.Sum(c => c.NumFacturas);
        var facturado = beneficio.Ingresos; // base imponible de venta real del periodo
        var ticketMedio = numFacturas > 0 ? Redondeo.Dos(facturado / numFacturas) : 0m;
        var margenPct = facturado > 0m ? Redondeo.Dos(beneficio.MargenBruto / facturado * 100m) : 0m;

        static decimal? Conversion(int numero, int baseNumero) => baseNumero > 0 ? Redondeo.Dos((decimal)numero / baseNumero * 100m) : null;

        var embudo = new List<EtapaEmbudoDto>
        {
            new("Presupuestos", previas.Presupuestos, previas.ImportePresupuestos, null),
            new("Pedidos", previas.Pedidos, previas.ImportePedidos, Conversion(previas.Pedidos, previas.Presupuestos)),
            new("Albaranes", previas.Albaranes, previas.ImporteAlbaranes, Conversion(previas.Albaranes, previas.Pedidos)),
            new("Facturas", numFacturas, Redondeo.Dos(facturado), Conversion(numFacturas, previas.Pedidos)),
        };

        return new CuadroMandoComercialDto(
            desde, hasta, Redondeo.Dos(facturado), beneficio.MargenBruto, margenPct,
            numFacturas, ticketMedio, clientes.Clientes.Count,
            embudo,
            clientes.Clientes.Take(5).ToList(),
            articulos.Articulos.Take(5).ToList());
    }
}
