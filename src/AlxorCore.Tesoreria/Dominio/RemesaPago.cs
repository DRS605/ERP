using AlxorCore.Nucleo.Comun;
using AlxorCore.Nucleo.Dominio;
using AlxorCore.Nucleo.Resultados;
using AlxorCore.Nucleo.Tiempo;

namespace AlxorCore.Tesoreria.Dominio;

/// <summary>Cómo paga el banco una remesa de pagos.</summary>
public enum FormatoRemesaPago
{
    /// <summary>Transferencias SEPA: el banco las abona el día de ejecución.</summary>
    Transferencia = 1,

    /// <summary>El banco paga cada factura a su vencimiento y ofrece al proveedor anticiparla.</summary>
    Confirming = 2,
}

/// <summary>Estado de una remesa de pagos.</summary>
public enum EstadoRemesaPago
{
    /// <summary>Espera las firmas que piden las reglas de aprobación: no se entrega al banco.</summary>
    PendienteAprobacion = 1,

    Generada = 2,

    /// <summary>Todos sus pagos están registrados o rechazados.</summary>
    Pagada = 3,

    Anulada = 4,
}

/// <summary>Estado de un vencimiento dentro de una remesa de pagos.</summary>
public enum EstadoLineaPago
{
    /// <summary>Va en la remesa. Mientras no se registre su pago, ese vencimiento no puede ir en otra.</summary>
    Incluida = 1,

    /// <summary>El banco no ha hecho la transferencia o la ha devuelto: vuelve a estar pendiente.</summary>
    Rechazada = 2,

    Anulada = 3,
}

/// <summary>Un vencimiento para pagarlo en una remesa.</summary>
/// <param name="Referencia">El número de factura del proveedor, que es el que reconoce.</param>
/// <param name="Registro">El número con el que está registrada en la empresa.</param>
/// <param name="FechaCargo">El día en que el banco lo carga en la cuenta.</param>
/// <param name="Importe">Lo que se paga de él. Negativo = un abono que se descuenta.</param>
/// <param name="Transferencia">El identificador de la transferencia en la que va: varios vencimientos de un proveedor pueden ir en la misma.</param>
public sealed record PagoDeRemesa(
    TipoDocumentoTesoreria Tipo, Guid DocumentoId, int NumeroVencimiento, int TotalVencimientos, string Referencia, string? Registro, Guid? ProveedorId, string ProveedorNombre,
    DateOnly FechaDocumento, DateOnly FechaVencimiento, DateOnly FechaCargo, decimal Importe, string Transferencia, string? Iban, string? Bic = null, string? Titular = null);

/// <summary>Los datos de una remesa de pagos.</summary>
/// <param name="FechaEjecucion">El día en que el banco hace las transferencias. En un confirming, el primero en el que puede pagar.</param>
/// <param name="Agrupada">Una sola transferencia por proveedor, con todas sus facturas.</param>
/// <param name="CargoUnico">El banco carga de una vez todas las transferencias. Si no, una a una.</param>
/// <param name="Inmediata">Transferencias inmediatas.</param>
public sealed record DatosRemesaPago(Guid? CuentaBancariaId, string IbanCargo, DateOnly FechaEjecucion, bool Agrupada = false, bool CargoUnico = true, bool Inmediata = false, string? Notas = null);

/// <summary>Un vencimiento incluido en una remesa de pagos.</summary>
public sealed class LineaRemesaPago : EntidadBase<Guid>
{
    public const int LongitudMaximaReferencia = 60;
    public const int LongitudMaximaProveedor = 200;
    public const int LongitudMaximaMotivo = 300;
    public const int LongitudMaximaCodigo = 10;
    public const int LongitudMaximaTransferencia = 35;

    // EF Core
    private LineaRemesaPago()
        : base(Guid.Empty)
    {
        Referencia = string.Empty;
        ProveedorNombre = string.Empty;
        Transferencia = string.Empty;
    }

