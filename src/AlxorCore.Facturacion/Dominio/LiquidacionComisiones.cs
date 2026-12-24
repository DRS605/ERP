using AlxorCore.Nucleo.Comun;
using AlxorCore.Nucleo.Dominio;
using AlxorCore.Nucleo.Resultados;
using AlxorCore.Nucleo.Tiempo;

namespace AlxorCore.Facturacion.Dominio;

/// <summary>Estado de una liquidación de comisiones.</summary>
public enum EstadoLiquidacionComisiones
{
    /// <summary>Emitida: lo que liquida ya no vuelve a salir como pendiente.</summary>
    Emitida = 1,

    /// <summary>Anulada: lo que liquidaba vuelve a estar pendiente (y la factura del agente, si la hubo, se anula).</summary>
    Anulada = 2,
}

/// <summary>Lo que el cálculo de comisiones necesita de una factura del comercial.</summary>
/// <param name="Vigente">Cuenta como venta (no está anulada ni rectificada).</param>
/// <param name="Comision">Comisión de la factura: la de sus líneas, congelada al emitirla, o la general sobre su base.</param>
public sealed record FacturaComisionable(Guid FacturaId, string Numero, DateOnly Fecha, string? Cliente, decimal Base, decimal Total, bool Vigente, decimal Comision);

/// <summary>Comisión de una factura pendiente de liquidar.</summary>
/// <param name="Comision">Comisión de la factura (0 si ya no cuenta como venta).</param>
/// <param name="PorcentajeDevengado">Parte ganada: 100 al facturar; al cobrar, lo cobrado de la factura.</param>
/// <param name="YaLiquidado">Lo que ya se le liquidó por esta factura en otras liquidaciones.</param>
/// <param name="Pendiente">Lo que falta por liquidar (negativo si se le liquidó de más: factura anulada o rectificada después).</param>
public sealed record ComisionPendiente(Guid FacturaId, string Numero, DateOnly Fecha, string? Cliente, decimal Base, decimal Comision,
    decimal PorcentajeDevengado, decimal YaLiquidado, decimal Pendiente);

/// <summary>
/// Cálculo de lo pendiente de liquidar a un comercial. Al facturar, entran las facturas del periodo con toda su
/// comisión; al cobrar, las emitidas hasta el final del periodo, en proporción a lo cobrado de cada una hasta ese día.
/// A lo ganado se le resta lo ya liquidado: una factura no se liquida dos veces, y si una ya liquidada se anula o se
/// rectifica, su comisión se descuenta en la siguiente liquidación (la rectificativa entra como factura nueva).
/// </summary>
public static class CalculoComisiones
{
    /// <summary>
    /// De una factura cuyo IVA se ha recuperado por impago, lo que vale lo cobrado si el IVA siguiera dentro: el que se recupera no es dinero del cliente, y lo que él
    /// pague después es solo base.
    /// </summary>
    /// <param name="cobrado">Lo saldado de la factura, con el IVA recuperado.</param>
    /// <param name="credito">Lo que se debía cuando se recuperó, con su IVA.</param>
    /// <param name="cuota">El IVA recuperado.</param>
    public static decimal CobradoConIva(decimal cobrado, decimal total, decimal credito, decimal cuota)
    {
        var dinero = cobrado - cuota;
        var antes = Math.Max(0m, total - credito);
        return cuota <= 0m || credito <= cuota ? cobrado
            : dinero <= antes ? dinero
            : Redondeo.Dos(antes + ((dinero - antes) * credito / (credito - cuota)));
    }

