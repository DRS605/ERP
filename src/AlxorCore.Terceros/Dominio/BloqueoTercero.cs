using AlxorCore.Nucleo.Dominio;
using AlxorCore.Nucleo.Resultados;
using AlxorCore.Nucleo.Tiempo;

namespace AlxorCore.Terceros.Dominio;

/// <summary>
/// Proceso que un bloqueo de tercero impide o sobre el que avisa (el TipoBloqueo de Hispatec). Los tres
/// primeros son grupos: <see cref="Ventas"/> cubre presupuestos, pedidos, albaranes y facturas de venta;
/// <see cref="Compras"/>, pedidos, recepciones y facturas de compra; <see cref="Todo"/>, cualquier operación,
/// cobros y pagos incluidos. Los demás afectan solo a su operación. Los valores se guardan por nombre.
/// </summary>
public enum ProcesoBloqueado
{
    /// <summary>Todas las ventas: presupuestos, pedidos, albaranes y facturas (también tickets y recurrentes).</summary>
    Ventas = 1,

    /// <summary>Todas las compras: pedidos, recepciones y facturas de compra o gastos.</summary>
    Compras = 2,

    /// <summary>Cualquier operación con el tercero: ventas, compras, cobros por remesa y pagos.</summary>
    Todo = 3,

    /// <summary>Presupuestos (ofertas) de venta.</summary>
    Presupuestos = 10,

    /// <summary>Pedidos de venta, también los que salen de un presupuesto.</summary>
    PedidosVenta = 11,

    /// <summary>Albaranes de venta (entregas de un pedido).</summary>
    AlbaranesVenta = 12,

    /// <summary>Facturas de venta: directas, de un pedido, tickets nominativos y recurrentes.</summary>
    FacturasVenta = 13,

    /// <summary>Girarle recibos: sus vencimientos no entran en remesas de adeudo (SEPA ni Cuaderno 19).</summary>
    Cobros = 14,

    /// <summary>Pedidos de compra.</summary>
    PedidosCompra = 20,

    /// <summary>Recepciones de mercancía (albaranes de compra).</summary>
    RecepcionesCompra = 21,

    /// <summary>Facturas de compra y gastos (también los que factura un pedido de compra).</summary>
    FacturasCompra = 22,

    /// <summary>Pagarle: registrar pagos, transferencias, confirming y pagos automáticos al contado.</summary>
    Pagos = 23,
}

/// <summary>Qué hace un bloqueo cuando aplica: vetar la operación o solo avisar (TipoBloqueo bloqueo/aviso de Hispatec).</summary>
public enum NivelBloqueo
{
    /// <summary>Impide la operación; el motivo es el mensaje de error.</summary>
    Bloqueo = 1,

    /// <summary>Deja hacer la operación y muestra el motivo como aviso.</summary>
    Aviso = 2,
}

/// <summary>Lado del tercero al que afecta un proceso: venta (cliente), compra (proveedor) o los dos.</summary>
public enum AmbitoBloqueo
{
    Venta = 1,
    Compra = 2,
    Todo = 3,
}

/// <summary>Reglas de los procesos de bloqueo: qué operaciones cubre cada uno y cómo se nombran.</summary>
public static class ProcesosBloqueo
{
    /// <summary>¿Un bloqueo del proceso <paramref name="bloqueado"/> afecta a la operación <paramref name="operacion"/>?</summary>
    public static bool Cubre(ProcesoBloqueado bloqueado, ProcesoBloqueado operacion) =>
        bloqueado == operacion || bloqueado switch
        {
            ProcesoBloqueado.Todo => true,
            ProcesoBloqueado.Ventas => operacion is ProcesoBloqueado.Presupuestos or ProcesoBloqueado.PedidosVenta
                or ProcesoBloqueado.AlbaranesVenta or ProcesoBloqueado.FacturasVenta,
            ProcesoBloqueado.Compras => operacion is ProcesoBloqueado.PedidosCompra or ProcesoBloqueado.RecepcionesCompra
                or ProcesoBloqueado.FacturasCompra,
            _ => false,
        };

    /// <summary>A qué lado del tercero afecta el proceso.</summary>
    public static AmbitoBloqueo Ambito(ProcesoBloqueado proceso) => proceso switch
    {
        ProcesoBloqueado.Todo => AmbitoBloqueo.Todo,
        ProcesoBloqueado.Compras or ProcesoBloqueado.PedidosCompra or ProcesoBloqueado.RecepcionesCompra
            or ProcesoBloqueado.FacturasCompra or ProcesoBloqueado.Pagos => AmbitoBloqueo.Compra,
        _ => AmbitoBloqueo.Venta,
    };

