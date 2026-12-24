using AlxorCore.Catalogo.Dominio;
using AlxorCore.Nucleo.Resultados;
using AlxorCore.Nucleo.Tiempo;

namespace AlxorCore.Catalogo.Aplicacion;

/// <summary>Por qué lleva un artículo una característica.</summary>
public enum OrigenCaracteristica
{
    /// <summary>Se la pone su familia o una de las que cuelga.</summary>
    Familia = 1,

    /// <summary>Tiene un valor sin que su familia la lleve.</summary>
    Articulo = 2,

    /// <summary>Es una variante y se distingue por ella: el valor no se cambia aquí.</summary>
    Variante = 3,

    /// <summary>Es una plantilla y sus variantes se distinguen por ella: cada una tiene el suyo.</summary>
    Plantilla = 4,
}

/// <summary>El valor desde un día. Null = desde entonces no tiene.</summary>
public sealed record ValorFechadoDto(DateOnly Desde, string? Valor, string? Texto = null);

/// <summary>Una característica en la ficha de un artículo.</summary>
/// <param name="Valor">El que vale hoy, como se guarda.</param>
/// <param name="Texto">El que vale hoy, para leerlo.</param>
/// <param name="Historico">Todos sus valores, del último al primero, también los que empiezan más adelante.</param>
public sealed record CaracteristicaArticuloDto(Guid CaracteristicaId, string Nombre, OrigenCaracteristica Origen, Guid? FamiliaId, bool Obligatoria,
    string? Valor, string? Texto, DateOnly? Desde, IReadOnlyList<ValorFechadoDto> Historico);

/// <summary>El valor nuevo de una característica. Null o vacío = quitarlo.</summary>
public sealed record ValorCaracteristicaPedido(Guid CaracteristicaId, string? Valor);

/// <summary>Valores que toma un artículo desde un día (sin decirlo, desde hoy). Lo que no viene no cambia.</summary>
public sealed record DatosCaracteristicasArticulo(IReadOnlyList<ValorCaracteristicaPedido> Valores, DateOnly? Desde = null);

/// <summary>El histórico completo de una característica en un artículo: sustituye al que tiene.</summary>
public sealed record DatosHistoricoCaracteristica(IReadOnlyList<ValorFechadoDto> Valores);

/// <summary>Las características de todos los artículos del grupo, cargadas de una vez.</summary>
/// <param name="Ejes">Las que distinguen a las variantes de cada plantilla.</param>
/// <param name="Valores">Los de cada artículo, con su histórico.</param>
public sealed record CaracteristicasDeMuchos(IReadOnlyDictionary<Guid, Caracteristica> PorId, IReadOnlyDictionary<Guid, Familia> Familias, IReadOnlyDictionary<Guid, HashSet<Guid>> Ejes,
    Dictionary<Guid, List<CaracteristicaArticulo>> Valores, DateOnly Hoy)
{
    /// <summary>El valor de hoy de cada una en un artículo, como se guarda; en una variante, también lo que la distingue.</summary>
    public IReadOnlyDictionary<Guid, string> DeHoy(ProductoDto articulo)
    {
        ArgumentNullException.ThrowIfNull(articulo);
        var suyos = new Dictionary<Guid, string>();
        foreach (var g in (Valores.GetValueOrDefault(articulo.Id) ?? []).Where(v => v.Desde <= Hoy).GroupBy(v => v.CaracteristicaId))
        {
            if (g.MaxBy(v => v.Desde)!.Valor is { } valor)
            {
                suyos[g.Key] = valor;
            }
        }

        foreach (var a in articulo.Atributos ?? [])
        {
            if (a.CaracteristicaId is { } id)
            {
                suyos[id] = a.Valor;
            }
        }

        return suyos;
    }

    internal List<CaracteristicaArticulo> ValoresDe(Guid articulo) => Valores.TryGetValue(articulo, out var suyos) ? suyos : Valores[articulo] = [];
}

/// <summary>
/// Las características de un artículo: las que le tocan por su familia, las que tiene además y las que distinguen a sus
/// variantes, cada una con su valor de hoy y los anteriores.
/// </summary>
public sealed class CaracteristicasDeArticulo
{
    private const int MaximoHistorico = 200;

    private readonly IRepositorioProductos _productos;
    private readonly IRepositorioCaracteristicas _caracteristicas;
    private readonly IRepositorioFamilias _familias;
    private readonly IUnidadDeTrabajoCatalogo _unidad;
    private readonly IReloj _reloj;

