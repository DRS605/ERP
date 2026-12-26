using AlxorCore.Nucleo.Dominio;
using AlxorCore.Nucleo.Resultados;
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
    /// Si es <c>true</c>, al emitir un <b>albarán de venta</b> se reconoce la venta por anticipado
    /// (asiento Debe 4309 «clientes, facturas pendientes de formalizar» / Haber ingreso, por la base,
    /// sin IVA); la factura posterior regulariza (430 / 4309) y añade el IVA, sin duplicar el ingreso.
    /// Por defecto <c>false</c> (solo la factura contabiliza). Solo aplica en modo Completo.
    /// </summary>
    public bool ContabilizarAlbaranes { get; private set; }

    /// <summary>
    /// Los cobros, los pagos, los traspasos y los cierres de caja generan su asiento (572/570 contra 430/400…). Activado en las empresas nuevas; en las que
    /// ya existían, a elección suya: podían estar apuntándolos directamente en el diario. Solo aplica en modo Completo.
    /// </summary>
    public bool ContabilizarTesoreria { get; private set; } = true;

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

    /// <summary>Longitud máxima admitida para una raíz de tercero (debe dejar sitio a la secuencia).</summary>
    public const int LongitudRaizMaxima = LongitudSubcuentaMaxima - 1;

    /// <summary>
    /// Raíz contable de las subcuentas de <b>cliente</b> para esta empresa. <c>null</c> usa el valor del
    /// PGC (430). Si se personaliza, debe <b>empezar por la raíz estándar</b> (p. ej. 4300) para que
    /// las subcuentas sigan agregándose bajo el mismo grupo del plan y los informes no se vean afectados.
    /// </summary>
    public string? RaizClientes { get; private set; }

    /// <summary>Raíz de subcuentas de <b>proveedor</b>. <c>null</c> usa el valor del PGC (400).</summary>
    public string? RaizProveedores { get; private set; }

    /// <summary>Raíz de subcuentas de <b>acreedor</b>. <c>null</c> usa el valor del PGC (410).</summary>
    public string? RaizAcreedores { get; private set; }

    /// <summary>Raíz de subcuentas de <b>trabajador</b>. <c>null</c> usa el valor del PGC (465).</summary>
    public string? RaizTrabajadores { get; private set; }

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

    public void CambiarContabilizarAlbaranes(bool contabilizar) => ContabilizarAlbaranes = contabilizar;

    public void CambiarContabilizarTesoreria(bool contabilizar) => ContabilizarTesoreria = contabilizar;

    public void CambiarLongitudSubcuenta(int longitud)
    {
        LongitudSubcuenta = Math.Clamp(longitud, LongitudSubcuentaMinima, LongitudSubcuentaMaxima);
    }

    public void CambiarPermitirDescuadres(bool permitir) => PermitirAsientosDescuadrados = permitir;

    /// <summary>
    /// Personaliza (o restablece, con <c>null</c>) las raíces contables de los tipos de tercero. Cada
    /// raíz se valida contra su valor estándar del PGC (<paramref name="clientes"/>.defecto, etc.): si se
    /// indica, debe ser numérica, empezar por la raíz estándar y no superar <see cref="LongitudRaizMaxima"/>
    /// dígitos. Un valor igual al estándar (o vacío) equivale a <c>null</c> (sin personalizar). Validación
    /// atómica: si alguna falla no se cambia ninguna.
    /// </summary>
    public Resultado CambiarRaices(
        (string? Valor, string Defecto) clientes,
        (string? Valor, string Defecto) proveedores,
        (string? Valor, string Defecto) acreedores,
        (string? Valor, string Defecto) trabajadores)
    {
        var c = NormalizarRaiz(clientes.Valor, clientes.Defecto, "clientes");
        if (c.EsFallo) { return Resultado.Fallo(c.Error); }
        var p = NormalizarRaiz(proveedores.Valor, proveedores.Defecto, "proveedores");
        if (p.EsFallo) { return Resultado.Fallo(p.Error); }
        var a = NormalizarRaiz(acreedores.Valor, acreedores.Defecto, "acreedores");
        if (a.EsFallo) { return Resultado.Fallo(a.Error); }
        var t = NormalizarRaiz(trabajadores.Valor, trabajadores.Defecto, "trabajadores");
        if (t.EsFallo) { return Resultado.Fallo(t.Error); }

        RaizClientes = c.Valor;
        RaizProveedores = p.Valor;
        RaizAcreedores = a.Valor;
        RaizTrabajadores = t.Valor;
        return Resultado.Ok();
    }

    /// <summary>Normaliza una raíz: <c>null</c>/vacía/igual al estándar → <c>null</c>; si no, valida formato.</summary>
    private static Resultado<string?> NormalizarRaiz(string? valor, string defecto, string campo)
    {
        var v = valor?.Trim();
        if (string.IsNullOrEmpty(v) || v == defecto)
        {
            return Resultado.Ok<string?>(null);
        }

        if (!v.All(char.IsDigit))
        {
            return Resultado.Fallo<string?>(Error.Validacion("contabilidad.raiz_invalida", $"La raíz de {campo} debe ser numérica."));
        }

        if (!v.StartsWith(defecto, StringComparison.Ordinal))
        {
            return Resultado.Fallo<string?>(Error.Validacion("contabilidad.raiz_fuera_grupo", $"La raíz de {campo} debe empezar por {defecto} (el grupo del PGC) para no afectar a los informes."));
        }

        if (v.Length > LongitudRaizMaxima)
        {
            return Resultado.Fallo<string?>(Error.Validacion("contabilidad.raiz_larga", $"La raíz de {campo} no puede superar {LongitudRaizMaxima} dígitos."));
        }

        return Resultado.Ok<string?>(v);
    }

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
