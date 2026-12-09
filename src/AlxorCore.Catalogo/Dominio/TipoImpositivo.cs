using AlxorCore.Nucleo.Dominio;
using AlxorCore.Nucleo.Resultados;
using AlxorCore.Nucleo.Tiempo;

namespace AlxorCore.Catalogo.Dominio;

/// <summary>Territorio de aplicación del impuesto indirecto (determina IVA vs IGIC/IPSI y las operaciones exteriores).</summary>
public enum TerritorioIva
{
    /// <summary>Península y Baleares (IVA peninsular).</summary>
    Peninsular = 1,

    /// <summary>Canarias (IGIC).</summary>
    Canarias = 2,

    /// <summary>Ceuta y Melilla (IPSI).</summary>
    CeutaMelilla = 3,

    /// <summary>Operación intracomunitaria (entrega/adquisición en otro Estado miembro).</summary>
    Intracomunitario = 4,

    /// <summary>Operación con terceros países (importación/exportación).</summary>
    Extracomunitario = 5,
}

/// <summary>Régimen de IVA bajo el que se declara la operación (afecta a libros y modelos).</summary>
public enum RegimenIva
{
    /// <summary>Régimen general.</summary>
    General = 1,

    /// <summary>Recargo de equivalencia (minoristas).</summary>
    RecargoEquivalencia = 2,

    /// <summary>Régimen especial de la agricultura, ganadería y pesca (REAGP).</summary>
    AgriculturaREAGP = 3,

    /// <summary>Régimen especial del criterio de caja (RECC).</summary>
    CriterioCaja = 4,

    /// <summary>Régimen simplificado (módulos).</summary>
    Simplificado = 5,

    /// <summary>Régimen especial de bienes usados, agencias de viajes u oro de inversión (margen).</summary>
    Especial = 6,
}

/// <summary>Libro registro de IVA al que se lleva la operación.</summary>
public enum LibroIva
{
    /// <summary>IVA repercutido: libro de facturas <b>emitidas</b> (ventas).</summary>
    Repercutido = 1,

    /// <summary>IVA soportado: libro de facturas <b>recibidas</b> (compras/gastos).</summary>
    Soportado = 2,
}

/// <summary>
/// <b>Tipo impositivo</b>: el porcentaje de un <see cref="TipoIva"/> <i>vigente en un centro y desde una
/// fecha</i>, con su cableado fiscal-contable completo. A diferencia del tipo de IVA (que es la
/// cabecera: código, clase, exento/IGIC/ISP), el tipo impositivo es la <b>serie histórica</b>: el 21 %
/// no es un número fijo sino «21 % desde 01/09/2012»; al refacturar una operación antigua se aplica el
/// tipo que regía entonces. Permite además varios tipos por centro (p. ej. IGIC en Canarias) y guarda
/// las cuentas contables (IVA, recargo, gastos/ingresos) que convierten la factura en asiento.
/// </summary>
public sealed class TipoImpositivo : RaizAgregadoEmpresa<Guid>
{
    public const int LongitudMaximaCuenta = 20;
    public const decimal PorcentajeMaximo = 100m;

    private TipoImpositivo(Guid id)
        : base(id, Guid.Empty)
    {
    }

    private TipoImpositivo(Guid id, Guid empresaId, Guid tipoIvaId, Guid? centroId, DateOnly fechaAplicacion, int orden,
        decimal porcentajeIva, decimal porcentajeRecargo, TerritorioIva territorio, RegimenIva regimen, LibroIva libro,
        bool esDeducible, bool esOperacionAsimilada, string? cuentaIva, string? cuentaRecargo, string? cuentaGastosIngresos, DateTimeOffset ahora)
        : base(id, empresaId)
    {
        TipoIvaId = tipoIvaId;
        CentroId = centroId;
        FechaAplicacion = fechaAplicacion;
        Orden = orden;
        PorcentajeIva = porcentajeIva;
        PorcentajeRecargo = porcentajeRecargo;
        Territorio = territorio;
        Regimen = regimen;
        Libro = libro;
        EsDeducible = esDeducible;
        EsOperacionAsimilada = esOperacionAsimilada;
        CuentaIva = cuentaIva;
        CuentaRecargo = cuentaRecargo;
        CuentaGastosIngresos = cuentaGastosIngresos;
        CreadoEn = ahora;
        ActualizadoEn = ahora;
    }

    /// <summary>Tipo de IVA (cabecera) al que pertenece este tipo impositivo.</summary>
    public Guid TipoIvaId { get; private set; }

    /// <summary>Centro contable para el que rige. Null = general (todos los centros de la empresa).</summary>
    public Guid? CentroId { get; private set; }

    /// <summary>Fecha desde la que rige este tipo (el vigente es el de mayor fecha ≤ fecha de operación).</summary>
    public DateOnly FechaAplicacion { get; private set; }

