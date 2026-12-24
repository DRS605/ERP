using AlxorCore.Catalogo.Dominio;
using AlxorCore.Nucleo.Multiempresa;
using AlxorCore.Nucleo.Resultados;
using AlxorCore.Nucleo.Tiempo;

namespace AlxorCore.Catalogo.Aplicacion;

/// <summary>Una mercancía peligrosa y cuánto se usa.</summary>
/// <param name="EnCarta">Como sale en la carta de porte, sin lo que ponga cada artículo.</param>
/// <param name="PideNombreTecnico">Su designación es genérica: hay que decir qué contiene.</param>
/// <param name="PuntosPorUnidad">Puntos por kilo o litro para la exención por cantidad. Null = no la tiene o no se sabe.</param>
/// <param name="Articulos">Artículos que la llevan, también los de baja.</param>
public sealed record MercanciaPeligrosaDto(Guid Id, string NumeroOnu, string Designacion, string Clase, string? CodigoClasificacion, GrupoEmbalaje? GrupoEmbalaje, string Etiquetas, int? CategoriaTransporte,
    string? CodigoTunel, string? CantidadLimitada, string? DisposicionesEspeciales, string? NumeroPeligro, MedidaAdr Medida, string? Observaciones, bool Activa, string EnCarta, bool PideNombreTecnico,
    bool AdmiteCantidadLimitada, bool AdmiteExencion375, decimal? PuntosPorUnidad, int Articulos, DateTimeOffset CreadoEn, DateTimeOffset ActualizadoEn);

/// <summary>Las que se han pedido: cuántas son y las primeras.</summary>
/// <param name="EnMaestro">Cuántas hay en total, sin filtrar.</param>
public sealed record ListaPeligrosasDto(int EnMaestro, int Total, IReadOnlyList<MercanciaPeligrosaDto> Mercancias);

/// <summary>Un artículo que es mercancía peligrosa, con lo que saldrá de él en la carta de porte.</summary>
/// <param name="Cantidad">Litros o kilos de mercancía peligrosa por unidad base. Null = no se sabe.</param>
/// <param name="CantidadCalculada">Sale de su unidad o de su peso; si no, se ha escrito en su ficha.</param>
/// <param name="Faltan">Lo que falta para poder transportarlo.</param>
public sealed record ArticuloPeligrosoDto(Guid Id, string? Codigo, string Nombre, string? Familia, bool Activo, Guid MercanciaId, string NumeroOnu, GrupoEmbalaje? GrupoEmbalaje, RegimenAdr Regimen, string Unidad,
    MedidaAdr Medida, decimal? Cantidad, bool CantidadCalculada, string EnCarta, IReadOnlyList<string> Faltan);

/// <summary>Los artículos que son mercancía peligrosa: cuántos son y los primeros.</summary>
public sealed record ArticulosPeligrososDto(int Total, IReadOnlyList<ArticuloPeligrosoDto> Articulos);

/// <summary>Cómo queda un artículo con una mercancía peligrosa, para enseñarlo mientras se rellena su ficha.</summary>
/// <param name="CantidadCalculada">Litros o kilos por unidad base que salen de su unidad o de su peso. Null = hay que escribirlos.</param>
public sealed record AdrDeArticuloDto(MercanciaPeligrosaDto Mercancia, string EnCarta, decimal? CantidadCalculada, IReadOnlyList<string> Faltan);

/// <summary>Lo que hace falta de un artículo peligroso para saber cómo se transporta.</summary>
public sealed record FilaArticuloPeligroso(Guid Id, string? Codigo, string Nombre, string? Familia, bool Activo, Guid MercanciaId, string? NombreTecnico, RegimenAdr? Regimen, decimal? Cantidad, bool Contaminante,
    string Unidad, decimal? PesoNeto);

