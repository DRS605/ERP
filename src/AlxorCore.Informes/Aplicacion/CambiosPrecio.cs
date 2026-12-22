using AlxorCore.Catalogo.Aplicacion;
using AlxorCore.Catalogo.Dominio;
using AlxorCore.Nucleo.Aplicacion;
using AlxorCore.Nucleo.Resultados;
using AlxorCore.Nucleo.Tiempo;
using AlxorCore.Terceros.Aplicacion;
using static AlxorCore.Informes.Aplicacion.FormatoPrecios;

namespace AlxorCore.Informes.Aplicacion;

/// <summary>Qué ha pasado con un precio. Cada cambio es de una sola.</summary>
public enum SituacionCambioPrecio
{
    Todas,
    Suben,
    Bajan,

    /// <summary>No había ninguno.</summary>
    Nuevos,

    Quitados,

    /// <summary>Cambian las fechas o la unidad, o el de antes y el de ahora no se pueden comparar.</summary>
    Otros,
}

public enum AgrupacionCambiosPrecio
{
    Dia,

    /// <summary>La tarifa, el cliente, el tipo de cliente o la ficha.</summary>
    Origen,

    Articulo,
    Familia,
    Usuario,
    Ninguna,
}

/// <param name="Desde">Primer día de los cambios. Null = los últimos 30 días.</param>
/// <param name="Hasta">Null = hoy.</param>
/// <param name="De">Null = de todo.</param>
/// <param name="DeId">La tarifa, el cliente o el tipo de cliente. Null = todos.</param>
/// <param name="FamiliaId">Una familia y sus subfamilias. Vacío = los artículos que no la tienen.</param>
/// <param name="Usuario">Nombre de quien lo cambió.</param>
/// <param name="Limite">Cuántos cambios se devuelven como mucho; el resumen los cuenta todos. Null = sin límite.</param>
public sealed record FiltroInformeCambios(DateOnly? Desde = null, DateOnly? Hasta = null, OrigenCambioPrecio? De = null, Guid? DeId = null, Guid? ProductoId = null, Guid? FamiliaId = null,
    string? Texto = null, string? Usuario = null, ProcesoPrecio? Proceso = null, SituacionCambioPrecio Situacion = SituacionCambioPrecio.Todas, AgrupacionCambiosPrecio Agrupar = AgrupacionCambiosPrecio.Dia,
    int? Limite = null);

/// <summary>Un cambio de precio, de qué es y qué ha pasado con él.</summary>
/// <param name="DeNombre">«Tarifa Mayorista», «Bar Pepe», «Ficha del artículo».</param>
/// <param name="Familia">La del artículo, con las de arriba.</param>
public sealed record CambioPrecioListaDto(OrigenCambioPrecio De, Guid? DeId, string DeNombre, string Divisa, bool ConIva, string? Familia, SituacionCambioPrecio Situacion, CambioPrecioDto Cambio);

public sealed record GrupoCambiosPrecioDto(string Clave, string Nombre, IReadOnlyList<CambioPrecioListaDto> Cambios);

/// <summary>Cuántos cambios hay de cada situación entre los que cumplen los demás filtros.</summary>
public sealed record ResumenCambiosPrecioDto(int Cambios, int Suben, int Bajan, int Nuevos, int Quitados, int Otros);

/// <param name="DeNombre">De quién son los cambios, si se ha pedido uno.</param>
/// <param name="Articulo">El artículo pedido.</param>
/// <param name="Total">Cuántos cumplen los filtros, aunque no se devuelvan todos.</param>
/// <param name="Usuarios">Quiénes han cambiado precios esos días.</param>
public sealed record CambiosPrecioDto(DateOnly Desde, DateOnly Hasta, string? DeNombre, string? Articulo, AgrupacionCambiosPrecio Agrupacion, IReadOnlyList<string> Filtros, IReadOnlyList<GrupoCambiosPrecioDto> Grupos,
    ResumenCambiosPrecioDto Resumen, int Total, IReadOnlyList<string> Usuarios);

/// <summary>Prepara el informe de los precios de venta que han cambiado entre dos días.</summary>
public sealed class ConsultarCambiosPrecio
{
    private readonly CambiosDePrecio _cambios;
    private readonly IConsultaProductos _productos;
    private readonly IConsultaFamilias _familias;
    private readonly IRepositorioTarifas _tarifas;
    private readonly IConsultaClientes _clientes;
    private readonly IClientesDeVenta _nombres;
    private readonly IReloj _reloj;