    internal LineaRemesaPago(Guid remesaId, PagoDeRemesa p)
        : base(Guid.NewGuid())
    {
        RemesaId = remesaId;
        TipoDocumento = p.Tipo;
        DocumentoId = p.DocumentoId;
        NumeroVencimiento = p.NumeroVencimiento;
        TotalVencimientos = p.TotalVencimientos;
        Referencia = Cortar(p.Referencia, LongitudMaximaReferencia);
        Registro = string.IsNullOrWhiteSpace(p.Registro) ? null : Cortar(p.Registro, LongitudMaximaReferencia);
        ProveedorId = p.ProveedorId;
        ProveedorNombre = Cortar(p.ProveedorNombre, LongitudMaximaProveedor);
        FechaDocumento = p.FechaDocumento;
        FechaVencimiento = p.FechaVencimiento;
        FechaCargo = p.FechaCargo;
        Importe = Redondeo.Dos(p.Importe);
        Transferencia = p.Transferencia;
        Iban = CuentaIban.Normalizar(p.Iban);
        Bic = string.IsNullOrWhiteSpace(p.Bic) ? null : p.Bic.Trim();
        Titular = string.IsNullOrWhiteSpace(p.Titular) ? null : Cortar(p.Titular, LongitudMaximaProveedor);
        Estado = EstadoLineaPago.Incluida;
    }

    public Guid RemesaId { get; private set; }

    public TipoDocumentoTesoreria TipoDocumento { get; private set; }

    public Guid DocumentoId { get; private set; }

    public int NumeroVencimiento { get; private set; }

    public int TotalVencimientos { get; private set; }

    /// <summary>El número de factura del proveedor.</summary>
    public string Referencia { get; private set; }

    /// <summary>El número con el que está registrada en la empresa.</summary>
    public string? Registro { get; private set; }

    public Guid? ProveedorId { get; private set; }

    public string ProveedorNombre { get; private set; }

    public DateOnly FechaDocumento { get; private set; }

    public DateOnly FechaVencimiento { get; private set; }

    /// <summary>El día en que el banco lo carga en la cuenta.</summary>
    public DateOnly FechaCargo { get; private set; }

    /// <summary>Lo que se paga del vencimiento. Negativo = un abono que se descuenta.</summary>
    public decimal Importe { get; private set; }

    /// <summary>El identificador de la transferencia en la que va (EndToEndId).</summary>
    public string Transferencia { get; private set; }

    public string? Iban { get; private set; }

    public string? Bic { get; private set; }

    /// <summary>El titular de la cuenta del proveedor, si es distinto de él.</summary>
    public string? Titular { get; private set; }

    public EstadoLineaPago Estado { get; private set; }

    /// <summary>El movimiento con el que se registró el pago.</summary>
    public Guid? MovimientoId { get; private set; }

    public DateOnly? FechaRechazo { get; private set; }

    public string? CodigoRechazo { get; private set; }

    public string? MotivoRechazo { get; private set; }

    /// <summary>Lo que cobra el banco por el rechazo.</summary>
    public decimal GastosRechazo { get; private set; }

    /// <summary>La operación con la que el dinero volvió a la cuenta.</summary>
    public Guid? OperacionRechazoId { get; private set; }

    public Guid? MovimientoRechazoId { get; private set; }

    /// <summary>Cuándo se envió al proveedor el aviso de este pago.</summary>
    public DateTimeOffset? AvisadoEn { get; private set; }

    public bool Pagada => MovimientoId is not null;

    /// <summary>A nombre de quién va la transferencia.</summary>
    public string Beneficiario => Titular ?? ProveedorNombre;

    /// <summary>La factura y, si tiene varios, el plazo.</summary>
    public string Descripcion => TotalVencimientos > 1 ? $"{Referencia} · plazo {NumeroVencimiento}/{TotalVencimientos}" : Referencia;

    internal void CargarEl(DateOnly fecha) => FechaCargo = fecha;

    internal void Pagar(Guid movimientoId) => MovimientoId = movimientoId;

    internal void DeshacerPago() => MovimientoId = null;

    internal void Rechazar(DatosDevolucion datos)
    {
        Estado = EstadoLineaPago.Rechazada;
        FechaRechazo = datos.Fecha;
        CodigoRechazo = string.IsNullOrWhiteSpace(datos.Codigo) ? null : Cortar(datos.Codigo.Trim().ToUpperInvariant(), LongitudMaximaCodigo);
        MotivoRechazo = string.IsNullOrWhiteSpace(datos.Motivo) ? MotivosRechazoPago.Describir(CodigoRechazo) : Cortar(datos.Motivo, LongitudMaximaMotivo);
        GastosRechazo = Redondeo.Dos(datos.Gastos);
    }

