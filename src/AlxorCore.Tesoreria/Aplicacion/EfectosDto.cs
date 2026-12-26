using AlxorCore.Nucleo.Comun;
using AlxorCore.Tesoreria.Dominio;

namespace AlxorCore.Tesoreria.Aplicacion;

/// <summary>Persistencia de los pagarés, los cheques y las letras.</summary>
public interface IRepositorioEfectos
{
    void Agregar(Efecto efecto);

    Task<Efecto?> ObtenerAsync(Guid empresaId, Guid id, CancellationToken ct = default);

    /// <summary>Unos cuantos, para cambiarlos.</summary>
    Task<IReadOnlyList<Efecto>> VariosAsync(Guid empresaId, IReadOnlyCollection<Guid> ids, CancellationToken ct = default);

    /// <summary>Por orden de vencimiento. Solo para consultar.</summary>
    Task<IReadOnlyList<Efecto>> ListarAsync(Guid empresaId, FiltroEfectos filtro, int maximo, CancellationToken ct = default);

    /// <summary>El que se cobró, se cargó o se devolvió con una operación, para cambiarlo.</summary>
    Task<IReadOnlyList<Efecto>> DeOperacionAsync(Guid empresaId, Guid operacionId, CancellationToken ct = default);

    /// <summary>Si ya hay otro en vigor del mismo tercero con ese número.</summary>
    /// <param name="salvo">Los que no se cuentan.</param>
    Task<bool> RepetidoAsync(Guid empresaId, SentidoMovimiento sentido, ClaseEfecto clase, string numero, Guid? terceroId, string tercero, IReadOnlyCollection<Guid> salvo, CancellationToken ct = default);

    /// <summary>El siguiente correlativo. Los demás esperan a que se guarde.</summary>
    Task<int> SiguienteRegistroAsync(Guid empresaId, SentidoMovimiento sentido, CancellationToken ct = default);
}

/// <param name="Vivos">Solo los que están sin cobrar o sin cargar.</param>
/// <param name="Desde">Por vencimiento.</param>
/// <param name="Texto">En el número, el tercero, la entidad o el documento que cubre.</param>
public sealed record FiltroEfectos(SentidoMovimiento? Sentido = null, EstadoEfecto? Estado = null, bool Vivos = false, DateOnly? Desde = null, DateOnly? Hasta = null, Guid? Cuenta = null, Guid? Tercero = null,
    string? Texto = null);

// ---------------------------------------------------------------------------------------- Comandos

/// <summary>Un vencimiento que se documenta.</summary>
/// <param name="Importe">Null = todo lo que tiene libre. En negativo, un abono que se descuenta.</param>
public sealed record VencimientoDeEfecto(TipoDocumentoTesoreria Tipo, Guid DocumentoId, int Numero = 1, decimal? Importe = null);

/// <summary>Un documento que se recibe o se emite.</summary>
/// <param name="Vencimiento">Null = el del último vencimiento que cubre o, en un cheque, la fecha.</param>
/// <param name="Importe">Null = todo, si solo hay uno.</param>
public sealed record EfectoNuevo(ClaseEfecto Clase = ClaseEfecto.Pagare, string? Numero = null, DateOnly? Vencimiento = null, decimal? Importe = null, bool ALaOrden = true, bool Cruzado = false, string? Entidad = null,
    string? Iban = null);

/// <summary>Registra los efectos con los que un cliente se compromete a pagar, o la empresa a un proveedor.</summary>
/// <param name="Efectos">Uno o varios: la suma de sus importes es la de los vencimientos.</param>
/// <param name="Fecha">La de recepción o emisión. Null = hoy.</param>
/// <param name="CuentaBancariaId">La cuenta de la empresa en la que se ingresarán o se cargarán.</param>
public sealed record RegistrarEfectosComando(SentidoMovimiento Sentido, IReadOnlyList<VencimientoDeEfecto>? Vencimientos, IReadOnlyList<EfectoNuevo>? Efectos, DateOnly? Fecha = null, Guid? CuentaBancariaId = null,
    string? Notas = null);

public sealed record ModificarEfectoComando(string? Numero, DateOnly Fecha, DateOnly Vencimiento, bool ALaOrden = true, bool Cruzado = false, string? Entidad = null, string? Iban = null, Guid? CuentaBancariaId = null,
    string? Notas = null);

/// <param name="Fecha">Null = hoy.</param>
/// <param name="Quitar">Deja de constar como entregado.</param>
public sealed record EntregarEfectoComando(DateOnly? Fecha = null, bool Quitar = false);

/// <summary>El cobro de unos efectos recibidos o el cargo de unos emitidos.</summary>
/// <param name="Fecha">Null = el vencimiento de cada uno o, si es posterior a hoy, hoy.</param>
/// <param name="CuentaBancariaId">Null = la de cada efecto.</param>
public sealed record LiquidarEfectosComando(IReadOnlyList<Guid>? Efectos, DateOnly? Fecha = null, Guid? CuentaBancariaId = null, GastosDelBanco? Gastos = null);

/// <param name="Gastos">Los del banco por devolverlo, con su IVA.</param>
public sealed record EfectoDevuelto(Guid Id, string? Motivo = null, decimal Gastos = 0m);

/// <summary>Los efectos que devuelve el banco en un día.</summary>
/// <param name="Iva">El incluido en los gastos, si los factura la entidad.</param>
/// <param name="Repercutir">Los gastos se reclaman a cada cliente.</param>
public sealed record DevolverEfectosComando(IReadOnlyList<EfectoDevuelto>? Efectos, DateOnly? Fecha = null, decimal Iva = 0m, string? NumeroFactura = null, bool Repercutir = false);