/// <summary>Mercancías peligrosas del grupo.</summary>
public interface IRepositorioPeligrosas
{
    /// <summary>Las que tienen todas las palabras (o empiezan por esas cifras), por número ONU.</summary>
    Task<(int Total, IReadOnlyList<MercanciaPeligrosa> Mercancias)> BuscarAsync(string? texto, bool soloEnUso, bool soloActivas, int maximo, CancellationToken ct = default);

    Task<int> ContarAsync(CancellationToken ct = default);

    Task<IReadOnlyList<MercanciaPeligrosa>> ListarAsync(CancellationToken ct = default);

    Task<IReadOnlyList<MercanciaPeligrosa>> PorIdsAsync(IReadOnlyCollection<Guid> ids, CancellationToken ct = default);

    /// <summary>Las de ese número ONU que están de alta.</summary>
    Task<IReadOnlyList<MercanciaPeligrosa>> PorOnuAsync(string numeroOnu, CancellationToken ct = default);

    Task<MercanciaPeligrosa?> ObtenerAsync(Guid id, CancellationToken ct = default);

    Task<bool> ExisteAsync(string busqueda, Guid salvo, CancellationToken ct = default);

    void Agregar(MercanciaPeligrosa mercancia);

    void Eliminar(MercanciaPeligrosa mercancia);

    /// <summary>Cuántos artículos llevan cada una.</summary>
    Task<IReadOnlyDictionary<Guid, int>> UsosAsync(CancellationToken ct = default);

    /// <summary>Los artículos de una mercancía, también los de baja, o los de alta que lleven alguna; por nombre.</summary>
    Task<IReadOnlyList<FilaArticuloPeligroso>> ArticulosAsync(Guid? mercanciaId, CancellationToken ct = default);
}

/// <summary>Mercancías peligrosas del ADR y qué artículos lo son.</summary>
public sealed class MaestroPeligrosas
{
    /// <summary>Las que se enseñan de una vez.</summary>
    public const int Maximo = 500;

    private readonly IRepositorioPeligrosas _repositorio;
    private readonly MaestroUnidades _unidades;
    private readonly IUnidadDeTrabajoCatalogo _unidad;
    private readonly IContextoEmpresa _contexto;
    private readonly IReloj _reloj;

    public MaestroPeligrosas(IRepositorioPeligrosas repositorio, MaestroUnidades unidades, IUnidadDeTrabajoCatalogo unidad, IContextoEmpresa contexto, IReloj reloj)
    {
        _repositorio = repositorio;
        _unidades = unidades;
        _unidad = unidad;
        _contexto = contexto;
        _reloj = reloj;
    }

    public async Task<ListaPeligrosasDto> ListarAsync(string? texto, bool soloEnUso, bool soloActivas, int? maximo, CancellationToken ct = default)
    {
        var (total, mercancias) = await _repositorio.BuscarAsync(texto, soloEnUso, soloActivas, Math.Clamp(maximo ?? Maximo, 1, Maximo), ct).ConfigureAwait(false);
        var usos = await _repositorio.UsosAsync(ct).ConfigureAwait(false);
        return new ListaPeligrosasDto(await _repositorio.ContarAsync(ct).ConfigureAwait(false), total, mercancias.Select(m => Vista(m, usos)).ToList());
    }

    public async Task<Resultado<MercanciaPeligrosaDto>> ObtenerAsync(Guid id, CancellationToken ct = default) =>
        await _repositorio.ObtenerAsync(id, ct).ConfigureAwait(false) is { } m ? Resultado.Ok(await VistaAsync(m, ct).ConfigureAwait(false)) : Resultado.Fallo<MercanciaPeligrosaDto>(NoExiste);

    public async Task<Resultado<MercanciaPeligrosaDto>> CrearAsync(Guid grupoId, DatosMercanciaPeligrosa datos, CancellationToken ct = default)
    {
        var m = MercanciaPeligrosa.Crear(grupoId, datos, _reloj);
        if ((m.EsFallo ? m.Error : await DuplicadaAsync(m.Valor, ct).ConfigureAwait(false)) is { } error)
        {
            return Resultado.Fallo<MercanciaPeligrosaDto>(error);
        }

        _repositorio.Agregar(m.Valor);
        await _unidad.GuardarCambiosAsync(ct).ConfigureAwait(false);
        return Resultado.Ok(await VistaAsync(m.Valor, ct).ConfigureAwait(false));
    }

