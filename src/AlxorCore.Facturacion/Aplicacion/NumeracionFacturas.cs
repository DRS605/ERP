using AlxorCore.Facturacion.Dominio;
using AlxorCore.Nucleo.Aplicacion;
using AlxorCore.Nucleo.Resultados;
using AlxorCore.Organizacion.Aplicacion.Puertos;
using AlxorCore.Organizacion.Dominio;

namespace AlxorCore.Facturacion.Aplicacion;

/// <summary>Da número a las facturas, los tickets y las rectificativas, y avisa de los que dejarían de ir en el orden de las fechas.</summary>
public sealed class NumeracionFacturas
{
    private readonly IResolverSerie _series;
    private readonly IRepositorioFacturas _facturas;
    private readonly IAvisosPeticion _avisos;

    public NumeracionFacturas(IResolverSerie series, IRepositorioFacturas facturas, IAvisosPeticion avisos)
    {
        _series = series;
        _facturas = facturas;
        _avisos = avisos;
    }

    /// <summary>La serie que se ha pedido o, si no, la del cliente, la del centro o la general de la empresa.</summary>
    public Task<Resultado<NumeracionSerie>> SerieAsync(Guid empresaId, TipoDocumento tipo, DateOnly fecha, string? pedida, Guid? clienteId, Guid? centroId, CancellationToken ct = default) =>
        _series.ParaAsync(empresaId, tipo, fecha.Year, pedida, clienteId, centroId, ct);

    /// <summary>Si la serie ya tiene otras con una fecha posterior. No se impide: a veces hay que emitir hoy la que se quedó sin hacer.</summary>
    public async Task<string?> AvisoAsync(Guid empresaId, NumeracionSerie serie, DateOnly fecha, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(serie);
        return await _facturas.UltimaFechaAsync(empresaId, serie.Prefijo, fecha.Year, ct).ConfigureAwait(false) is { } ultima && ultima > fecha
            ? $"La serie {serie.Prefijo} ya va por el {ultima:dd/MM/yyyy}: con fecha {fecha:dd/MM/yyyy}, el número es mayor y la fecha anterior."
            : null;
    }

    /// <summary>El número que le toca. Es lo último que se pide: queda reservado hasta que se guarda, y si no se guarda lo lleva la siguiente.</summary>
    public async Task<NumeroFactura> SiguienteAsync(Guid empresaId, NumeracionSerie serie, DateOnly fecha, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(serie);
        var numero = await _facturas.SiguienteNumeroAsync(empresaId, serie, ct).ConfigureAwait(false);
        if (await AvisoAsync(empresaId, serie, fecha, ct).ConfigureAwait(false) is { } aviso)
        {
            _avisos.Avisar(aviso);
        }

        return new NumeroFactura(serie.Prefijo, serie.Ejercicio, numero);
    }
}