    /// <summary>Anota con qué operación ha vuelto el dinero a la cuenta.</summary>
    internal void AnotarRechazo(Guid? operacionId, Guid? movimientoId) => (OperacionRechazoId, MovimientoRechazoId) = (operacionId, movimientoId);

    internal void DeshacerRechazo()
    {
        Estado = EstadoLineaPago.Incluida;
        (FechaRechazo, CodigoRechazo, MotivoRechazo, GastosRechazo, OperacionRechazoId, MovimientoRechazoId) = (null, null, null, 0m, null, null);
    }

    internal void Avisar(DateTimeOffset cuando) => AvisadoEn = cuando;

    internal void Anular() => Estado = EstadoLineaPago.Anulada;

    private static string Cortar(string texto, int maximo) => texto.Trim() is var t && t.Length > maximo ? t[..maximo] : t;
}

/// <summary>Una transferencia de una remesa: los vencimientos de un proveedor que se pagan de una vez.</summary>
public sealed record TransferenciaDeRemesa(string Identificador, IReadOnlyList<LineaRemesaPago> Lineas)
{
    private const int LongitudMaximaConcepto = 140;

    public LineaRemesaPago Primera => Lineas[0];

    public decimal Importe => Redondeo.Dos(Lineas.Sum(l => l.Importe));

    /// <summary>El texto que recibe el proveedor: los números de sus facturas o, si no caben, cuántas son.</summary>
    public string Concepto
    {
        get
        {
            var facturas = Lineas.Where(l => l.Importe > 0m).ToList();
            var abonos = Lineas.Where(l => l.Importe < 0m).ToList();
            var texto = Todas("Factura", "Facturas", facturas) + (abonos.Count == 0 ? string.Empty : $" - {Todas("Abono", "Abonos", abonos)}");
            return texto.Length <= LongitudMaximaConcepto ? texto
                : $"{facturas.Count} facturas" + (abonos.Count == 0 ? string.Empty : $" y {abonos.Count} {(abonos.Count == 1 ? "abono" : "abonos")}") + ", según aviso de pago";

            static string Todas(string una, string varias, List<LineaRemesaPago> lineas) =>
                $"{(lineas.Count == 1 ? una : varias)} {string.Join(", ", lineas.Select(l => l.TotalVencimientos > 1 ? $"{l.Referencia} ({l.NumeroVencimiento}/{l.TotalVencimientos})" : l.Referencia))}";
        }
    }
}

/// <summary>
/// Remesa de pagos a proveedores: los vencimientos que se pagan con un mismo fichero, desde una cuenta. Cada uno solo puede estar por pagar en una remesa.
/// </summary>
public sealed class RemesaPago : RaizAgregadoEmpresa<Guid>
{
    public const int LongitudMaximaNombreArchivo = 120;
    public const int LongitudMaximaNotas = 500;

    private readonly List<LineaRemesaPago> _lineas = [];

    // EF Core
    private RemesaPago()
        : base(Guid.Empty, Guid.Empty)
    {
        IbanCargo = string.Empty;
        NombreArchivo = string.Empty;
        Fichero = string.Empty;
        CreadoPor = string.Empty;
    }

    private RemesaPago(Guid id, Guid empresaId, int numero, FormatoRemesaPago formato, DatosRemesaPago datos, Autor autor, DateTimeOffset ahora)
        : base(id, empresaId)
    {
        Numero = numero;
        Formato = formato;
        Estado = EstadoRemesaPago.Generada;
        CuentaBancariaId = datos.CuentaBancariaId is { } cuenta && cuenta != Guid.Empty ? cuenta : null;
        IbanCargo = CuentaIban.Normalizar(datos.IbanCargo) ?? datos.IbanCargo;
        FechaEjecucion = datos.FechaEjecucion;
        Agrupada = datos.Agrupada;
        CargoUnico = datos.CargoUnico;
        Inmediata = formato == FormatoRemesaPago.Transferencia && datos.Inmediata;
        NombreArchivo = string.Empty;
        Fichero = string.Empty;
        (CreadoPorId, CreadoPor, CreadoEn) = (autor.Id, autor.Nombre, ahora);
        Anotar(datos.Notas);
    }

    public int Numero { get; private set; }

    public FormatoRemesaPago Formato { get; private set; }

    public EstadoRemesaPago Estado { get; private set; }

