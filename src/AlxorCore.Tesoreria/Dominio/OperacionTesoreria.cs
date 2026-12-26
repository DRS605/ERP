using System.Text.Json.Serialization;
using AlxorCore.Nucleo.Comun;
using AlxorCore.Nucleo.Dominio;
using AlxorCore.Nucleo.Resultados;

namespace AlxorCore.Tesoreria.Dominio;

/// <summary>Qué hace una operación con el dinero de la empresa.</summary>
public enum TipoOperacion
{
    /// <summary>Entra dinero de uno o varios documentos de venta.</summary>
    Cobro = 1,

    /// <summary>Sale dinero para uno o varios documentos de compra.</summary>
    Pago = 2,

    /// <summary>Pasa de una cuenta o caja propia a otra.</summary>
    Traspaso = 3,

    /// <summary>Entra o sale de una cuenta o de una caja sin documento: comisiones, intereses, impuestos, aportaciones…</summary>
    Apunte = 4,
}

public enum EstadoOperacion
{
    Registrada = 1,
    Anulada = 2,
}

/// <summary>Quién ha dado lugar a la operación.</summary>
public enum OrigenOperacion
{
    /// <summary>Registrada en su pantalla, en la ficha de un documento o en la cartera.</summary>
    Manual = 1,

    /// <summary>El cobro de una remesa de adeudos.</summary>
    Remesa = 2,

    /// <summary>Una venta o una devolución en una caja del mostrador.</summary>
    Mostrador = 3,

    Conciliacion = 4,

    /// <summary>La cuota de un préstamo, un leasing o un renting.</summary>
    Financiacion = 5,

    /// <summary>Los pagos de una remesa de pagos.</summary>
    RemesaPago = 6,

    /// <summary>El cobro, el cargo o la devolución de un pagaré, un cheque o una letra.</summary>
    Efecto = 7,

    /// <summary>De antes de que los cobros y los pagos se numerasen.</summary>
    Anterior = 9,
}

/// <summary>Lo que acompaña a un cobro o un pago sin ser del documento, o de lo que trata un movimiento directo.</summary>
public enum ConceptoOperacion
{
    ComisionBancaria = 1,
    InteresesDeudores = 2,
    InteresesAcreedores = 3,

    /// <summary>El descuento por pagar antes que se le reconoce al cliente.</summary>
    ProntoPagoConcedido = 4,

    /// <summary>El que reconoce el proveedor.</summary>
    ProntoPagoObtenido = 5,

    /// <summary>Lo que se deja de cobrar porque no compensa reclamarlo.</summary>
    Perdida = 6,
    DiferenciaNegativa = 7,
    DiferenciaPositiva = 8,

    /// <summary>La que practica quien paga unos intereses o un alquiler.</summary>
    Retencion = 9,
    Impuestos = 10,
    SeguridadSocial = 11,
    Nominas = 12,
    Aportacion = 13,

    /// <summary>Billetes y monedas que se ingresan en la cuenta o se sacan de ella, sin pasar por una caja del mostrador.</summary>
    Efectivo = 14,

    /// <summary>Lo que anticipa el banco por una remesa al descuento, que se le devuelve cuando la cobra.</summary>
    DeudaDescuento = 15,
    InteresesDescuento = 16,
    Otro = 99,
}

/// <summary>Un concepto con la cuenta que se propone y si es un gasto para la empresa o un ingreso.</summary>
public sealed record ConceptoDeOperacion(ConceptoOperacion Concepto, string Nombre, string? Cuenta, bool Cargo)
{
    /// <param name="importe">En positivo, a cargo de la empresa.</param>
    internal ConceptoAplicado Por(decimal importe) => new(Concepto, Nombre, importe, Cuenta ?? string.Empty);
}