    public static IReadOnlyList<ComisionPendiente> Pendientes(
        IEnumerable<FacturaComisionable> facturas,
        bool alCobrar,
        DateOnly desde,
        DateOnly hasta,
        IReadOnlyDictionary<Guid, decimal> yaLiquidado,
        IReadOnlyDictionary<Guid, decimal> cobrado)
    {
        ArgumentNullException.ThrowIfNull(facturas);
        ArgumentNullException.ThrowIfNull(yaLiquidado);
        ArgumentNullException.ThrowIfNull(cobrado);

        var lineas = new List<ComisionPendiente>();
        foreach (var f in facturas.OrderBy(f => f.Fecha).ThenBy(f => f.Numero, StringComparer.Ordinal))
        {
            var ya = yaLiquidado.TryGetValue(f.FacturaId, out var l) ? l : 0m;
            var enPeriodo = alCobrar ? f.Fecha <= hasta : f.Fecha >= desde && f.Fecha <= hasta;
            if (!enPeriodo && ya == 0m)
            {
                continue;
            }

            var comision = f.Vigente ? f.Comision : 0m;
            var parte = 1m;
            if (f.Vigente && alCobrar && f.Total > 0m)
            {
                var cobradoFactura = cobrado.TryGetValue(f.FacturaId, out var c) ? c : 0m;
                parte = Math.Clamp(cobradoFactura / f.Total, 0m, 1m);
            }

            var pendiente = Redondeo.Dos(Redondeo.Dos(comision * parte) - ya);
            if (pendiente == 0m)
            {
                continue;
            }

            lineas.Add(new ComisionPendiente(f.FacturaId, f.Numero, f.Fecha, f.Cliente, f.Vigente ? f.Base : 0m, comision,
                Math.Round(parte * 100m, 2, MidpointRounding.AwayFromZero), ya, pendiente));
        }

        return lineas;
    }
}

/// <summary>Datos de cabecera de una liquidación de comisiones (el comercial se congela con su nombre).</summary>
public sealed record DatosLiquidacionComisiones(
    Guid ComercialId,
    string ComercialNombre,
    string? ComercialCodigo,
    bool Agente,
    bool AlCobrar,
    DateOnly Fecha,
    DateOnly Desde,
    DateOnly Hasta,
    string? Observaciones = null);

/// <summary>Una factura liquidada: su comisión, lo ganado, lo liquidado antes y lo que liquida esta liquidación.</summary>
public sealed class LineaLiquidacionComisiones
{
    private LineaLiquidacionComisiones() => FacturaNumero = null!;

    internal LineaLiquidacionComisiones(Guid id, int orden, ComisionPendiente p)
    {
        Id = id;
        Orden = orden;
        FacturaId = p.FacturaId;
        FacturaNumero = p.Numero;
        FechaFactura = p.Fecha;
        Cliente = p.Cliente;
        BaseVenta = p.Base;
        ComisionFactura = p.Comision;
        PorcentajeDevengado = p.PorcentajeDevengado;
        YaLiquidado = p.YaLiquidado;
        Importe = p.Pendiente;
    }

    public Guid Id { get; private set; }

    /// <summary>Posición de la línea en la liquidación (las líneas se devuelven en este orden).</summary>
    public int Orden { get; private set; }

    public Guid FacturaId { get; private set; }

    public string FacturaNumero { get; private set; }

    public DateOnly FechaFactura { get; private set; }

    public string? Cliente { get; private set; }

    /// <summary>Base de la venta (sin IVA); 0 si la factura ya no cuenta (anulada o rectificada).</summary>
    public decimal BaseVenta { get; private set; }

    /// <summary>Comisión total de la factura.</summary>
    public decimal ComisionFactura { get; private set; }

    /// <summary>Parte ganada de la factura (100 al facturar; al cobrar, lo cobrado).</summary>
    public decimal PorcentajeDevengado { get; private set; }

    /// <summary>Lo liquidado por la factura antes de esta liquidación.</summary>
    public decimal YaLiquidado { get; private set; }

    /// <summary>Lo que liquida esta liquidación por la factura (negativo si descuenta).</summary>
    public decimal Importe { get; private set; }
}

/// <summary>
/// Liquidación de comisiones de un comercial en un periodo: congela, factura a factura, lo ganado y aún no liquidado.
/// Si es un agente externo, puede llevar su factura de comisiones (un gasto a su ficha de acreedor). Anularla devuelve
/// lo liquidado a pendiente.
/// </summary>
public sealed class LiquidacionComisiones : RaizAgregadoEmpresa<Guid>
{
    public const string Serie = "LC";
    public const int LongitudMaximaObservaciones = 500;
    public const int LongitudMaximaMotivo = 200;
    public const int LongitudMaximaNumeroFactura = 60;