    /// <summary>La cuenta de la empresa en la que se carga. Null = la de los datos de cobro, si no está en el maestro.</summary>
    public Guid? CuentaBancariaId { get; private set; }

    public string IbanCargo { get; private set; }

    /// <summary>El día en que el banco hace las transferencias. En un confirming, el primero en el que puede pagar.</summary>
    public DateOnly FechaEjecucion { get; private set; }

    /// <summary>Una sola transferencia por proveedor.</summary>
    public bool Agrupada { get; private set; }

    /// <summary>El banco carga de una vez todas las transferencias.</summary>
    public bool CargoUnico { get; private set; }

    public bool Inmediata { get; private set; }

    public string NombreArchivo { get; private set; }

    public string Fichero { get; private set; }

    /// <summary>El identificador del fichero (MsgId): el que trae el banco en los rechazos.</summary>
    public string? IdentificadorMensaje { get; private set; }

    public DateOnly? FechaPresentacion { get; private set; }

    /// <summary>El último día en que se cargó algún pago, cuando ya no queda ninguno por pagar.</summary>
    public DateOnly? FechaPago { get; private set; }

    public DateTimeOffset CreadoEn { get; private set; }

    public Guid? CreadoPorId { get; private set; }

    public string CreadoPor { get; private set; }

    public DateTimeOffset? AnuladaEn { get; private set; }

    public string? MotivoAnulacion { get; private set; }

    /// <summary>Lo que ha cargado o devuelto el banco, por orden.</summary>
    public IReadOnlyList<LiquidacionRemesa> Liquidaciones { get; private set; } = [];

    /// <summary>Las facturas de la entidad con sus comisiones.</summary>
    public IReadOnlyList<FacturaEntidad> Facturas { get; private set; } = [];

    public string? Notas { get; private set; }

    public IReadOnlyList<LineaRemesaPago> Lineas => _lineas.AsReadOnly();

    public IEnumerable<LineaRemesaPago> PorPagar => _lineas.Where(l => l is { Estado: EstadoLineaPago.Incluida, MovimientoId: null });

    /// <summary>El importe de los pagos sin los rechazados.</summary>
    public decimal Total => Redondeo.Dos(_lineas.Where(l => l.Estado != EstadoLineaPago.Rechazada).Sum(l => l.Importe));

    /// <summary>Las transferencias, en el orden en que se generaron.</summary>
    public IReadOnlyList<TransferenciaDeRemesa> Transferencias => Agrupar(_lineas);

    public static IReadOnlyList<TransferenciaDeRemesa> Agrupar(IEnumerable<LineaRemesaPago> lineas) =>
        lineas.GroupBy(l => l.Transferencia, StringComparer.Ordinal).OrderBy(g => g.Key, StringComparer.Ordinal)
            .Select(g => new TransferenciaDeRemesa(g.Key, g.OrderBy(l => l.Importe < 0m).ThenBy(l => l.FechaVencimiento).ThenBy(l => l.Referencia, StringComparer.Ordinal).ThenBy(l => l.NumeroVencimiento).ToList())).ToList();

    public static Resultado<RemesaPago> Crear(Guid empresaId, int numero, FormatoRemesaPago formato, IReadOnlyList<PagoDeRemesa> pagos, DatosRemesaPago datos, Autor autor, IReloj reloj)
    {
        ArgumentNullException.ThrowIfNull(pagos);
        ArgumentNullException.ThrowIfNull(datos);
        ArgumentNullException.ThrowIfNull(autor);
        ArgumentNullException.ThrowIfNull(reloj);
        if (numero <= 0)
        {
            return Fallo(Error.Validacion("remesa.numero_invalido", "El número de la remesa debe ser mayor que cero."));
        }

        if (pagos.Count == 0)
        {
            return Fallo(Error.Validacion("remesa.sin_pagos", "Selecciona al menos un vencimiento para la remesa de pagos."));
        }

        if (pagos.GroupBy(p => (p.Tipo, p.DocumentoId, p.NumeroVencimiento)).FirstOrDefault(g => g.Count() > 1) is { } repetido)
        {
            return Fallo(Error.Validacion("remesa.vencimiento_repetido", $"El vencimiento {repetido.Key.NumeroVencimiento} de {repetido.First().Referencia} está repetido."));
        }

        if (formato == FormatoRemesaPago.Transferencia && pagos.FirstOrDefault(p => string.IsNullOrWhiteSpace(p.Iban)) is { } sinCuenta)
        {
            return Fallo(Error.Validacion("remesa.sin_iban", $"{sinCuenta.ProveedorNombre} no tiene cuenta bancaria."));
        }

        var remesa = new RemesaPago(Guid.NewGuid(), empresaId, numero, formato, datos, autor, reloj.AhoraUtc);
        remesa._lineas.AddRange(pagos.Select(p => new LineaRemesaPago(remesa.Id, p)));
        return remesa.SinImporte() is { } no ? Fallo(no) : Resultado.Ok(remesa);

        static Resultado<RemesaPago> Fallo(Error error) => Resultado.Fallo<RemesaPago>(error);
    }

