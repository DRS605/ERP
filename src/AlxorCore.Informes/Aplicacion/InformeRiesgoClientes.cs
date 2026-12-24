using System.Globalization;
using System.Text;
using AlxorCore.Documentos.Aplicacion;
using AlxorCore.Nucleo.Comun;
using AlxorCore.Terceros.Aplicacion;
using AlxorCore.Terceros.Dominio;
using AlxorCore.Tesoreria.Aplicacion;

namespace AlxorCore.Informes.Aplicacion;

// ---------------------------------------------------------------------------
// Informe de riesgo de clientes (T7e2b): el riesgo de cada cliente frente a su límite, con su desglose
// (vencido y su antigüedad, por vencer, servido sin facturar, pedido sin servir), filtrado por comercial,
// zona, tipo, estado del riesgo, vencido, límite, bloqueos y bajas, agrupado con subtotales y ordenado a
// elección; en pantalla, en PDF y en CSV.
// ---------------------------------------------------------------------------

/// <summary>Cómo se agrupa el informe de riesgo (con un subtotal por grupo).</summary>
public enum AgrupacionRiesgo
{
    Ninguna = 0,
    Comercial = 1,
    Zona = 2,
    Tipo = 3,
    Estado = 4,
}

/// <summary>Orden de los clientes dentro del informe (o de cada grupo).</summary>
public enum OrdenRiesgo
{
    /// <summary>Del más comprometido al menos: superados, luego % consumido y riesgo.</summary>
    Consumo = 0,
    Riesgo = 1,
    Vencido = 2,
    Antiguedad = 3,
    Nombre = 4,
    Codigo = 5,
}

/// <summary>
/// Filtros del informe de riesgo. En comercial, zona y tipo, <see cref="SinAsignar"/> pide los clientes que no
/// tienen ninguno.
/// </summary>
public sealed record FiltroInformeRiesgo(
    Guid? ComercialId = null,
    Guid? ZonaId = null,
    string? Tipo = null,
    IReadOnlyCollection<EstadoRiesgo>? Estados = null,
    bool SoloConVencido = false,
    bool SoloConLimite = false,
    bool SoloBloqueados = false,
    bool IncluirBajas = false,
    decimal? RiesgoMinimo = null,
    int? DiasVencidoMinimo = null,
    AgrupacionRiesgo Agrupar = AgrupacionRiesgo.Ninguna,
    OrdenRiesgo Orden = OrdenRiesgo.Consumo)
{
    /// <summary>Valor de comercial, zona o tipo que pide los clientes sin asignar.</summary>
    public const string SinAsignar = "sin";
}

/// <summary>Un cliente del informe de riesgo.</summary>
public sealed record LineaInformeRiesgoDto(
    Guid ClienteId, string? Codigo, string Nombre, string? Poblacion,
    Guid? ComercialId, string? Comercial, Guid? ZonaId, string? Zona, string? Tipo, bool Activo,
    decimal? Limite, decimal AvalVigente, decimal Vencido, int DiasVencido, decimal PorVencer, decimal AbonosPendientes,
    decimal CarteraInicial, decimal ServidoSinFacturar, decimal PedidoSinServir, decimal Riesgo, decimal? Disponible,
    decimal? PorcentajeConsumido, decimal Descubierto, EstadoRiesgo Estado, NivelBloqueo? Bloqueo, string? MotivoBloqueo);

/// <summary>Sumas de un grupo o del informe entero.</summary>
public sealed record TotalesInformeRiesgoDto(
    int Clientes, decimal Limite, decimal AvalVigente, decimal Vencido, decimal PorVencer, decimal ServidoSinFacturar,
    decimal PedidoSinServir, decimal Riesgo, decimal Descubierto, int Superados, int CercaDelLimite, int ConVencido, int Bloqueados);