    public CaracteristicasDeArticulo(IRepositorioProductos productos, IRepositorioCaracteristicas caracteristicas, IRepositorioFamilias familias,
        IUnidadDeTrabajoCatalogo unidad, IReloj reloj)
    {
        _productos = productos;
        _caracteristicas = caracteristicas;
        _familias = familias;
        _unidad = unidad;
        _reloj = reloj;
    }

    public async Task<Resultado<IReadOnlyList<CaracteristicaArticuloDto>>> ObtenerAsync(Guid productoId, CancellationToken ct = default)
    {
        var contexto = await CargarAsync(productoId, ct).ConfigureAwait(false);
        return contexto.EsFallo ? Resultado.Fallo<IReadOnlyList<CaracteristicaArticuloDto>>(contexto.Error) : Vista(contexto.Valor);
    }

    public async Task<Resultado<IReadOnlyList<CaracteristicaArticuloDto>>> GuardarAsync(Guid productoId, DatosCaracteristicasArticulo datos, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(datos);
        var cargado = await CargarAsync(productoId, ct).ConfigureAwait(false);
        if (cargado.EsFallo)
        {
            return Resultado.Fallo<IReadOnlyList<CaracteristicaArticuloDto>>(cargado.Error);
        }

        var contexto = cargado.Valor;
        var hoy = ReglasCaracteristica.Hoy(_reloj);
        var desde = datos.Desde ?? hoy;
        foreach (var pedido in datos.Valores ?? [])
        {
            var c = contexto.Editable(pedido.CaracteristicaId);
            if (c.EsFallo)
            {
                return Resultado.Fallo<IReadOnlyList<CaracteristicaArticuloDto>>(c.Error);
            }

            ValorCaracteristica? nuevo = null;
            if (!string.IsNullOrWhiteSpace(pedido.Valor))
            {
                var leido = LeerValor(c.Valor, pedido.Valor);
                if (leido.EsFallo)
                {
                    return Resultado.Fallo<IReadOnlyList<CaracteristicaArticuloDto>>(leido.Error);
                }

                nuevo = leido.Valor;
            }

            Poner(contexto, c.Valor.Id, desde, nuevo);
        }

        if (Falta(contexto, desde > hoy ? desde : hoy) is { } falta)
        {
            return Resultado.Fallo<IReadOnlyList<CaracteristicaArticuloDto>>(Error.Validacion("caracteristica.obligatoria",
                $"Falta «{falta.Nombre}»: es obligatoria en su familia."));
        }

        await _unidad.GuardarCambiosAsync(ct).ConfigureAwait(false);
        return Vista(contexto);
    }

    /// <summary>Corrige el histórico de una característica: los valores dados sustituyen a los que tiene.</summary>
    public async Task<Resultado<IReadOnlyList<CaracteristicaArticuloDto>>> GuardarHistoricoAsync(Guid productoId, Guid caracteristicaId, DatosHistoricoCaracteristica datos,
        CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(datos);
        var cargado = await CargarAsync(productoId, ct).ConfigureAwait(false);
        if (cargado.EsFallo)
        {
            return Resultado.Fallo<IReadOnlyList<CaracteristicaArticuloDto>>(cargado.Error);
        }

        var contexto = cargado.Valor;
        var c = contexto.Editable(caracteristicaId);
        if (c.EsFallo)
        {
            return Resultado.Fallo<IReadOnlyList<CaracteristicaArticuloDto>>(c.Error);
        }

        var valores = (datos.Valores ?? []).OrderBy(v => v.Desde).ToList();
        if (valores.Count > MaximoHistorico)
        {
            return Resultado.Fallo<IReadOnlyList<CaracteristicaArticuloDto>>(Error.Validacion("caracteristica.historico_largo", $"El histórico admite {MaximoHistorico} valores."));
        }

        if (valores.Zip(valores.Skip(1)).FirstOrDefault(p => p.First.Desde == p.Second.Desde) is { First: { } repetido })
        {
            return Resultado.Fallo<IReadOnlyList<CaracteristicaArticuloDto>>(Error.Validacion("caracteristica.fecha_repetida",
                $"Dos valores desde el {repetido.Desde:dd/MM/yyyy}: elimina uno."));
        }

        var leidos = new List<(DateOnly Desde, ValorCaracteristica? Valor)>();
        foreach (var v in valores)
        {
            if (string.IsNullOrWhiteSpace(v.Valor))
            {
                leidos.Add((v.Desde, null));
                continue;
            }

            var leido = LeerValor(c.Valor, v.Valor);
            if (leido.EsFallo)
            {
                return Resultado.Fallo<IReadOnlyList<CaracteristicaArticuloDto>>(leido.Error);
            }

            leidos.Add((v.Desde, leido.Valor));
        }

        foreach (var sobra in contexto.De(caracteristicaId).Where(v => !leidos.Exists(l => l.Desde == v.Desde)).ToList())
        {
            contexto.Valores.Remove(sobra);
            _caracteristicas.QuitarValor(sobra);
        }

        foreach (var (desde, valor) in leidos)
        {
            PonerEn(contexto, caracteristicaId, desde, valor);
        }

        if (Falta(contexto, ReglasCaracteristica.Hoy(_reloj)) is { } falta && falta.Id == caracteristicaId)
        {
            return Resultado.Fallo<IReadOnlyList<CaracteristicaArticuloDto>>(Error.Validacion("caracteristica.obligatoria",
                $"«{falta.Nombre}» es obligatoria en su familia: indica un valor vigente hoy."));
        }

        await _unidad.GuardarCambiosAsync(ct).ConfigureAwait(false);
        return Vista(contexto);
    }