    /// <summary>Una transferencia no puede ir a cero ni en negativo: los abonos solo se descuentan de lo que se paga.</summary>
    private Error? SinImporte() => Transferencias.FirstOrDefault(t => t.Importe <= 0m) is { } sin
        ? Error.Validacion("remesa.importe_invalido", $"El pago a {sin.Primera.ProveedorNombre} no tiene importe: los abonos no pueden superar las facturas que se pagan con ellos.") : null;

    public void AdjuntarFichero(string nombreArchivo, string fichero, string? identificador)
    {
        ArgumentNullException.ThrowIfNull(nombreArchivo);
        NombreArchivo = nombreArchivo[..Math.Min(nombreArchivo.Length, LongitudMaximaNombreArchivo)];
        Fichero = fichero;
        IdentificadorMensaje = identificador;
    }

    public void Anotar(string? notas) => Notas = string.IsNullOrWhiteSpace(notas) ? null : notas.Trim()[..Math.Min(notas.Trim().Length, LongitudMaximaNotas)];

    /// <summary>Las reglas de la empresa piden que se apruebe antes de entregarla al banco.</summary>
    public void PedirAprobacion() => Estado = Estado == EstadoRemesaPago.Generada ? EstadoRemesaPago.PendienteAprobacion : Estado;

    /// <summary>Aprobada, o ya no hace falta aprobarla.</summary>
    public void Aprobar() => Estado = Estado == EstadoRemesaPago.PendienteAprobacion ? EstadoRemesaPago.Generada : Estado;

    /// <summary>No se aprueba: queda anulada y sus vencimientos, libres.</summary>
    public void NoAprobar(DateTimeOffset ahora)
    {
        if (Estado == EstadoRemesaPago.PendienteAprobacion)
        {
            Cerrar("Aprobación rechazada", ahora);
        }
    }

    /// <summary>Por qué no se puede cambiar lo que lleva el fichero. Null si se puede.</summary>
    private Error? NoSeCambia() => Estado == EstadoRemesaPago.Anulada ? YaAnulada
        : FechaPresentacion is not null || Liquidaciones.Count > 0 || Estado == EstadoRemesaPago.Pagada
            ? Error.Conflicto("remesa.presentada", $"La remesa de pagos nº {Numero} ya se ha presentado: su fichero no se puede cambiar.")
            : null;

    /// <summary>Cambia cuándo y cómo la ejecuta el banco, antes de presentarla. Hay que rehacer su fichero.</summary>
    /// <returns>Si ha cambiado algo del fichero.</returns>
    public Resultado<bool> CambiarEjecucion(DateOnly fecha, bool cargoUnico, bool inmediata)
    {
        inmediata = inmediata && Formato == FormatoRemesaPago.Transferencia;
        if ((fecha, cargoUnico, inmediata) == (FechaEjecucion, CargoUnico, Inmediata))
        {
            return Resultado.Ok(false);
        }

        if (NoSeCambia() is { } no)
        {
            return Resultado.Fallo<bool>(no);
        }

        (FechaEjecucion, CargoUnico, Inmediata) = (fecha, cargoUnico, inmediata);
        foreach (var t in Transferencias)
        {
            // Los vencimientos de una transferencia se cargan a la vez, aunque venzan en días distintos.
            var dia = t.Lineas.Where(l => l.Importe > 0m).Max(l => CargoDe(Formato, l.FechaVencimiento, fecha));
            t.Lineas.ToList().ForEach(l => l.CargarEl(dia));
        }

        return Resultado.Ok(true);
    }

