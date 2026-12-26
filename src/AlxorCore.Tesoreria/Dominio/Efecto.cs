using System.Globalization;
using AlxorCore.Nucleo.Comun;
using AlxorCore.Nucleo.Dominio;
using AlxorCore.Nucleo.Resultados;

namespace AlxorCore.Tesoreria.Dominio;

public enum ClaseEfecto
{
    Pagare = 1,
    Cheque = 2,
    Letra = 3,
}

public enum EstadoEfecto
{
    /// <summary>Recibido o emitido, sin cobrar ni cargar.</summary>
    EnCartera = 1,

    /// <summary>Entregado al banco en una remesa de efectos.</summary>
    EnRemesa = 2,

    /// <summary>Cobrado o, si es de la empresa, cargado en su cuenta.</summary>
    Liquidado = 3,

    /// <summary>Impagado: sus vencimientos vuelven a estar pendientes.</summary>
    Devuelto = 4,

    /// <summary>Sustituido por otros con vencimientos nuevos.</summary>
    Renovado = 5,

    Anulado = 6,
}

/// <summary>Otro efecto con el que se relaciona: el que renueva o por el que se renueva.</summary>
public sealed record EfectoRelacionado(Guid Id, string Nombre, DateOnly Vencimiento, decimal Importe);

/// <summary>Un vencimiento que se documenta con un efecto, con el importe que cubre.</summary>
/// <param name="Importe">En negativo, un abono que se descuenta.</param>
public sealed record DatosPartidaEfecto(TipoDocumentoTesoreria TipoDocumento, Guid DocumentoId, int NumeroVencimiento, int TotalVencimientos, string Referencia, decimal Importe);

/// <summary>Los datos del propio documento.</summary>
/// <param name="Numero">El que lleva impreso.</param>
/// <param name="Fecha">El día en que se recibe o se emite.</param>
/// <param name="Iban">La cuenta en la que está domiciliado, si es recibido.</param>
/// <param name="CuentaBancariaId">La cuenta de la empresa en la que se ingresa o se carga.</param>
public sealed record DatosEfecto(ClaseEfecto Clase, string? Numero, DateOnly Fecha, DateOnly Vencimiento, bool ALaOrden = true, bool Cruzado = false, string? Entidad = null, string? Iban = null,
    Guid? CuentaBancariaId = null, string? Notas = null);

/// <summary>Lo que cubre un efecto de un vencimiento.</summary>
public sealed class PartidaEfecto : EntidadBase<Guid>
{
    public const int LongitudMaximaReferencia = 60;

    private PartidaEfecto(Guid id)
        : base(id) =>
        Referencia = null!;

    internal PartidaEfecto(Guid efectoId, DatosPartidaEfecto d)
        : base(Guid.NewGuid())
    {
        (EfectoId, TipoDocumento, DocumentoId, NumeroVencimiento, TotalVencimientos) = (efectoId, d.TipoDocumento, d.DocumentoId, d.NumeroVencimiento, d.TotalVencimientos);
        Referencia = d.Referencia.Length <= LongitudMaximaReferencia ? d.Referencia : d.Referencia[..LongitudMaximaReferencia];
        Importe = Redondeo.Dos(d.Importe);
    }

    public Guid EfectoId { get; private set; }

    public TipoDocumentoTesoreria TipoDocumento { get; private set; }

    public Guid DocumentoId { get; private set; }

    public int NumeroVencimiento { get; private set; }

    public int TotalVencimientos { get; private set; }

    public string Referencia { get; private set; }

    public decimal Importe { get; private set; }

    /// <summary>El cobro o el pago con el que se saldó. Null mientras no se liquida.</summary>
    public Guid? MovimientoId { get; private set; }

    /// <summary>El que lo deshizo al devolverse.</summary>
    public Guid? MovimientoDevolucionId { get; private set; }

    /// <summary>El documento y, si tiene varios, el plazo.</summary>
    public string Descripcion => TotalVencimientos > 1 ? $"{Referencia} · plazo {NumeroVencimiento}/{TotalVencimientos}" : Referencia;