    private readonly List<LineaLiquidacionComisiones> _lineas = [];

    private LiquidacionComisiones(Guid id)
        : base(id, Guid.Empty)
    {
        ComercialNombre = null!;
    }

    private LiquidacionComisiones(Guid id, Guid empresaId)
        : base(id, empresaId)
    {
        ComercialNombre = null!;
    }

    public Guid ComercialId { get; private set; }

    /// <summary>Nombre del comercial al liquidar.</summary>
    public string ComercialNombre { get; private set; }

    public string? ComercialCodigo { get; private set; }

    /// <summary>Era un agente externo (factura sus comisiones) al liquidar.</summary>
    public bool Agente { get; private set; }

    /// <summary>Ganaba la comisión al cobrar (si no, al facturar).</summary>
    public bool AlCobrar { get; private set; }

    public int Ejercicio { get; private set; }

    public int Numero { get; private set; }

    public string NumeroCompleto => $"{Serie}-{Ejercicio}-{Numero:D5}";

    public DateOnly Fecha { get; private set; }

    public DateOnly Desde { get; private set; }

    public DateOnly Hasta { get; private set; }

    public EstadoLiquidacionComisiones Estado { get; private set; }

    public string? Observaciones { get; private set; }

    /// <summary>Factura de comisiones del agente (gasto a su ficha de acreedor), si se registró.</summary>
    public Guid? GastoId { get; private set; }

    /// <summary>Número de la factura del agente.</summary>
    public string? NumeroFacturaAgente { get; private set; }

    public string? MotivoAnulacion { get; private set; }

    public DateTimeOffset? AnuladaEn { get; private set; }

    public DateTimeOffset CreadoEn { get; private set; }

    public IReadOnlyList<LineaLiquidacionComisiones> Lineas => _lineas.OrderBy(l => l.Orden).ToList();

    public decimal BaseVenta => Redondeo.Dos(_lineas.Sum(l => l.BaseVenta));

    /// <summary>Importe liquidado (negativo si sale a favor de la empresa).</summary>
    public decimal Importe => Redondeo.Dos(_lineas.Sum(l => l.Importe));

    public static Resultado<LiquidacionComisiones> Emitir(Guid empresaId, DatosLiquidacionComisiones datos, int numero,
        IReadOnlyList<ComisionPendiente> pendientes, IReloj reloj)
    {
        ArgumentNullException.ThrowIfNull(datos);
        ArgumentNullException.ThrowIfNull(pendientes);
        ArgumentNullException.ThrowIfNull(reloj);

        if (datos.Hasta < datos.Desde)
        {
            return Resultado.Fallo<LiquidacionComisiones>(Error.Validacion("liquidacion_comisiones.periodo", "Periodo incorrecto: «hasta» es anterior a «desde»."));
        }

        if (datos.Fecha < datos.Desde)
        {
            return Resultado.Fallo<LiquidacionComisiones>(Error.Validacion("liquidacion_comisiones.fecha", "La liquidación no puede tener fecha anterior al periodo que liquida."));
        }

        var con = pendientes.Where(p => p.Pendiente != 0m).ToList();
        if (con.Count == 0)
        {
            return Resultado.Fallo<LiquidacionComisiones>(Error.Validacion("liquidacion_comisiones.vacia", "El comercial no tiene comisiones pendientes de liquidar en ese periodo."));
        }

        if (con.GroupBy(p => p.FacturaId).Any(g => g.Count() > 1))
        {
            return Resultado.Fallo<LiquidacionComisiones>(Error.Validacion("liquidacion_comisiones.factura_repetida", "Una factura está duplicada en la liquidación."));
        }

        var observaciones = Texto(datos.Observaciones);
        if (observaciones is { Length: > LongitudMaximaObservaciones })
        {
            return Resultado.Fallo<LiquidacionComisiones>(Error.Validacion("liquidacion_comisiones.observaciones_largas",
                $"Las observaciones no pueden pasar de {LongitudMaximaObservaciones} caracteres."));
        }

        var l = new LiquidacionComisiones(Guid.NewGuid(), empresaId)
        {
            ComercialId = datos.ComercialId,
            ComercialNombre = datos.ComercialNombre.Trim(),
            ComercialCodigo = Texto(datos.ComercialCodigo),
            Agente = datos.Agente,
            AlCobrar = datos.AlCobrar,
            Ejercicio = datos.Fecha.Year,
            Numero = numero,
            Fecha = datos.Fecha,
            Desde = datos.Desde,
            Hasta = datos.Hasta,
            Estado = EstadoLiquidacionComisiones.Emitida,
            Observaciones = observaciones,
            CreadoEn = reloj.AhoraUtc,
        };
        l._lineas.AddRange(con.Select((p, i) => new LineaLiquidacionComisiones(Guid.NewGuid(), i + 1, p)));
        return Resultado.Ok(l);
    }

