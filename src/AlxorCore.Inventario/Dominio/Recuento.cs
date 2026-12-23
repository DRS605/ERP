using AlxorCore.Nucleo.Comun;
using AlxorCore.Nucleo.Dominio;
using AlxorCore.Nucleo.Resultados;
using AlxorCore.Nucleo.Tiempo;

namespace AlxorCore.Inventario.Dominio;

/// <summary>Por dónde va un recuento.</summary>
public enum EstadoRecuento
{
    /// <summary>Se está contando.</summary>
    Abierto = 1,

    /// <summary>Regularizado: las diferencias ya se han llevado al stock.</summary>
    Aplicado = 2,

    /// <summary>Descartado sin tocar nada.</summary>
    Anulado = 3,

    /// <summary>Ya está contado: se miran las diferencias antes de regularizar. Se puede volver a contar.</summary>
    Contado = 4,
}

/// <summary>Una línea de un recuento: un artículo en una ubicación y un lote, lo que decía el programa y lo que se ha contado.</summary>
public sealed class LineaRecuento : EntidadBase<Guid>
{
    public const int LongitudMaximaObservaciones = 200;

    private LineaRecuento(Guid id) : base(id) { }

    internal LineaRecuento(Guid recuentoId, int orden, Recuento.ExistenciaTeorica e, bool anadida = false, DateOnly? caducidad = null)
        : base(Guid.NewGuid())
    {
        RecuentoId = recuentoId;
        Orden = orden;
        ProductoId = e.ProductoId;
        UbicacionId = e.UbicacionId;
        Lote = string.IsNullOrWhiteSpace(e.Lote) ? null : e.Lote.Trim();
        StockTeorico = Redondear(e.StockTeorico);
        Anadida = anadida;
        Caducidad = caducidad;
    }

    public Guid RecuentoId { get; private set; }

    /// <summary>Puesto de la línea en la hoja de recuento (1, 2, 3…).</summary>
    public int Orden { get; private set; }

    public Guid ProductoId { get; private set; }

    public Guid? UbicacionId { get; private set; }

    public string? Lote { get; private set; }

    /// <summary>De un lote que ha aparecido y no tenía ficha, cuándo caduca.</summary>
    public DateOnly? Caducidad { get; private set; }

    /// <summary>Lo que decía el programa: al abrir el recuento o, si el almacén seguía en marcha, al anotar lo contado.</summary>
    public decimal StockTeorico { get; private set; }

    /// <summary>Lo contado. Null mientras no se ha contado.</summary>
    public decimal? CantidadContada { get; private set; }

    /// <summary>Lo que se contó la vez anterior, si se ha mandado contar otra vez.</summary>
    public decimal? ConteoAnterior { get; private set; }

    /// <summary>No estaba en la hoja: ha aparecido al contar.</summary>
    public bool Anadida { get; private set; }

    public Guid? ContadoPor { get; private set; }

    public DateTimeOffset? ContadoEn { get; private set; }

    public string? Observaciones { get; private set; }

    /// <summary>Lo que valía cada unidad al regularizar.</summary>
    public decimal? CosteUnitario { get; private set; }

    public bool Contada => CantidadContada.HasValue;

    /// <summary>Contado − teórico (0 si aún no se ha contado).</summary>
    public decimal Diferencia => CantidadContada is { } c ? Redondear(c - StockTeorico) : 0m;

    internal void Contar(decimal? cantidad, string? observaciones, decimal? stockAhora, Guid? usuarioId, DateTimeOffset ahora)
    {
        Observaciones = string.IsNullOrWhiteSpace(observaciones) ? null : observaciones.Trim();
        var nueva = cantidad is { } c ? Redondear(c) : (decimal?)null;
        if (nueva == CantidadContada)
        {
            return;
        }

        CantidadContada = nueva;
        ContadoPor = nueva is null ? null : usuarioId;
        ContadoEn = nueva is null ? null : ahora;
        if (nueva is not null && stockAhora is { } hay)
        {
            StockTeorico = Redondear(hay);
        }
    }