/// <summary>Los conceptos que se ofrecen, con su cuenta del plan general.</summary>
public static class ConceptosDeOperacion
{
    public static IReadOnlyList<ConceptoDeOperacion> Todos { get; } =
    [
        new(ConceptoOperacion.ComisionBancaria, "Comisión bancaria", "626", Cargo: true),
        new(ConceptoOperacion.InteresesDeudores, "Intereses deudores", "669", Cargo: true),
        new(ConceptoOperacion.InteresesAcreedores, "Intereses acreedores", "769", Cargo: false),
        new(ConceptoOperacion.ProntoPagoConcedido, "Descuento por pronto pago concedido", "706", Cargo: true),
        new(ConceptoOperacion.ProntoPagoObtenido, "Descuento por pronto pago obtenido", "606", Cargo: false),
        new(ConceptoOperacion.Perdida, "Importe no recuperado", "650", Cargo: true),
        new(ConceptoOperacion.DiferenciaNegativa, "Diferencia de menos", "659", Cargo: true),
        new(ConceptoOperacion.DiferenciaPositiva, "Diferencia de más", "759", Cargo: false),
        new(ConceptoOperacion.Retencion, "Retención soportada", "473", Cargo: true),
        new(ConceptoOperacion.Impuestos, "Impuestos y tasas", "631", Cargo: true),
        new(ConceptoOperacion.SeguridadSocial, "Seguridad Social", "476", Cargo: true),
        new(ConceptoOperacion.Nominas, "Remuneraciones", "465", Cargo: true),
        new(ConceptoOperacion.Aportacion, "Aportación de los socios", "118", Cargo: false),
        new(ConceptoOperacion.Efectivo, "Ingreso o retirada de efectivo", "570", Cargo: false),
        new(ConceptoOperacion.DeudaDescuento, "Deuda por efectos descontados", "5208", Cargo: false),
        new(ConceptoOperacion.InteresesDescuento, "Intereses por descuento de efectos", "665", Cargo: true),
        new(ConceptoOperacion.Otro, "Otro concepto", null, Cargo: true),
    ];

    public static ConceptoDeOperacion De(ConceptoOperacion concepto) => Todos.Single(c => c.Concepto == concepto);
}

/// <summary>La parte de una operación que salda un documento.</summary>
/// <param name="Numero">El del documento.</param>
/// <param name="Vencimiento">El plazo que salda. Null = los más antiguos.</param>
/// <param name="Importe">Lo que salda, en euros. En negativo, lo que se devuelve o se descuenta de un abono.</param>
/// <param name="DiferenciaCambio">Los euros que han pasado por el banco de más o de menos que los que salda.</param>
/// <param name="TerceroId">El cliente o el proveedor.</param>
public sealed record PartidaOperacion(
    TipoDocumentoTesoreria Tipo, Guid DocumentoId, string Numero, int? Vencimiento, decimal Importe, string? Divisa, decimal? ImporteDivisa, decimal DiferenciaCambio, Guid? TerceroId, string? Tercero)
{
    /// <summary>Los euros que han entrado o salido por ella.</summary>
    [JsonIgnore]
    public decimal EnBanco => Importe + DiferenciaCambio;

    /// <summary>La cuenta contable en la que está la deuda, si no es la de los clientes o la de los proveedores.</summary>
    public string? Cuenta { get; init; }
}

/// <summary>Un concepto que no es de un documento.</summary>
/// <param name="Importe">En positivo, un cargo para la empresa (resta en un cobro y suma en un pago); en negativo, un ingreso.</param>
/// <param name="Cuenta">Su cuenta contable.</param>
public sealed record ConceptoAplicado(ConceptoOperacion Concepto, string Descripcion, decimal Importe, string Cuenta);

/// <summary>De dónde sale o dónde entra el dinero. Una de las dos, o ninguna si no se sabe.</summary>
/// <param name="TurnoCajaId">El turno de la caja en el que se hizo.</param>
public sealed record LugarDelDinero(Guid? CuentaBancariaId = null, Guid? CajaId = null, Guid? TurnoCajaId = null);

/// <summary>Los datos de una operación que se pueden corregir mientras no se anula.</summary>
public sealed record DatosOperacion(string? Medio = null, string? Referencia = null, string? Notas = null);