/// <summary>Un grupo del informe con sus clientes y su subtotal.</summary>
public sealed record GrupoInformeRiesgoDto(string Clave, string Nombre, IReadOnlyList<LineaInformeRiesgoDto> Clientes, TotalesInformeRiesgoDto Totales);

/// <summary>GET /informes/riesgo-clientes.</summary>
public sealed record InformeRiesgoClientesDto(
    DateOnly ALaFecha, bool IncluyeServidoSinFacturar, bool IncluyePedidosSinServir,
    AgrupacionRiesgo Agrupacion, IReadOnlyList<string> Filtros,
    IReadOnlyList<GrupoInformeRiesgoDto> Grupos, TotalesInformeRiesgoDto Totales);

/// <summary>Los grupos del informe y el total, una vez filtrado, ordenado y agrupado.</summary>
public sealed record ComposicionInformeRiesgo(IReadOnlyList<GrupoInformeRiesgoDto> Grupos, TotalesInformeRiesgoDto Totales);

/// <summary>Caso de uso: el informe de riesgo de clientes de la empresa activa con los filtros pedidos.</summary>
public sealed class ConsultarInformeRiesgoClientes
{
    private readonly CalculoRiesgoClientes _riesgo;
    private readonly IConsultaClientes _clientes;
    private readonly IRepositorioComerciales _comerciales;
    private readonly IRepositorioZonasReparto _zonas;
    private readonly IBloqueosTercero _bloqueos;

    public ConsultarInformeRiesgoClientes(CalculoRiesgoClientes riesgo, IConsultaClientes clientes, IRepositorioComerciales comerciales,
        IRepositorioZonasReparto zonas, IBloqueosTercero bloqueos)
    {
        _riesgo = riesgo;
        _clientes = clientes;
        _comerciales = comerciales;
        _zonas = zonas;
        _bloqueos = bloqueos;
    }

    public async Task<InformeRiesgoClientesDto> EjecutarAsync(Guid empresaId, Guid grupoId, FiltroInformeRiesgo filtro, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(filtro);

        var riesgos = await _riesgo.TodosAsync(empresaId, grupoId, ct).ConfigureAwait(false);
        var clientes = (await _clientes.ListarAsync(grupoId, incluirInactivos: true, ct: ct).ConfigureAwait(false)).ToDictionary(c => c.Id);
        var comerciales = (await _comerciales.ListarAsync(grupoId, false, ct).ConfigureAwait(false)).ToDictionary(c => c.Id, c => c.Nombre);
        var zonas = (await _zonas.ListarAsync(grupoId, false, ct).ConfigureAwait(false)).ToDictionary(z => z.Id, z => z.Nombre);

        var sujetos = clientes.Values.Where(c => c.SujetoId is not null).Select(c => c.SujetoId!.Value).Distinct().ToList();
        var bloqueos = sujetos.Count == 0
            ? new Dictionary<Guid, BloqueoTerceroDto>()
            : (await _bloqueos.VigentesAsync(sujetos, riesgos.ALaFecha, ct).ConfigureAwait(false))
                .Where(b => b.Ambito is AmbitoBloqueo.Venta or AmbitoBloqueo.Todo)
                .GroupBy(b => b.SujetoId)
                // Si tiene bloqueo y aviso, manda el bloqueo.
                .ToDictionary(g => g.Key, g => g.OrderByDescending(b => b.Nivel == NivelBloqueo.Bloqueo).ThenBy(b => b.Proceso).First());

        var lineas = new List<LineaInformeRiesgoDto>();
        foreach (var r in riesgos.Clientes)
        {
            clientes.TryGetValue(r.ClienteId, out var c);
            var bloqueo = c?.SujetoId is { } s && bloqueos.TryGetValue(s, out var b) ? b : null;
            lineas.Add(new LineaInformeRiesgoDto(
                r.ClienteId, r.Codigo, r.Nombre, Vacio(c?.Poblacion),
                c?.ComercialId, c?.ComercialId is { } comercialId && comerciales.TryGetValue(comercialId, out var nc) ? nc : null,
                c?.ZonaRepartoId, c?.ZonaRepartoId is { } zonaId && zonas.TryGetValue(zonaId, out var nz) ? nz : null,
                Vacio(c?.Tipo), c?.Activo ?? true,
                r.Limite, r.AvalVigente, r.Vencido, r.DiasVencido, r.PorVencer, r.AbonosPendientes, r.CarteraInicial,
                r.ServidoSinFacturar, r.PedidoSinServir, r.Riesgo, r.Disponible, r.PorcentajeConsumido, r.Descubierto, r.Estado,
                bloqueo?.Nivel, bloqueo?.Motivo));
        }

        var (grupos, totales) = Componer(lineas, filtro);
        return new InformeRiesgoClientesDto(riesgos.ALaFecha, riesgos.IncluyeServidoSinFacturar, riesgos.IncluyePedidosSinServir,
            filtro.Agrupar, DescribirFiltros(filtro, comerciales, zonas), grupos, totales);
    }

