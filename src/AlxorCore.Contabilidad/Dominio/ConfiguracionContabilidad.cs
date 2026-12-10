using AlxorCore.Nucleo.Dominio;
using AlxorCore.Nucleo.Tiempo;

namespace AlxorCore.Contabilidad.Dominio;

/// <summary>Modo de contabilidad elegido por la empresa.</summary>
public enum ModoContabilidad
{
    /// <summary>"Un libro": contabilizar registra un gasto con IVA soportado (autónomos/pymes pequeñas).</summary>
    Simple = 1,

    /// <summary>Partida doble: además del gasto, genera el asiento contable (libro diario y mayor).</summary>
    Completo = 2,
}

/// <summary>Ajustes de contabilidad de una empresa. Su clave es el propio <c>empresa_id</c>.</summary>
public sealed class ConfiguracionContabilidad : RaizAgregadoEmpresa<Guid>
{
    private ConfiguracionContabilidad()
        : base(Guid.Empty, Guid.Empty)
    {
    }

    public ConfiguracionContabilidad(Guid empresaId, ModoContabilidad modo)
        : base(empresaId, empresaId)
    {
        Modo = modo;
        LongitudSubcuenta = LongitudSubcuentaDefecto;
    }

    /// <summary>Longitud por defecto de las subcuentas de tercero (estándar ContaPlus/a3: 8 dígitos).</summary>
    public const int LongitudSubcuentaDefecto = 8;

    public const int LongitudSubcuentaMinima = 4;

    public const int LongitudSubcuentaMaxima = 12;

    public ModoContabilidad Modo { get; private set; }

    /// <summary>
    /// Si es <c>true</c>, los documentos se contabilizan automáticamente al crearse; si es
    /// <c>false</c> (por defecto), quedan <b>pendientes de contabilizar</b> a la espera de que el
    /// contable los revise y confirme (pudiendo ajustar la fecha de registro).
    /// </summary>
    public bool ContabilizacionAutomatica { get; private set; }

    /// <summary>
    /// Longitud total (dígitos) de las subcuentas individuales de cliente/proveedor/trabajador. Con
    /// raíz 430 y longitud 8, un cliente sería 43000001. Solo aplica en modo Completo; en Simple los
    /// terceros comparten la cuenta raíz (430/400/465).
    /// </summary>
    public int LongitudSubcuenta { get; private set; } = LongitudSubcuentaDefecto;

    /// <summary>
    /// Si es <c>true</c>, la <b>entrada manual</b> de asientos admite guardarlos descuadrados (debe ≠ haber),
    /// útil para correcciones o asientos en elaboración. Los asientos <b>automáticos</b> (facturas, cierre,
    /// amortizaciones…) siempre deben cuadrar. Por defecto <c>false</c>.
    /// </summary>
    public bool PermitirAsientosDescuadrados { get; private set; }

    /// <summary>
    /// Fecha de bloqueo contable: el periodo <b>hasta esta fecha, inclusive</b>, está cerrado y no
    /// admite nuevos asientos, modificaciones ni contabilizaciones con fecha igual o anterior. Es la
    /// garantía de integridad que exige una auditoría (nadie retoca un mes ya declarado). <c>null</c>
    /// significa que no hay ningún periodo bloqueado. El cierre de ejercicio es la excepción: asienta
    /// la regularización y el cierre a 31/12 aunque ese periodo esté bloqueado.
    /// </summary>
    public DateOnly? FechaBloqueo { get; private set; }

    /// <summary>Cuándo se cambió por última vez la fecha de bloqueo (el quién queda en el registro de auditoría).</summary>
    public DateTimeOffset? BloqueoActualizadoEn { get; private set; }

    public void CambiarModo(ModoContabilidad modo) => Modo = modo;

    public void CambiarContabilizacionAutomatica(bool automatica) => ContabilizacionAutomatica = automatica;

    public void CambiarLongitudSubcuenta(int longitud)
    {
        LongitudSubcuenta = Math.Clamp(longitud, LongitudSubcuentaMinima, LongitudSubcuentaMaxima);
    }

    public void CambiarPermitirDescuadres(bool permitir) => PermitirAsientosDescuadrados = permitir;

    /// <summary>
    /// Fija (o retira, con <c>null</c>) la fecha de bloqueo contable. Avanzarla cierra más periodos;
    /// retrocederla o retirarla reabre periodos (acción de administrador que queda registrada en la
    /// auditoría). Registra el instante del cambio.
    /// </summary>
    public void EstablecerBloqueo(DateOnly? fecha, IReloj reloj)
    {
        ArgumentNullException.ThrowIfNull(reloj);
        FechaBloqueo = fecha;
        BloqueoActualizadoEn = reloj.AhoraUtc;
    }

    /// <summary>¿Admite el periodo un asiento con esta fecha? Falso si cae en un periodo bloqueado.</summary>
    public bool PermiteAsientoEn(DateOnly fecha) => FechaBloqueo is not { } tope || fecha > tope;
}