    internal void VolverAContar()
    {
        ConteoAnterior = CantidadContada ?? ConteoAnterior;
        CantidadContada = null;
        ContadoPor = null;
        ContadoEn = null;
    }

    internal void Valorar(decimal? coste) => CosteUnitario = coste is { } c ? Redondeo.Precio(c) : null;

    private static decimal Redondear(decimal n) => Math.Round(n, 3, MidpointRounding.AwayFromZero);
}

/// <summary>Cómo se abre un recuento.</summary>
/// <param name="Fecha">De qué día es la foto. Si ya ha pasado, lo que había al acabar ese día.</param>
/// <param name="Alcance">Qué se cuenta, escrito: «Familia Bebidas · De la A-01 a la A-20». Null = todo el almacén.</param>
/// <param name="Ciego">Quien cuenta no ve lo que dice el programa ni las diferencias hasta que se da por contado.</param>
/// <param name="AlmacenEnMarcha">Mientras se cuenta entra y sale mercancía: cada línea se compara con lo que hay al anotarla, y no con la foto.</param>
public sealed record DatosRecuento(Guid AlmacenId, DateOnly Fecha, string? Descripcion = null, string? Alcance = null, bool Ciego = false, bool AlmacenEnMarcha = false);

/// <summary>Lo que se anota de una línea.</summary>
/// <param name="Cantidad">Null = quitar lo anotado.</param>
/// <param name="StockAhora">Con el almacén en marcha, lo que hay en este momento.</param>
public sealed record ConteoRecuento(Guid LineaId, decimal? Cantidad, string? Observaciones = null, decimal? StockAhora = null);

/// <summary>
/// Un recuento de inventario: la foto de lo que dice el programa que hay en un almacén (o en una parte), sobre la que se anota lo que se cuenta.
/// Al regularizarlo, la diferencia (contado − foto) se suma a lo que haya en ese momento, así que lo que se ha movido después no se pierde.
/// </summary>
public sealed class Recuento : RaizAgregadoEmpresa<Guid>
{
    public const int MaximoLineas = 10_000;
    public const int LongitudMaximaDescripcion = 200;
    public const int LongitudMaximaAlcance = 300;

    private readonly List<LineaRecuento> _lineas = [];

    private Recuento(Guid id) : base(id, Guid.Empty) => NumeroCompleto = null!;

    private Recuento(Guid id, Guid empresaId, DatosRecuento d, int numero, Guid? usuarioId, DateTimeOffset ahora)
        : base(id, empresaId)
    {
        Ejercicio = d.Fecha.Year;
        Numero = numero;
        NumeroCompleto = Numeracion(d.Fecha.Year, numero);
        AlmacenId = d.AlmacenId;
        Descripcion = Limpio(d.Descripcion);
        Alcance = Limpio(d.Alcance) is { } a ? a.Length > LongitudMaximaAlcance ? a[..LongitudMaximaAlcance] : a : null;
        Fecha = d.Fecha;
        Ciego = d.Ciego;
        AlmacenEnMarcha = d.AlmacenEnMarcha;
        Estado = EstadoRecuento.Abierto;
        CreadoPor = usuarioId;
        CreadoEn = ahora;
    }

    public int Ejercicio { get; private set; }

    public int Numero { get; private set; }

    /// <summary>«REC2026/000004».</summary>
    public string NumeroCompleto { get; private set; }

    public Guid AlmacenId { get; private set; }

    public string? Descripcion { get; private set; }

    /// <summary>Qué se cuenta, si no es todo el almacén.</summary>
    public string? Alcance { get; private set; }

    /// <summary>De qué día es la foto.</summary>
    public DateOnly Fecha { get; private set; }

    public bool Ciego { get; private set; }

    public bool AlmacenEnMarcha { get; private set; }

    public EstadoRecuento Estado { get; private set; }

    public Guid? CreadoPor { get; private set; }

    public DateTimeOffset CreadoEn { get; private set; }

    /// <summary>Quién lo regularizó.</summary>
    public Guid? AplicadoPor { get; private set; }

    public DateTimeOffset? AplicadoEn { get; private set; }