    /// <summary>Filtra, ordena y agrupa los clientes, con el subtotal de cada grupo y el total de lo que queda.</summary>
    public static ComposicionInformeRiesgo Componer(IEnumerable<LineaInformeRiesgoDto> lineas, FiltroInformeRiesgo filtro)
    {
        ArgumentNullException.ThrowIfNull(lineas);
        ArgumentNullException.ThrowIfNull(filtro);
        var filtradas = Ordenar(lineas.Where(l => Cumple(l, filtro)), filtro.Orden).ToList();
        return new ComposicionInformeRiesgo(Agrupar(filtradas, filtro.Agrupar), Sumar(filtradas));
    }

    /// <summary>¿Entra el cliente con estos filtros?</summary>
    public static bool Cumple(LineaInformeRiesgoDto l, FiltroInformeRiesgo f)
    {
        ArgumentNullException.ThrowIfNull(l);
        ArgumentNullException.ThrowIfNull(f);
        return (f.IncluirBajas || l.Activo)
            && (f.ComercialId is not { } comercial || (comercial == Guid.Empty ? l.ComercialId is null : l.ComercialId == comercial))
            && (f.ZonaId is not { } zona || (zona == Guid.Empty ? l.ZonaId is null : l.ZonaId == zona))
            && (string.IsNullOrWhiteSpace(f.Tipo)
                || (f.Tipo == FiltroInformeRiesgo.SinAsignar ? l.Tipo is null : string.Equals(l.Tipo, f.Tipo.Trim(), StringComparison.OrdinalIgnoreCase)))
            && (f.Estados is not { Count: > 0 } estados || estados.Contains(l.Estado))
            && (!f.SoloConVencido || l.Vencido > 0m)
            && (!f.SoloConLimite || l.Limite is > 0m)
            && (!f.SoloBloqueados || l.Bloqueo is not null)
            && (f.RiesgoMinimo is not { } minimo || l.Riesgo >= minimo)
            && (f.DiasVencidoMinimo is not { } dias || l.DiasVencido >= dias);
    }

    private static IEnumerable<LineaInformeRiesgoDto> Ordenar(IEnumerable<LineaInformeRiesgoDto> lineas, OrdenRiesgo orden) => orden switch
    {
        OrdenRiesgo.Riesgo => lineas.OrderByDescending(l => l.Riesgo).ThenBy(l => l.Nombre, StringComparer.OrdinalIgnoreCase),
        OrdenRiesgo.Vencido => lineas.OrderByDescending(l => l.Vencido).ThenByDescending(l => l.DiasVencido).ThenBy(l => l.Nombre, StringComparer.OrdinalIgnoreCase),
        OrdenRiesgo.Antiguedad => lineas.OrderByDescending(l => l.DiasVencido).ThenByDescending(l => l.Vencido).ThenBy(l => l.Nombre, StringComparer.OrdinalIgnoreCase),
        OrdenRiesgo.Nombre => lineas.OrderBy(l => l.Nombre, StringComparer.OrdinalIgnoreCase),
        OrdenRiesgo.Codigo => lineas.OrderBy(l => CodigoOrdenable(l.Codigo), StringComparer.Ordinal).ThenBy(l => l.Nombre, StringComparer.OrdinalIgnoreCase),
        _ => lineas.OrderByDescending(l => l.Estado == EstadoRiesgo.Superado).ThenByDescending(l => l.PorcentajeConsumido ?? -1m)
            .ThenByDescending(l => l.Riesgo).ThenBy(l => l.Nombre, StringComparer.OrdinalIgnoreCase),
    };