    /// <summary>Las de muchos artículos, para leerlas o cambiarlas sin ir de uno en uno.</summary>
    /// <param name="articulos">Todos los del grupo: de las plantillas hacen falta sus variantes.</param>
    public async Task<CaracteristicasDeMuchos> DeMuchosAsync(Guid grupoId, IReadOnlyCollection<ProductoDto> articulos, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(articulos);
        var ejes = articulos.Where(a => a.ProductoPadreId is not null).SelectMany(a => (a.Atributos ?? []).Where(x => x.CaracteristicaId is not null).Select(x => (Plantilla: a.ProductoPadreId!.Value, Eje: x.CaracteristicaId!.Value)))
            .GroupBy(x => x.Plantilla).ToDictionary(g => g.Key, g => g.Select(x => x.Eje).ToHashSet());
        return new CaracteristicasDeMuchos((await _caracteristicas.ListarAsync(grupoId, ct).ConfigureAwait(false)).ToDictionary(c => c.Id),
            (await _familias.ListarTodasAsync(grupoId, ct).ConfigureAwait(false)).ToDictionary(f => f.Id), ejes,
            (await _caracteristicas.TodosLosValoresAsync(ct).ConfigureAwait(false)).GroupBy(v => v.ProductoId).ToDictionary(g => g.Key, g => g.ToList()), ReglasCaracteristica.Hoy(_reloj));
    }

    /// <summary>Pone a un artículo esos valores desde hoy, sin guardar. Null quita el que tenga, si su familia no lo exige.</summary>
    public Resultado Poner(CaracteristicasDeMuchos todas, Producto producto, IReadOnlyDictionary<Guid, string?> valores)
    {
        ArgumentNullException.ThrowIfNull(todas);
        ArgumentNullException.ThrowIfNull(producto);
        ArgumentNullException.ThrowIfNull(valores);
        var familia = producto.FamiliaId is { } id ? todas.Familias.GetValueOrDefault(id) : null;
        var contexto = new Contexto(producto, todas.PorId, ArbolFamilias.Caracteristicas(familia, todas.Familias), todas.Ejes.GetValueOrDefault(producto.Id) ?? [], todas.ValoresDe(producto.Id));
        foreach (var (caracteristicaId, texto) in valores)
        {
            var c = contexto.Editable(caracteristicaId);
            var leido = c.EsFallo || string.IsNullOrWhiteSpace(texto) ? null : LeerValor(c.Valor, texto);
            if (c.EsFallo || leido is { EsFallo: true })
            {
                return Resultado.Fallo(c.EsFallo ? c.Error : leido!.Error);
            }

            Poner(contexto, caracteristicaId, todas.Hoy, leido?.Valor);
        }

        return Faltan(contexto, todas.Hoy).FirstOrDefault(c => valores.ContainsKey(c.Id)) is { } falta
            ? Resultado.Fallo(Error.Validacion("caracteristica.obligatoria", $"«{falta.Nombre}» es obligatoria en su familia."))
            : Resultado.Ok();
    }

