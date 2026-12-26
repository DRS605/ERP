using AlxorCore.Nucleo.Aplicacion;
using AlxorCore.Nucleo.Dominio;
using AlxorCore.Nucleo.Resultados;

namespace AlxorCore.Contabilidad.Dominio;

/// <summary>Estado de un documento en la cola de contabilización.</summary>
public enum EstadoContabilizacion
{
    /// <summary>Pendiente de que el contable lo revise y contabilice.</summary>
    Pendiente = 1,

    /// <summary>Ya contabilizado (tiene su asiento/gasto).</summary>
    Contabilizado = 2,

    /// <summary>Anulado: su documento de origen se anuló. Si estaba contabilizado, se le hizo contrasiento.</summary>
    Anulado = 3,
}

/// <summary>
/// Documento a la espera de ser contabilizado. Recoge lo necesario para que el contable lo revise en
/// un panel único, ajuste la <b>fecha de registro</b> y lo contabilice. Referencia al documento de
/// origen (factura, gasto…) sin depender de su módulo.
/// </summary>
public sealed class DocumentoPendiente : RaizAgregadoEmpresa<Guid>
{
    private DocumentoPendiente(Guid id) : base(id, Guid.Empty)
    {
        Lineas = [];
        Suplidos = [];
        Apuntes = [];
        OrigenTipo = null!;
        Referencia = null!;
        TerceroNombre = null!;
        CodigoIva = null!;
    }

    private DocumentoPendiente(Guid id, Guid empresaId, DocumentoContabilizable d, DateTimeOffset ahora)
        : base(id, empresaId)
    {
        Sentido = d.Sentido;
        OrigenTipo = d.OrigenTipo;
        OrigenId = d.OrigenId;
        Referencia = Recortar(d.Referencia, LongitudMaximaReferencia);
        TerceroId = d.TerceroId;
        TerceroNombre = Recortar(d.TerceroNombre, LongitudMaximaTercero);
        FechaDocumento = d.FechaDocumento;
        FechaRegistro = d.FechaDocumento;
        BaseImponible = d.BaseImponible;
        CodigoIva = d.CodigoIva;
        CuotaIva = d.CuotaIva;
        CuotaRecargo = d.CuotaRecargo;
        PorcentajeIrpf = d.PorcentajeIrpf;
        RetencionIrpf = d.RetencionIrpf;
        Total = d.Total;
        CuotaIgic = d.CuotaIgic;
        CuotaAutoliquidada = d.CuotaAutoliquidada;
        Lineas = d.Lineas is { Count: > 0 } lineas ? lineas.ToList() : [];
        Suplidos = d.Suplidos is { Count: > 0 } suplidos ? suplidos.ToList() : [];
        Apuntes = d.Apuntes is { Count: > 0 } apuntes ? apuntes.ToList() : [];
        BaseReconocidaPendiente = Lineas.Count > 0 ? Lineas.Sum(l => l.BaseReconocida) : d.BaseReconocidaPendiente;
        ProductoId = d.ProductoId;
        Familia = d.Familia is null ? null : Recortar(d.Familia, LongitudMaximaClasificacion);
        TipoTercero = d.TipoTercero is null ? null : Recortar(d.TipoTercero, LongitudMaximaClasificacion);
        CuentaResultado = string.IsNullOrWhiteSpace(d.CuentaResultado) ? null : Recortar(d.CuentaResultado, LongitudMaximaCuenta);
        Estado = EstadoContabilizacion.Pendiente;
        CreadoEn = ahora;
    }

    public SentidoContable Sentido { get; private set; }

    public string OrigenTipo { get; private set; }

    public Guid OrigenId { get; private set; }

    public string Referencia { get; private set; }

    public Guid? TerceroId { get; private set; }

    public string TerceroNombre { get; private set; }

    /// <summary>Fecha del documento (emisión / factura).</summary>
    public DateOnly FechaDocumento { get; private set; }

    /// <summary>Fecha con la que se registrará el asiento (editable por el contable; por defecto la del documento).</summary>
    public DateOnly FechaRegistro { get; private set; }

    public decimal BaseImponible { get; private set; }

    public string CodigoIva { get; private set; }

    public decimal CuotaIva { get; private set; }

    /// <summary>Recargo de equivalencia repercutido (incluido en <see cref="Total"/>).</summary>
    public decimal CuotaRecargo { get; private set; }

    /// <summary>Parte de <see cref="CuotaIva"/> que es IGIC: va a sus propias cuentas.</summary>
    public decimal CuotaIgic { get; private set; }

    /// <summary>En una compra, la cuota que liquida la empresa y no cobra el proveedor.</summary>
    public decimal CuotaAutoliquidada { get; private set; }

    public decimal PorcentajeIrpf { get; private set; }

    public decimal RetencionIrpf { get; private set; }

    public decimal Total { get; private set; }

    /// <summary>
    /// Base ya reconocida en «clientes, facturas pendientes de formalizar» (4309) por albaranes
    /// contabilizados. En una factura de venta indica cuánta base regularizar contra 4309 (el resto va a
    /// ingreso 7xx). 0 en el flujo normal.
    /// </summary>
    public decimal BaseReconocidaPendiente { get; private set; }

    /// <summary>
    /// La base repartida por artículos, para llevar cada línea a su cuenta. Vacía en los documentos sin artículos y en los
    /// anteriores al reparto: su base va entera a una cuenta.
    /// </summary>
    public IReadOnlyList<LineaContabilizable> Lineas { get; private set; }