    /// <summary>Los códigos numéricos ordenan como números («2» antes que «10»); los demás, como texto, detrás.</summary>
    private static string CodigoOrdenable(string? codigo) =>
        string.IsNullOrWhiteSpace(codigo) ? "~"
        : long.TryParse(codigo, NumberStyles.None, CultureInfo.InvariantCulture, out var n) ? n.ToString("D20", CultureInfo.InvariantCulture)
        : "~" + codigo.ToUpperInvariant();

    private static List<GrupoInformeRiesgoDto> Agrupar(List<LineaInformeRiesgoDto> lineas, AgrupacionRiesgo agrupar)
    {
        if (agrupar == AgrupacionRiesgo.Ninguna)
        {
            return [new GrupoInformeRiesgoDto("todos", "Todos los clientes", lineas, Sumar(lineas))];
        }

        (string Clave, string Nombre, int Orden) Grupo(LineaInformeRiesgoDto l) => agrupar switch
        {
            AgrupacionRiesgo.Comercial => l.ComercialId is { } id ? (id.ToString(), l.Comercial ?? "Comercial sin nombre", 0) : ("sin", "Sin comercial", 1),
            AgrupacionRiesgo.Zona => l.ZonaId is { } id ? (id.ToString(), l.Zona ?? "Zona sin nombre", 0) : ("sin", "Sin zona", 1),
            AgrupacionRiesgo.Tipo => l.Tipo is { } t ? (t.ToUpperInvariant(), t, 0) : ("sin", "Sin tipo", 1),
            _ => (l.Estado.ToString(), NombreEstado(l.Estado), OrdenEstado(l.Estado)),
        };

        return lineas
            .GroupBy(l => Grupo(l).Clave)
            .Select(g => (Info: Grupo(g.First()), Lineas: g.ToList()))
            .OrderBy(g => g.Info.Orden)
            .ThenBy(g => agrupar == AgrupacionRiesgo.Estado ? string.Empty : g.Info.Nombre, StringComparer.OrdinalIgnoreCase)
            .Select(g => new GrupoInformeRiesgoDto(g.Info.Clave, g.Info.Nombre, g.Lineas, Sumar(g.Lineas)))
            .ToList();
    }

    private static int OrdenEstado(EstadoRiesgo e) => e switch
    {
        EstadoRiesgo.Superado => 0,
        EstadoRiesgo.CercaDelLimite => 1,
        EstadoRiesgo.Holgado => 2,
        _ => 3,
    };

    /// <summary>Nombre del estado del riesgo como se lee en pantalla y en el impreso.</summary>
    public static string NombreEstado(EstadoRiesgo e) => e switch
    {
        EstadoRiesgo.Superado => "Límite superado",
        EstadoRiesgo.CercaDelLimite => "Cerca del límite",
        EstadoRiesgo.Holgado => "Holgado",
        _ => "Sin límite",
    };

