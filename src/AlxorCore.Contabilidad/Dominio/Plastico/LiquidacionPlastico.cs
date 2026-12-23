using AlxorCore.Nucleo.Comun;
using AlxorCore.Nucleo.Dominio;
using AlxorCore.Nucleo.Resultados;
using AlxorCore.Nucleo.Tiempo;

namespace AlxorCore.Contabilidad.Dominio.Plastico;

/// <summary>Qué se hace con el resultado.</summary>
public enum DestinoPlastico
{
    Ingresar = 1,

    /// <summary>Cero: no hay nada que ingresar ni a favor.</summary>
    SinCuota = 2,

    /// <summary>Queda a favor para los cuatro años siguientes (art. 80.3 de la Ley 7/2022).</summary>
    Compensar = 3,

    /// <summary>Se pide que lo devuelvan: solo en el último periodo del año, o en el A22 (arts. 80.4 y 81).</summary>
    Devolver = 4,
}

public enum EstadoLiquidacionPlastico
{
    Presentada = 1,
    Anulada = 2,
}

/// <summary>Lo que se usa del saldo que quedó a favor en otra declaración.</summary>
public sealed record CompensacionPlastico(Guid LiquidacionId, string Periodo, decimal Importe);

/// <summary>Con qué se presenta una declaración.</summary>
/// <param name="Justificante">El número que da la Agencia Tributaria al presentarla.</param>
/// <param name="Nrc">El del ingreso en el banco.</param>
/// <param name="Iban">La cuenta en la que se paga por domiciliación o se recibe la devolución.</param>
public sealed record DatosPresentacionPlastico(DateOnly Fecha, DestinoPlastico Destino, string? Justificante, string? Nrc, string? Iban);

/// <summary>
/// Una declaración del impuesto sobre los envases de plástico ya presentada, con el libro y las casillas de ese día. No se cambia: si estaba mal,
/// se anula y se vuelve a presentar.
/// </summary>
public sealed class LiquidacionPlastico : RaizAgregadoEmpresa<Guid>
{
    /// <summary>Origen de sus asientos en el diario.</summary>
    public const string Origen = "Plastico";

    public const int LongitudMaximaJustificante = 30;

    private LiquidacionPlastico(Guid id)
        : base(id, Guid.Empty)
    {
        Periodo = null!;
        Cip = null!;
    }

    private LiquidacionPlastico(Guid id, Guid empresaId, ActividadPlastico actividad, PeriodoPlastico periodo, string cip, CasillasPlastico casillas,
        IReadOnlyList<AsientoPlastico> libro, IReadOnlyList<CompensacionPlastico> compensaciones, DatosPresentacionPlastico datos, DateTimeOffset ahora)
        : base(id, empresaId)
    {
        Actividad = actividad;
        Ejercicio = periodo.Ejercicio;
        Periodo = periodo.Codigo;
        Desde = periodo.Desde;
        Hasta = periodo.Hasta;
        Cip = cip;
        Kg = casillas.Kg;
        KgNoReciclado = casillas.KgNoReciclado;
        Tipo = casillas.Tipo;
        Cuota = casillas.Cuota;
        Deduccion = casillas.Deduccion;
        Compensacion = casillas.Compensacion;
        Resultado = casillas.Resultado;
        Libro = libro;
        Compensaciones = compensaciones;
        Fecha = datos.Fecha;
        Destino = datos.Destino;
        Justificante = datos.Justificante;
        Nrc = datos.Nrc;
        Iban = datos.Iban;
        CreadoEn = ahora;
    }

    public ActividadPlastico Actividad { get; private set; }

    public int Ejercicio { get; private set; }

    /// <summary>1T a 4T o 1 a 12.</summary>
    public string Periodo { get; private set; }

    public DateOnly Desde { get; private set; }

    public DateOnly Hasta { get; private set; }

    public string Cip { get; private set; }