/// <summary>Sustituye unos efectos del mismo tercero por otros con vencimientos nuevos.</summary>
/// <param name="Efectos">Los que se sustituyen.</param>
/// <param name="Nuevos">La suma de sus importes es la de los anteriores más los intereses.</param>
/// <param name="Intereses">Los del aplazamiento, que se añaden a la deuda.</param>
public sealed record RenovarEfectosComando(IReadOnlyList<Guid>? Efectos, IReadOnlyList<EfectoNuevo>? Nuevos, decimal Intereses = 0m, DateOnly? Fecha = null, string? Notas = null);

public sealed record AnularEfectoComando(string? Motivo = null);

// -------------------------------------------------------------------------------------------- DTO

public sealed record PartidaEfectoDto(Guid Id, TipoDocumentoTesoreria Tipo, Guid DocumentoId, int Numero, string Documento, string Descripcion, decimal Importe);

public sealed record OperacionDeEfecto(Guid Id, string? Numero);

/// <summary>Un pagaré, un cheque o una letra.</summary>
/// <param name="Nombre">«Pagaré nº 8200123».</param>
/// <param name="Situacion">El estado escrito: «En cartera», «Vencido», «Cobrado»…</param>
/// <param name="DiasVencido">Los que lleva vencido sin cobrarse o cargarse.</param>
public sealed record EfectoDto(Guid Id, SentidoMovimiento Sentido, ClaseEfecto Clase, int Registro, string Numero, string Nombre, Guid? TerceroId, string Tercero, decimal Importe, DateOnly Fecha, DateOnly Vencimiento,
    EstadoEfecto Estado, string Situacion, int DiasVencido, bool ALaOrden, bool Cruzado, string? Entidad, string? Iban, Guid? CuentaBancariaId, string? Cuenta, string Documentos)
{
    public DateOnly? FechaEntrega { get; init; }

    public DateOnly? FechaLiquidacion { get; init; }

    public DateOnly? FechaDevolucion { get; init; }

    public string? MotivoDevolucion { get; init; }

    public decimal GastosDevolucion { get; init; }

    public string? MotivoAnulacion { get; init; }

    public string? Notas { get; init; }

    public string CreadoPor { get; init; } = string.Empty;

    public DateTimeOffset CreadoEn { get; init; }

    // Solo en su ficha.
    public IReadOnlyList<PartidaEfectoDto>? Partidas { get; init; }

    public IReadOnlyList<EfectoRelacionado>? Renueva { get; init; }

    public IReadOnlyList<EfectoRelacionado>? RenovadoPor { get; init; }

    public OperacionDeEfecto? Operacion { get; init; }

    public OperacionDeEfecto? OperacionDevolucion { get; init; }

    /// <summary>Se reclamaron al cliente los gastos de su devolución.</summary>
    public bool GastosRepercutidos { get; init; }

    /// <summary>Los gastos de devolución según las condiciones de la cuenta.</summary>
    public decimal? GastosPropuestos { get; init; }

    /// <summary>El % de IVA de las comisiones de la entidad, si las factura con él.</summary>
    public decimal? IvaComisiones { get; init; }

    /// <summary>La entidad tiene su ficha de acreedor: se puede registrar su factura.</summary>
    public bool EntidadConFicha { get; init; }

    internal static EfectoDto Desde(Efecto e, string? cuenta, DateOnly hoy)
    {
        var vencido = e.Estado == EstadoEfecto.EnCartera && e.Vencimiento < hoy;
        var frase = vencido ? e.Clase == ClaseEfecto.Letra ? "vencida" : "vencido" : Efecto.EnFrase(e.Estado, e.Clase, e.Sentido);
        return new EfectoDto(e.Id, e.Sentido, e.Clase, e.Registro, e.Numero, e.Nombre, e.TerceroId, e.Tercero, e.Importe, e.Fecha, e.Vencimiento, e.Estado, char.ToUpperInvariant(frase[0]) + frase[1..],
            vencido ? hoy.DayNumber - e.Vencimiento.DayNumber : 0, e.ALaOrden, e.Cruzado, e.Entidad, e.Iban, e.CuentaBancariaId, cuenta, 
            string.Join(", ", e.Partidas.OrderBy(p => p.TipoDocumento == TipoDocumentoTesoreria.CarteraInicial).ThenBy(p => p.Referencia, StringComparer.Ordinal).Select(p => p.Referencia).Distinct()))
        {
            FechaEntrega = e.FechaEntrega, FechaLiquidacion = e.FechaLiquidacion, FechaDevolucion = e.FechaDevolucion, MotivoDevolucion = e.MotivoDevolucion, GastosDevolucion = e.GastosDevolucion,
            MotivoAnulacion = e.MotivoAnulacion, Notas = e.Notas, CreadoPor = e.CreadoPor, CreadoEn = e.CreadoEn,
        };
    }
}

/// <param name="EnCartera">El importe de los que están sin cobrar o sin cargar.</param>
/// <param name="HayMas">Hay más de los que se han leído.</param>
public sealed record EfectosDto(IReadOnlyList<EfectoDto> Efectos, decimal EnCartera, decimal Vencido, bool HayMas);

/// <summary>El efecto con el que está documentado un vencimiento, o parte de él.</summary>
public sealed record EfectoDeVencimiento(Guid Id, ClaseEfecto Clase, string Numero, DateOnly Vencimiento, decimal Importe)
{
    /// <summary>«Pagaré nº 8200123».</summary>
    public string Nombre => Efecto.NombreDe(Clase, Numero);

    /// <summary>«el pagaré nº 8200123».</summary>
    internal string ConArticulo => Efecto.ConArticuloDe(Clase, Numero);
}