    internal void Saldar(Guid? movimientoId) => MovimientoId = movimientoId;

    internal void Deshacer(Guid? movimientoId) => MovimientoDevolucionId = movimientoId;
}

/// <summary>
/// Un pagaré, un cheque o una letra, recibido de un cliente o emitido a un proveedor. No salda los vencimientos que documenta hasta que se cobra (CC, art. 1170): mientras está en cartera los ocupa, para que nadie los
/// cobre o los pague por otro lado, y al liquidarse registra sus cobros o sus pagos. Si se devuelve o se renueva, vuelven a quedar libres.
/// </summary>
public sealed class Efecto : RaizAgregadoEmpresa<Guid>
{
    public const int LongitudMaximaNumero = 25;
    public const int LongitudMaximaTercero = 200;
    public const int LongitudMaximaEntidad = 100;
    public const int LongitudMaximaNotas = 500;
    public const int LongitudMaximaMotivo = 300;

    private readonly List<PartidaEfecto> _partidas = [];

    private Efecto(Guid id)
        : base(id, Guid.Empty) =>
        (Numero, Tercero, CreadoPor) = (null!, null!, null!);

    private Efecto(Guid empresaId, SentidoMovimiento sentido, int registro, Guid? terceroId, string tercero, DatosEfecto d, Autor quien, DateTimeOffset ahora)
        : base(Guid.NewGuid(), empresaId)
    {
        (Sentido, Registro, TerceroId, Clase, Numero) = (sentido, registro, terceroId, d.Clase, d.Numero!.Trim());
        Tercero = tercero.Length <= LongitudMaximaTercero ? tercero : tercero[..LongitudMaximaTercero];
        (CreadoPorId, CreadoPor, CreadoEn, Estado) = (quien.Id, quien.Nombre, ahora, EstadoEfecto.EnCartera);
        Poner(d);

        // El cheque se paga a la vista: se contabiliza al ingresarlo o al cargarse.
        (ContableId, FechaContable) = (d.Clase == ClaseEfecto.Cheque ? null : Guid.NewGuid(), d.Fecha);
    }

    /// <summary>Cobro si es recibido, pago si es emitido.</summary>
    public SentidoMovimiento Sentido { get; private set; }

    public ClaseEfecto Clase { get; private set; }

    /// <summary>Correlativo en la empresa, uno para los recibidos y otro para los emitidos.</summary>
    public int Registro { get; private set; }

    /// <summary>El que lleva impreso el documento.</summary>
    public string Numero { get; private set; }

    public Guid? TerceroId { get; private set; }

    public string Tercero { get; private set; }

    public decimal Importe { get; private set; }

    public DateOnly Fecha { get; private set; }

    public DateOnly Vencimiento { get; private set; }

    public bool ALaOrden { get; private set; }

    /// <summary>Un cheque que solo se puede abonar en cuenta.</summary>
    public bool Cruzado { get; private set; }

    /// <summary>La entidad en la que está domiciliado, si es recibido.</summary>
    public string? Entidad { get; private set; }

    public string? Iban { get; private set; }

    /// <summary>La cuenta de la empresa en la que se ingresa o se carga. Null = la del documento o la predeterminada.</summary>
    public Guid? CuentaBancariaId { get; private set; }

    public string? Notas { get; private set; }

    public EstadoEfecto Estado { get; private set; }

    /// <summary>El día en que se entregó al proveedor.</summary>
    public DateOnly? FechaEntrega { get; private set; }

    public DateOnly? FechaLiquidacion { get; private set; }

    /// <summary>La operación con su cobro o su cargo.</summary>
    public Guid? OperacionId { get; private set; }

    public DateOnly? FechaDevolucion { get; private set; }

    public string? MotivoDevolucion { get; private set; }

    /// <summary>Lo que cobra el banco por la devolución, con su IVA.</summary>
    public decimal GastosDevolucion { get; private set; }

    /// <summary>La operación con el cargo de la devolución. Null si no movió dinero.</summary>
    public Guid? OperacionDevolucionId { get; private set; }

    /// <summary>La partida de la cartera con los gastos que se reclaman al cliente.</summary>
    public Guid? CargoGastosId { get; private set; }