    /// <summary>Nombre del proceso en minúsculas, para componer mensajes («bloqueado para …»).</summary>
    public static string Nombre(ProcesoBloqueado proceso) => proceso switch
    {
        ProcesoBloqueado.Ventas => "ventas",
        ProcesoBloqueado.Compras => "compras",
        ProcesoBloqueado.Todo => "cualquier operación",
        ProcesoBloqueado.Presupuestos => "presupuestos",
        ProcesoBloqueado.PedidosVenta => "pedidos de venta",
        ProcesoBloqueado.AlbaranesVenta => "albaranes de venta",
        ProcesoBloqueado.FacturasVenta => "facturas de venta",
        ProcesoBloqueado.Cobros => "cobros por remesa",
        ProcesoBloqueado.PedidosCompra => "pedidos de compra",
        ProcesoBloqueado.RecepcionesCompra => "recepciones de compra",
        ProcesoBloqueado.FacturasCompra => "facturas de compra",
        ProcesoBloqueado.Pagos => "pagos",
        _ => proceso.ToString(),
    };
}

/// <summary>
/// <b>Bloqueo de un tercero por proceso en una empresa</b> (ClienteBloqueos/ProveedorBloqueos de Hispatec).
/// Durante su vigencia (<see cref="FechaInicio"/>–<see cref="FechaFin"/>) impide operar con el
/// <see cref="SujetoId"/> (la identidad compartida de cliente y proveedor) en <see cref="Proceso"/> o, si su
/// <see cref="Nivel"/> es <see cref="NivelBloqueo.Aviso"/>, deja operar mostrando el <see cref="Motivo"/>
/// (obligatorio). No mira importes, como el límite de riesgo: veta o avisa. Levantarlo no lo borra: queda
/// el histórico con quién lo puso y quién lo levantó.
/// </summary>
public sealed class BloqueoTercero : RaizAgregadoEmpresa<Guid>
{
    public const int LongitudMaximaMotivo = 400;
    public const int LongitudMaximaUsuario = 120;

    private BloqueoTercero(Guid id)
        : base(id, Guid.Empty)
    {
        Motivo = null!;
    }

    private BloqueoTercero(Guid id, Guid empresaId, Guid sujetoId, ProcesoBloqueado proceso, NivelBloqueo nivel, string motivo,
        DateOnly? fechaInicio, DateOnly? fechaFin, string? creadoPor, DateTimeOffset ahora)
        : base(id, empresaId)
    {
        SujetoId = sujetoId;
        Proceso = proceso;
        Nivel = nivel;
        Motivo = motivo;
        FechaInicio = fechaInicio;
        FechaFin = fechaFin;
        Activo = true;
        CreadoPor = creadoPor;
        CreadoEn = ahora;
        ActualizadoEn = ahora;
    }

    /// <summary>Identidad fiscal (sujeto) del tercero bloqueado; cubre sus roles de cliente y proveedor.</summary>
    public Guid SujetoId { get; private set; }

    /// <summary>Proceso al que afecta (un grupo, como Ventas, o una operación concreta).</summary>
    public ProcesoBloqueado Proceso { get; private set; }

    /// <summary>Si veta la operación o solo avisa.</summary>
    public NivelBloqueo Nivel { get; private set; } = NivelBloqueo.Bloqueo;

    /// <summary>Motivo del bloqueo (obligatorio); se muestra al intentar operar con el tercero.</summary>
    public string Motivo { get; private set; }

    /// <summary>Inicio de la vigencia. Null = desde siempre.</summary>
    public DateOnly? FechaInicio { get; private set; }

    /// <summary>Fin de la vigencia (inclusive). Null = sin fin.</summary>
    public DateOnly? FechaFin { get; private set; }

    /// <summary>Si el bloqueo sigue vigente (false cuando se ha levantado).</summary>
    public bool Activo { get; private set; }

    /// <summary>Usuario que lo puso.</summary>
    public string? CreadoPor { get; private set; }

    public DateTimeOffset CreadoEn { get; private set; }

    public DateTimeOffset ActualizadoEn { get; private set; }

    /// <summary>Cuándo se levantó (null mientras está activo).</summary>
    public DateTimeOffset? LevantadoEn { get; private set; }

    /// <summary>Usuario que lo levantó.</summary>
    public string? LevantadoPor { get; private set; }

    /// <summary>¿Está activo y dentro de su vigencia en la fecha dada?</summary>
    public bool EsVigente(DateOnly fecha) =>
        Activo && (FechaInicio is not { } inicio || fecha >= inicio) && (FechaFin is not { } fin || fecha <= fin);