    private Resultado<ValorCaracteristica> LeerValor(Caracteristica c, string texto)
    {
        var leido = c.Leer(texto);
        if (leido.EsCorrecto)
        {
            c.AnadirValor(leido.Valor.Valor, _reloj);
        }

        return leido;
    }

    /// <summary>Pone el valor desde un día si no es el que ya valía entonces.</summary>
    private void Poner(Contexto contexto, Guid caracteristicaId, DateOnly desde, ValorCaracteristica? nuevo)
    {
        if (contexto.Vigente(caracteristicaId, desde)?.Valor == nuevo?.Valor)
        {
            return;
        }

        // Quitar el valor de hoy que se puso hoy, sin otro antes, es como no haberlo puesto.
        var deEseDia = contexto.De(caracteristicaId).FirstOrDefault(v => v.Desde == desde);
        if (nuevo is null && deEseDia is not null && !contexto.De(caracteristicaId).Any(v => v.Desde < desde))
        {
            contexto.Valores.Remove(deEseDia);
            _caracteristicas.QuitarValor(deEseDia);
            return;
        }

        PonerEn(contexto, caracteristicaId, desde, nuevo);
    }

    private void PonerEn(Contexto contexto, Guid caracteristicaId, DateOnly desde, ValorCaracteristica? valor)
    {
        if (contexto.De(caracteristicaId).FirstOrDefault(v => v.Desde == desde) is { } deEseDia)
        {
            deEseDia.Cambiar(valor);
            return;
        }

        var fila = new CaracteristicaArticulo(contexto.Producto.GrupoId, contexto.Producto.Id, caracteristicaId, desde, valor, _reloj.AhoraUtc);
        contexto.Valores.Add(fila);
        _caracteristicas.AgregarValor(fila);
    }

    private static Caracteristica? Falta(Contexto contexto, DateOnly dia) => Faltan(contexto, dia).FirstOrDefault();

    private static IEnumerable<Caracteristica> Faltan(Contexto contexto, DateOnly dia) =>
        contexto.DeFamilia.Where(f => f.Obligatoria && !contexto.Ejes.Contains(f.CaracteristicaId) && !contexto.EsAtributo(f.CaracteristicaId))
            .Select(f => contexto.PorId.GetValueOrDefault(f.CaracteristicaId)).OfType<Caracteristica>()
            .Where(c => c.Activa && contexto.Vigente(c.Id, dia)?.Valor is null);

    private Resultado<IReadOnlyList<CaracteristicaArticuloDto>> Vista(Contexto x)
    {
        var hoy = ReglasCaracteristica.Hoy(_reloj);
        var lista = new List<CaracteristicaArticuloDto>();

        // Lo que distingue a la variante, lo que lleva su familia en su orden, lo que tiene además y lo que distingue a sus variantes.
        foreach (var a in x.Producto.AtributosEnOrden)
        {
            lista.Add(new CaracteristicaArticuloDto(a.CaracteristicaId ?? Guid.Empty, a.Nombre, OrigenCaracteristica.Variante, null, false, a.Valor, a.Valor, null, []));
        }

        var puestas = x.Producto.Atributos.Select(a => a.CaracteristicaId).OfType<Guid>().ToHashSet();
        foreach (var f in x.DeFamilia)
        {
            if (x.PorId.GetValueOrDefault(f.CaracteristicaId) is { } c && (c.Activa || x.De(c.Id).Any()) && !x.Ejes.Contains(c.Id) && puestas.Add(c.Id))
            {
                lista.Add(Fila(x, c, OrigenCaracteristica.Familia, f.FamiliaId, f.Obligatoria && c.Activa, hoy));
            }
        }

        foreach (var c in x.Valores.Select(v => v.CaracteristicaId).Distinct().Select(id => x.PorId.GetValueOrDefault(id)).OfType<Caracteristica>()
            .Where(c => !x.Ejes.Contains(c.Id)).OrderBy(c => c.Nombre, StringComparer.OrdinalIgnoreCase).Where(c => puestas.Add(c.Id)))
        {
            lista.Add(Fila(x, c, OrigenCaracteristica.Articulo, null, false, hoy));
        }

        lista.AddRange(x.Ejes.Select(id => x.PorId.GetValueOrDefault(id)).OfType<Caracteristica>().OrderBy(c => c.Nombre, StringComparer.OrdinalIgnoreCase)
            .Select(c => new CaracteristicaArticuloDto(c.Id, c.Nombre, OrigenCaracteristica.Plantilla, null, false, null, null, null, [])));
        return Resultado.Ok<IReadOnlyList<CaracteristicaArticuloDto>>(lista);
    }