    public DateOnly? FechaRenovacion { get; private set; }

    /// <summary>Los que sustituye.</summary>
    public IReadOnlyList<EfectoRelacionado> Renueva { get; private set; } = [];

    /// <summary>Los que lo sustituyen.</summary>
    public IReadOnlyList<EfectoRelacionado> RenovadoPor { get; private set; } = [];

    /// <summary>El asiento de su registro. Null si no lo lleva: es un cheque o ha dejado de estar en vigor.</summary>
    public Guid? ContableId { get; private set; }

    /// <summary>La fecha de ese asiento: la del efecto o, si vuelve a la cartera después de devolverse, la de ese día.</summary>
    public DateOnly FechaContable { get; private set; }

    public Guid? CreadoPorId { get; private set; }

    public string CreadoPor { get; private set; }

    public DateTimeOffset CreadoEn { get; private set; }

    public DateTimeOffset? AnuladoEn { get; private set; }

    public string? MotivoAnulacion { get; private set; }

    public IReadOnlyList<PartidaEfecto> Partidas => _partidas.AsReadOnly();

    /// <summary>«Pagaré nº 8200123».</summary>
    public string Nombre => NombreDe(Clase, Numero);

    /// <summary>«el pagaré nº 8200123», «la letra nº 15».</summary>
    public string ConArticulo => ConArticuloDe(Clase, Numero);

    /// <summary>El día en que dejó de valer su asiento. Null = nunca se debió registrar: se corrige en su propia fecha.</summary>
    public DateOnly? FinContable => Estado switch
    {
        EstadoEfecto.Devuelto => FechaDevolucion,
        EstadoEfecto.Renovado => FechaRenovacion,
        _ => null,
    };

    /// <summary>Los que ocupan sus vencimientos.</summary>
    public bool Vivo => Estado is EstadoEfecto.EnCartera or EstadoEfecto.EnRemesa;

    public static string NombreDe(ClaseEfecto clase, string numero) => $"{Clases[clase]} nº {numero}";

    public static string ConArticuloDe(ClaseEfecto clase, string numero) => $"{(clase == ClaseEfecto.Letra ? "la" : "el")} {Clases[clase].ToLowerInvariant()} nº {numero}";

    private static readonly Dictionary<ClaseEfecto, string> Clases = new() { [ClaseEfecto.Pagare] = "Pagaré", [ClaseEfecto.Cheque] = "Cheque", [ClaseEfecto.Letra] = "Letra" };

    /// <summary>Por qué no valen los datos del documento. Null si valen.</summary>
    public static Error? NoVale(DatosEfecto d)
    {
        ArgumentNullException.ThrowIfNull(d);
        return !Enum.IsDefined(d.Clase) ? Error.Validacion("efecto.clase_no_valida", "Indica si es un pagaré, un cheque o una letra.")
            : string.IsNullOrWhiteSpace(d.Numero) ? Error.Validacion("efecto.sin_numero", $"Indica el número {(d.Clase == ClaseEfecto.Letra ? "de la letra" : $"del {Clases[d.Clase].ToLowerInvariant()}")}.")
            : d.Numero.Trim().Length > LongitudMaximaNumero ? Error.Validacion("efecto.numero_largo", $"El número del documento no puede superar {LongitudMaximaNumero} caracteres.")
            : d.Vencimiento < d.Fecha ? Error.Validacion("efecto.vencimiento_no_valido", string.Create(CultureInfo.InvariantCulture, $"El vencimiento de {ConArticuloDe(d.Clase, d.Numero.Trim())} no puede ser anterior al {d.Fecha:dd/MM/yyyy}."))
            : d.Entidad?.Trim().Length > LongitudMaximaEntidad ? Error.Validacion("efecto.entidad_larga", $"El nombre de la entidad no puede superar {LongitudMaximaEntidad} caracteres.")
            : d.Notas?.Trim().Length > LongitudMaximaNotas ? Error.Validacion("efecto.notas_largas", $"Las observaciones no pueden superar {LongitudMaximaNotas} caracteres.")
            : !string.IsNullOrWhiteSpace(d.Iban) && !CuentaIban.EsValido(d.Iban) ? Error.Validacion("efecto.iban_no_valido", $"El IBAN {d.Iban.Trim()} no es válido.") : null;
    }

