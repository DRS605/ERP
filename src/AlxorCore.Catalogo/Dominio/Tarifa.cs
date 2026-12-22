using AlxorCore.Nucleo.Dominio;
using AlxorCore.Nucleo.Resultados;
using AlxorCore.Nucleo.Tiempo;

namespace AlxorCore.Catalogo.Dominio;

/// <summary>Los datos de una tarifa, sin sus precios.</summary>
/// <param name="EsDefecto">Es la de los clientes que no tienen otra.</param>
/// <param name="Divisa">Divisa de sus precios (ISO 4217). Null = euro.</param>
/// <param name="PreciosConIva">Sus precios llevan el IVA dentro.</param>
/// <param name="PermiteCambiarPrecio">En los documentos se puede poner otro precio.</param>
/// <param name="EmpresaId">La única empresa del grupo que la usa. Null = todas.</param>
public sealed record FichaTarifa(string? Nombre, string? Codigo = null, bool EsDefecto = false, DateOnly? FechaInicio = null, DateOnly? FechaFin = null, string? Descripcion = null,
    string? Divisa = null, bool PreciosConIva = false, bool PermiteCambiarPrecio = true, Guid? EmpresaId = null);

/// <summary>Los precios especiales de quién son: de un cliente o de un tipo de cliente. Se rellena uno de los dos.</summary>
public readonly record struct DuenoPrecios(Guid? ClienteId, Guid? TipoClienteId)
{
    public static DuenoPrecios Cliente(Guid id) => new(id, null);

    public static DuenoPrecios Tipo(Guid id) => new(null, id);

    public bool EsValido => ClienteId is { } c ? c != Guid.Empty && TipoClienteId is null : TipoClienteId is { } t && t != Guid.Empty;
}

/// <summary>Cómo son los precios especiales de un cliente o de un tipo de cliente.</summary>
/// <param name="FechaInicio">Primer día del acuerdo. Null = desde siempre.</param>
/// <param name="FechaFin">Último día. Null = sin fin.</param>
/// <param name="Notas">Lo pactado: con quién, referencia del contrato…</param>
/// <param name="SumaDescuentos">Su descuento se suma al que ya tenga la tarifa del cliente. Si no, lo sustituye.</param>
public sealed record FichaPreciosEspeciales(DateOnly? FechaInicio = null, DateOnly? FechaFin = null, string? Notas = null, string? Divisa = null, bool PreciosConIva = false, bool PermiteCambiarPrecio = true,
    bool SumaDescuentos = true);

/// <summary>
/// Tarifa de venta del grupo: los precios y descuentos (<see cref="LineaPrecioVenta"/>) que se aplican a los clientes que la
/// tienen asignada o, si es la de por defecto, a los que no tienen otra. Puede valer solo unas fechas y ser de una sola empresa.
/// Los precios especiales de un cliente o de un tipo de cliente son una tarifa que solo es suya: van por delante de la que tenga
/// asignada y lo que en ellos es un descuento, un recargo o un importe se aplica sobre el precio de esa tarifa.
/// </summary>
public sealed class Tarifa : RaizAgregadoGrupo<Guid>
{
    public const int LongitudMaximaNombre = 100;
    public const int LongitudMaximaCodigo = 20;
    public const int LongitudMaximaDescripcion = 1000;

    private const string NombreDeCliente = "Precio especial del cliente";
    private const string NombreDeTipo = "Precio especial de su tipo de cliente";

    private Tarifa(Guid id)
        : base(id, Guid.Empty)
    {
        Nombre = null!;
    }

    private Tarifa(Guid id, Guid grupoId, DateTimeOffset ahora)
        : base(id, grupoId)
    {
        Nombre = null!;
        CreadoEn = ahora;
    }

    public string Nombre { get; private set; }

    /// <summary>Código corto opcional (p. ej. «PVP», «MAYORISTA»). Único entre las que ve la empresa.</summary>
    public string? Codigo { get; private set; }

    /// <summary>Para qué es y cómo se calculan sus precios.</summary>
    public string? Descripcion { get; private set; }

    /// <summary>Se aplica a los clientes que no tienen otra. Hay una por empresa y otra para todo el grupo.</summary>
    public bool EsDefecto { get; private set; }

    /// <summary>Primer día en que vale. Null = desde siempre.</summary>
    public DateOnly? FechaInicio { get; private set; }

    /// <summary>Último día en que vale. Null = sin fin.</summary>
    public DateOnly? FechaFin { get; private set; }

    /// <summary>Divisa de sus precios (ISO 4217).</summary>
    public string Divisa { get; private set; } = "EUR";

    /// <summary>Sus precios llevan el IVA dentro.</summary>
    public bool PreciosConIva { get; private set; }

    /// <summary>Quien hace el documento puede poner otro precio. Sin marcar, vale el de la tarifa.</summary>
    public bool PermiteCambiarPrecio { get; private set; } = true;

    /// <summary>La única empresa del grupo que la usa. Null = todas.</summary>
    public Guid? EmpresaId { get; private set; }

    /// <summary>El cliente de quien son estos precios especiales. Null = no son de un cliente.</summary>
    public Guid? ClienteId { get; private set; }

    /// <summary>El tipo de cliente de quien son estos precios especiales. Null = no son de un tipo.</summary>
    public Guid? TipoClienteId { get; private set; }

    /// <summary>En los precios especiales: su descuento se suma al de la tarifa del cliente. Si no, lo sustituye.</summary>
    public bool SumaDescuentos { get; private set; } = true;

    /// <summary>Son los precios especiales de un cliente o de un tipo de cliente, no una tarifa que se asigne.</summary>
    public bool EsEspecial => ClienteId is not null || TipoClienteId is not null;