    public ConsultarCambiosPrecio(CambiosDePrecio cambios, IConsultaProductos productos, IConsultaFamilias familias, IRepositorioTarifas tarifas, IConsultaClientes clientes, IClientesDeVenta nombres, IReloj reloj)
    {
        _cambios = cambios;
        _productos = productos;
        _familias = familias;
        _tarifas = tarifas;
        _clientes = clientes;
        _nombres = nombres;
        _reloj = reloj;
    }

    /// <param name="veClientes">Si puede ver los precios especiales, que dicen de qué cliente son.</param>
    /// <param name="actividadesArticulos">Actividades de los artículos que puede ver el usuario. Null = todos.</param>
    /// <param name="actividadesClientes">Lo mismo de los clientes.</param>
    public async Task<Resultado<CambiosPrecioDto>> EjecutarAsync(Guid empresaId, Guid grupoId, FiltroInformeCambios f, bool veClientes = true, IReadOnlyCollection<Guid>? actividadesArticulos = null,
        IReadOnlyCollection<Guid>? actividadesClientes = null, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(f);
        var hoy = _reloj.Hoy;
        var hasta = f.Hasta ?? hoy;
        var desde = f.Desde ?? DateOnly.FromDayNumber(Math.Max(0, (hasta < hoy ? hasta : hoy).DayNumber - 30));
        var leidos = await _cambios.ListarAsync(empresaId, grupoId, new FiltroCambiosPrecio(desde, hasta, f.De, f.DeId, f.ProductoId), ct).ConfigureAwait(false);
        if (leidos.EsFallo)
        {
            return Resultado.Fallo<CambiosPrecioDto>(leidos.Error);
        }

        var quien = await QuienesAsync(grupoId, f, leidos.Valor, veClientes, actividadesClientes, ct).ConfigureAwait(false);
        if (f is { De: not (null or OrigenCambioPrecio.Ficha), DeId: { } pedido } && !quien.ContainsKey((f.De.Value, pedido)))
        {
            return Resultado.Fallo<CambiosPrecioDto>(f.De switch
            {
                OrigenCambioPrecio.Cliente => Error.NoEncontrado("cliente.no_encontrado", "El cliente no existe."),
                OrigenCambioPrecio.TipoCliente => Error.NoEncontrado("tipo_tercero.no_encontrado", "El tipo de cliente no existe."),
                _ => Error.NoEncontrado("tarifa.no_encontrada", "La tarifa no existe."),
            });
        }

        var articulos = (await _productos.ListarAsync(grupoId, true, actividadesArticulos, ct).ConfigureAwait(false)).ToDictionary(a => a.Id);
        if (f.ProductoId is { } uno && !articulos.ContainsKey(uno))
        {
            return Resultado.Fallo<CambiosPrecioDto>(Error.NoEncontrado("producto.no_encontrado", "El producto no existe."));
        }

        var familias = await _familias.ListarAsync(ct).ConfigureAwait(false);
        var rutas = familias.ToDictionary(x => x.Id, x => x.RutaCompleta);
        var filas = new List<(CambioPrecioListaDto Fila, Guid? FamiliaId, ProductoDto? Articulo)>();
        foreach (var c in leidos.Valor)
        {
            var articulo = c.Cambio.ProductoId is { } p ? articulos.GetValueOrDefault(p) : null;
            var nombre = c.De == OrigenCambioPrecio.Ficha ? "Ficha del artículo" : quien.GetValueOrDefault((c.De, c.DeId!.Value));
            if (nombre is null || (c.Cambio.ProductoId is not null && articulo is null))
            {
                // De un cliente o de un artículo que no puede ver.
                continue;
            }

            // Con la hora de la empresa: es la que decide el día, y la que se imprime.
            var cambio = c.Cambio with { RegistradoEn = _reloj.Zona.Hora(c.Cambio.RegistradoEn) };
            var familia = articulo is null ? cambio.FamiliaId : articulo.FamiliaId;
            filas.Add((new CambioPrecioListaDto(c.De, c.DeId, nombre, c.Divisa, c.PreciosConIva, familia is { } id ? rutas.GetValueOrDefault(id) : null, Situacion(cambio),
                articulo is null ? cambio : cambio with { Nombre = ConVariante(articulo) }), familia, articulo));
        }

        var usuarios = filas.Select(x => x.Fila.Cambio.Usuario).OfType<string>().Distinct().Order(StringComparer.OrdinalIgnoreCase).ToList();
        var elegidos = Filtrar(filas, f, familias).ToList();
        int Cuantos(SituacionCambioPrecio s) => elegidos.Count(c => c.Situacion == s);
        var resumen = new ResumenCambiosPrecioDto(elegidos.Count, Cuantos(SituacionCambioPrecio.Suben), Cuantos(SituacionCambioPrecio.Bajan), Cuantos(SituacionCambioPrecio.Nuevos),
            Cuantos(SituacionCambioPrecio.Quitados), Cuantos(SituacionCambioPrecio.Otros));
        var lista = f.Situacion == SituacionCambioPrecio.Todas ? elegidos : elegidos.Where(c => c.Situacion == f.Situacion).ToList();
        return Resultado.Ok(new CambiosPrecioDto(desde, hasta, f.De is { } de && f.DeId is { } suyo ? quien.GetValueOrDefault((de, suyo)) : null, f.ProductoId is { } a ? ConVariante(articulos[a]) : null, f.Agrupar,
            Filtros(f, rutas), Agrupar(lista, f), resumen, lista.Count, usuarios));
    }

