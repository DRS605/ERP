using AlxorCore.Nucleo.Comun;
using AlxorCore.Nucleo.Dominio;
using AlxorCore.Nucleo.Resultados;
using AlxorCore.Nucleo.Tiempo;

namespace AlxorCore.Tesoreria.Dominio;

/// <summary>Documento al que se asocia un movimiento de tesorería.</summary>
public enum TipoDocumentoTesoreria
{
    Factura = 1,
    Gasto = 2,

    /// <summary>Partida de cartera inicial (cobro/pago pendiente cargado al implantar la empresa).</summary>
    CarteraInicial = 3,
}

/// <summary>Sentido del movimiento.</summary>
public enum SentidoMovimiento
{
    /// <summary>Cobro (entra dinero; asociado a una factura).</summary>
    Cobro = 1,

    /// <summary>Pago (sale dinero; asociado a un gasto).</summary>
    Pago = 2,
}

/// <summary>Estado de cobro/pago de un documento, derivado del saldo (invariante P2).</summary>
public enum EstadoSaldo
{
    Pendiente = 1,
    Parcial = 2,
    Liquidado = 3,
}

/// <summary>Se ha registrado un movimiento de tesorería.</summary>
public sealed record MovimientoRegistrado(Guid MovimientoId, Guid EmpresaId, decimal Importe, DateTimeOffset OcurridoEn) : IEventoDominio;

/// <summary>
/// Movimiento de tesorería: un cobro (contra una factura) o un pago (contra un gasto), total o
/// parcial. El estado de saldo del documento se deriva de la suma de sus movimientos, no se fija a
/// mano (invariante P2). El caso de uso impide el sobrepago (invariante P1).
/// <para>
/// Un cobro en negativo es dinero que se le devuelve al cliente. Y si a una factura se le descuenta lo que otra le debe al cliente, no entra ni sale
/// dinero: son dos movimientos del mismo importe, uno en cada factura y con signos contrarios, unidos por su <see cref="CompensacionId"/>.
/// </para>
/// </summary>
public sealed class Movimiento : RaizAgregadoEmpresa<Guid>
{
    /// <summary>Con el que se apunta lo que se descuenta de otra factura.</summary>
    public const string MetodoCompensacion = "Compensación";

    public const int LongitudMaximaMetodo = 40;

    /// <summary>El IVA de lo que el cliente no paga, que se ha recuperado de Hacienda y deja de deberle a la empresa.</summary>
    public const string MetodoIvaRecuperado = "IVA recuperado";

    /// <summary>En una rectificativa por impago, la base: no se le perdona, la sigue debiendo en la factura que corrige.</summary>
    public const string MetodoSeSigueDebiendo = "Se debe en la factura";

    /// <summary>Lo ha apuntado una rectificativa por impago: no se deshace suelto.</summary>
    public bool EsDeImpago => CompensacionId is not null && Metodo is MetodoIvaRecuperado or MetodoSeSigueDebiendo;

    private Movimiento(Guid id)
        : base(id, Guid.Empty)
    {
    }

    private Movimiento(Guid id, Guid empresaId, TipoDocumentoTesoreria tipoDocumento, Guid documentoId, SentidoMovimiento sentido, decimal importe, DateOnly fecha, string? metodo, DateTimeOffset ahora)
        : base(id, empresaId)
    {
        TipoDocumento = tipoDocumento;
        DocumentoId = documentoId;
        Sentido = sentido;
        Importe = importe;
        Fecha = fecha;
        Metodo = metodo;
        CreadoEn = ahora;
    }

    public TipoDocumentoTesoreria TipoDocumento { get; private set; }

    public Guid DocumentoId { get; private set; }

    public SentidoMovimiento Sentido { get; private set; }

    /// <summary>Lo que salda del documento, en euros.</summary>
    public decimal Importe { get; private set; }

    /// <summary>La moneda en la que se ha pagado. Null si es el euro.</summary>
    public string? Divisa { get; private set; }

    /// <summary>Lo que se ha pagado en esa moneda.</summary>
    public decimal? ImporteDivisa { get; private set; }

    /// <summary>
    /// Los euros que han pasado por el banco de más (positiva) o de menos (negativa) que los que salda, por haber cambiado el valor de la moneda
    /// desde la factura. Cero si se paga en euros.
    /// </summary>
    public decimal DiferenciaCambio { get; private set; }

    /// <summary>Lo que se ha ganado (positivo) o perdido (negativo) con el cambio: al cobrar se gana si entra de más, y al pagar, si sale de menos.</summary>
    public decimal ResultadoCambio => Sentido == SentidoMovimiento.Pago ? -DiferenciaCambio : DiferenciaCambio;

    /// <summary>Los euros que han entrado o salido de verdad.</summary>
    public decimal ImporteBanco => Importe + DiferenciaCambio;

