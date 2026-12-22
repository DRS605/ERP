using AlxorCore.Catalogo.Dominio;
using AlxorCore.Nucleo.Resultados;

namespace AlxorCore.Catalogo.Aplicacion;

/// <summary>De qué es el precio que ha cambiado.</summary>
public enum OrigenCambioPrecio
{
    /// <summary>El de la ficha del artículo, sin IVA y en euros.</summary>
    Ficha = 1,

    Tarifa = 2,

    /// <summary>Un precio especial de un cliente.</summary>
    Cliente = 3,

    /// <summary>Un precio especial de un tipo de cliente.</summary>
    TipoCliente = 4,
}

/// <summary>Qué cambios de precio se piden. Las fechas son las del cambio.</summary>
/// <param name="De">Null = de todo.</param>
/// <param name="DeId">La tarifa, el cliente o el tipo de cliente. Null = todos.</param>
public sealed record FiltroCambiosPrecio(DateOnly Desde, DateOnly Hasta, OrigenCambioPrecio? De = null, Guid? DeId = null, Guid? ProductoId = null);

/// <summary>Un cambio de precio y de qué era.</summary>
/// <param name="DeId">La tarifa, el cliente o el tipo. Null = la ficha del artículo.</param>
/// <param name="Tarifa">El nombre de la tarifa, si es de una.</param>
public sealed record CambioDePrecioDto(OrigenCambioPrecio De, Guid? DeId, string? Tarifa, string Divisa, bool PreciosConIva, CambioPrecioDto Cambio);

/// <summary>Los cambios de precio de venta de una empresa: los de las tarifas y los precios especiales que usa y los de las fichas de los artículos.</summary>
public sealed class CambiosDePrecio
{
    private readonly IRepositorioTarifas _tarifas;
    private readonly IConsultaHistoricoPrecios _fichas;
    private readonly PreciosDeTarifa _precios;
    private readonly IRepositorioProductos _productos;

    public CambiosDePrecio(IRepositorioTarifas tarifas, IConsultaHistoricoPrecios fichas, PreciosDeTarifa precios, IRepositorioProductos productos)
    {
        _tarifas = tarifas;
        _fichas = fichas;
        _precios = precios;
        _productos = productos;
    }

    /// <summary>Del último al primero. Si hay demasiados para leerlos de una vez, lo dice en vez de dejarse alguno.</summary>
    public async Task<Resultado<IReadOnlyList<CambioDePrecioDto>>> ListarAsync(Guid empresaId, Guid grupoId, FiltroCambiosPrecio f, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(f);
        if (f.Hasta < f.Desde)
        {
            return Resultado.Fallo<IReadOnlyList<CambioDePrecioDto>>(Error.Validacion("cambios_precio.fechas", "La segunda fecha es anterior a la primera."));
        }

        var deTarifas = await DeTarifasAsync(empresaId, grupoId, f, ct).ConfigureAwait(false);
        var deFichas = f.De is null or OrigenCambioPrecio.Ficha && f.DeId is null
            ? await _fichas.CambiosDeVentaAsync(grupoId, f.Desde, f.Hasta, f.ProductoId, FiltroHistoricoTarifa.LimiteMaximo + 1, ct).ConfigureAwait(false) : [];
        if (deTarifas is null || deFichas.Count + deTarifas.Count > FiltroHistoricoTarifa.LimiteMaximo)
        {
            return Resultado.Fallo<IReadOnlyList<CambioDePrecioDto>>(Error.Validacion("cambios_precio.demasiados",
                $"Hay más de {FiltroHistoricoTarifa.LimiteMaximo / 1000}.000 cambios entre esas fechas. Elige menos días o solo una tarifa."));
        }

        var articulos = (await _productos.PorVariosIdsAsync(deFichas.Select(c => c.ProductoId).Distinct().ToList(), ct).ConfigureAwait(false)).ToDictionary(a => a.Id);
        return Resultado.Ok<IReadOnlyList<CambioDePrecioDto>>(deTarifas
            .Concat(deFichas.Where(c => articulos.ContainsKey(c.ProductoId)).Select(c => DeFicha(c, articulos[c.ProductoId])))
            .OrderByDescending(c => c.Cambio.RegistradoEn).ToList());
    }

    // Null = hay demasiados.
    private async Task<List<CambioDePrecioDto>?> DeTarifasAsync(Guid empresaId, Guid grupoId, FiltroCambiosPrecio f, CancellationToken ct)
    {
        if (f.De == OrigenCambioPrecio.Ficha)
        {
            return [];
        }

        var tarifas = (await _tarifas.TodasAsync(ct).ConfigureAwait(false))
            .Where(t => t.GrupoId == grupoId && t.LaUsa(empresaId))
            .Select(t => (Tarifa: t, De: Origen(t), Id: t.ClienteId ?? t.TipoClienteId ?? t.Id))
            .Where(x => (f.De is null || x.De == f.De) && (f.DeId is null || x.Id == f.DeId))
            .ToDictionary(x => x.Tarifa.Id);
        var (cambios, total) = await _tarifas.HistoricoAsync(tarifas.Keys, new FiltroHistoricoTarifa(f.ProductoId, null, f.Desde, f.Hasta, FiltroHistoricoTarifa.LimiteMaximo), ct).ConfigureAwait(false);
        if (total > cambios.Count)
        {
            return null;
        }

        var descritos = await _precios.DescribirAsync(grupoId, cambios, ct).ConfigureAwait(false);
        return cambios.Zip(descritos, (c, d) =>
        {
            var (t, de, id) = tarifas[c.TarifaId];
            return new CambioDePrecioDto(de, id, de == OrigenCambioPrecio.Tarifa ? t.Nombre : null, t.Divisa, t.PreciosConIva, d);
        }).ToList();
    }

    private static OrigenCambioPrecio Origen(Tarifa t) =>
        t.ClienteId is not null ? OrigenCambioPrecio.Cliente : t.TipoClienteId is not null ? OrigenCambioPrecio.TipoCliente : OrigenCambioPrecio.Tarifa;

    private static CambioDePrecioDto DeFicha(CambioDeFicha c, Producto a)
    {
        PrecioRegistradoDto Precio(decimal precio) => new(precio, 0m, 0m, a.Unidad, 1m);
        var (antes, ahora) = (Precio(c.Anterior), Precio(c.Nuevo));
        return new CambioDePrecioDto(OrigenCambioPrecio.Ficha, null, null, "EUR", false, new CambioPrecioDto(c.RegistradoEn, c.Usuario, ProcesoPrecio.Manual, null, AmbitoPrecio.Articulo, a.Id, null, a.Nombre,
            a.Referencia, null, null, 0m, antes, ahora, PrecioRegistradoDto.Cambio(antes, ahora, _ => 1m), false));
    }
}