    /// <summary>Anota la factura de comisiones del agente (el gasto registrado a su ficha de acreedor).</summary>
    public Resultado AnotarFacturaAgente(Guid gastoId, string? numeroFactura)
    {
        var puede = ComprobarFacturaAgente(numeroFactura);
        if (puede.EsFallo)
        {
            return puede;
        }

        GastoId = gastoId;
        NumeroFacturaAgente = Texto(numeroFactura);
        return Resultado.Ok();
    }

    /// <summary>Si se le puede anotar la factura del agente (se comprueba antes de registrar el gasto).</summary>
    public Resultado ComprobarFacturaAgente(string? numeroFactura)
    {
        if (Estado != EstadoLiquidacionComisiones.Emitida)
        {
            return Resultado.Fallo(Error.Conflicto("liquidacion_comisiones.anulada", "La liquidación está anulada."));
        }

        if (!Agente)
        {
            return Resultado.Fallo(Error.Validacion("liquidacion_comisiones.no_agente",
                "Solo un agente externo factura sus comisiones: las de un vendedor de plantilla se pagan en nómina."));
        }

        if (GastoId is not null)
        {
            return Resultado.Fallo(Error.Conflicto("liquidacion_comisiones.ya_facturada", "La liquidación ya tiene la factura del agente."));
        }

        if (Importe <= 0m)
        {
            return Resultado.Fallo(Error.Validacion("liquidacion_comisiones.a_favor_empresa",
                "La liquidación resulta a favor de la empresa: no se factura (se descuenta en la siguiente)."));
        }

        if (Texto(numeroFactura) is { Length: > LongitudMaximaNumeroFactura })
        {
            return Resultado.Fallo(Error.Validacion("liquidacion_comisiones.numero_factura_largo", "El número de la factura del agente es demasiado largo."));
        }

        return Resultado.Ok();
    }

    /// <summary>La factura del agente se anuló aparte (desde gastos): la liquidación sigue emitida, sin factura.</summary>
    public bool QuitarFacturaAgente(Guid gastoId)
    {
        if (Estado != EstadoLiquidacionComisiones.Emitida || GastoId != gastoId)
        {
            return false;
        }

        GastoId = null;
        NumeroFacturaAgente = null;
        return true;
    }

    /// <summary>Anula la liquidación: lo que liquidaba vuelve a estar pendiente.</summary>
    public Resultado Anular(string? motivo, IReloj reloj)
    {
        ArgumentNullException.ThrowIfNull(reloj);
        if (Estado == EstadoLiquidacionComisiones.Anulada)
        {
            return Resultado.Fallo(Error.Conflicto("liquidacion_comisiones.anulada", "La liquidación ya está anulada."));
        }

        var texto = Texto(motivo);
        if (texto is null)
        {
            return Resultado.Fallo(Error.Validacion("liquidacion_comisiones.sin_motivo", "Indica el motivo de la anulación de la liquidación."));
        }

        Estado = EstadoLiquidacionComisiones.Anulada;
        MotivoAnulacion = texto.Length > LongitudMaximaMotivo ? texto[..LongitudMaximaMotivo] : texto;
        AnuladaEn = reloj.AhoraUtc;
        return Resultado.Ok();
    }

    private static string? Texto(string? t) => string.IsNullOrWhiteSpace(t) ? null : t.Trim();
}