    /// <summary>Lo pagado por cuenta del cliente, que está en el <see cref="Total"/> y no en la base: salda la cuenta en la que se apuntó al pagarlo.</summary>
    public IReadOnlyList<SuplidoContabilizable> Suplidos { get; private set; }

    /// <summary>Los apuntes que trae hechos (tesorería). Vacío en los documentos que reparte la contabilidad.</summary>
    public IReadOnlyList<ApunteContabilizable> Apuntes { get; private set; }

    public Guid? ProductoId { get; private set; }

    /// <summary>Familia del artículo (si aplica), para elegir la cuenta contable.</summary>
    public string? Familia { get; private set; }

    /// <summary>Tipo/categoría del tercero (si aplica), para elegir la cuenta contable.</summary>
    public string? TipoTercero { get; private set; }

    /// <summary>
    /// Cuenta de gasto o ingreso de este documento: la de las condiciones del proveedor en la empresa o la que ponga el
    /// contable (<see cref="CuentaManual"/>). La del proveedor cubre las líneas cuyo artículo y familias no tienen cuenta;
    /// la del contable, todo el documento. Null = la de los artículos o las reglas.
    /// </summary>
    public string? CuentaResultado { get; private set; }

    /// <summary>El contable fijó <see cref="CuentaResultado"/> para este documento: toda la base va a ella.</summary>
    public bool CuentaManual { get; private set; }

    public EstadoContabilizacion Estado { get; private set; }

    public Guid? AsientoId { get; private set; }

    /// <summary>
    /// Por qué no se pudo contabilizar la última vez (periodo cerrado, asiento descuadrado…), o null.
    /// Se limpia al contabilizarlo. Así el contable ve en el panel qué falla sin reintentar a ciegas.
    /// </summary>
    public string? UltimoError { get; private set; }

    /// <summary>Longitud máxima del motivo guardado.</summary>
    public const int LongitudMaximaError = 500;

    /// <summary>Longitudes de las columnas de texto: lo que las supera se recorta para no perder el documento.</summary>
    public const int LongitudMaximaReferencia = 80;

    public const int LongitudMaximaTercero = 200;

    public const int LongitudMaximaClasificacion = 80;

    /// <summary>Longitud máxima de <see cref="CuentaResultado"/> (la de un código de cuenta del plan).</summary>
    public const int LongitudMaximaCuenta = Cuenta.LongitudMaximaCodigo;

    public DateTimeOffset CreadoEn { get; private set; }

    public static DocumentoPendiente Crear(Guid empresaId, DocumentoContabilizable d, DateTimeOffset ahora)
    {
        ArgumentNullException.ThrowIfNull(d);
        return new DocumentoPendiente(Guid.NewGuid(), empresaId, d, ahora);
    }

    public Resultado CambiarFechaRegistro(DateOnly fecha)
    {
        if (Estado != EstadoContabilizacion.Pendiente)
        {
            return Resultado.Fallo(Error.Conflicto("pendiente.ya_contabilizado", "El documento ya está contabilizado."));
        }

        FechaRegistro = fecha;
        return Resultado.Ok();
    }

    /// <summary>
    /// Fija la cuenta de gasto o ingreso de este documento, para toda su base (null o vacía = la de sus artículos o la de
    /// las reglas de contabilización). Solo mientras está pendiente; que exista en el plan lo comprueba quien la cambia.
    /// </summary>
    public Resultado CambiarCuentaResultado(string? cuenta)
    {
        if (Estado != EstadoContabilizacion.Pendiente)
        {
            return Resultado.Fallo(Error.Conflicto("pendiente.ya_contabilizado", "El documento ya está contabilizado."));
        }

        var codigo = string.IsNullOrWhiteSpace(cuenta) ? null : cuenta.Trim();
        if (codigo is not null && (codigo.Length is < 3 or > LongitudMaximaCuenta || !codigo.All(char.IsAsciiDigit)))
        {
            return Resultado.Fallo(Error.Validacion("pendiente.cuenta_invalida",
                $"La cuenta «{codigo}» no es válida: han de ser de 3 a {LongitudMaximaCuenta} dígitos."));
        }

        CuentaResultado = codigo;
        CuentaManual = codigo is not null;
        return Resultado.Ok();
    }

    public Resultado MarcarContabilizado(Guid? asientoId)
    {
        if (Estado != EstadoContabilizacion.Pendiente)
        {
            return Resultado.Fallo(Error.Conflicto("pendiente.ya_contabilizado", "El documento ya está contabilizado."));
        }

        Estado = EstadoContabilizacion.Contabilizado;
        AsientoId = asientoId;
        UltimoError = null;
        return Resultado.Ok();
    }

    /// <summary>Anota por qué falló el último intento de contabilizarlo. El documento sigue pendiente.</summary>
    public void RegistrarError(string mensaje)
    {
        var texto = string.IsNullOrWhiteSpace(mensaje) ? "Error desconocido al contabilizar." : mensaje.Trim();
        UltimoError = texto.Length > LongitudMaximaError ? texto[..LongitudMaximaError] : texto;
    }

    /// <summary>
    /// Anula el documento pendiente (su origen se anuló). Si estaba contabilizado, el llamador habrá
    /// creado el contrasiento que lo revierte. Idempotente: si ya está anulado, no hace nada.
    /// </summary>
    public void Anular()
    {
        if (Estado == EstadoContabilizacion.Anulado)
        {
            return;
        }

        Estado = EstadoContabilizacion.Anulado;
    }

    private static string Recortar(string? texto, int maximo)
    {
        var limpio = (texto ?? string.Empty).Trim();
        return limpio.Length > maximo ? limpio[..maximo] : limpio;
    }
}