    public static Resultado<Efecto> Crear(Guid empresaId, SentidoMovimiento sentido, int registro, Guid? terceroId, string tercero, DatosEfecto datos, IReadOnlyList<DatosPartidaEfecto> partidas, Autor quien,
        DateTimeOffset ahora)
    {
        ArgumentNullException.ThrowIfNull(partidas);
        ArgumentNullException.ThrowIfNull(tercero);
        ArgumentNullException.ThrowIfNull(quien);
        if (NoVale(datos) is { } no)
        {
            return Resultado.Fallo<Efecto>(no);
        }

        if (partidas.Count is 0 or > OperacionTesoreria.PartidasMaximas)
        {
            return Resultado.Fallo<Efecto>(Error.Validacion("efecto.sin_vencimientos", partidas.Count == 0 ? "Selecciona al menos un vencimiento." : $"Cada efecto admite {OperacionTesoreria.PartidasMaximas} vencimientos."));
        }

        if (partidas.Any(p => Redondeo.Dos(p.Importe) == 0m) || partidas.GroupBy(p => (p.TipoDocumento, p.DocumentoId, p.NumeroVencimiento)).Any(g => g.Count() > 1))
        {
            return Resultado.Fallo<Efecto>(Error.Validacion("efecto.vencimiento_repetido", "Cada vencimiento debe aparecer una sola vez y con su importe."));
        }

        var efecto = new Efecto(empresaId, sentido, registro, terceroId, tercero, datos, quien, ahora);
        efecto._partidas.AddRange(partidas.Select(p => new PartidaEfecto(efecto.Id, p)));
        efecto.Importe = Redondeo.Dos(efecto._partidas.Sum(p => p.Importe));
        return efecto.Importe <= 0m ? Resultado.Fallo<Efecto>(Error.Validacion("efecto.importe_no_valido", $"El importe de {efecto.ConArticulo} debe ser mayor que cero.")) : Resultado.Ok(efecto);
    }

    private void Poner(DatosEfecto d)
    {
        (Fecha, Vencimiento, ALaOrden, Cruzado) = (d.Fecha, d.Vencimiento, d.ALaOrden, d.Cruzado && d.Clase == ClaseEfecto.Cheque);
        (Entidad, Notas) = (Texto(d.Entidad), Texto(d.Notas));
        Iban = CuentaIban.Normalizar(d.Iban);
        CuentaBancariaId = d.CuentaBancariaId is { } cuenta && cuenta != Guid.Empty ? cuenta : null;

        static string? Texto(string? valor) => string.IsNullOrWhiteSpace(valor) ? null : valor.Trim();
    }

    /// <summary>Corrige los datos del documento mientras está en cartera. Después solo admite observaciones.</summary>
    public Resultado Modificar(DatosEfecto datos)
    {
        if (NoVale(datos) is { } no)
        {
            return Resultado.Fallo(no);
        }

        if (Estado != EstadoEfecto.EnCartera)
        {
            Notas = string.IsNullOrWhiteSpace(datos.Notas) ? null : datos.Notas.Trim();
            return Resultado.Ok();
        }

        // La fecha es la de su asiento: si cambia, se rehace.
        if (ContableId is not null && (datos.Fecha != Fecha || datos.Numero!.Trim() != Numero))
        {
            (ContableId, FechaContable) = (Guid.NewGuid(), datos.Fecha);
        }

        Numero = datos.Numero!.Trim();
        Poner(datos);
        return Resultado.Ok();
    }

    public Resultado Entregar(DateOnly? fecha)
    {
        if (Sentido != SentidoMovimiento.Pago)
        {
            return Resultado.Fallo(Error.Conflicto("efecto.recibido", $"{Nombre} es un efecto recibido: la entrega se registra en los emitidos."));
        }

        FechaEntrega = fecha;
        return Resultado.Ok();
    }