    /// <summary>Une los dos movimientos con los que una factura se descuenta de otra. Null si es dinero que ha entrado o salido.</summary>
    public Guid? CompensacionId { get; private set; }

    public DateOnly Fecha { get; private set; }

    public string? Metodo { get; private set; }

    /// <summary>El turno de caja en el que se ha cobrado o pagado. Null si no ha sido en una caja.</summary>
    public Guid? TurnoCajaId { get; private set; }

    /// <summary>Se cobra o se paga en una caja. Lo que no dice con qué es en efectivo.</summary>
    public Movimiento EnCaja(Guid? turnoId)
    {
        TurnoCajaId = turnoId;
        Metodo = turnoId is null ? Metodo : Metodo ?? TurnoCaja.Efectivo;
        return this;
    }

    public DateTimeOffset CreadoEn { get; private set; }

    /// <summary>El cobro o el pago del que forma parte. Null en las compensaciones, que no mueven dinero.</summary>
    public Guid? OperacionId { get; private set; }

    /// <summary>El vencimiento que salda. Null = los más antiguos del documento.</summary>
    public int? NumeroVencimiento { get; private set; }

    /// <summary>La cuenta por la que se ha dicho que pasa, para la operación que se registre con él.</summary>
    public Guid? CuentaPedida { get; private set; }

    public Movimiento EnCuenta(Guid? cuentaBancariaId)
    {
        CuentaPedida = cuentaBancariaId;
        return this;
    }

    public Movimiento Del(int? numeroVencimiento)
    {
        NumeroVencimiento = numeroVencimiento;
        return this;
    }

    public Movimiento EnOperacion(Guid operacionId)
    {
        OperacionId = operacionId;
        return this;
    }

    /// <summary>Se corrige con qué se cobró o se pagó.</summary>
    public void CambiarMetodo(string? metodo) => Metodo = metodo;

    /// <param name="importe">Lo que salda del documento, en euros.</param>
    /// <param name="enDivisa">Lo que se ha pagado en otra moneda y su diferencia de cambio.</param>
    public static Resultado<Movimiento> Crear(
        Guid empresaId, TipoDocumentoTesoreria tipoDocumento, Guid documentoId, SentidoMovimiento sentido, decimal importe, DateOnly fecha, string? metodo, IReloj reloj, CobroEnDivisa? enDivisa = null) =>
        Apuntar(empresaId, tipoDocumento, documentoId, sentido, importe, fecha, metodo, reloj, enDivisa, signo: 1);

    private static Resultado<Movimiento> Apuntar(
        Guid empresaId, TipoDocumentoTesoreria tipoDocumento, Guid documentoId, SentidoMovimiento sentido, decimal importe, DateOnly fecha, string? metodo, IReloj reloj, CobroEnDivisa? enDivisa, int signo)
    {
        ArgumentNullException.ThrowIfNull(reloj);

        if (importe <= 0 || enDivisa is { Importe: <= 0m } || importe + (enDivisa?.Diferencia ?? 0m) < 0m)
        {
            return Resultado.Fallo<Movimiento>(Error.Validacion("movimiento.importe_invalido", "El importe debe ser mayor que cero."));
        }

        var movimiento = new Movimiento(
            Guid.NewGuid(), empresaId, tipoDocumento, documentoId, sentido, signo * Redondeo.Dos(importe), fecha,
            string.IsNullOrWhiteSpace(metodo) ? null : metodo.Trim(), reloj.AhoraUtc)
        {
            Divisa = enDivisa?.Divisa,
            ImporteDivisa = enDivisa is null ? null : signo * Redondeo.Dos(enDivisa.Importe),
            DiferenciaCambio = signo * Redondeo.Dos(enDivisa?.Diferencia ?? 0m),
        };
        movimiento.RegistrarEvento(new MovimientoRegistrado(movimiento.Id, empresaId, movimiento.Importe, reloj.AhoraUtc));
        return Resultado.Ok(movimiento);
    }

    /// <summary>El reembolso de un saldo a favor: dinero que se le devuelve al cliente o, en una factura de compra, que devuelve el proveedor. Los importes van en positivo.</summary>
    /// <param name="importe">Lo que salda del documento, en euros.</param>
    /// <param name="enDivisa">Lo que se ha devuelto en otra moneda y los euros que se han movido de más o de menos.</param>
    /// <param name="sentido">El del documento. Null = el de su tipo; una partida de la cartera inicial puede ser de los dos.</param>
    public static Resultado<Movimiento> Devolver(Guid empresaId, Guid facturaId, decimal importe, DateOnly fecha, string? metodo, IReloj reloj, CobroEnDivisa? enDivisa = null,
        TipoDocumentoTesoreria tipo = TipoDocumentoTesoreria.Factura, SentidoMovimiento? sentido = null) =>
        Apuntar(empresaId, tipo, facturaId, sentido ?? SentidoDe(tipo), importe, fecha, metodo, reloj, enDivisa, signo: -1);