/// <summary>Un cobro, un pago, un traspaso o un movimiento directo, con su número, la cuenta o la caja por la que pasa y lo que salda.</summary>
public sealed class OperacionTesoreria : RaizAgregadoEmpresa<Guid>
{
    public const int LongitudMaximaMedio = 40;
    public const int LongitudMaximaReferencia = 60;
    public const int LongitudMaximaNotas = 1000;
    public const int LongitudMaximaMotivo = 200;
    public const int LongitudMaximaDescripcion = 200;
    public const int PartidasMaximas = 500;
    public const decimal ImporteMaximo = 999_999_999.99m;

    private OperacionTesoreria(Guid id) : base(id, Guid.Empty)
    {
        (Serie, NumeroCompleto, RegistradoPor) = (null!, null!, null!);
    }

    private OperacionTesoreria(Guid id, Guid empresaId, TipoOperacion tipo, DateOnly fecha, LugarDelDinero lugar, IReadOnlyList<PartidaOperacion> partidas, IReadOnlyList<ConceptoAplicado> conceptos, decimal importe,
        OrigenOperacion origen, Guid? origenId, Autor quien, DateTimeOffset ahora) : base(id, empresaId)
    {
        (Tipo, Fecha, Partidas, Conceptos, Importe, Origen, OrigenId) = (tipo, fecha, partidas, conceptos, importe, origen, origenId);
        (CuentaBancariaId, CajaId, TurnoCajaId) = (lugar.CuentaBancariaId, lugar.CajaId, lugar.TurnoCajaId);
        (RegistradoPorId, RegistradoPor, CreadoEn) = (quien.Id, quien.Nombre, ahora);
        (Serie, NumeroCompleto, ContableId, Estado) = (string.Empty, string.Empty, Guid.NewGuid(), EstadoOperacion.Registrada);
        var terceros = partidas.Where(p => p.TerceroId is not null || p.Tercero is not null).Select(p => (p.TerceroId, p.Tercero)).Distinct().ToList();
        (TerceroId, Tercero) = terceros.Count == 1 ? terceros[0] : (null, null);
    }

    public TipoOperacion Tipo { get; private set; }

    public string Serie { get; private set; }

    public int Ejercicio { get; private set; }

    public int Numero { get; private set; }

    public string NumeroCompleto { get; private set; }

    public DateOnly Fecha { get; private set; }

    /// <summary>La cuenta propia por la que pasa; en un traspaso, de la que sale. Null si es una caja o no se sabe.</summary>
    public Guid? CuentaBancariaId { get; private set; }

    public Guid? CajaId { get; private set; }

    public Guid? TurnoCajaId { get; private set; }

    /// <summary>En un traspaso, la cuenta en la que entra.</summary>
    public Guid? DestinoCuentaId { get; private set; }

    public Guid? DestinoCajaId { get; private set; }

    public Guid? DestinoTurnoId { get; private set; }

    /// <summary>El de todas las partidas. Null si son varios o no hay ninguno.</summary>
    public Guid? TerceroId { get; private set; }

    public string? Tercero { get; private set; }

    public string? Medio { get; private set; }

    /// <summary>La que da el banco, el nº de un cheque, el del recibo…</summary>
    public string? Referencia { get; private set; }

    public string? Notas { get; private set; }

    /// <summary>
    /// Los euros que han pasado por la cuenta o la caja, en el sentido del tipo: lo que ha entrado en un cobro o un movimiento directo y lo que ha salido en un pago o un traspaso.
    /// En negativo, al contrario.
    /// </summary>
    public decimal Importe { get; private set; }

    /// <summary>Lo que llega a la cuenta de destino de un traspaso.</summary>
    public decimal ImporteDestino { get; private set; }

    public IReadOnlyList<PartidaOperacion> Partidas { get; private set; } = [];

    public IReadOnlyList<ConceptoAplicado> Conceptos { get; private set; } = [];

    public EstadoOperacion Estado { get; private set; }

    public OrigenOperacion Origen { get; private set; }

    public Guid? OrigenId { get; private set; }

    /// <summary>Con el que se contabiliza: cambia al corregirla, para que el asiento anterior se anule y salga uno nuevo.</summary>
    public Guid ContableId { get; private set; }

    public Guid? RegistradoPorId { get; private set; }

    public string RegistradoPor { get; private set; }