    /// <summary>Qué día carga el banco un vencimiento: las transferencias, el de ejecución; un confirming, el de su vencimiento si es posterior.</summary>
    public static DateOnly CargoDe(FormatoRemesaPago formato, DateOnly vencimiento, DateOnly ejecucion) => formato == FormatoRemesaPago.Confirming && vencimiento > ejecucion ? vencimiento : ejecucion;

    /// <summary>Anota el día en que se entrega al banco. Null = no se ha entregado.</summary>
    public Resultado Presentar(DateOnly? fecha)
    {
        if (NoSePaga() is { } no)
        {
            return Resultado.Fallo(no);
        }

        if (Liquidaciones.Count > 0)
        {
            return Resultado.Fallo(Error.Conflicto("remesa.liquidada", $"La remesa de pagos nº {Numero} ya tiene pagos registrados."));
        }

        FechaPresentacion = fecha;
        return Resultado.Ok();
    }

    /// <summary>Quita unos vencimientos antes de entregarla al banco: vuelven a estar libres. Hay que rehacer su fichero.</summary>
    public Resultado Quitar(IReadOnlyCollection<Guid> lineaIds)
    {
        ArgumentNullException.ThrowIfNull(lineaIds);
        if (NoSeCambia() is { } no)
        {
            return Resultado.Fallo(no);
        }

        var suyas = _lineas.Where(l => lineaIds.Contains(l.Id)).ToList();
        if (suyas.Count == 0 || suyas.Count != lineaIds.Count)
        {
            return Resultado.Fallo(LineaNoEncontrada);
        }

        if (suyas.Count == _lineas.Count)
        {
            return Resultado.Fallo(Error.Conflicto("remesa.sin_pagos", "La remesa se quedaría sin pagos: anúlala."));
        }

        suyas.ForEach(l => _lineas.Remove(l));
        return SinImporte() is { } sin ? Resultado.Fallo(sin) : Resultado.Ok();
    }

    /// <summary>Por qué no se pueden registrar sus pagos ni entregarla. Null si se puede.</summary>
    public Error? NoSePaga() => Estado switch
    {
        EstadoRemesaPago.PendienteAprobacion => Error.Conflicto("remesa.pendiente_aprobacion", $"La remesa de pagos nº {Numero} está pendiente de aprobación."),
        EstadoRemesaPago.Pagada => Error.Conflicto("remesa.no_generada", $"La remesa de pagos nº {Numero} ya está pagada."),
        EstadoRemesaPago.Anulada => YaAnulada,
        _ => null,
    };

    /// <summary>Anota lo que ha cargado o devuelto el banco.</summary>
    public void Liquidar(LiquidacionRemesa liquidacion) => Liquidaciones = [.. Liquidaciones, liquidacion];

    public void AnotarFactura(FacturaEntidad factura) => Facturas = [.. Facturas, factura];

    /// <summary>Anota los vencimientos pagados, con el movimiento de cada uno en <paramref name="pagos"/>.</summary>
    public Resultado MarcarPagada(DateOnly fecha, IReadOnlyDictionary<Guid, Guid> pagos)
    {
        ArgumentNullException.ThrowIfNull(pagos);
        if (NoSePaga() is { } no)
        {
            return Resultado.Fallo(no);
        }

        var suyas = PorPagar.Where(l => pagos.ContainsKey(l.Id)).ToList();
        if (suyas.Count == 0)
        {
            return Resultado.Fallo(Error.Conflicto("remesa.sin_pagos_vivos", "La remesa no tiene pagos por registrar."));
        }

        suyas.ForEach(l => l.Pagar(pagos[l.Id]));
        FechaPresentacion ??= fecha;
        AlDia(fecha);
        return Resultado.Ok();
    }

    /// <summary>Está pagada mientras no quede ningún vencimiento por pagar.</summary>
    private void AlDia(DateOnly? fecha)
    {
        var pagada = !PorPagar.Any() && _lineas.Exists(l => l.Pagada);
        (Estado, FechaPago) = pagada ? (EstadoRemesaPago.Pagada, fecha ?? FechaPago ?? Liquidaciones.LastOrDefault(l => l.Tipo == TipoLiquidacion.Pago)?.Fecha) : (EstadoRemesaPago.Generada, null);
    }