    private static SentidoMovimiento SentidoDe(TipoDocumentoTesoreria tipo) => tipo == TipoDocumentoTesoreria.Gasto ? SentidoMovimiento.Pago : SentidoMovimiento.Cobro;

    /// <summary>
    /// Descuenta de una factura lo que otra tiene a favor del cliente o, en las compras, de la empresa. No mueve dinero. Si no van en euros, lo que vale lo compensado al cambio de cada una puede no
    /// ser lo mismo: eso es la diferencia de cambio, y queda en la que tiene el saldo a favor.
    /// </summary>
    /// <param name="aFavorId">La factura con saldo a favor.</param>
    /// <param name="pendienteId">La que está por pagar.</param>
    public static Resultado<(Movimiento AFavor, Movimiento Pendiente)> Compensar(
        Guid empresaId, Guid aFavorId, ImporteCompensado aFavor, Guid pendienteId, ImporteCompensado pendiente, string? divisa, DateOnly fecha, IReloj reloj, string metodo = MetodoCompensacion,
        TipoDocumentoTesoreria tipo = TipoDocumentoTesoreria.Factura)
    {
        ArgumentNullException.ThrowIfNull(aFavor);
        ArgumentNullException.ThrowIfNull(pendiente);

        CobroEnDivisa? Suya(ImporteCompensado i, decimal diferencia) => divisa is null ? null : new CobroEnDivisa(divisa, i.EnDivisa ?? 0m, diferencia);
        var cobro = Crear(empresaId, tipo, pendienteId, SentidoDe(tipo), pendiente.Euros, fecha, metodo, reloj, Suya(pendiente, 0m));
        // Lo de una se salda con lo de la otra: entre las dos, por el banco no pasa nada.
        var abono = Devolver(empresaId, aFavorId, aFavor.Euros, fecha, metodo, reloj, Suya(aFavor, pendiente.Euros - aFavor.Euros), tipo);
        if (cobro.EsFallo || abono.EsFallo)
        {
            return Resultado.Fallo<(Movimiento, Movimiento)>(cobro.EsFallo ? cobro.Error : abono.Error);
        }

        cobro.Valor.CompensacionId = abono.Valor.CompensacionId = Guid.NewGuid();
        return Resultado.Ok((abono.Valor, cobro.Valor));
    }

    /// <summary>Quita de una rectificativa por impago lo que se sigue debiendo en las facturas que corrige. No mueve dinero.</summary>
    /// <param name="aFavor">La rectificativa está a favor del cliente. Si no, es la que vuelve a repercutir el impuesto.</param>
    public static Resultado<Movimiento> SeSigueDebiendo(Guid empresaId, Guid rectificativaId, bool aFavor, ImporteCompensado importe, string? divisa, DateOnly fecha, IReloj reloj)
    {
        ArgumentNullException.ThrowIfNull(importe);
        var hecho = Apuntar(empresaId, TipoDocumentoTesoreria.Factura, rectificativaId, SentidoMovimiento.Cobro, importe.Euros, fecha, MetodoSeSigueDebiendo, reloj,
            divisa is null ? null : new CobroEnDivisa(divisa, importe.EnDivisa ?? 0m, 0m), aFavor ? -1 : 1);
        if (hecho.EsCorrecto)
        {
            hecho.Valor.CompensacionId = Guid.NewGuid();
        }

        return hecho;
    }

    /// <summary>
    /// Pasa el movimiento a otro documento del mismo tipo: los cobros de una factura rectificada se
    /// aplican a la rectificativa que la sustituye. Fecha, importe y método no cambian.
    /// </summary>
    public void ReasignarDocumento(Guid documentoId)
    {
        if (documentoId == Guid.Empty)
        {
            throw new ArgumentException("El documento de destino es obligatorio.", nameof(documentoId));
        }

        // Los plazos de la otra factura son otros: salda los que vencen antes.
        (DocumentoId, NumeroVencimiento) = (documentoId, null);
    }

    /// <summary>Deriva el estado de saldo de un documento a partir de su total y lo ya liquidado (P2). El de un abono, que está en negativo, igual.</summary>
    public static EstadoSaldo DerivarEstado(decimal total, decimal liquidado)
    {
        if (total < 0m)
        {
            (total, liquidado) = (-total, -liquidado);
        }

        if (liquidado <= 0)
        {
            return EstadoSaldo.Pendiente;
        }

        return liquidado >= total ? EstadoSaldo.Liquidado : EstadoSaldo.Parcial;
    }
}