    public DateTimeOffset CreadoEn { get; private set; }

    public string? MotivoAnulacion { get; private set; }

    public string? AnuladaPor { get; private set; }

    public DateTimeOffset? AnuladaEn { get; private set; }

    public bool Viva => Estado == EstadoOperacion.Registrada;

    /// <summary>Lo que cambia el saldo de la cuenta o de la caja de la que sale o en la que entra.</summary>
    public decimal EnSuCuenta => Tipo is TipoOperacion.Pago or TipoOperacion.Traspaso ? -Importe : Importe;

    /// <summary>Un cobro o un pago de documentos, con sus gastos y ajustes.</summary>
    public static Resultado<OperacionTesoreria> DeDocumentos(Guid empresaId, TipoOperacion tipo, DateOnly fecha, LugarDelDinero lugar, IReadOnlyList<PartidaOperacion> partidas, IReadOnlyList<ConceptoAplicado> conceptos,
        DatosOperacion datos, OrigenOperacion origen, Guid? origenId, Autor quien, DateTimeOffset ahora)
    {
        ArgumentNullException.ThrowIfNull(lugar);
        ArgumentNullException.ThrowIfNull(partidas);
        ArgumentNullException.ThrowIfNull(conceptos);
        ArgumentNullException.ThrowIfNull(quien);
        if (partidas.Count is 0 or > PartidasMaximas)
        {
            return Fallo("operacion.sin_partidas", partidas.Count == 0 ? "Selecciona al menos un vencimiento." : $"Cada operación admite {PartidasMaximas} vencimientos.");
        }

        var cargos = conceptos.Sum(c => c.Importe);
        var importe = partidas.Sum(p => p.EnBanco) + (tipo == TipoOperacion.Pago ? cargos : -cargos);
        return Crear(new OperacionTesoreria(Guid.NewGuid(), empresaId, tipo, fecha, lugar, partidas, conceptos, Redondeo.Dos(importe), origen, origenId, quien, ahora), datos);
    }

    /// <summary>Dinero que entra o sale sin documento.</summary>
    public static Resultado<OperacionTesoreria> Directa(Guid empresaId, DateOnly fecha, LugarDelDinero lugar, IReadOnlyList<ConceptoAplicado> conceptos, DatosOperacion datos, OrigenOperacion origen, Guid? origenId, Autor quien,
        DateTimeOffset ahora)
    {
        ArgumentNullException.ThrowIfNull(lugar);
        ArgumentNullException.ThrowIfNull(conceptos);
        ArgumentNullException.ThrowIfNull(quien);
        if (conceptos.Count == 0)
        {
            return Fallo("operacion.sin_conceptos", "Indica al menos un concepto con su importe.");
        }

        if (lugar.CuentaBancariaId is null && lugar.CajaId is null)
        {
            return Fallo("operacion.sin_cuenta", "Indica la cuenta bancaria o la caja.");
        }

        return Crear(new OperacionTesoreria(Guid.NewGuid(), empresaId, TipoOperacion.Apunte, fecha, lugar, [], conceptos, Redondeo.Dos(-conceptos.Sum(c => c.Importe)), origen, origenId, quien, ahora), datos);
    }

    /// <summary>De una cuenta o caja propia a otra.</summary>
    /// <param name="conceptos">Los gastos del traspaso, que se cobran en la cuenta de salida además del importe.</param>
    public static Resultado<OperacionTesoreria> DeTraspaso(Guid empresaId, DateOnly fecha, LugarDelDinero desde, LugarDelDinero hasta, decimal importe, IReadOnlyList<ConceptoAplicado> conceptos, DatosOperacion datos,
        OrigenOperacion origen, Guid? origenId, Autor quien, DateTimeOffset ahora)
    {
        ArgumentNullException.ThrowIfNull(desde);
        ArgumentNullException.ThrowIfNull(hasta);
        ArgumentNullException.ThrowIfNull(conceptos);
        ArgumentNullException.ThrowIfNull(quien);
        if ((desde.CuentaBancariaId ?? desde.CajaId) is not { } sale || (hasta.CuentaBancariaId ?? hasta.CajaId) is not { } entra)
        {
            return Fallo("operacion.sin_cuenta", "Indica la cuenta de origen y la de destino.");
        }

        if (sale == entra)
        {
            return Fallo("operacion.misma_cuenta", "El origen y el destino deben ser distintos.");
        }

        if (Redondeo.Dos(importe) <= 0m)
        {
            return Fallo("operacion.importe_no_valido", "El importe debe ser mayor que cero.");
        }

        return Crear(new OperacionTesoreria(Guid.NewGuid(), empresaId, TipoOperacion.Traspaso, fecha, desde, [], conceptos, Redondeo.Dos(importe + conceptos.Sum(c => c.Importe)), origen, origenId, quien, ahora)
        {
            DestinoCuentaId = hasta.CuentaBancariaId, DestinoCajaId = hasta.CajaId, DestinoTurnoId = hasta.TurnoCajaId, ImporteDestino = Redondeo.Dos(importe),
        }, datos);
    }