    public async Task<Resultado<MercanciaPeligrosaDto>> ActualizarAsync(Guid id, DatosMercanciaPeligrosa datos, CancellationToken ct = default)
    {
        var m = await _repositorio.ObtenerAsync(id, ct).ConfigureAwait(false);
        if (m is null)
        {
            return Resultado.Fallo<MercanciaPeligrosaDto>(NoExiste);
        }

        var r = m.Actualizar(datos, _reloj);
        if ((r.EsFallo ? r.Error : await DuplicadaAsync(m, ct).ConfigureAwait(false)) is { } error)
        {
            return Resultado.Fallo<MercanciaPeligrosaDto>(error);
        }

        await _unidad.GuardarCambiosAsync(ct).ConfigureAwait(false);
        return Resultado.Ok(await VistaAsync(m, ct).ConfigureAwait(false));
    }

    public async Task<Resultado> EliminarAsync(Guid id, CancellationToken ct = default)
    {
        var m = await _repositorio.ObtenerAsync(id, ct).ConfigureAwait(false);
        if (m is null)
        {
            return Resultado.Fallo(NoExiste);
        }

        if ((await _repositorio.UsosAsync(ct).ConfigureAwait(false)).GetValueOrDefault(id) is var articulos and > 0)
        {
            return Resultado.Fallo(Error.Conflicto("peligrosa.en_uso", $"{m.Nombre} la {(articulos == 1 ? "lleva 1 artículo" : $"llevan {articulos} artículos")}: dala de baja o asigna otra en su ficha."));
        }

        _repositorio.Eliminar(m);
        await _unidad.GuardarCambiosAsync(ct).ConfigureAwait(false);
        return Resultado.Ok();
    }

    /// <summary>Los artículos que son mercancía peligrosa: los de una entrada (también los de baja) o todos los de alta, los incompletos primero.</summary>
    public async Task<ArticulosPeligrososDto> ArticulosAsync(Guid? mercanciaId, CancellationToken ct = default)
    {
        var filas = await _repositorio.ArticulosAsync(mercanciaId, ct).ConfigureAwait(false);
        var mercancias = (await _repositorio.PorIdsAsync(filas.Select(f => f.MercanciaId).Distinct().ToList(), ct).ConfigureAwait(false)).ToDictionary(m => m.Id);
        var unidades = await UnidadesAsync(ct).ConfigureAwait(false);
        var articulos = filas.Select(f =>
        {
            var m = mercancias[f.MercanciaId];
            var regimen = f.Regimen ?? RegimenAdr.Completo;
            var calculada = f.Cantidad is null ? Calculada(m.Medida, unidades, f.Unidad, f.PesoNeto) : null;
            return new ArticuloPeligrosoDto(f.Id, f.Codigo, f.Nombre, f.Familia, f.Activo, m.Id, m.NumeroOnu, m.GrupoEmbalaje, regimen, f.Unidad, m.Medida, f.Cantidad ?? calculada, calculada is not null,
                m.EnCartaDePorte(f.NombreTecnico, f.Contaminante), Faltan(m, regimen, f.NombreTecnico, f.Cantidad ?? calculada));
        }).ToList();
        return new ArticulosPeligrososDto(articulos.Count, articulos.OrderByDescending(a => a.Faltan.Count > 0).Take(Maximo).ToList());
    }