    /// <summary>Por qué no se puede liquidar. Null si se puede.</summary>
    public Error? NoSeLiquida() => Estado == EstadoEfecto.EnCartera ? null : EnOtroEstado(Sentido == SentidoMovimiento.Pago ? "su cargo se registra con el efecto en cartera" : "su cobro se registra con el efecto en cartera");

    private Error EnOtroEstado(string queHacer) => Error.Conflicto("efecto.estado_no_valido", $"{Nombre} está {EnFrase(Estado, Clase, Sentido)}: {queHacer}.");

    /// <summary>«en cartera», «devuelta», «cobrado».</summary>
    public static string EnFrase(EstadoEfecto estado, ClaseEfecto clase, SentidoMovimiento sentido)
    {
        var (o, a) = clase == ClaseEfecto.Letra ? ("a", "a") : ("o", "o");
        return estado switch
        {
            EstadoEfecto.EnCartera => sentido == SentidoMovimiento.Pago ? "pendiente de cargo" : "en cartera",
            EstadoEfecto.EnRemesa => "en una remesa",
            EstadoEfecto.Liquidado => sentido == SentidoMovimiento.Pago ? $"pagad{o}" : $"cobrad{a}",
            EstadoEfecto.Devuelto => $"devuelt{o}",
            EstadoEfecto.Renovado => $"renovad{o}",
            _ => $"anulad{o}",
        };
    }

    /// <summary>Se ha cobrado o se ha cargado en la cuenta.</summary>
    /// <param name="movimientos">El de cada partida.</param>
    public Resultado Liquidar(DateOnly fecha, Guid operacionId, IReadOnlyDictionary<Guid, Guid> movimientos)
    {
        ArgumentNullException.ThrowIfNull(movimientos);
        if (NoSeLiquida() is { } no)
        {
            return Resultado.Fallo(no);
        }

        _partidas.ForEach(p => p.Saldar(movimientos[p.Id]));
        (Estado, FechaLiquidacion, OperacionId) = (EstadoEfecto.Liquidado, fecha, operacionId);
        return Resultado.Ok();
    }

    /// <summary>Por qué no se puede devolver. Null si se puede.</summary>
    public Error? NoSeDevuelve() => Estado is EstadoEfecto.EnCartera or EstadoEfecto.Liquidado ? null : EnOtroEstado("no se puede registrar su devolución");

    /// <summary>Lo devuelve el banco. Si no se había liquidado, deja de documentar sus vencimientos; si se había cobrado, quien llama registra el cargo.</summary>
    /// <param name="movimientos">Los que deshacen sus cobros o sus pagos, por partida. Vacío si no se había liquidado.</param>
    public Resultado Devolver(DateOnly fecha, string? motivo, decimal gastos, Guid? operacionId, IReadOnlyDictionary<Guid, Guid> movimientos, Guid? cargoId)
    {
        ArgumentNullException.ThrowIfNull(movimientos);
        if (NoSeDevuelve() is { } no)
        {
            return Resultado.Fallo(no);
        }

        if (gastos < 0m)
        {
            return Resultado.Fallo(Error.Validacion("efecto.gastos_no_validos", "Los gastos de devolución no pueden ser negativos."));
        }

        if (Estado == EstadoEfecto.EnCartera)
        {
            ContableId = null;
        }

        _partidas.ForEach(p => p.Deshacer(movimientos.TryGetValue(p.Id, out var m) ? m : null));
        (Estado, FechaDevolucion, GastosDevolucion, OperacionDevolucionId, CargoGastosId) = (EstadoEfecto.Devuelto, fecha, Redondeo.Dos(gastos), operacionId, cargoId);
        MotivoDevolucion = string.IsNullOrWhiteSpace(motivo) ? null : motivo.Trim()[..Math.Min(motivo.Trim().Length, LongitudMaximaMotivo)];
        return Resultado.Ok();
    }