    public decimal Kg { get; private set; }

    public decimal KgNoReciclado { get; private set; }

    public decimal Tipo { get; private set; }

    public decimal Cuota { get; private set; }

    public decimal Deduccion { get; private set; }

    public decimal Compensacion { get; private set; }

    public decimal Resultado { get; private set; }

    public DestinoPlastico Destino { get; private set; }

    /// <summary>El día en que se presentó.</summary>
    public DateOnly Fecha { get; private set; }

    public string? Justificante { get; private set; }

    public string? Nrc { get; private set; }

    public string? Iban { get; private set; }

    public IReadOnlyList<AsientoPlastico> Libro { get; private set; } = [];

    public IReadOnlyList<CompensacionPlastico> Compensaciones { get; private set; } = [];

    public EstadoLiquidacionPlastico Estado { get; private set; } = EstadoLiquidacionPlastico.Presentada;

    /// <summary>El asiento del diario. Null si se presentó sin contabilizar.</summary>
    public Guid? AsientoId { get; private set; }

    public int? AsientoNumero { get; private set; }

    /// <summary>El día en que se pagó o se cobró.</summary>
    public DateOnly? FechaPago { get; private set; }

    public Guid? PagoId { get; private set; }

    public int? PagoNumero { get; private set; }

    public DateTimeOffset CreadoEn { get; private set; }

    /// <summary>Hay algo que pagar o que cobrar.</summary>
    public bool SePaga => Destino is DestinoPlastico.Ingresar or DestinoPlastico.Devolver;

    public static Resultado<LiquidacionPlastico> Presentar(Guid empresaId, ActividadPlastico actividad, PeriodoPlastico periodo, string? cip, CasillasPlastico casillas,
        IReadOnlyList<AsientoPlastico> libro, IReadOnlyList<CompensacionPlastico> compensaciones, DatosPresentacionPlastico datos, IReloj reloj)
    {
        ArgumentNullException.ThrowIfNull(periodo);
        ArgumentNullException.ThrowIfNull(casillas);
        ArgumentNullException.ThrowIfNull(datos);
        ArgumentNullException.ThrowIfNull(reloj);
        var iban = CuentaIban.Revisar(datos.Iban);
        var (justificante, nrc) = (Limpio(datos.Justificante), Limpio(datos.Nrc));
        Error? error =
            cip is null ? Error.Validacion("plastico.sin_cip", $"Falta el CIP de la empresa como {(actividad == ActividadPlastico.Fabricante ? "fabricante" : "adquirente")}: ponlo en Datos del impuesto.")
            : periodo.Hasta >= reloj.Hoy ? Error.Conflicto("plastico.periodo_abierto", $"El periodo {periodo} acaba el {periodo.Hasta:dd/MM/yyyy}: hasta entonces puede cambiar.")
            : datos.Fecha <= periodo.Hasta || datos.Fecha > reloj.Hoy ? Error.Validacion("plastico.fecha_presentacion", $"La fecha de presentación ha de estar entre el {periodo.Hasta.AddDays(1):dd/MM/yyyy} y hoy.")
            : !DestinosPosibles(actividad, periodo, casillas.Resultado).Contains(datos.Destino) ? Error.Validacion("plastico.destino", MotivoDestino(actividad, periodo, casillas.Resultado))
            : justificante?.Length > LongitudMaximaJustificante || nrc?.Length > LongitudMaximaJustificante ? Error.Validacion("plastico.justificante", $"El número de justificante y el NRC no pueden pasar de {LongitudMaximaJustificante} caracteres.")
            : iban.EsFallo ? iban.Error
            : null;
        return error is not null
            ? Nucleo.Resultados.Resultado.Fallo<LiquidacionPlastico>(error)
            : Nucleo.Resultados.Resultado.Ok(new LiquidacionPlastico(Guid.NewGuid(), empresaId, actividad, periodo, cip!, casillas, libro, compensaciones,
                datos with { Justificante = justificante, Nrc = nrc, Iban = iban.Valor }, reloj.AhoraUtc));
    }