    /// <summary>Sumas de un conjunto de clientes (el límite, solo de los que lo tienen).</summary>
    public static TotalesInformeRiesgoDto Sumar(IReadOnlyCollection<LineaInformeRiesgoDto> l)
    {
        ArgumentNullException.ThrowIfNull(l);
        return new TotalesInformeRiesgoDto(
            l.Count,
            Redondeo.Dos(l.Sum(x => x.Limite ?? 0m)), Redondeo.Dos(l.Sum(x => x.AvalVigente)),
            Redondeo.Dos(l.Sum(x => x.Vencido)), Redondeo.Dos(l.Sum(x => x.PorVencer)),
            Redondeo.Dos(l.Sum(x => x.ServidoSinFacturar)), Redondeo.Dos(l.Sum(x => x.PedidoSinServir)),
            Redondeo.Dos(l.Sum(x => x.Riesgo)), Redondeo.Dos(l.Sum(x => x.Descubierto)),
            l.Count(x => x.Estado == EstadoRiesgo.Superado), l.Count(x => x.Estado == EstadoRiesgo.CercaDelLimite),
            l.Count(x => x.Vencido > 0m), l.Count(x => x.Bloqueo is not null));
    }

    private static List<string> DescribirFiltros(FiltroInformeRiesgo f, Dictionary<Guid, string> comerciales, Dictionary<Guid, string> zonas)
    {
        var d = new List<string>();
        if (f.ComercialId is { } comercial)
        {
            d.Add(comercial == Guid.Empty ? "Sin comercial" : $"Comercial: {(comerciales.TryGetValue(comercial, out var n) ? n : "desconocido")}");
        }

        if (f.ZonaId is { } zona)
        {
            d.Add(zona == Guid.Empty ? "Sin zona" : $"Zona: {(zonas.TryGetValue(zona, out var n) ? n : "desconocida")}");
        }

        if (!string.IsNullOrWhiteSpace(f.Tipo))
        {
            d.Add(f.Tipo == FiltroInformeRiesgo.SinAsignar ? "Sin tipo" : $"Tipo: {f.Tipo.Trim()}");
        }

        if (f.Estados is { Count: > 0 } estados)
        {
            d.Add("Estado: " + string.Join(", ", estados.OrderBy(OrdenEstado).Select(NombreEstado)));
        }

        if (f.SoloConVencido)
        {
            d.Add("Con vencido");
        }

        if (f.DiasVencidoMinimo is { } dias)
        {
            d.Add($"Vencido de {dias} días o más");
        }

        if (f.SoloConLimite)
        {
            d.Add("Con límite");
        }

        if (f.SoloBloqueados)
        {
            d.Add("Con bloqueo o aviso de ventas");
        }

        if (f.RiesgoMinimo is { } minimo)
        {
            d.Add($"Riesgo desde {Redondeo.Formatear(minimo)} €");
        }

        if (f.IncluirBajas)
        {
            d.Add("Incluye bajas");
        }

        return d;
    }

    private static string? Vacio(string? s) => string.IsNullOrWhiteSpace(s) ? null : s.Trim();
}