    private static Resultado<OperacionTesoreria> Crear(OperacionTesoreria operacion, DatosOperacion datos)
    {
        if (Math.Abs(operacion.Importe) > ImporteMaximo)
        {
            return Fallo("operacion.importe_no_valido", "El importe no es válido.");
        }

        foreach (var c in operacion.Conceptos)
        {
            if (Redondeo.Dos(c.Importe) == 0m || c.Importe != Redondeo.Dos(c.Importe))
            {
                return Fallo("operacion.concepto_no_valido", $"Indica el importe de «{c.Descripcion}», con dos decimales.");
            }

            if (string.IsNullOrWhiteSpace(c.Descripcion) || c.Descripcion.Length > LongitudMaximaDescripcion)
            {
                return Fallo("operacion.concepto_no_valido", $"Indica la descripción de cada concepto, con un máximo de {LongitudMaximaDescripcion} caracteres.");
            }
        }

        var puestos = operacion.Poner(datos);
        return puestos.EsFallo ? Resultado.Fallo<OperacionTesoreria>(puestos.Error) : Resultado.Ok(operacion);
    }

    /// <summary>Su número, que se da al guardarla.</summary>
    public void Numerar(string serie, int ejercicio, int numero, string numeroCompleto) => (Serie, Ejercicio, Numero, NumeroCompleto) = (serie, ejercicio, numero, numeroCompleto);

    /// <summary>Corrige con qué se ha cobrado o pagado, la referencia, las notas y la cuenta por la que ha pasado. Lo que salda no cambia: para eso se anula.</summary>
    /// <returns>Si hay que rehacer el asiento.</returns>
    public Resultado<bool> Corregir(LugarDelDinero lugar, DatosOperacion datos)
    {
        ArgumentNullException.ThrowIfNull(lugar);
        ArgumentNullException.ThrowIfNull(datos);
        if (!Viva)
        {
            return Resultado.Fallo<bool>(YaAnulada());
        }

        var otra = lugar.CuentaBancariaId != CuentaBancariaId;
        if ((TurnoCajaId ?? DestinoTurnoId) is not null && otra)
        {
            return Resultado.Fallo<bool>(Error.Conflicto("operacion.de_caja", $"{NumeroCompleto} está en una caja: anúlala y regístrala en la cuenta bancaria."));
        }

        if (otra && lugar.CuentaBancariaId is { } nueva && nueva == DestinoCuentaId)
        {
            return Resultado.Fallo<bool>(Error.Validacion("operacion.misma_cuenta", "El origen y el destino deben ser distintos."));
        }

        if (otra && lugar.CuentaBancariaId is null && (Tipo is TipoOperacion.Traspaso or TipoOperacion.Apunte))
        {
            return Resultado.Fallo<bool>(Error.Validacion("operacion.sin_cuenta", "Indica la cuenta bancaria."));
        }

        // Sin cuenta, en metálico o no decide si es la caja o el banco de la empresa.
        var cambia = otra || (lugar.CuentaBancariaId is null && LimiteEfectivo.EsEfectivo(datos.Medio) != LimiteEfectivo.EsEfectivo(Medio));
        var puestos = Poner(datos);
        if (puestos.EsFallo)
        {
            return Resultado.Fallo<bool>(puestos.Error);
        }

        if (cambia)
        {
            (CuentaBancariaId, ContableId) = (lugar.CuentaBancariaId, Guid.NewGuid());
        }

        return Resultado.Ok(cambia);
    }