    /// <summary>
    /// El banco no ha hecho una transferencia o la ha devuelto: sus vencimientos vuelven a estar pendientes. El pago que tuvieran sigue registrado; quien llama apunta su devolución.
    /// </summary>
    /// <param name="transferencia">Su identificador.</param>
    public Resultado<IReadOnlyList<LineaRemesaPago>> Rechazar(string transferencia, DatosDevolucion datos)
    {
        ArgumentNullException.ThrowIfNull(datos);
        if (Estado is EstadoRemesaPago.Anulada or EstadoRemesaPago.PendienteAprobacion)
        {
            return Resultado.Fallo<IReadOnlyList<LineaRemesaPago>>(NoSePaga()!);
        }

        var suyas = _lineas.Where(l => l.Transferencia == transferencia).ToList();
        if (suyas.Count == 0)
        {
            return Resultado.Fallo<IReadOnlyList<LineaRemesaPago>>(LineaNoEncontrada);
        }

        if (suyas.Exists(l => l.Estado == EstadoLineaPago.Rechazada))
        {
            return Resultado.Fallo<IReadOnlyList<LineaRemesaPago>>(Error.Conflicto("remesa.pago_rechazado", $"El pago a {suyas[0].ProveedorNombre} ya está rechazado."));
        }

        // Los gastos son de la transferencia: se guardan en su primera factura.
        for (var i = 0; i < suyas.Count; i++)
        {
            suyas[i].Rechazar(i == 0 ? datos : datos with { Gastos = 0m });
        }

        FechaPresentacion ??= datos.Fecha;
        AlDia(null);
        return Resultado.Ok<IReadOnlyList<LineaRemesaPago>>(suyas);
    }

    /// <summary>Deshace un rechazo que no ha pasado por la cuenta: los vencimientos vuelven a la remesa.</summary>
    public Resultado<IReadOnlyList<LineaRemesaPago>> Restituir(string transferencia)
    {
        var suyas = _lineas.Where(l => l.Transferencia == transferencia).ToList();
        if (suyas.Count == 0)
        {
            return Resultado.Fallo<IReadOnlyList<LineaRemesaPago>>(LineaNoEncontrada);
        }

        if (suyas.Exists(l => l.Estado != EstadoLineaPago.Rechazada || l.OperacionRechazoId is not null))
        {
            return Resultado.Fallo<IReadOnlyList<LineaRemesaPago>>(Error.Conflicto("remesa.pago_no_rechazado", suyas.Exists(l => l.OperacionRechazoId is not null)
                ? $"El rechazo del pago a {suyas[0].ProveedorNombre} está registrado en la cuenta: anula su movimiento." : $"El pago a {suyas[0].ProveedorNombre} no está rechazado."));
        }

        suyas.ForEach(l => l.DeshacerRechazo());
        AlDia(null);
        return Resultado.Ok<IReadOnlyList<LineaRemesaPago>>(suyas);
    }

    /// <summary>Por qué no se puede anular la operación con uno de sus pagos. Null si se puede.</summary>
    /// <param name="movimientos">Los movimientos de la operación.</param>
    public Error? NoSeDeshace(IReadOnlyCollection<Guid> movimientos) =>
        _lineas.Find(l => l.MovimientoId is { } m && movimientos.Contains(m) && l.Estado == EstadoLineaPago.Rechazada) is { } rechazada
            ? Error.Conflicto("remesa.pago_rechazado", $"El pago de {rechazada.Descripcion} a {rechazada.ProveedorNombre} está rechazado: anula antes su devolución.") : null;

    /// <summary>Se ha anulado la operación de uno de sus pagos o rechazos: lo que recogía vuelve a estar como antes.</summary>
    /// <param name="movimientos">Los movimientos de la operación.</param>
    /// <returns>Los vencimientos que vuelven a la remesa porque se deshace su rechazo.</returns>
    public Resultado<IReadOnlyList<LineaRemesaPago>> Deshacer(Guid operacionId, IReadOnlyCollection<Guid> movimientos)
    {
        ArgumentNullException.ThrowIfNull(movimientos);
        if (NoSeDeshace(movimientos) is { } no)
        {
            return Resultado.Fallo<IReadOnlyList<LineaRemesaPago>>(no);
        }

        _lineas.Where(l => l.MovimientoId is { } m && movimientos.Contains(m)).ToList().ForEach(l => l.DeshacerPago());
        var rechazadas = _lineas.Where(l => l.OperacionRechazoId == operacionId).ToList();
        rechazadas.ForEach(l => l.DeshacerRechazo());
        Liquidaciones = Liquidaciones.Where(l => l.OperacionId != operacionId).ToList();
        AlDia(null);
        return Resultado.Ok<IReadOnlyList<LineaRemesaPago>>(rechazadas);
    }