/// <summary>Impreso (PDF) y exportación (CSV) del informe de riesgo de clientes.</summary>
public static class ImpresoInformeRiesgo
{
    /// <summary>El informe como tabla imprimible: una cabecera y un subtotal por grupo, y el total.</summary>
    public static InformePdf Pdf(InformeRiesgoClientesDto informe)
    {
        ArgumentNullException.ThrowIfNull(informe);
        var conComercial = informe.Agrupacion != AgrupacionRiesgo.Comercial;
        var conZona = informe.Agrupacion != AgrupacionRiesgo.Zona;

        var columnas = new List<InformePdfColumna> { new("Código", false, 0.9f), new("Cliente", false, 3f) };
        if (conComercial)
        {
            columnas.Add(new("Comercial", false, 1.8f));
        }

        if (conZona)
        {
            columnas.Add(new("Zona", false, 1.5f));
        }

        columnas.AddRange([
            new("Límite", true), new("Vencido", true), new("Días", true, 0.55f), new("Por vencer", true),
            new(informe.IncluyeServidoSinFacturar ? "Servido sin fact." : "Servido sin fact.*", true),
            new(informe.IncluyePedidosSinServir ? "Pedido sin servir" : "Pedido sin servir*", true),
            new("Riesgo", true), new("Disponible", true), new("% cons.", true, 0.95f), new("Estado", false, 1.7f),
        ]);

        var filas = new List<IReadOnlyList<string>>();
        var estilos = new List<string>();
        var agrupado = informe.Agrupacion != AgrupacionRiesgo.Ninguna;
        foreach (var g in informe.Grupos)
        {
            if (agrupado)
            {
                filas.Add(Vacia(columnas.Count, $"{g.Nombre} · {Contar(g.Totales.Clientes, "cliente", "clientes")}"));
                estilos.Add(EstiloFilaInforme.Grupo);
            }

            foreach (var l in g.Clientes)
            {
                var fila = new List<string> { l.Codigo ?? "", l.Nombre + (l.Activo ? "" : " (baja)") };
                if (conComercial)
                {
                    fila.Add(l.Comercial ?? "");
                }

                if (conZona)
                {
                    fila.Add(l.Zona ?? "");
                }

                fila.AddRange([
                    l.Limite is { } lim ? Num(lim) : "Sin límite", Num(l.Vencido), l.DiasVencido > 0 ? l.DiasVencido.ToString(CultureInfo.InvariantCulture) : "",
                    Num(l.PorVencer), Num(l.ServidoSinFacturar), Num(l.PedidoSinServir), Num(l.Riesgo),
                    l.Disponible is { } d ? Num(d) : "", l.PorcentajeConsumido is { } p ? Porcentaje(p) : "",
                    EstadoImpreso(l),
                ]);
                filas.Add(fila);
                estilos.Add(string.Empty);
            }

            if (agrupado)
            {
                filas.Add(Totales(columnas.Count, conComercial, conZona, $"Total {g.Nombre}", g.Totales));
                estilos.Add(EstiloFilaInforme.Subtotal);
            }
        }

        var subtitulo = new StringBuilder($"A {informe.ALaFecha:dd/MM/yyyy}");
        if (informe.Filtros.Count > 0)
        {
            subtitulo.Append(" · ").Append(string.Join(" · ", informe.Filtros));
        }

        if (!informe.IncluyeServidoSinFacturar || !informe.IncluyePedidosSinServir)
        {
            subtitulo.Append(" · (*) no suma al riesgo");
        }

        return new InformePdf("Riesgo de clientes", subtitulo.ToString(), columnas, filas,
            Totales(columnas.Count, conComercial, conZona, "Total", informe.Totales), estilos);
    }

    /// <summary>CSV para hoja de cálculo: separador «;», decimales con coma, una fila por cliente.</summary>
    public static string Csv(InformeRiesgoClientesDto informe)
    {
        ArgumentNullException.ThrowIfNull(informe);
        var sb = new StringBuilder();
        sb.Append("Grupo;Código;Cliente;Población;Comercial;Zona;Tipo;Activo;Límite;Avales;Vencido;Días vencido;Por vencer;")
          .Append("Abonos pendientes;Cartera inicial;Servido sin facturar;Pedido sin servir;Riesgo;Disponible;% consumido;Sin cubrir por avales;Estado;Bloqueo;Motivo del bloqueo\n");
        foreach (var g in informe.Grupos)
        {
            foreach (var l in g.Clientes)
            {
                string[] celdas =
                [
                    informe.Agrupacion == AgrupacionRiesgo.Ninguna ? "" : g.Nombre, l.Codigo ?? "", l.Nombre, l.Poblacion ?? "", l.Comercial ?? "", l.Zona ?? "",
                    l.Tipo ?? "", l.Activo ? "Sí" : "No", l.Limite is { } lim ? Num(lim) : "", Num(l.AvalVigente), Num(l.Vencido),
                    l.DiasVencido.ToString(CultureInfo.InvariantCulture), Num(l.PorVencer), Num(l.AbonosPendientes), Num(l.CarteraInicial),
                    Num(l.ServidoSinFacturar), Num(l.PedidoSinServir), Num(l.Riesgo), l.Disponible is { } d ? Num(d) : "",
                    l.PorcentajeConsumido is { } p ? Decimal1(p) : "", Num(l.Descubierto), ConsultarInformeRiesgoClientes.NombreEstado(l.Estado),
                    l.Bloqueo switch { NivelBloqueo.Bloqueo => "Bloqueo", NivelBloqueo.Aviso => "Aviso", _ => "" }, l.MotivoBloqueo ?? "",
                ];
                sb.Append(string.Join(';', celdas.Select(Escapar))).Append('\n');
            }
        }

        return sb.ToString();
    }