    /// <summary>Orden de la línea dentro del conjunto centro+fecha (permite varias líneas, p. ej. tramos).</summary>
    public int Orden { get; private set; }

    public decimal PorcentajeIva { get; private set; }

    public decimal PorcentajeRecargo { get; private set; }

    public TerritorioIva Territorio { get; private set; }

    public RegimenIva Regimen { get; private set; }

    public LibroIva Libro { get; private set; }

    /// <summary>¿El IVA soportado es deducible? (prorrata; solo relevante en el libro de soportado).</summary>
    public bool EsDeducible { get; private set; }

    /// <summary>Operación asimilada (marca para los modelos informativos).</summary>
    public bool EsOperacionAsimilada { get; private set; }

    /// <summary>Código de la cuenta contable de IVA (4770/4720…). Null hasta configurar contabilidad.</summary>
    public string? CuentaIva { get; private set; }

    /// <summary>Código de la cuenta de recargo de equivalencia. Null si no aplica.</summary>
    public string? CuentaRecargo { get; private set; }

    /// <summary>Código de la cuenta de gastos/ingresos por defecto para la base. Null si no se fija aquí.</summary>
    public string? CuentaGastosIngresos { get; private set; }

    public DateTimeOffset CreadoEn { get; private set; }

    public DateTimeOffset ActualizadoEn { get; private set; }

    public static Resultado<TipoImpositivo> Crear(Guid empresaId, Guid tipoIvaId, Guid? centroId, DateOnly fechaAplicacion, int orden,
        decimal porcentajeIva, decimal porcentajeRecargo, TerritorioIva territorio, RegimenIva regimen, LibroIva libro,
        bool esDeducible, bool esOperacionAsimilada, string? cuentaIva, string? cuentaRecargo, string? cuentaGastosIngresos, IReloj reloj)
    {
        ArgumentNullException.ThrowIfNull(reloj);

        if (tipoIvaId == Guid.Empty)
        {
            return Resultado.Fallo<TipoImpositivo>(Error.Validacion("tipoimpositivo.tipoiva_requerido", "Falta el tipo de IVA."));
        }

        var error = Validar(porcentajeIva, porcentajeRecargo);
        if (error is not null)
        {
            return Resultado.Fallo<TipoImpositivo>(error);
        }

        return Resultado.Ok(new TipoImpositivo(Guid.NewGuid(), empresaId, tipoIvaId, NormalizarCentro(centroId), fechaAplicacion, orden <= 0 ? 1 : orden,
            porcentajeIva, porcentajeRecargo, territorio, regimen, libro, esDeducible, esOperacionAsimilada,
            NormalizarCuenta(cuentaIva), NormalizarCuenta(cuentaRecargo), NormalizarCuenta(cuentaGastosIngresos), reloj.AhoraUtc));
    }

    public Resultado Actualizar(Guid? centroId, DateOnly fechaAplicacion, int orden, decimal porcentajeIva, decimal porcentajeRecargo,
        TerritorioIva territorio, RegimenIva regimen, LibroIva libro, bool esDeducible, bool esOperacionAsimilada,
        string? cuentaIva, string? cuentaRecargo, string? cuentaGastosIngresos, IReloj reloj)
    {
        ArgumentNullException.ThrowIfNull(reloj);

        var error = Validar(porcentajeIva, porcentajeRecargo);
        if (error is not null)
        {
            return Resultado.Fallo(error);
        }

        CentroId = NormalizarCentro(centroId);
        FechaAplicacion = fechaAplicacion;
        Orden = orden <= 0 ? 1 : orden;
        PorcentajeIva = porcentajeIva;
        PorcentajeRecargo = porcentajeRecargo;
        Territorio = territorio;
        Regimen = regimen;
        Libro = libro;
        EsDeducible = esDeducible;
        EsOperacionAsimilada = esOperacionAsimilada;
        CuentaIva = NormalizarCuenta(cuentaIva);
        CuentaRecargo = NormalizarCuenta(cuentaRecargo);
        CuentaGastosIngresos = NormalizarCuenta(cuentaGastosIngresos);
        ActualizadoEn = reloj.AhoraUtc;
        return Resultado.Ok();
    }

    private static Error? Validar(decimal porcentajeIva, decimal porcentajeRecargo)
    {
        if (porcentajeIva is < 0m or > PorcentajeMaximo || porcentajeRecargo is < 0m or > PorcentajeMaximo)
        {
            return Error.Validacion("tipoimpositivo.porcentaje_invalido", "El porcentaje no es válido.");
        }

        return null;
    }

    private static Guid? NormalizarCentro(Guid? centroId) => centroId is { } c && c != Guid.Empty ? c : null;

    private static string? NormalizarCuenta(string? cuenta)
    {
        if (string.IsNullOrWhiteSpace(cuenta))
        {
            return null;
        }

        var limpio = cuenta.Trim();
        return limpio.Length > LongitudMaximaCuenta ? limpio[..LongitudMaximaCuenta] : limpio;
    }
}
