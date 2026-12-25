using AlxorCore.Gastos.Dominio;
using AlxorCore.Nucleo.Aplicacion;
using AlxorCore.Nucleo.Comun;
using AlxorCore.Nucleo.Resultados;
using AlxorCore.Nucleo.Tiempo;
using AlxorCore.Organizacion.Aplicacion.Puertos;

namespace AlxorCore.Gastos.Aplicacion;

/// <summary>Una factura de compra calculada sin guardarla.</summary>
/// <param name="Avisos">Por qué no se podría registrar así: el total no es el de la factura, ya está registrada, el periodo está cerrado…</param>
public sealed record GastoCalculado(GastoDto Factura, IReadOnlyList<string> Avisos);

/// <summary>Calcula una factura de compra sin guardarla, con las mismas reglas que al registrarla o corregirla.</summary>
public sealed class CalcularGasto
{
    private readonly PreparacionFacturaCompra _preparacion;
    private readonly CorregirGasto _corregir;
    private readonly IRepositorioGastos _gastos;
    private readonly IUnidadDeTrabajoGastos _unidad;
    private readonly IControlBloqueoDocumentos _periodos;
    private readonly ImputacionCentros _centros;
    private readonly IReloj _reloj;

    public CalcularGasto(PreparacionFacturaCompra preparacion, CorregirGasto corregir, IRepositorioGastos gastos, IUnidadDeTrabajoGastos unidad, IControlBloqueoDocumentos periodos, ImputacionCentros centros, IReloj reloj) =>
        (_preparacion, _corregir, _gastos, _unidad, _periodos, _centros, _reloj) = (preparacion, corregir, gastos, unidad, periodos, centros, reloj);

    /// <param name="gastoId">La factura que se corrige. Null = una nueva.</param>
    /// <param name="vienen">Los pedidos o albaranes que factura.</param>
    public async Task<Resultado<GastoCalculado>> EjecutarAsync(Guid empresaId, Guid? gastoId, RegistrarGastoComando comando, IReadOnlyCollection<IDocumentoConMoneda>? vienen = null, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(comando);
        var calculado = gastoId is { } id ? await _corregir.CalcularAsync(empresaId, id, comando, vienen, ct).ConfigureAwait(false) : await NuevaAsync(empresaId, comando, vienen, ct).ConfigureAwait(false);
        if (calculado.EsFallo)
        {
            return Resultado.Fallo<GastoCalculado>(calculado.Error);
        }

        var gasto = calculado.Valor;
        var avisos = new[]
        {
            PreparacionFacturaCompra.NoCuadra(gasto, comando.TotalFactura),
            await RegistrarGasto.RepetidaAsync(_gastos, _unidad, gasto, ct).ConfigureAwait(false),
            gastoId is not null ? null : await _periodos.NoAdmiteAsync(empresaId, AlxorCore.Organizacion.Dominio.TipoDocumento.FacturaCompra, gasto.Fecha, "gasto", ct).ConfigureAwait(false),
        };
        return Resultado.Ok(new GastoCalculado(GastoDto.Desde(gasto), [.. avisos.OfType<Error>().Select(e => e.Mensaje), .. await AbonadoDeMasAsync(gasto, ct).ConfigureAwait(false)]));
    }

    /// <summary>Las facturas de las que se abona más de lo que suman, contando sus otras rectificativas.</summary>
    private async Task<IReadOnlyList<string>> AbonadoDeMasAsync(Gasto gasto, CancellationToken ct)
    {
        var registradas = (gasto.Rectificacion?.Facturas ?? []).Where(f => f is { FacturaId: not null, CambiaTotal: < 0m }).ToList();
        if (registradas.Count == 0)
        {
            return [];
        }

        var otras = await _gastos.RectificativasDeAsync(gasto.EmpresaId, registradas.Select(f => f.FacturaId!.Value).ToList(), ct).ConfigureAwait(false);
        var avisos = new List<string>();
        foreach (var f in registradas)
        {
            var original = await _gastos.ObtenerPorIdAsync(f.FacturaId!.Value, ct).ConfigureAwait(false);
            var queda = (original?.TotalDocumentoDivisa ?? 0m) + otras.Where(r => r.RectificadaId == f.FacturaId && r.Id != gasto.Id && r.Estado != nameof(EstadoGasto.Anulado)).Sum(r => r.Total) + f.CambiaTotal;
            if (original is { TotalDocumentoDivisa: > 0m } && queda < 0m)
            {
                avisos.Add($"La rectificativa abona {gasto.Moneda.Formatear(-queda)} más de lo que suma la factura {f.Numero}.");
            }
        }

        return avisos;
    }

    private async Task<Resultado<Gasto>> NuevaAsync(Guid empresaId, RegistrarGastoComando comando, IReadOnlyCollection<IDocumentoConMoneda>? vienen, CancellationToken ct)
    {
        var preparada = await _preparacion.PrepararAsync(empresaId, comando, vienen: vienen, ct: ct).ConfigureAwait(false);
        if (preparada.EsFallo)
        {
            return Resultado.Fallo<Gasto>(preparada.Error);
        }

        var gasto = Gasto.RegistrarFactura(empresaId, preparada.Valor.Datos, _reloj);
        if (gasto.EsFallo)
        {
            return gasto;
        }

        var centros = await RegistrarGasto.CentrosAsync(_centros, empresaId, comando.CentroCosteId, gasto.Valor, ct).ConfigureAwait(false);
        return PreparacionFacturaCompra.Completar(gasto.Valor, preparada.Valor, comando, centros) is { EsFallo: true } no ? Resultado.Fallo<Gasto>(no.Error) : gasto;
    }
}