    /// <summary>Cómo queda un artículo que se cuenta en esa unidad y pesa eso con una mercancía peligrosa.</summary>
    public async Task<Resultado<AdrDeArticuloDto>> ComprobarAsync(DatosAdrArticulo adr, string? unidad, decimal? pesoNeto, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(adr);
        var m = await _repositorio.ObtenerAsync(adr.MercanciaId, ct).ConfigureAwait(false);
        if (m is null)
        {
            return Resultado.Fallo<AdrDeArticuloDto>(NoExiste);
        }

        var calculada = Calculada(m.Medida, await UnidadesAsync(ct).ConfigureAwait(false), unidad, pesoNeto);
        return Resultado.Ok(new AdrDeArticuloDto(await VistaAsync(m, ct).ConfigureAwait(false), m.EnCartaDePorte(adr.NombreTecnico, adr.Contaminante), calculada,
            Faltan(m, adr.Regimen, adr.NombreTecnico, adr.Cantidad ?? calculada)));
    }

    // --- En los artículos ---

    /// <summary>Pone en un artículo cómo se transporta: en qué bulto y, si lo es, qué mercancía peligrosa es.</summary>
    public async Task<Resultado> AplicarTransporteAsync(Producto producto, DatosProducto datos, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(producto);
        ArgumentNullException.ThrowIfNull(datos);
        var bulto = producto.EstablecerBulto(datos.UnidadBulto);
        return bulto.EsFallo ? bulto : await AplicarAsync(producto, datos.Adr, ct).ConfigureAwait(false);
    }

    /// <summary>Pone en un artículo lo que tiene de mercancía peligrosa. Lo que ya llevaba se conserva aunque se haya dado de baja en la lista.</summary>
    public async Task<Resultado> AplicarAsync(Producto producto, DatosAdrArticulo? adr, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(producto);
        var anterior = producto.Adr;
        if (adr is null || producto.Tipo == TipoProducto.Servicio)
        {
            return producto.EstablecerAdr(null);
        }

        if ((adr.MercanciaId, adr.Regimen) != (anterior?.MercanciaId, anterior?.Regimen))
        {
            var m = await _repositorio.ObtenerAsync(adr.MercanciaId, ct).ConfigureAwait(false);
            if ((m is null ? Error.Validacion("peligrosa.no_encontrada", "La mercancía peligrosa seleccionada no existe.") : m.Activa || m.Id == anterior?.MercanciaId ? RegimenNoAdmitido(m, adr.Regimen)
                : Error.Validacion("peligrosa.de_baja", $"{m.Nombre} está de baja en la lista de mercancías peligrosas: selecciona otra.")) is { } error)
            {
                return Resultado.Fallo(error);
            }
        }

        return producto.EstablecerAdr(adr);
    }

    /// <summary>
    /// Busca la mercancía de un número ONU escrito en un fichero («3082», «UN 1263 II»). Si el número tiene varias, hay que decir el grupo
    /// de embalaje.
    /// </summary>
    public async Task<Resultado<Guid?>> BuscarOnuAsync(string? texto, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(texto))
        {
            return Resultado.Ok<Guid?>(null);
        }

        var partes = texto.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
        var grupo = partes.Length > 1 && MercanciaPeligrosa.LeerGrupo(partes[^1]) is { } g && MercanciaPeligrosa.LimpiarOnu(texto) is null ? g : (GrupoEmbalaje?)null;
        var numero = MercanciaPeligrosa.LimpiarOnu(grupo is null ? texto : string.Join(' ', partes[^2].Equals("GE", StringComparison.OrdinalIgnoreCase) ? partes[..^2] : partes[..^1]));
        if (numero is null)
        {
            return Resultado.Fallo<Guid?>(Error.Validacion("peligrosa.numero_no_valido", $"«{texto.Trim()}» no es un número ONU: son cuatro cifras, con su grupo de embalaje si tiene varios («1263 II»)."));
        }