    /// <summary>El documento de almacén con lo que se ha corregido. Null si todo cuadraba.</summary>
    public Guid? RegularizacionId { get; private set; }

    /// <summary>Lo que no se contó se dio por perdido.</summary>
    public bool SinContarACero { get; private set; }

    public IReadOnlyList<LineaRecuento> Lineas => _lineas.OrderBy(l => l.Orden).ToList();

    /// <summary>Lo que se cuenta: al abrirlo y al darlo por contado. Lo que queda sin contar no cambia, si no se dice que es cero.</summary>
    public bool EnCurso => Estado is EstadoRecuento.Abierto or EstadoRecuento.Contado;

    /// <summary>Quien cuenta no tiene que saber lo que dice el programa.</summary>
    public bool SinVerTeorico => Ciego && Estado == EstadoRecuento.Abierto;

    /// <summary>Lo que hay de un artículo en un sitio, para abrir el recuento.</summary>
    public readonly record struct ExistenciaTeorica(Guid ProductoId, Guid? UbicacionId, string? Lote, decimal StockTeorico);

    /// <summary>Cómo se escribe el número. La cuenta empieza cada año.</summary>
    public static string Numeracion(int ejercicio, int numero) => string.Create(System.Globalization.CultureInfo.InvariantCulture, $"REC{ejercicio}/{numero:000000}");

    public static Resultado<Recuento> Abrir(Guid empresaId, DatosRecuento d, int numero, IReadOnlyList<ExistenciaTeorica> existencias, Guid? usuarioId, IReloj reloj)
    {
        ArgumentNullException.ThrowIfNull(d);
        ArgumentNullException.ThrowIfNull(reloj);
        ArgumentNullException.ThrowIfNull(existencias);
        var error = d.AlmacenId == Guid.Empty ? Error.Validacion("recuento.almacen_vacio", "Indica el almacén a recontar.")
            : d.Fecha > reloj.Hoy ? Error.Validacion("recuento.fecha_futura", "La fecha no puede ser posterior a hoy.")
            : d.AlmacenEnMarcha && d.Fecha != reloj.Hoy ? Error.Validacion("recuento.en_marcha_pasado", "Con el almacén en marcha se compara con lo que hay hoy: quita la fecha o esa opción.")
            : d.Descripcion?.Trim().Length > LongitudMaximaDescripcion ? Error.Validacion("recuento.descripcion_larga", $"La descripción no puede pasar de {LongitudMaximaDescripcion} caracteres.")
            : existencias.Count == 0 ? Error.Validacion("recuento.sin_existencias", "No hay existencias que recontar en lo que has elegido.")
            : existencias.Count > MaximoLineas ? Error.Validacion("recuento.demasiadas_lineas", $"Salen {existencias.Count} líneas y caben {MaximoLineas}: cuenta por familias o por ubicaciones.")
            : null;
        if (error is not null)
        {
            return Resultado.Fallo<Recuento>(error);
        }

        var recuento = new Recuento(Guid.NewGuid(), empresaId, d, numero, usuarioId, reloj.AhoraUtc);
        foreach (var e in existencias)
        {
            recuento._lineas.Add(new LineaRecuento(recuento.Id, recuento._lineas.Count + 1, e));
        }

        return Resultado.Ok(recuento);
    }

    /// <summary>Anota lo contado en varias líneas, o ninguna si alguna no vale.</summary>
    public Resultado Contar(IReadOnlyList<ConteoRecuento> conteos, Guid? usuarioId, IReloj reloj)
    {
        ArgumentNullException.ThrowIfNull(conteos);
        ArgumentNullException.ThrowIfNull(reloj);
        if (PorQueNoSeCuenta() is { } cerrado)
        {
            return Resultado.Fallo(cerrado);
        }

        var porId = _lineas.ToDictionary(l => l.Id);
        foreach (var c in conteos)
        {
            var error = !porId.ContainsKey(c.LineaId) ? Error.NoEncontrado("recuento.linea_no_encontrada", "La línea no pertenece al recuento.") : ErrorEn(c.Cantidad, c.Observaciones);
            if (error is not null)
            {
                return Resultado.Fallo(error);
            }
        }

        var ahora = reloj.AhoraUtc;
        foreach (var c in conteos)
        {
            porId[c.LineaId].Contar(c.Cantidad, c.Observaciones, AlmacenEnMarcha ? c.StockAhora : null, usuarioId, ahora);
        }

        return Resultado.Ok();
    }