    // El nombre de cada tarifa, cliente y tipo de los que hay cambios, y del que se ha pedido. Los que no puede ver no salen.
    private async Task<Dictionary<(OrigenCambioPrecio De, Guid Id), string>> QuienesAsync(Guid grupoId, FiltroInformeCambios f, IReadOnlyList<CambioDePrecioDto> cambios, bool veClientes,
        IReadOnlyCollection<Guid>? actividadesClientes, CancellationToken ct)
    {
        var nombres = new Dictionary<(OrigenCambioPrecio, Guid), string>();
        foreach (var c in cambios.Where(c => c.Tarifa is not null))
        {
            nombres.TryAdd((c.De, c.DeId!.Value), $"Tarifa {c.Tarifa}");
        }

        if (f is { De: OrigenCambioPrecio.Tarifa, DeId: { } tarifa } && await _tarifas.ObtenerPorIdAsync(tarifa, ct).ConfigureAwait(false) is { EsEspecial: false } pedida && pedida.GrupoId == grupoId)
        {
            nombres.TryAdd((OrigenCambioPrecio.Tarifa, tarifa), $"Tarifa {pedida.Nombre}");
        }

        if (!veClientes)
        {
            return nombres;
        }

        List<Guid> De(OrigenCambioPrecio de) => cambios.Where(c => c.De == de).Select(c => c.DeId!.Value).Concat(f.De == de && f.DeId is { } id ? [id] : []).Distinct().ToList();
        if (De(OrigenCambioPrecio.Cliente) is { Count: > 0 } clientes)
        {
            var visibles = actividadesClientes is null ? null : (await _clientes.ListarAsync(grupoId, true, actividadesClientes, ct).ConfigureAwait(false)).Select(c => c.Id).ToHashSet();
            foreach (var (id, c) in await _nombres.ClientesAsync(clientes, ct).ConfigureAwait(false))
            {
                if (visibles is null || visibles.Contains(id))
                {
                    nombres[(OrigenCambioPrecio.Cliente, id)] = c.Nombre;
                }
            }
        }

        if (De(OrigenCambioPrecio.TipoCliente) is { Count: > 0 } tipos)
        {
            foreach (var (id, nombre) in await _nombres.TiposAsync(tipos, ct).ConfigureAwait(false))
            {
                nombres[(OrigenCambioPrecio.TipoCliente, id)] = $"Clientes {nombre}";
            }
        }

        return nombres;
    }

    private static IEnumerable<CambioPrecioListaDto> Filtrar(IEnumerable<(CambioPrecioListaDto Fila, Guid? FamiliaId, ProductoDto? Articulo)> filas, FiltroInformeCambios f, IReadOnlyList<FamiliaDto> familias)
    {
        var subfamilias = f.FamiliaId is { } fam && fam != Guid.Empty ? ConSubfamilias(fam, familias) : null;
        var texto = string.IsNullOrWhiteSpace(f.Texto) ? null : Plano(f.Texto);
        return filas.Where(x => f.FamiliaId is null || (subfamilias is null ? x is { FamiliaId: null, Articulo: not null } : x.FamiliaId is { } id && subfamilias.Contains(id)))
            .Where(x => texto is null || new[] { x.Fila.Cambio.Nombre, x.Fila.Cambio.Codigo, x.Articulo?.CodigoBarras, x.Fila.Cambio.Detalle }.Any(t => t is not null && Plano(t).Contains(texto, StringComparison.Ordinal)))
            .Where(x => string.IsNullOrWhiteSpace(f.Usuario) || string.Equals(x.Fila.Cambio.Usuario, f.Usuario.Trim(), StringComparison.OrdinalIgnoreCase))
            .Where(x => f.Proceso is null || (x.Fila.De != OrigenCambioPrecio.Ficha && x.Fila.Cambio.Proceso == f.Proceso) || (f.Proceso == ProcesoPrecio.Manual && x.Fila.De == OrigenCambioPrecio.Ficha))
            .Select(x => x.Fila);
    }