    /// <summary>¿Este bloqueo (o aviso) afecta a la operación indicada en la fecha dada?</summary>
    public bool AplicaA(ProcesoBloqueado operacion, DateOnly fecha) => EsVigente(fecha) && ProcesosBloqueo.Cubre(Proceso, operacion);

    public static Resultado<BloqueoTercero> Crear(Guid empresaId, Guid sujetoId, ProcesoBloqueado proceso, string? motivo,
        DateOnly? fechaInicio, DateOnly? fechaFin, IReloj reloj, NivelBloqueo nivel = NivelBloqueo.Bloqueo, string? creadoPor = null)
    {
        ArgumentNullException.ThrowIfNull(reloj);

        if (sujetoId == Guid.Empty)
        {
            return Resultado.Fallo<BloqueoTercero>(Error.Validacion("bloqueo.sujeto_requerido", "Falta el tercero a bloquear."));
        }

        var datos = Validar(proceso, nivel, motivo, fechaInicio, fechaFin);
        if (datos.EsFallo)
        {
            return Resultado.Fallo<BloqueoTercero>(datos.Error);
        }

        return Resultado.Ok(new BloqueoTercero(Guid.NewGuid(), empresaId, sujetoId, proceso, nivel, datos.Valor, fechaInicio, fechaFin,
            Usuario(creadoPor), reloj.AhoraUtc));
    }

    /// <summary>Cambia un bloqueo activo: proceso, nivel, motivo o vigencia. Uno levantado ya no se cambia.</summary>
    public Resultado Modificar(ProcesoBloqueado proceso, NivelBloqueo nivel, string? motivo, DateOnly? fechaInicio, DateOnly? fechaFin, IReloj reloj)
    {
        ArgumentNullException.ThrowIfNull(reloj);
        if (!Activo)
        {
            return Resultado.Fallo(Error.Conflicto("bloqueo.levantado", "El bloqueo está levantado: crea uno nuevo si se requiere."));
        }

        var datos = Validar(proceso, nivel, motivo, fechaInicio, fechaFin);
        if (datos.EsFallo)
        {
            return Resultado.Fallo(datos.Error);
        }

        Proceso = proceso;
        Nivel = nivel;
        Motivo = datos.Valor;
        FechaInicio = fechaInicio;
        FechaFin = fechaFin;
        ActualizadoEn = reloj.AhoraUtc;
        return Resultado.Ok();
    }

    /// <summary>Levanta el bloqueo (lo desactiva sin borrarlo, para conservar el histórico).</summary>
    public Resultado Levantar(IReloj reloj, string? por = null)
    {
        ArgumentNullException.ThrowIfNull(reloj);
        if (!Activo)
        {
            return Resultado.Fallo(Error.Conflicto("bloqueo.ya_levantado", "El bloqueo ya estaba levantado."));
        }

        Activo = false;
        LevantadoEn = reloj.AhoraUtc;
        LevantadoPor = Usuario(por);
        ActualizadoEn = reloj.AhoraUtc;
        return Resultado.Ok();
    }

    // Proceso y nivel conocidos, motivo obligatorio (recortado a su longitud) y fin no anterior al inicio.
    private static Resultado<string> Validar(ProcesoBloqueado proceso, NivelBloqueo nivel, string? motivo, DateOnly? fechaInicio, DateOnly? fechaFin)
    {
        if (!Enum.IsDefined(proceso))
        {
            return Resultado.Fallo<string>(Error.Validacion("bloqueo.proceso_invalido", "Indica los procesos bloqueados: ventas, compras, cobros, pagos…"));
        }

        if (!Enum.IsDefined(nivel))
        {
            return Resultado.Fallo<string>(Error.Validacion("bloqueo.nivel_invalido", "El bloqueo solo puede bloquear o avisar."));
        }

        if (string.IsNullOrWhiteSpace(motivo))
        {
            return Resultado.Fallo<string>(Error.Validacion("bloqueo.motivo_requerido", "El motivo del bloqueo es obligatorio."));
        }

        if (fechaInicio is { } ini && fechaFin is { } fin && fin < ini)
        {
            return Resultado.Fallo<string>(Error.Validacion("bloqueo.fechas", "La fecha de fin no puede ser anterior a la de inicio."));
        }

        var limpio = motivo.Trim();
        return Resultado.Ok(limpio.Length > LongitudMaximaMotivo ? limpio[..LongitudMaximaMotivo] : limpio);
    }

    private static string? Usuario(string? nombre) =>
        string.IsNullOrWhiteSpace(nombre) ? null : nombre.Trim() is { Length: > LongitudMaximaUsuario } largo ? largo[..LongitudMaximaUsuario] : nombre.Trim();
}