    /// <summary>Añade algo que ha aparecido al contar y no estaba en la hoja.</summary>
    /// <param name="caducidad">De un lote sin ficha, cuándo caduca.</param>
    public Resultado<LineaRecuento> Anadir(ExistenciaTeorica e, decimal cantidad, DateOnly? caducidad, string? observaciones, Guid? usuarioId, IReloj reloj)
    {
        ArgumentNullException.ThrowIfNull(reloj);
        var lote = Limpio(e.Lote);
        var repetida = _lineas.Find(l => l.ProductoId == e.ProductoId && l.UbicacionId == e.UbicacionId && string.Equals(l.Lote, lote, StringComparison.Ordinal));
        var error = PorQueNoSeCuenta() ?? ErrorEn(cantidad, observaciones)
            ?? (e.ProductoId == Guid.Empty ? Error.Validacion("recuento.sin_articulo", "Elige el artículo.")
                : repetida is not null ? Error.Conflicto("recuento.linea_repetida", $"Ya está en el recuento, en la línea {repetida.Orden}: anota ahí lo que has contado.")
                : _lineas.Count >= MaximoLineas ? Error.Validacion("recuento.demasiadas_lineas", $"Un recuento lleva {MaximoLineas} líneas como mucho.")
                : null);
        if (error is not null)
        {
            return Resultado.Fallo<LineaRecuento>(error);
        }

        var linea = new LineaRecuento(Id, _lineas.Count == 0 ? 1 : _lineas.Max(l => l.Orden) + 1, e, anadida: true, caducidad);
        linea.Contar(cantidad, observaciones, null, usuarioId, reloj.AhoraUtc);
        _lineas.Add(linea);
        return Resultado.Ok(linea);
    }

    /// <summary>Quita una línea que se añadió al contar. Las de la foto no se quitan: se dejan sin contar.</summary>
    public Resultado Quitar(Guid lineaId)
    {
        if (PorQueNoSeCuenta() is { } cerrado)
        {
            return Resultado.Fallo(cerrado);
        }

        if (_lineas.Find(l => l.Id == lineaId) is not { } linea)
        {
            return Resultado.Fallo(Error.NoEncontrado("recuento.linea_no_encontrada", "La línea no pertenece al recuento."));
        }

        if (!linea.Anadida)
        {
            return Resultado.Fallo(Error.Validacion("recuento.linea_de_la_foto", "Esa línea salió al abrir el recuento: si no la vas a contar, déjala en blanco."));
        }

        _lineas.Remove(linea);
        return Resultado.Ok();
    }

    /// <summary>Se ha terminado de contar: toca mirar las diferencias.</summary>
    public Resultado DarPorContado()
    {
        if (PorQueNoSeCuenta() is { } cerrado)
        {
            return Resultado.Fallo(cerrado);
        }

        if (!_lineas.Exists(l => l.Contada))
        {
            return Resultado.Fallo(Error.Validacion("recuento.nada_contado", "Todavía no se ha contado nada."));
        }

        Estado = EstadoRecuento.Contado;
        return Resultado.Ok();
    }

    /// <summary>Vuelve a abrirlo para contar otra vez esas líneas (guarda lo que se contó antes) o, sin ninguna, para seguir contando.</summary>
    public Resultado VolverAContar(IReadOnlyCollection<Guid> lineas)
    {
        ArgumentNullException.ThrowIfNull(lineas);
        if (!EnCurso)
        {
            return Resultado.Fallo(YaCerrado());
        }

        var otraVez = _lineas.Where(l => lineas.Contains(l.Id)).ToList();
        if (otraVez.Count != lineas.Distinct().Count())
        {
            return Resultado.Fallo(Error.NoEncontrado("recuento.linea_no_encontrada", "La línea no pertenece al recuento."));
        }

        otraVez.ForEach(l => l.VolverAContar());
        Estado = EstadoRecuento.Abierto;
        return Resultado.Ok();
    }