    /// <summary>Qué ha pasado con el precio.</summary>
    public static SituacionCambioPrecio Situacion(CambioPrecioDto c) => c switch
    {
        { Nuevo: null } => SituacionCambioPrecio.Quitados,
        { Anterior: null } => SituacionCambioPrecio.Nuevos,
        { Variacion: > 0m } => SituacionCambioPrecio.Suben,
        { Variacion: < 0m } => SituacionCambioPrecio.Bajan,
        _ => SituacionCambioPrecio.Otros,
    };

    private static List<GrupoCambiosPrecioDto> Agrupar(IReadOnlyList<CambioPrecioListaDto> cambios, FiltroInformeCambios f)
    {
        static DateOnly Dia(CambioPrecioListaDto c) => DateOnly.FromDateTime(c.Cambio.RegistradoEn.DateTime);
        var ordenados = cambios.OrderByDescending(c => c.Cambio.RegistradoEn).ThenBy(c => Plano(c.Cambio.Nombre), StringComparer.Ordinal).ThenBy(c => c.Cambio.Codigo, StringComparer.OrdinalIgnoreCase)
            .ThenBy(c => c.Cambio.Desde).ThenBy(c => c.Cambio.CantidadDesde);
        (string Clave, string Nombre) Grupo(CambioPrecioListaDto c) => f.Agrupar switch
        {
            AgrupacionCambiosPrecio.Dia => ($"{Dia(c):yyyy-MM-dd}", Fecha(Dia(c))),
            AgrupacionCambiosPrecio.Origen => ($"{c.De}{c.DeId}", c.DeNombre),
            AgrupacionCambiosPrecio.Articulo => ($"{c.Cambio.ProductoId}{c.Cambio.FamiliaId}", c.Cambio.Codigo is { } codigo ? $"{codigo} {c.Cambio.Nombre}" : c.Cambio.Nombre),
            AgrupacionCambiosPrecio.Familia => c.Familia is { } familia ? (familia, familia) : ("", c.Cambio.Ambito == AmbitoPrecio.Todos ? "Todos los artículos" : SinFamilia),
            AgrupacionCambiosPrecio.Usuario => c.Cambio.Usuario is { } usuario ? (usuario, usuario) : ("", "Sin usuario"),
            _ => ("", ""),
        };
        var grupos = ordenados.GroupBy(Grupo);
        var enOrden = f.Agrupar == AgrupacionCambiosPrecio.Dia ? grupos.OrderByDescending(g => g.Key.Clave, StringComparer.Ordinal)
            : grupos.OrderBy(g => g.Key.Clave.Length == 0).ThenBy(g => Plano(g.Key.Nombre), StringComparer.Ordinal);
        var quedan = f.Limite ?? int.MaxValue;
        var lista = new List<GrupoCambiosPrecioDto>();
        foreach (var g in enOrden)
        {
            var suyos = g.Take(quedan).ToList();
            quedan -= suyos.Count;
            if (suyos.Count > 0)
            {
                lista.Add(new GrupoCambiosPrecioDto(g.Key.Clave, g.Key.Nombre, suyos));
            }
        }

        return lista;
    }

    private static List<string> Filtros(FiltroInformeCambios f, Dictionary<Guid, string> rutas)
    {
        List<string?> filtros =
        [
            f.DeId is not null ? null : f.De switch
            {
                OrigenCambioPrecio.Ficha => "Fichas de los artículos",
                OrigenCambioPrecio.Tarifa => "Tarifas",
                OrigenCambioPrecio.Cliente => "Precios de clientes",
                OrigenCambioPrecio.TipoCliente => "Precios de tipos de cliente",
                _ => null,
            },
            f.FamiliaId is { } fam ? fam == Guid.Empty ? SinFamilia : $"Familia: {rutas.GetValueOrDefault(fam) ?? "?"}" : null,
            string.IsNullOrWhiteSpace(f.Texto) ? null : $"Contiene: {f.Texto.Trim()}",
            string.IsNullOrWhiteSpace(f.Usuario) ? null : $"Cambiados por {f.Usuario.Trim()}",
            f.Proceso is { } proceso ? ImpresoCambiosPrecio.Proceso(proceso) : null,
            f.Situacion switch
            {
                SituacionCambioPrecio.Suben => "Suben",
                SituacionCambioPrecio.Bajan => "Bajan",
                SituacionCambioPrecio.Nuevos => "Nuevos",
                SituacionCambioPrecio.Quitados => "Quitados",
                SituacionCambioPrecio.Otros => "Otros cambios",
                _ => null,
            },
        ];
        return filtros.OfType<string>().ToList();
    }
}