    public bool Activa { get; private set; } = true;

    public DateTimeOffset CreadoEn { get; private set; }

    public DateTimeOffset ActualizadoEn { get; private set; }

    public bool LaUsa(Guid? empresaId) => EmpresaId is null || EmpresaId == empresaId;

    /// <summary>Está activa y vale ese día.</summary>
    public bool EstaVigente(DateOnly fecha) =>
        Activa
        && (FechaInicio is null || fecha >= FechaInicio.Value)
        && (FechaFin is null || fecha <= FechaFin.Value);

    public static Resultado<Tarifa> Crear(Guid grupoId, FichaTarifa ficha, IReloj reloj)
    {
        ArgumentNullException.ThrowIfNull(reloj);
        var nueva = new Tarifa(Guid.NewGuid(), grupoId, reloj.AhoraUtc);
        var r = nueva.Actualizar(ficha, activa: true, reloj);
        return r.EsFallo ? Resultado.Fallo<Tarifa>(r.Error) : Resultado.Ok(nueva);
    }

    /// <summary>Los precios especiales de un cliente o de un tipo de cliente, en todas las empresas del grupo o en una.</summary>
    public static Resultado<Tarifa> Especial(Guid grupoId, DuenoPrecios dueno, Guid? empresaId, FichaPreciosEspeciales ficha, IReloj reloj)
    {
        ArgumentNullException.ThrowIfNull(reloj);
        if (!dueno.EsValido)
        {
            return Resultado.Fallo<Tarifa>(Error.Validacion("precios_especiales.sin_dueno", "Los precios especiales son de un cliente o de un tipo de cliente."));
        }

        var nueva = new Tarifa(Guid.NewGuid(), grupoId, reloj.AhoraUtc) { ClienteId = dueno.ClienteId, TipoClienteId = dueno.TipoClienteId, EmpresaId = empresaId };
        var r = nueva.ActualizarEspecial(ficha, reloj);
        return r.EsFallo ? Resultado.Fallo<Tarifa>(r.Error) : Resultado.Ok(nueva);
    }

    /// <summary>Cambia las fechas, las notas, la divisa y las reglas de unos precios especiales.</summary>
    public Resultado ActualizarEspecial(FichaPreciosEspeciales ficha, IReloj reloj)
    {
        ArgumentNullException.ThrowIfNull(ficha);
        if (!EsEspecial)
        {
            return Resultado.Fallo(Error.Validacion("precios_especiales.es_tarifa", "Esos precios son de una tarifa, no de un cliente."));
        }

        var r = Actualizar(new FichaTarifa(ClienteId is not null ? NombreDeCliente : NombreDeTipo, null, false, ficha.FechaInicio, ficha.FechaFin, ficha.Notas, ficha.Divisa, ficha.PreciosConIva,
            ficha.PermiteCambiarPrecio, EmpresaId), activa: true, reloj);
        if (r.EsCorrecto)
        {
            SumaDescuentos = ficha.SumaDescuentos;
        }

        return r;
    }

    public Resultado Actualizar(FichaTarifa ficha, bool activa, IReloj reloj)
    {
        ArgumentNullException.ThrowIfNull(ficha);
        ArgumentNullException.ThrowIfNull(reloj);
        var nombre = Limpio(ficha.Nombre);
        var codigo = Limpio(ficha.Codigo)?.ToUpperInvariant();
        var descripcion = Limpio(ficha.Descripcion);
        var divisa = Limpio(ficha.Divisa)?.ToUpperInvariant() ?? "EUR";
        var error = nombre is null ? Error.Validacion("tarifa.nombre_vacio", "La tarifa necesita un nombre.")
            : nombre.Length > LongitudMaximaNombre ? Error.Validacion("tarifa.nombre_largo", $"El nombre de la tarifa no puede tener más de {LongitudMaximaNombre} caracteres.")
            : codigo?.Length > LongitudMaximaCodigo ? Error.Validacion("tarifa.codigo_largo", $"El código de la tarifa no puede tener más de {LongitudMaximaCodigo} caracteres.")
            : descripcion?.Length > LongitudMaximaDescripcion ? Error.Validacion("tarifa.descripcion_larga", $"La descripción no puede tener más de {LongitudMaximaDescripcion} caracteres.")
            : ficha.FechaFin < ficha.FechaInicio ? Error.Validacion("tarifa.vigencia_invalida", "La fecha de fin no puede ser anterior a la de inicio.")
            : divisa.Length != 3 || !divisa.All(char.IsAsciiLetterUpper) ? Error.Validacion("tarifa.divisa_no_valida", $"«{divisa}» no es el código de una divisa.")
            : null;
        if (error is not null)
        {
            return Resultado.Fallo(error);
        }

        Nombre = nombre!;
        Codigo = codigo;
        Descripcion = descripcion;
        EsDefecto = ficha.EsDefecto;
        FechaInicio = ficha.FechaInicio;
        FechaFin = ficha.FechaFin;
        Divisa = divisa;
        PreciosConIva = ficha.PreciosConIva;
        PermiteCambiarPrecio = ficha.PermiteCambiarPrecio;
        EmpresaId = ficha.EmpresaId is { } e && e != Guid.Empty ? e : null;
        Activa = activa;
        ActualizadoEn = reloj.AhoraUtc;
        return Resultado.Ok();
    }

    /// <summary>Deja de ser la de por defecto, porque ahora lo es otra.</summary>
    public void DejarDeSerDefecto(IReloj reloj)
    {
        ArgumentNullException.ThrowIfNull(reloj);
        EsDefecto = false;
        ActualizadoEn = reloj.AhoraUtc;
    }

    private static string? Limpio(string? texto) => string.IsNullOrWhiteSpace(texto) ? null : texto.Trim();
}