    /// <summary>Lo que hay que corregir: las líneas contadas con diferencia y, si se dice que lo que no se ha contado no está, también esas.</summary>
    public Resultado<IReadOnlyList<(LineaRecuento Linea, decimal Diferencia)>> Correcciones(bool sinContarACero)
    {
        if (!EnCurso)
        {
            return Resultado.Fallo<IReadOnlyList<(LineaRecuento, decimal)>>(YaCerrado());
        }

        if (SinVerTeorico)
        {
            return Resultado.Fallo<IReadOnlyList<(LineaRecuento, decimal)>>(Error.Validacion("recuento.sin_revisar", "Es un recuento a ciegas: dalo por contado y mira las diferencias antes de regularizar."));
        }

        return Resultado.Ok<IReadOnlyList<(LineaRecuento, decimal)>>(_lineas.OrderBy(l => l.Orden)
            .Select(l => (l, l.Contada ? l.Diferencia : sinContarACero ? -l.StockTeorico : 0m)).Where(x => x.Item2 != 0m).ToList());
    }

    /// <summary>Lo cierra: las diferencias ya están en el stock.</summary>
    /// <param name="regularizacionId">El documento con lo corregido. Null si todo cuadraba.</param>
    public Resultado Aplicar(Guid? regularizacionId, bool sinContarACero, IReadOnlyDictionary<Guid, decimal> costes, Guid? usuarioId, IReloj reloj)
    {
        ArgumentNullException.ThrowIfNull(costes);
        ArgumentNullException.ThrowIfNull(reloj);
        if (!EnCurso)
        {
            return Resultado.Fallo(YaCerrado());
        }

        var ahora = reloj.AhoraUtc;
        if (sinContarACero)
        {
            foreach (var l in _lineas.Where(l => !l.Contada))
            {
                l.Contar(0m, l.Observaciones, null, usuarioId, ahora);
            }
        }

        _lineas.ForEach(l => l.Valorar(costes.TryGetValue(l.ProductoId, out var coste) ? coste : null));
        SinContarACero = sinContarACero;
        RegularizacionId = regularizacionId;
        AplicadoPor = usuarioId;
        AplicadoEn = ahora;
        Estado = EstadoRecuento.Aplicado;
        return Resultado.Ok();
    }

    /// <summary>Descarta el recuento sin tocar nada.</summary>
    public Resultado Anular()
    {
        if (!EnCurso)
        {
            return Resultado.Fallo(Error.Validacion("recuento.no_abierto", Estado == EstadoRecuento.Aplicado
                ? "Ya está regularizado: para deshacerlo, anula su documento de regularización."
                : "El recuento ya está anulado."));
        }

        Estado = EstadoRecuento.Anulado;
        return Resultado.Ok();
    }

    private Error? PorQueNoSeCuenta() => Estado switch
    {
        EstadoRecuento.Abierto => null,
        EstadoRecuento.Contado => Error.Validacion("recuento.no_abierto", "El recuento está dado por contado: vuelve a abrirlo para cambiar algo."),
        _ => YaCerrado(),
    };

    private Error YaCerrado() => Error.Validacion("recuento.no_abierto", Estado == EstadoRecuento.Aplicado ? "El recuento ya está regularizado." : "El recuento está anulado.");

    private static Error? ErrorEn(decimal? cantidad, string? observaciones) =>
        cantidad < 0m ? Error.Validacion("recuento.cantidad_negativa", "La cantidad contada no puede ser negativa.")
        : cantidad > 99_999_999_999m ? Error.Validacion("recuento.cantidad_grande", "Esa cantidad es demasiado grande.")
        : observaciones?.Trim().Length > LineaRecuento.LongitudMaximaObservaciones
            ? Error.Validacion("recuento.observaciones_largas", $"Las observaciones no pueden pasar de {LineaRecuento.LongitudMaximaObservaciones} caracteres.")
        : null;

    private static string? Limpio(string? texto) => string.IsNullOrWhiteSpace(texto) ? null : texto.Trim();
}