    /// <summary>Lo que se puede hacer con ese resultado.</summary>
    public static IReadOnlyList<DestinoPlastico> DestinosPosibles(ActividadPlastico actividad, PeriodoPlastico periodo, decimal resultado)
    {
        ArgumentNullException.ThrowIfNull(periodo);
        return resultado > 0m ? [DestinoPlastico.Ingresar]
            : actividad == ActividadPlastico.Devolucion ? (resultado < 0m ? [DestinoPlastico.Devolver] : [])
            : resultado == 0m ? [DestinoPlastico.SinCuota]
            : periodo.EsElUltimoDelAnio ? [DestinoPlastico.Compensar, DestinoPlastico.Devolver]
            : [DestinoPlastico.Compensar];
    }

    /// <summary>Apunta el número de justificante o el NRC que faltaba.</summary>
    public Resultado Completar(string? justificante, string? nrc)
    {
        var (uno, otro) = (Limpio(justificante), Limpio(nrc));
        if (uno?.Length > LongitudMaximaJustificante || otro?.Length > LongitudMaximaJustificante)
        {
            return Nucleo.Resultados.Resultado.Fallo(Error.Validacion("plastico.justificante", $"El número de justificante y el NRC no pueden pasar de {LongitudMaximaJustificante} caracteres."));
        }

        (Justificante, Nrc) = (uno, otro);
        return Nucleo.Resultados.Resultado.Ok();
    }

    public void Contabilizada(Asiento asiento)
    {
        ArgumentNullException.ThrowIfNull(asiento);
        (AsientoId, AsientoNumero) = (asiento.Id, asiento.Numero);
    }

    /// <summary>Apunta que se pagó o se cobró, con su asiento si la empresa los lleva.</summary>
    public Resultado Pagar(DateOnly fecha, Asiento? asiento, DateOnly hoy)
    {
        Error? error = Estado == EstadoLiquidacionPlastico.Anulada ? Error.Conflicto("plastico.anulada", "Esa declaración está anulada.")
            : !SePaga ? Error.Conflicto("plastico.sin_pago", "Esa declaración no tiene nada que pagar ni que cobrar.")
            : FechaPago is not null ? Error.Conflicto("plastico.ya_pagada", $"Ya está apuntado: {(Destino == DestinoPlastico.Ingresar ? "se pagó" : "se cobró")} el {FechaPago:dd/MM/yyyy}.")
            : fecha <= Hasta || fecha > hoy ? Error.Validacion("plastico.fecha_pago", $"La fecha ha de estar entre el {Hasta.AddDays(1):dd/MM/yyyy} y hoy.")
            : null;
        if (error is not null)
        {
            return Nucleo.Resultados.Resultado.Fallo(error);
        }

        (FechaPago, PagoId, PagoNumero) = (fecha, asiento?.Id, asiento?.Numero);
        return Nucleo.Resultados.Resultado.Ok();
    }

    public void Anular() => Estado = EstadoLiquidacionPlastico.Anulada;

    private static string MotivoDestino(ActividadPlastico actividad, PeriodoPlastico periodo, decimal resultado) =>
        resultado > 0m ? "Sale a ingresar: no se puede compensar ni devolver."
        : actividad == ActividadPlastico.Devolucion ? "No hay nada que pedir en ese trimestre."
        : resultado == 0m ? "Sale a cero: no hay nada que ingresar ni a favor."
        : periodo.EsElUltimoDelAnio ? "Sale a favor: elige si lo compensas o pides que te lo devuelvan."
        : "Sale a favor y solo se puede compensar: la devolución se pide en la última declaración del año (art. 80.4 de la Ley 7/2022).";

    private static string? Limpio(string? texto) => texto?.Trim() is { Length: > 0 } t ? t : null;
}