    /// <summary>Deshace una devolución que no llegó a pasar por la cuenta: vuelve a la cartera.</summary>
    public Resultado Restituir(DateOnly hoy)
    {
        if (Estado != EstadoEfecto.Devuelto)
        {
            return Resultado.Fallo(EnOtroEstado("solo vuelve a la cartera un efecto devuelto"));
        }

        if (OperacionDevolucionId is not null)
        {
            return Resultado.Fallo(Error.Conflicto("efecto.con_movimiento", $"La devolución de {ConArticulo} está registrada en la cuenta: anula su movimiento."));
        }

        SinDevolucion(hoy);
        return Resultado.Ok();
    }

    private void SinDevolucion(DateOnly hoy)
    {
        (FechaDevolucion, MotivoDevolucion, GastosDevolucion, OperacionDevolucionId, CargoGastosId) = (null, null, 0m, null, null);
        _partidas.ForEach(p => p.Deshacer(null));
        Estado = OperacionId is null ? EstadoEfecto.EnCartera : EstadoEfecto.Liquidado;
        if (Clase != ClaseEfecto.Cheque && ContableId is null)
        {
            (ContableId, FechaContable) = (Guid.NewGuid(), hoy);
        }
    }

    /// <summary>Por qué no se puede anular la operación de su cobro, de su cargo o de su devolución. Null si se puede.</summary>
    public Error? NoSeDeshace(Guid operacionId) => operacionId == OperacionId && Estado != EstadoEfecto.Liquidado ? EnOtroEstado("anula antes su devolución")
        : operacionId == OperacionDevolucionId && Estado != EstadoEfecto.Devuelto ? EnOtroEstado("la devolución no se puede anular") : null;

    /// <summary>Se ha anulado una de sus operaciones: vuelve a estar como antes de ella.</summary>
    /// <returns>Si vuelve a ocupar unos vencimientos que habían quedado libres.</returns>
    public Resultado<bool> Deshacer(Guid operacionId, DateOnly hoy)
    {
        if (NoSeDeshace(operacionId) is { } no)
        {
            return Resultado.Fallo<bool>(no);
        }

        if (operacionId == OperacionDevolucionId)
        {
            SinDevolucion(hoy);
            return Resultado.Ok(true);
        }

        if (operacionId == OperacionId)
        {
            _partidas.ForEach(p => p.Saldar(null));
            (Estado, FechaLiquidacion, OperacionId) = (EstadoEfecto.EnCartera, null, null);
        }

        return Resultado.Ok(false);
    }

    /// <summary>Por qué no se puede renovar. Null si se puede.</summary>
    public Error? NoSeRenueva() => Estado is EstadoEfecto.EnCartera or EstadoEfecto.Devuelto ? null : EnOtroEstado("solo se renuevan los efectos en cartera o devueltos");

    /// <summary>Se sustituye por otros con vencimientos nuevos.</summary>
    public Resultado Renovar(DateOnly fecha, IReadOnlyList<EfectoRelacionado> nuevos)
    {
        if (NoSeRenueva() is { } no)
        {
            return Resultado.Fallo(no);
        }

        // Si se había cobrado y devuelto, su asiento quedó cancelado con el cobro.
        ContableId = OperacionId is null ? null : ContableId;
        (Estado, FechaRenovacion, RenovadoPor) = (EstadoEfecto.Renovado, fecha, nuevos);
        return Resultado.Ok();
    }

    public void Sustituye(IReadOnlyList<EfectoRelacionado> anteriores) => Renueva = anteriores;

    public Resultado Anular(string? motivo, DateTimeOffset ahora)
    {
        if (Estado != EstadoEfecto.EnCartera)
        {
            return Resultado.Fallo(EnOtroEstado(Estado == EstadoEfecto.Liquidado ? "anula antes su movimiento" : "no se puede anular"));
        }

        if (string.IsNullOrWhiteSpace(motivo))
        {
            return Resultado.Fallo(Error.Validacion("efecto.sin_motivo", "Indica el motivo de la anulación."));
        }

        (Estado, ContableId, AnuladoEn) = (EstadoEfecto.Anulado, null, ahora);
        MotivoAnulacion = motivo.Trim()[..Math.Min(motivo.Trim().Length, LongitudMaximaMotivo)];
        return Resultado.Ok();
    }

    public EfectoRelacionado Resumen() => new(Id, Nombre, Vencimiento, Importe);
}