        var mercancias = (await _repositorio.PorOnuAsync(numero, ct).ConfigureAwait(false)).Where(m => grupo is null || m.GrupoEmbalaje == grupo).ToList();
        return mercancias.Count switch
        {
            1 => Resultado.Ok<Guid?>(mercancias[0].Id),
            0 => Resultado.Fallo<Guid?>(Error.Validacion("peligrosa.no_esta", $"UN {numero}{(grupo is null ? string.Empty : $" {grupo}")} no está entre las mercancías peligrosas: impórtala o dala de alta.")),
            _ => Resultado.Fallo<Guid?>(Error.Validacion("peligrosa.varias", $"UN {numero} tiene {mercancias.Count} entradas en la lista: {(grupo is null ? $"indica el grupo de embalaje («{numero} III») o " : string.Empty)}elígela en la ficha del artículo.")),
        };
    }

    private static Error? RegimenNoAdmitido(MercanciaPeligrosa m, RegimenAdr regimen) => regimen switch
    {
        RegimenAdr.CantidadLimitada when !m.AdmiteCantidadLimitada => Error.Validacion("peligrosa.sin_cantidad_limitada", $"{m.Nombre} no se puede transportar como cantidad limitada."),
        RegimenAdr.Exento when !m.AdmiteExencion375 => Error.Validacion("peligrosa.sin_exencion", $"La disposición especial 375 no se aplica a {m.Nombre}: solo a las materias peligrosas únicamente para el medio ambiente."),
        _ => null,
    };

    private static decimal? Calculada(MedidaAdr medida, IReadOnlyList<UnidadMedida> unidades, string? unidad, decimal? pesoNeto) =>
        CantidadAdr.PorUnidadBase(medida, UnidadMedida.Buscar(unidades, unidad), pesoNeto);

    // De lo que va exento no hay que decir nada; en cantidad limitada, solo los kilos brutos, que salen del peso.
    private static List<string> Faltan(MercanciaPeligrosa m, RegimenAdr regimen, string? nombreTecnico, decimal? cantidad)
    {
        string?[] faltan = regimen != RegimenAdr.Completo ? [] :
        [
            m.PideNombreTecnico && string.IsNullOrWhiteSpace(nombreTecnico) ? "nombre técnico" : null,
            cantidad is null ? m.Medida == MedidaAdr.Litros ? "litros por unidad" : "kilos por unidad" : null,
            m.CategoriaTransporte is null ? "categoría de transporte" : null,
        ];
        return faltan.OfType<string>().ToList();
    }

    private async Task<IReadOnlyList<UnidadMedida>> UnidadesAsync(CancellationToken ct) =>
        _contexto.GrupoId is { } grupoId ? await _unidades.UnidadesAsync(grupoId, ct).ConfigureAwait(false) : [];

    private async Task<Error?> DuplicadaAsync(MercanciaPeligrosa m, CancellationToken ct) =>
        await _repositorio.ExisteAsync(m.Busqueda, m.Id, ct).ConfigureAwait(false) ? Error.Conflicto("peligrosa.duplicada", $"{m.Nombre} ya está dada de alta con esa designación.") : null;

    private async Task<MercanciaPeligrosaDto> VistaAsync(MercanciaPeligrosa m, CancellationToken ct) => Vista(m, await _repositorio.UsosAsync(ct).ConfigureAwait(false));

    private static MercanciaPeligrosaDto Vista(MercanciaPeligrosa m, IReadOnlyDictionary<Guid, int> usos) =>
        new(m.Id, m.NumeroOnu, m.Designacion, m.Clase, m.CodigoClasificacion, m.GrupoEmbalaje, m.Etiquetas, m.CategoriaTransporte, m.CodigoTunel, m.CantidadLimitada, m.DisposicionesEspeciales, m.NumeroPeligro,
            m.Medida, m.Observaciones, m.Activa, m.EnCartaDePorte(), m.PideNombreTecnico, m.AdmiteCantidadLimitada, m.AdmiteExencion375,
            m.CategoriaTransporte is { } c ? ExencionAdr.PuntosPorUnidad(c, m.NumeroOnu) : null, usos.GetValueOrDefault(m.Id), m.CreadoEn, m.ActualizadoEn);

    private static readonly Error NoExiste = Error.NoEncontrado("peligrosa.no_encontrada", "La mercancía peligrosa no existe.");
}