    /// <summary>Nombre del archivo: «riesgo-clientes-20261221.pdf» o «.csv».</summary>
    public static string NombreArchivo(InformeRiesgoClientesDto informe, string extension)
    {
        ArgumentNullException.ThrowIfNull(informe);
        return $"riesgo-clientes-{informe.ALaFecha:yyyyMMdd}.{extension}";
    }

    /// <summary>Estado en el impreso: el del riesgo (sin repetir «Sin límite», que ya dice la columna Límite) y el bloqueo de ventas.</summary>
    private static string EstadoImpreso(LineaInformeRiesgoDto l)
    {
        var estado = l.Estado == EstadoRiesgo.SinLimite ? null : ConsultarInformeRiesgoClientes.NombreEstado(l.Estado);
        var bloqueo = l.Bloqueo switch { NivelBloqueo.Bloqueo => "Bloqueado", NivelBloqueo.Aviso => "Aviso", _ => null };
        return string.Join(" · ", new[] { estado, bloqueo }.Where(s => s is not null));
    }

    private static string[] Totales(int columnas, bool conComercial, bool conZona, string etiqueta, TotalesInformeRiesgoDto t)
    {
        var fila = new List<string> { "", $"{etiqueta} · {Contar(t.Clientes, "cliente", "clientes")}" };
        if (conComercial)
        {
            fila.Add("");
        }

        if (conZona)
        {
            fila.Add("");
        }

        fila.AddRange([
            t.Limite > 0m ? Num(t.Limite) : "", Num(t.Vencido), "", Num(t.PorVencer), Num(t.ServidoSinFacturar), Num(t.PedidoSinServir), Num(t.Riesgo), "", "",
            t.Superados > 0 ? Contar(t.Superados, "superado", "superados") : "",
        ]);
        return fila.Count == columnas ? [.. fila] : throw new InvalidOperationException("Las columnas del total no coinciden con las del informe.");
    }

    /// <summary>Cabecera de grupo: el generador la pinta a todo el ancho con el texto de la primera celda.</summary>
    private static string[] Vacia(int columnas, string texto)
    {
        var fila = new string[columnas];
        Array.Fill(fila, "");
        fila[0] = texto;
        return fila;
    }

    private static string Num(decimal d) => Redondeo.Formatear(d);

    private static string Decimal1(decimal d) => d.ToString("0.0", CultureInfo.InvariantCulture).Replace('.', ',');

    private static string Porcentaje(decimal d) => Decimal1(d) + " %";

    private static string Contar(int n, string uno, string varios) => $"{n.ToString(CultureInfo.InvariantCulture)} {(n == 1 ? uno : varios)}";

    private static string Escapar(string valor) =>
        valor.Contains(';', StringComparison.Ordinal) || valor.Contains('"', StringComparison.Ordinal) || valor.Contains('\n', StringComparison.Ordinal)
            ? "\"" + valor.Replace("\"", "\"\"", StringComparison.Ordinal) + "\""
            : valor;
}
