using AlxorCore.Facturacion.Aplicacion;
using AlxorCore.Nucleo.Comun;
using AlxorCore.Terceros.Aplicacion;

namespace AlxorCore.Informes.Aplicacion;

/// <summary>Comisión liquidable a un comercial en el periodo (o la base sin comercial asignado).</summary>
public sealed record ComisionComercialDto(Guid? ComercialId, string Comercial, decimal ComisionPorcentaje, int NumFacturas, decimal BaseFacturada, decimal Comision);

/// <summary>Liquidación de comisiones de los comerciales en un periodo.</summary>
public sealed record ComisionesComercialesDto(DateOnly Desde, DateOnly Hasta, decimal BaseTotal, decimal ComisionTotal, IReadOnlyList<ComisionComercialDto> Comerciales);

/// <summary>
/// Caso de uso: <b>liquidación de comisiones de comerciales</b> en un periodo. Atribuye cada factura al
/// comercial de su cliente y aplica el porcentaje de comisión del comercial sobre la base imponible
/// facturada. Las facturas de clientes sin comercial asignado se agrupan aparte (sin comisión). Es la
/// respuesta a «¿cuánto le debo a cada agente este trimestre?».
/// </summary>
public sealed class GenerarComisionesComerciales
{
    private readonly IConsultaFacturas _facturas;
    private readonly IConsultaClientes _clientes;
    private readonly IRepositorioComerciales _comerciales;

    public GenerarComisionesComerciales(IConsultaFacturas facturas, IConsultaClientes clientes, IRepositorioComerciales comerciales)
    {
        _facturas = facturas;
        _clientes = clientes;
        _comerciales = comerciales;
    }

    public async Task<ComisionesComercialesDto> EjecutarAsync(Guid empresaId, Guid grupoId, DateOnly desde, DateOnly hasta, CancellationToken ct = default)
    {
        var facturas = (await _facturas.ListarAsync(empresaId, ct).ConfigureAwait(false))
            .Where(f => EstadosVenta.Cuenta(f.Estado) && f.FechaEmision >= desde && f.FechaEmision <= hasta)
            .ToList();

        var clientes = await _clientes.ListarAsync(grupoId, true, null, ct).ConfigureAwait(false);
        var comercialDeCliente = clientes
            .Where(c => c.ComercialId is not null)
            .ToDictionary(c => c.Id, c => c.ComercialId!.Value);

        var comerciales = await _comerciales.ListarAsync(grupoId, false, ct).ConfigureAwait(false);
        var datosComercial = comerciales.ToDictionary(c => c.Id, c => (c.Nombre, c.ComisionPorcentaje));

        var acumulado = new Dictionary<Guid, (decimal Base, int Num)>();
        decimal baseSin = 0m;
        var numSin = 0;

        foreach (var f in facturas)
        {
            // Comercial de la venta: el congelado en la factura al emitir (refleja quién la realizó aunque
            // luego cambie el comercial del cliente) o, en facturas antiguas sin ese dato, el del cliente.
            var comId = f.ComercialId ?? (f.ClienteId is Guid cid && comercialDeCliente.TryGetValue(cid, out var cc) ? cc : (Guid?)null);
            if (comId is { } cm && datosComercial.ContainsKey(cm))
            {
                acumulado.TryGetValue(cm, out var cur);
                acumulado[cm] = (cur.Base + f.BaseImponible, cur.Num + 1);
            }
            else
            {
                baseSin += f.BaseImponible;
                numSin++;
            }
        }

        var lineas = new List<ComisionComercialDto>();
        foreach (var (comId, datos) in acumulado)
        {
            var (nombre, pct) = datosComercial[comId];
            var comision = Redondeo.Dos(datos.Base * pct / 100m);
            lineas.Add(new ComisionComercialDto(comId, nombre, pct, datos.Num, Redondeo.Dos(datos.Base), comision));
        }

        lineas = lineas.OrderByDescending(l => l.Comision).ThenBy(l => l.Comercial, StringComparer.OrdinalIgnoreCase).ToList();
        if (numSin > 0)
        {
            lineas.Add(new ComisionComercialDto(null, "Sin comercial", 0m, numSin, Redondeo.Dos(baseSin), 0m));
        }

        return new ComisionesComercialesDto(
            desde, hasta,
            Redondeo.Dos(lineas.Sum(l => l.BaseFacturada)),
            Redondeo.Dos(lineas.Sum(l => l.Comision)),
            lineas);
    }
}