    private static CaracteristicaArticuloDto Fila(Contexto x, Caracteristica c, OrigenCaracteristica origen, Guid? familiaId, bool obligatoria, DateOnly hoy)
    {
        var vigente = x.Vigente(c.Id, hoy);
        return new CaracteristicaArticuloDto(c.Id, c.Nombre, origen, familiaId, obligatoria, vigente?.Valor, vigente?.Valor is { } v ? c.Texto(v) : null,
            vigente?.Valor is null ? null : vigente.Desde,
            x.De(c.Id).OrderByDescending(h => h.Desde).Select(h => new ValorFechadoDto(h.Desde, h.Valor, h.Valor is null ? null : c.Texto(h.Valor))).ToList());
    }

    private async Task<Resultado<Contexto>> CargarAsync(Guid productoId, CancellationToken ct)
    {
        var producto = await _productos.ObtenerPorIdAsync(productoId, ct).ConfigureAwait(false);
        if (producto is null)
        {
            return Resultado.Fallo<Contexto>(Error.NoEncontrado("producto.no_encontrado", "El artículo no existe."));
        }

        var porId = (await _caracteristicas.ListarAsync(producto.GrupoId, ct).ConfigureAwait(false)).ToDictionary(c => c.Id);
        var familias = (await _familias.ListarTodasAsync(producto.GrupoId, ct).ConfigureAwait(false)).ToDictionary(f => f.Id);
        var familia = producto.FamiliaId is { } id ? familias.GetValueOrDefault(id) : null;
        var ejes = producto.EsPlantilla
            ? (await _productos.VariantesDeAsync(productoId, ct).ConfigureAwait(false)).SelectMany(v => v.Atributos).Select(a => a.CaracteristicaId).OfType<Guid>().ToHashSet()
            : [];
        return Resultado.Ok(new Contexto(producto, porId, ArbolFamilias.Caracteristicas(familia, familias), ejes,
            (await _caracteristicas.ValoresDeArticuloAsync(productoId, ct).ConfigureAwait(false)).ToList()));
    }

    /// <param name="DeFamilia">Las que le ponen su familia y las de más arriba.</param>
    /// <param name="Ejes">Las que distinguen a sus variantes, si es una plantilla.</param>
    private sealed record Contexto(Producto Producto, IReadOnlyDictionary<Guid, Caracteristica> PorId, IReadOnlyList<CaracteristicaHeredadaDto> DeFamilia,
        HashSet<Guid> Ejes, List<CaracteristicaArticulo> Valores)
    {
        public IEnumerable<CaracteristicaArticulo> De(Guid caracteristicaId) => Valores.Where(v => v.CaracteristicaId == caracteristicaId);

        public CaracteristicaArticulo? Vigente(Guid caracteristicaId, DateOnly dia) => De(caracteristicaId).Where(v => v.Desde <= dia).MaxBy(v => v.Desde);

        public bool EsAtributo(Guid caracteristicaId) => Producto.Atributos.Any(a => a.CaracteristicaId == caracteristicaId);

        /// <summary>La característica si se le puede dar valor en este artículo.</summary>
        public Resultado<Caracteristica> Editable(Guid caracteristicaId)
        {
            if (PorId.GetValueOrDefault(caracteristicaId) is not { } c)
            {
                return Resultado.Fallo<Caracteristica>(ReglasCaracteristica.NoEncontrada);
            }

            return EsAtributo(c.Id) ? Resultado.Fallo<Caracteristica>(Error.Validacion("caracteristica.de_variante", $"«{c.Nombre}» es la característica diferenciadora de esta variante: no se modifica aquí."))
                : Ejes.Contains(c.Id) ? Resultado.Fallo<Caracteristica>(Error.Validacion("caracteristica.de_variantes", $"«{c.Nombre}» la tiene cada variante: no se pone en el artículo."))
                : !c.Activa && !De(c.Id).Any() ? Resultado.Fallo<Caracteristica>(Error.Validacion("caracteristica.de_baja", $"La característica «{c.Nombre}» está de baja: reactívala para usarla."))
                : Resultado.Ok(c);
        }
    }
}