    public Resultado Anular(string? motivo, Autor quien, DateTimeOffset ahora)
    {
        ArgumentNullException.ThrowIfNull(quien);
        var suyo = string.IsNullOrWhiteSpace(motivo) ? null : motivo.Trim();
        if (!Viva)
        {
            return Resultado.Fallo(YaAnulada());
        }

        if (suyo is null || suyo.Length > LongitudMaximaMotivo)
        {
            return Resultado.Fallo(Error.Validacion("operacion.sin_motivo", $"Indica el motivo de la anulación, con un máximo de {LongitudMaximaMotivo} caracteres."));
        }

        (Estado, MotivoAnulacion, AnuladaPor, AnuladaEn) = (EstadoOperacion.Anulada, suyo, quien.Nombre, ahora);
        return Resultado.Ok();
    }

    /// <summary>Uno de sus documentos deja de estar saldado: se ha deshecho su cobro o lo ha devuelto el banco. Sin ninguno, queda anulada.</summary>
    /// <param name="importe">Lo que saldaba, en euros.</param>
    /// <param name="motivo">Por qué, si se queda sin ninguno.</param>
    public void Quitar(Guid documentoId, int? vencimiento, decimal importe, string motivo, Autor quien, DateTimeOffset ahora)
    {
        ArgumentNullException.ThrowIfNull(quien);
        var suya = Partidas.FirstOrDefault(p => p.DocumentoId == documentoId && p.Vencimiento == vencimiento && p.Importe == importe) ?? Partidas.FirstOrDefault(p => p.DocumentoId == documentoId);
        if (!Viva || suya is null)
        {
            return;
        }

        if (Partidas.Count == 1)
        {
            // Lo que saldaba se queda escrito: es lo que se ha anulado.
            (Estado, MotivoAnulacion, AnuladaPor, AnuladaEn) = (EstadoOperacion.Anulada, motivo, quien.Nombre, ahora);
            return;
        }

        Partidas = Partidas.Where(p => !ReferenceEquals(p, suya)).ToList();
        (Importe, ContableId) = (Importe - suya.EnBanco, Guid.NewGuid());
    }

    /// <summary>La factura que saldaba se ha sustituido por otra: su cobro pasa a ella.</summary>
    public void Reasignar(Guid documentoId, Guid nuevoId, string? numero) =>
        Partidas = Partidas.Select(p => p.DocumentoId == documentoId ? p with { DocumentoId = nuevoId, Numero = numero ?? p.Numero, Vencimiento = null } : p).ToList();

    private Resultado Poner(DatosOperacion datos)
    {
        ArgumentNullException.ThrowIfNull(datos);
        var (medio, referencia, notas) = (Limpio(datos.Medio), Limpio(datos.Referencia), Limpio(datos.Notas));
        var error = medio?.Length > LongitudMaximaMedio ? $"El medio de pago admite {LongitudMaximaMedio} caracteres."
            : referencia?.Length > LongitudMaximaReferencia ? $"La referencia admite {LongitudMaximaReferencia} caracteres."
            : notas?.Length > LongitudMaximaNotas ? $"Las notas admiten {LongitudMaximaNotas} caracteres." : null;
        if (error is not null)
        {
            return Resultado.Fallo(Error.Validacion("operacion.texto_largo", error));
        }

        (Medio, Referencia, Notas) = (medio, referencia, notas);
        return Resultado.Ok();
    }

    private Error YaAnulada() => Error.Conflicto("operacion.anulada", $"{NumeroCompleto} está anulada.");

    private static string? Limpio(string? texto) => string.IsNullOrWhiteSpace(texto) ? null : texto.Trim();

    private static Resultado<OperacionTesoreria> Fallo(string codigo, string mensaje) => Resultado.Fallo<OperacionTesoreria>(Error.Validacion(codigo, mensaje));
}
