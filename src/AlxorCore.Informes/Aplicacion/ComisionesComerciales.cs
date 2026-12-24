using AlxorCore.Facturacion.Aplicacion;
using AlxorCore.Nucleo.Comun;
using AlxorCore.Terceros.Aplicacion;

namespace AlxorCore.Informes.Aplicacion;

/// <summary>Comisión liquidable a un comercial en el periodo (o la base sin comercial asignado).</summary>
public sealed record ComisionComercialDto(Guid? ComercialId, string Comercial, decimal ComisionPorcentaje, int NumFacturas, decimal BaseFacturada, decimal Comision,
    string? Codigo = null, string? Tipo = null, string? Responsable = null, decimal PorcentajeMedio = 0m);

/// <summary>Liquidación de comisiones de los comerciales en un periodo.</summary>
public sealed record ComisionesComercialesDto(DateOnly Desde, DateOnly Hasta, decimal BaseTotal, decimal ComisionTotal, IReadOnlyList<ComisionComercialDto> Comerciales);

/// <summary>
/// Caso de uso: <b>comisiones de los comerciales</b> en un periodo. Cada factura es del comercial con el que se emitió
/// y su comisión es la suma de la de sus líneas, con el % que se congeló al emitir (la comisión particular de su
/// cliente y familia, o la general). Las facturas anteriores a las comisiones por línea usan la general del comercial
/// sobre su base, y las de clientes sin comercial se agrupan aparte (sin comisión). Es la respuesta a «¿cuánto le debo
/// a cada agente este trimestre?».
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
        var facturas = EfectoDeFacturas.DeVentas(await _facturas.ListarAsync(empresaId, ct).ConfigureAwait(false))
            .Where(f => f.FechaEmision >= desde && f.FechaEmision <= hasta)
            .ToList();

        var clientes = await _clientes.ListarAsync(grupoId, true, null, ct).ConfigureAwait(false);
        var comercialDeCliente = clientes
            .Where(c => c.ComercialId is not null)
            .ToDictionary(c => c.Id, c => c.ComercialId!.Value);

        var comerciales = await _comerciales.ListarAsync(grupoId, false, ct).ConfigureAwait(false);
        var datosComercial = comerciales.ToDictionary(c => c.Id, c => (c.Nombre, c.ComisionPorcentaje));
        var fichas = comerciales.ToDictionary(c => c.Id);

        var acumulado = new Dictionary<Guid, (decimal Base, int Num, decimal Comision)>();
        decimal baseSin = 0m;
        var numSin = 0;

        foreach (var f in facturas)
        {
            // Comercial de la venta: el congelado en la factura al emitir (refleja quién la realizó aunque
            // luego cambie el comercial del cliente) o, en facturas antiguas sin comisión congelada, el del cliente.
            var comId = f.ComercialId
                ?? (!f.ComisionPorLinea && f.ClienteId is Guid cid && comercialDeCliente.TryGetValue(cid, out var cc) ? cc : (Guid?)null);
            if (comId is { } cm && datosComercial.TryGetValue(cm, out var datosCm))
            {
                acumulado.TryGetValue(cm, out var cur);
                var comision = f.ComisionPorLinea ? f.ImporteComision : Redondeo.Dos(f.BaseImponible * datosCm.ComisionPorcentaje / 100m);
                acumulado[cm] = (cur.Base + f.BaseImponible, cur.Num + (f.EsRectificativa ? 0 : 1), cur.Comision + comision);
            }
            else
            {
                baseSin += f.BaseImponible;
                numSin += f.EsRectificativa ? 0 : 1;
            }
        }

        var lineas = new List<ComisionComercialDto>();
        foreach (var (comId, datos) in acumulado)
        {
            var (nombre, pct) = datosComercial[comId];
            var ficha = fichas[comId];
            var comision = Redondeo.Dos(datos.Comision);
            var medio = datos.Base == 0m ? 0m : Math.Round(comision * 100m / datos.Base, 2, MidpointRounding.AwayFromZero);
            var responsable = ficha.ResponsableId is { } r && datosComercial.TryGetValue(r, out var resp) ? resp.Nombre : null;
            lineas.Add(new ComisionComercialDto(comId, nombre, pct, datos.Num, Redondeo.Dos(datos.Base), comision,
                ficha.Codigo, ficha.Tipo == AlxorCore.Terceros.Dominio.TipoComercial.Agente ? "Agente" : "Vendedor", responsable, medio));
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