    /// <summary>Anota que se ha enviado al proveedor el aviso de sus pagos.</summary>
    public void Avisar(IReadOnlyCollection<string> transferencias, DateTimeOffset ahora) => _lineas.Where(l => transferencias.Contains(l.Transferencia)).ToList().ForEach(l => l.Avisar(ahora));

    /// <summary>Anula una remesa de la que el banco aún no ha pagado nada: todos sus vencimientos vuelven a estar libres.</summary>
    public Resultado Anular(string? motivo, IReloj reloj)
    {
        ArgumentNullException.ThrowIfNull(reloj);
        if (Estado == EstadoRemesaPago.Anulada)
        {
            return Resultado.Fallo(YaAnulada);
        }

        if (Estado == EstadoRemesaPago.Pagada || Liquidaciones.Count > 0)
        {
            return Resultado.Fallo(Error.Conflicto("remesa.no_anulable", $"La remesa de pagos nº {Numero} ya tiene pagos registrados: anula antes sus movimientos o registra los rechazos."));
        }

        Cerrar(motivo, reloj.AhoraUtc);
        return Resultado.Ok();
    }

    private void Cerrar(string? motivo, DateTimeOffset ahora)
    {
        _lineas.Where(l => l.Estado == EstadoLineaPago.Incluida).ToList().ForEach(l => l.Anular());
        Estado = EstadoRemesaPago.Anulada;
        AnuladaEn = ahora;
        MotivoAnulacion = string.IsNullOrWhiteSpace(motivo) ? null : motivo.Trim()[..Math.Min(motivo.Trim().Length, LineaRemesaPago.LongitudMaximaMotivo)];
    }

    private Error YaAnulada => Error.Conflicto("remesa.anulada", $"La remesa de pagos nº {Numero} está anulada.");

    private static readonly Error LineaNoEncontrada = Error.NoEncontrado("remesa.linea_no_encontrada", "El pago no pertenece a esta remesa.");
}

/// <summary>Los motivos por los que una entidad rechaza o devuelve una transferencia SEPA (códigos de razón de la ISO 20022).</summary>
public static class MotivosRechazoPago
{
    public static IReadOnlyDictionary<string, string> Todos { get; } = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        ["AC01"] = "Número de cuenta incorrecto",
        ["AC04"] = "Cuenta cancelada",
        ["AC06"] = "Cuenta bloqueada",
        ["AG01"] = "La cuenta no admite transferencias",
        ["AG02"] = "Código de operación incorrecto",
        ["AM04"] = "Saldo insuficiente en la cuenta de cargo",
        ["AM05"] = "Operación duplicada",
        ["BE04"] = "Falta el domicilio del beneficiario o es incorrecto",
        ["CNOR"] = "La entidad del beneficiario no está adherida",
        ["CUST"] = "Devolución solicitada por el ordenante",
        ["DT01"] = "Fecha de ejecución no válida",
        ["ERIN"] = "La entidad no admite la información ampliada",
        ["FF01"] = "Formato de fichero no válido",
        ["FOCR"] = "Devuelta a petición del ordenante",
        ["FRAD"] = "Operación fraudulenta",
        ["MD07"] = "Beneficiario fallecido",
        ["MS02"] = "Rechazada por el beneficiario sin indicar el motivo",
        ["MS03"] = "Rechazada por la entidad sin indicar el motivo",
        ["RC01"] = "Entidad del beneficiario incorrecta",
        ["RR01"] = "Falta la cuenta o la identificación del ordenante",
        ["RR02"] = "Falta el nombre o el domicilio del ordenante",
        ["RR03"] = "Falta el nombre o el domicilio del beneficiario",
        ["RR04"] = "Razones regulatorias",
        ["TM01"] = "Recibida fuera de la hora límite",
    };

    /// <summary>Los que piden revisar la cuenta del proveedor antes de volver a pagarle.</summary>
    public static bool RevisarCuenta(string? codigo) => codigo is "AC01" or "AC04" or "AC06" or "AG01" or "BE04" or "MD07" or "RC01" or "RR03";

    public static string? Describir(string? codigo) => codigo is null ? null : Todos.GetValueOrDefault(codigo);
}
