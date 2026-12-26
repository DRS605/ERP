using AlxorCore.Nucleo.Comun;
using AlxorCore.Nucleo.Dominio;
using AlxorCore.Nucleo.Resultados;
using AlxorCore.Nucleo.Tiempo;

namespace AlxorCore.Tesoreria.Dominio;

/// <summary>Formato del fichero de una remesa de adeudos.</summary>
public enum FormatoRemesa
{
    /// <summary>Adeudos directos SEPA, XML <c>pain.008.001.02</c> (Norma 19 actual).</summary>
    SepaXml = 1,

    /// <summary>Cuaderno 19 clásico de longitud fija (CSB), solo para bancos que aún lo admitan.</summary>
    Cuaderno19 = 2,
}

/// <summary>Qué hace el banco con los adeudos.</summary>
public enum ModalidadRemesa
{
    /// <summary>Los abona al cobrarlos.</summary>
    Cobro = 1,

    /// <summary>Anticipa su importe, menos sus intereses, y lo recupera al cobrarlos.</summary>
    Descuento = 2,
}

/// <summary>Estado de una remesa de adeudos.</summary>
public enum EstadoRemesa
{
    /// <summary>Fichero generado y pendiente de que el banco cargue los adeudos.</summary>
    Generada = 1,

    /// <summary>El banco ha cargado los adeudos: cada línea viva tiene su cobro registrado.</summary>
    Cobrada = 2,

    /// <summary>Descartada antes de cobrarse: sus vencimientos vuelven a estar libres.</summary>
    Anulada = 3,
}

/// <summary>Estado de una línea (un adeudo, un vencimiento) dentro de su remesa.</summary>
public enum EstadoLineaRemesa
{
    /// <summary>El vencimiento va en la remesa: no se puede remesar otra vez.</summary>
    Incluida = 1,

    /// <summary>El banco lo devolvió (o se sacó de la remesa): el vencimiento vuelve a estar libre.</summary>
    Devuelta = 2,

    /// <summary>La remesa entera se anuló: el vencimiento vuelve a estar libre.</summary>
    Anulada = 3,
}

/// <summary>Lo que ha liquidado el banco.</summary>
public enum TipoLiquidacion
{
    /// <summary>El importe anticipado de una remesa al descuento.</summary>
    Anticipo = 1,

    /// <summary>Los adeudos cobrados: el abono, si es al cobro, o la cancelación de lo anticipado.</summary>
    Cobro = 2,

    /// <summary>Uno o varios adeudos devueltos.</summary>
    Devolucion = 3,

    /// <summary>Los pagos que ha hecho el banco, en una remesa de pagos.</summary>
    Pago = 4,

    /// <summary>Los pagos que ha devuelto.</summary>
    Rechazo = 5,
}

/// <summary>Una liquidación del banco, con la operación que la recoge.</summary>
/// <param name="Nominal">El importe de los adeudos.</param>
/// <param name="Comisiones">Las que no factura la entidad: van en la misma operación.</param>
/// <param name="Liquido">Lo que entra (o, en negativo, sale) por la cuenta con todo descontado.</param>
public sealed record LiquidacionRemesa(TipoLiquidacion Tipo, DateOnly Fecha, int Adeudos, decimal Nominal, decimal Intereses, decimal Comisiones, decimal Liquido, Guid OperacionId);

/// <summary>Una factura de la entidad con las comisiones de la remesa.</summary>
/// <param name="GastoId">La factura de compra.</param>
/// <param name="Total">Con su IVA.</param>
/// <param name="OperacionId">La de la liquidación a la que corresponde. Null si esta no movió dinero.</param>
public sealed record FacturaEntidad(Guid GastoId, string Numero, DateOnly Fecha, decimal Total, Guid? OperacionId);

/// <summary>Los datos de una devolución.</summary>
/// <param name="Fecha">El día del cargo en la cuenta.</param>
/// <param name="Codigo">El motivo del banco (<see cref="MotivosDevolucionSepa"/>).</param>
/// <param name="Gastos">Lo que cobra el banco por ella, con su IVA.</param>
public sealed record DatosDevolucion(DateOnly Fecha, string? Codigo = null, string? Motivo = null, decimal Gastos = 0m);

/// <summary>
/// Un adeudo de la remesa: un <b>vencimiento</b> concreto de una factura (o de una partida de cartera
/// inicial) con el importe que se carga y la fecha de cargo pedida al banco.
/// </summary>
public sealed class LineaRemesaAdeudo : EntidadBase<Guid>
{
    public const int LongitudMaximaReferencia = 60;
    public const int LongitudMaximaCliente = 200;
    public const int LongitudMaximaMotivo = 300;
    public const int LongitudMaximaCodigo = 10;

    private LineaRemesaAdeudo(Guid id)
        : base(id)
    {
        Referencia = null!;
        ClienteNombre = null!;
        IdentificadorAdeudo = null!;
    }

    internal LineaRemesaAdeudo(Guid remesaId, AdeudoRemesa a)
        : base(Guid.NewGuid())
    {
        RemesaId = remesaId;
        TipoDocumento = a.TipoDocumento;
        DocumentoId = a.DocumentoId;
        NumeroVencimiento = a.NumeroVencimiento;
        TotalVencimientos = a.TotalVencimientos;
        Referencia = Recortar(a.Referencia, LongitudMaximaReferencia);
        ClienteId = a.ClienteId;
        ClienteNombre = Recortar(a.ClienteNombre, LongitudMaximaCliente);
        FechaVencimiento = a.FechaVencimiento;
        FechaCargo = a.FechaCargo;
        Importe = Redondeo.Dos(a.Importe);
        IdentificadorAdeudo = a.IdentificadorAdeudo;
        MandatoId = a.MandatoId;
        MandatoReferencia = a.MandatoReferencia;
        Iban = a.Iban;
        Secuencia = a.Secuencia is null ? null : RemesaAdeudos.NormalizarSecuencia(a.Secuencia);
        Estado = EstadoLineaRemesa.Incluida;
    }

    public Guid RemesaId { get; private set; }

    public TipoDocumentoTesoreria TipoDocumento { get; private set; }

    public Guid DocumentoId { get; private set; }

    /// <summary>Número del vencimiento dentro del documento (1 si es de un solo plazo).</summary>
    public int NumeroVencimiento { get; private set; }

    public int TotalVencimientos { get; private set; }

    /// <summary>Número del documento (factura o referencia de la partida de cartera).</summary>
    public string Referencia { get; private set; }

    public Guid? ClienteId { get; private set; }

    public string ClienteNombre { get; private set; }

    public DateOnly FechaVencimiento { get; private set; }

    /// <summary>Fecha de cargo pedida al banco (nunca antes del vencimiento).</summary>
    public DateOnly FechaCargo { get; private set; }

    public decimal Importe { get; private set; }

    /// <summary>Identificador del adeudo en el fichero (EndToEndId SEPA): único dentro de la remesa.</summary>
    public string IdentificadorAdeudo { get; private set; }

    /// <summary>Mandato SEPA con el que se presentó (null en Cuaderno 19 y en remesas anteriores a los mandatos).</summary>
    public Guid? MandatoId { get; private set; }

    /// <summary>Referencia del mandato tal como se presentó (si luego cambia, el siguiente adeudo lo comunica).</summary>
    public string? MandatoReferencia { get; private set; }

    /// <summary>Cuenta del deudor en la que se cargó.</summary>
    public string? Iban { get; private set; }

    /// <summary>Secuencia SEPA con la que se presentó: FRST, RCUR u OOFF.</summary>
    public string? Secuencia { get; private set; }

    public EstadoLineaRemesa Estado { get; private set; }

    /// <summary>Cobro registrado en Tesorería al cobrar la remesa (null mientras no se cobra).</summary>
    public Guid? MovimientoId { get; private set; }

    public string? MotivoDevolucion { get; private set; }

    public DateTimeOffset? DevueltaEn { get; private set; }

    /// <summary>El día en que el banco cargó la devolución.</summary>
    public DateOnly? FechaDevolucion { get; private set; }

    /// <summary>El código del motivo que da el banco (AM04, MD06…).</summary>
    public string? CodigoDevolucion { get; private set; }

    /// <summary>Lo que cobró el banco por la devolución, con su IVA.</summary>
    public decimal GastosDevolucion { get; private set; }

    /// <summary>La operación con el cargo del banco. Null si no hubo ninguno.</summary>
    public Guid? OperacionDevolucionId { get; private set; }

    /// <summary>El movimiento que deshace su cobro. Null si se devolvió sin haberlo cobrado.</summary>
    public Guid? MovimientoDevolucionId { get; private set; }

    /// <summary>La partida de la cartera con los gastos que se reclaman al cliente.</summary>
    public Guid? CargoGastosId { get; private set; }

    public bool Cobrada => MovimientoId is not null;

    /// <summary>Texto con el plazo: «F-2026/0001» o «F-2026/0001 · plazo 2/3».</summary>
    public string Descripcion => TotalVencimientos > 1 ? $"{Referencia} · plazo {NumeroVencimiento}/{TotalVencimientos}" : Referencia;

    internal void Cobrar(Guid movimientoId) => MovimientoId = movimientoId;

    internal void DeshacerCobro() => MovimientoId = null;

    /// <summary>Con la que queda en el fichero al quitar otro adeudo de su mandato.</summary>
    internal void CambiarSecuencia(string secuencia) => Secuencia = secuencia;

    internal void Devolver(DatosDevolucion datos, DateTimeOffset ahora)
    {
        Estado = EstadoLineaRemesa.Devuelta;
        CodigoDevolucion = string.IsNullOrWhiteSpace(datos.Codigo) ? null : Recortar(datos.Codigo.Trim().ToUpperInvariant(), LongitudMaximaCodigo);
        MotivoDevolucion = string.IsNullOrWhiteSpace(datos.Motivo) ? MotivosDevolucionSepa.Describir(CodigoDevolucion) : Recortar(datos.Motivo.Trim(), LongitudMaximaMotivo);
        (FechaDevolucion, GastosDevolucion, DevueltaEn) = (datos.Fecha, Redondeo.Dos(datos.Gastos), ahora);
    }

    /// <summary>Con qué se ha recogido su devolución.</summary>
    /// <param name="operacionId">La del cargo en la cuenta.</param>
    /// <param name="movimientoId">El que deshace su cobro.</param>
    /// <param name="cargoId">La partida con los gastos que se reclaman al cliente.</param>
    public void AnotarDevolucion(Guid? operacionId, Guid? movimientoId, Guid? cargoId) => (OperacionDevolucionId, MovimientoDevolucionId, CargoGastosId) = (operacionId, movimientoId, cargoId);

    internal void DeshacerDevolucion()
    {
        (Estado, CodigoDevolucion, MotivoDevolucion, FechaDevolucion, DevueltaEn) = (EstadoLineaRemesa.Incluida, null, null, null, null);
        (GastosDevolucion, OperacionDevolucionId, MovimientoDevolucionId, CargoGastosId) = (0m, null, null, null);
    }

    internal void Anular() => Estado = EstadoLineaRemesa.Anulada;

    private static string Recortar(string valor, int max) => valor.Length <= max ? valor : valor[..max];
}

/// <summary>Datos de un adeudo al crear la remesa. En SEPA lleva el mandato, la cuenta y la secuencia.</summary>
public sealed record AdeudoRemesa(
    TipoDocumentoTesoreria TipoDocumento,
    Guid DocumentoId,
    int NumeroVencimiento,
    int TotalVencimientos,
    string Referencia,
    Guid? ClienteId,
    string ClienteNombre,
    DateOnly FechaVencimiento,
    DateOnly FechaCargo,
    decimal Importe,
    string IdentificadorAdeudo,
    Guid? MandatoId = null,
    string? MandatoReferencia = null,
    string? Iban = null,
    string? Secuencia = null);

/// <summary>
/// Remesa de adeudos domiciliados: el fichero que se entrega al banco para cobrar por domiciliación y la
/// relación de <b>vencimientos</b> que incluye. Mientras una línea está <see cref="EstadoLineaRemesa.Incluida"/>
/// ese vencimiento no puede ir en otra remesa (lo garantiza además un índice único en la base de datos).
/// Ciclo: <see cref="EstadoRemesa.Generada"/> → <see cref="EstadoRemesa.Cobrada"/> (se registran los cobros) o
/// <see cref="EstadoRemesa.Anulada"/> (se libera todo). Un adeudo devuelto por el banco se marca como
/// devuelto, se deshace su cobro si lo tenía y su vencimiento puede volver a remesarse.
/// </summary>
public sealed class RemesaAdeudos : RaizAgregadoEmpresa<Guid>
{
    public const int LongitudMaximaNombreArchivo = 120;
    public const int LongitudMaximaNotas = 500;

    /// <summary>Secuencia de una remesa SEPA cuyos adeudos van con secuencias distintas (FRST y RCUR…).</summary>
    public const string SecuenciaVarias = "VARIAS";

    private readonly List<LineaRemesaAdeudo> _lineas = [];

    private RemesaAdeudos(Guid id)
        : base(id, Guid.Empty)
    {
        NombreArchivo = null!;
        Fichero = null!;
        Esquema = null!;
        Secuencia = null!;
    }

    private RemesaAdeudos(Guid id, Guid empresaId, int numero, FormatoRemesa formato, string esquema, string secuencia, DateTimeOffset ahora)
        : base(id, empresaId)
    {
        Numero = numero;
        Formato = formato;
        Esquema = esquema;
        Secuencia = secuencia;
        Estado = EstadoRemesa.Generada;
        CreadoEn = ahora;
        NombreArchivo = string.Empty;
        Fichero = string.Empty;
    }

    /// <summary>Número correlativo de la remesa en la empresa.</summary>
    public int Numero { get; private set; }

    public FormatoRemesa Formato { get; private set; }

    /// <summary>CORE (particulares) o B2B (empresas).</summary>
    public string Esquema { get; private set; }

    /// <summary>
    /// OOFF, FRST, RCUR o FNAL. En SEPA la secuencia es de cada adeudo (sale de su mandato): si la remesa
    /// lleva varias, vale «VARIAS».
    /// </summary>
    public string Secuencia { get; private set; }

    public EstadoRemesa Estado { get; private set; }

    public string NombreArchivo { get; private set; }

    /// <summary>Contenido del fichero tal como se entregó al banco (para volver a descargarlo).</summary>
    public string Fichero { get; private set; }

    public DateTimeOffset CreadoEn { get; private set; }

    public DateOnly? FechaCobro { get; private set; }

    public DateTimeOffset? AnuladaEn { get; private set; }

    public string? MotivoAnulacion { get; private set; }

    /// <summary>Banco propio (cuenta de la empresa) en el que se abona la remesa; null si se usó el IBAN de los datos de cobro.</summary>
    public Guid? CuentaBancariaId { get; private set; }

    /// <summary>IBAN de la empresa en el que se abona la remesa (el del acreedor en el fichero).</summary>
    public string? IbanAbono { get; private set; }

    public ModalidadRemesa Modalidad { get; private set; } = ModalidadRemesa.Cobro;

    /// <summary>El día en que se entregó al banco.</summary>
    public DateOnly? FechaPresentacion { get; private set; }

    /// <summary>Con el que se identifica el fichero en el banco (MsgId), que es el que traen las devoluciones.</summary>
    public string? IdentificadorMensaje { get; private set; }

    /// <summary>El día en que el banco anticipó su importe, si es al descuento.</summary>
    public DateOnly? FechaAnticipo { get; private set; }

    /// <summary>Lo que ha ido liquidando el banco, por orden.</summary>
    public IReadOnlyList<LiquidacionRemesa> Liquidaciones { get; private set; } = [];

    /// <summary>Las facturas de la entidad con sus comisiones.</summary>
    public IReadOnlyList<FacturaEntidad> Facturas { get; private set; } = [];

    public string? Notas { get; private set; }

    public IReadOnlyList<LineaRemesaAdeudo> Lineas => _lineas.AsReadOnly();

    /// <summary>El banco ya ha anticipado su importe.</summary>
    public bool Anticipada => FechaAnticipo is not null;

    /// <summary>Los que faltan por cobrar.</summary>
    public IEnumerable<LineaRemesaAdeudo> PorCobrar => _lineas.Where(l => l is { Estado: EstadoLineaRemesa.Incluida, MovimientoId: null });

    /// <summary>Lo anticipado que el banco aún no ha recuperado: cuenta en el límite de la línea de descuento.</summary>
    public decimal RiesgoDescuento => Anticipada ? Redondeo.Dos(PorCobrar.Sum(l => l.Importe)) : 0m;

    /// <summary>Cambia si va al cobro o al descuento, mientras el banco no haya liquidado nada.</summary>
    public Resultado EnModalidad(ModalidadRemesa modalidad)
    {
        if (modalidad == Modalidad)
        {
            return Resultado.Ok();
        }

        if (!Enum.IsDefined(modalidad))
        {
            return Resultado.Fallo(Error.Validacion("remesa.modalidad_no_valida", "Indica si la remesa va al cobro o al descuento."));
        }

        if (Estado != EstadoRemesa.Generada || Liquidaciones.Count > 0)
        {
            return Resultado.Fallo(YaLiquidada);
        }

        Modalidad = modalidad;
        return Resultado.Ok();
    }

    public void Anotar(string? notas)
    {
        var texto = notas?.Trim();
        Notas = string.IsNullOrEmpty(texto) ? null : texto.Length <= LongitudMaximaNotas ? texto : texto[..LongitudMaximaNotas];
    }

    private Error YaLiquidada => Error.Conflicto("remesa.liquidada", Estado == EstadoRemesa.Anulada ? $"La remesa nº {Numero} está anulada." : $"La remesa nº {Numero} ya tiene liquidaciones del banco.");

    /// <summary>Anota el día en que se entrega al banco, o lo quita con null.</summary>
    public Resultado Presentar(DateOnly? fecha)
    {
        if (Estado != EstadoRemesa.Generada || Liquidaciones.Count > 0)
        {
            return Resultado.Fallo(YaLiquidada);
        }

        FechaPresentacion = fecha;
        return Resultado.Ok();
    }

    /// <summary>Quita unos adeudos antes de entregarla al banco: sus vencimientos vuelven a estar libres.</summary>
    /// <returns>Los que se quitan, para sacarlos del fichero.</returns>
    public Resultado<IReadOnlyList<LineaRemesaAdeudo>> Quitar(IReadOnlyCollection<Guid> lineaIds)
    {
        ArgumentNullException.ThrowIfNull(lineaIds);
        if (Estado != EstadoRemesa.Generada || FechaPresentacion is not null || Liquidaciones.Count > 0)
        {
            return Resultado.Fallo<IReadOnlyList<LineaRemesaAdeudo>>(Error.Conflicto("remesa.presentada", $"La remesa nº {Numero} ya se ha presentado: registra la devolución de los adeudos."));
        }

        var suyas = _lineas.Where(l => lineaIds.Contains(l.Id)).ToList();
        if (suyas.Count == 0 || suyas.Count != lineaIds.Count)
        {
            return Resultado.Fallo<IReadOnlyList<LineaRemesaAdeudo>>(LineaNoEncontrada);
        }

        if (suyas.Count == _lineas.Count)
        {
            return Resultado.Fallo<IReadOnlyList<LineaRemesaAdeudo>>(Error.Conflicto("remesa.sin_adeudos", "La remesa se quedaría sin adeudos: anúlala."));
        }

        suyas.ForEach(l => _lineas.Remove(l));
        return Resultado.Ok<IReadOnlyList<LineaRemesaAdeudo>>(suyas);
    }

    /// <summary>La secuencia con la que ha quedado cada adeudo en el fichero después de quitar otros.</summary>
    /// <param name="secuencias">Por identificador del adeudo.</param>
    public void CambiarSecuencias(IReadOnlyDictionary<string, string> secuencias)
    {
        ArgumentNullException.ThrowIfNull(secuencias);
        foreach (var l in _lineas.Where(l => secuencias.ContainsKey(l.IdentificadorAdeudo)))
        {
            l.CambiarSecuencia(secuencias[l.IdentificadorAdeudo]);
        }

        Secuencia = _lineas.Select(l => l.Secuencia).Distinct(StringComparer.Ordinal).ToList() is [{ } unica] ? unica : SecuenciaVarias;
    }

    /// <summary>Anota lo que ha liquidado el banco.</summary>
    public void Liquidar(LiquidacionRemesa liquidacion)
    {
        ArgumentNullException.ThrowIfNull(liquidacion);
        Liquidaciones = [.. Liquidaciones, liquidacion];
        if (liquidacion.Tipo == TipoLiquidacion.Anticipo)
        {
            FechaAnticipo = liquidacion.Fecha;
            FechaPresentacion ??= liquidacion.Fecha;
        }
    }

    public void AnotarFactura(FacturaEntidad factura) => Facturas = [.. Facturas, factura];

    /// <summary>Por qué no se puede anticipar. Null si se puede.</summary>
    public Error? NoSeAnticipa() =>
        Modalidad != ModalidadRemesa.Descuento ? Error.Conflicto("remesa.no_al_descuento", $"La remesa nº {Numero} va al cobro: cámbiala al descuento para registrar el anticipo.")
        : Estado != EstadoRemesa.Generada ? YaLiquidada
        : Anticipada ? Error.Conflicto("remesa.anticipada", $"El anticipo de la remesa nº {Numero} ya está registrado.")
        : _lineas.Exists(l => l.Cobrada) || !PorCobrar.Any() ? YaLiquidada
        : null;

    /// <summary>Anota la cuenta de la empresa en la que se abona (la del fichero que se entrega al banco).</summary>
    public void EstablecerCuentaAbono(Guid? cuentaBancariaId, string? iban)
    {
        CuentaBancariaId = cuentaBancariaId is { } id && id != Guid.Empty ? id : null;
        IbanAbono = CuentaIban.Normalizar(iban);
    }

    /// <summary>Importe de los adeudos vivos (sin los devueltos).</summary>
    public decimal Total => Redondeo.Dos(_lineas.Where(l => l.Estado != EstadoLineaRemesa.Devuelta).Sum(l => l.Importe));

    public static Resultado<RemesaAdeudos> Crear(Guid empresaId, int numero, FormatoRemesa formato, string? esquema, string? secuencia,
        IReadOnlyList<AdeudoRemesa> adeudos, IReloj reloj)
    {
        ArgumentNullException.ThrowIfNull(adeudos);
        ArgumentNullException.ThrowIfNull(reloj);

        if (numero <= 0)
        {
            return Resultado.Fallo<RemesaAdeudos>(Error.Validacion("remesa.numero_invalido", "El número de remesa debe ser mayor que cero."));
        }

        if (adeudos.Count == 0)
        {
            return Resultado.Fallo<RemesaAdeudos>(Error.Validacion("remesa.sin_adeudos", "La remesa no tiene ningún adeudo."));
        }

        var repetido = adeudos.GroupBy(a => (a.TipoDocumento, a.DocumentoId, a.NumeroVencimiento)).FirstOrDefault(g => g.Count() > 1);
        if (repetido is not null)
        {
            var a = repetido.First();
            return Resultado.Fallo<RemesaAdeudos>(Error.Validacion("remesa.vencimiento_repetido",
                $"El vencimiento {a.NumeroVencimiento} de {a.Referencia} está dos veces en la remesa."));
        }

        if (adeudos.Select(a => a.IdentificadorAdeudo).Distinct(StringComparer.Ordinal).Count() != adeudos.Count)
        {
            return Resultado.Fallo<RemesaAdeudos>(Error.Validacion("remesa.identificador_repetido", "Dos adeudos tienen el mismo identificador."));
        }

        if (adeudos.Any(a => Redondeo.Dos(a.Importe) <= 0m))
        {
            return Resultado.Fallo<RemesaAdeudos>(Error.Validacion("remesa.importe_invalido", "Todos los adeudos deben tener un importe mayor que cero."));
        }

        if (adeudos.Any(a => a.FechaCargo < a.FechaVencimiento))
        {
            return Resultado.Fallo<RemesaAdeudos>(Error.Validacion("remesa.cargo_antes_del_vencimiento", "No se puede cargar un adeudo antes de su vencimiento."));
        }

        var secuencias = adeudos.Select(a => a.Secuencia).Distinct(StringComparer.Ordinal).ToList();
        var resumen = secuencias.Any(x => x is null) ? NormalizarSecuencia(secuencia)
            : secuencias.Count == 1 ? NormalizarSecuencia(secuencias[0]) : SecuenciaVarias;
        var remesa = new RemesaAdeudos(Guid.NewGuid(), empresaId, numero, formato,
            string.Equals(esquema, "B2B", StringComparison.OrdinalIgnoreCase) ? "B2B" : "CORE",
            resumen, reloj.AhoraUtc);
        foreach (var a in adeudos)
        {
            remesa._lineas.Add(new LineaRemesaAdeudo(remesa.Id, a));
        }

        return Resultado.Ok(remesa);
    }

    /// <summary>Normaliza la secuencia SEPA: OOFF (por defecto), FRST, RCUR o FNAL.</summary>
    public static string NormalizarSecuencia(string? secuencia)
    {
        var s = (secuencia ?? "OOFF").Trim().ToUpperInvariant();
        return s is "OOFF" or "FRST" or "RCUR" or "FNAL" ? s : "OOFF";
    }

    /// <summary>Guarda el fichero generado (se genera después de crear la remesa, porque lleva su número).</summary>
    /// <param name="identificador">El del mensaje SEPA. Null = no cambia.</param>
    public void AdjuntarFichero(string nombreArchivo, string fichero, string? identificador = null)
    {
        IdentificadorMensaje = identificador ?? IdentificadorMensaje;
        ArgumentException.ThrowIfNullOrWhiteSpace(nombreArchivo);
        ArgumentNullException.ThrowIfNull(fichero);
        NombreArchivo = nombreArchivo.Length <= LongitudMaximaNombreArchivo ? nombreArchivo : nombreArchivo[..LongitudMaximaNombreArchivo];
        Fichero = fichero;
    }

    /// <summary>Líneas vivas: las que ocupan su vencimiento.</summary>
    public IEnumerable<LineaRemesaAdeudo> LineasIncluidas => _lineas.Where(l => l.Estado == EstadoLineaRemesa.Incluida);

    /// <summary>
    /// Anota los adeudos cobrados, con el movimiento de cada uno en <paramref name="cobros"/>. Queda cobrada cuando no falta ninguno.
    /// </summary>
    public Resultado MarcarCobrada(DateOnly fecha, IReadOnlyDictionary<Guid, Guid> cobros)
    {
        ArgumentNullException.ThrowIfNull(cobros);
        if (Estado != EstadoRemesa.Generada)
        {
            return Resultado.Fallo(Error.Conflicto("remesa.no_generada", $"La remesa nº {Numero} está {Estado.ToString().ToLowerInvariant()}: solo se cobra una remesa generada."));
        }

        var suyas = PorCobrar.Where(l => cobros.ContainsKey(l.Id)).ToList();
        if (suyas.Count == 0)
        {
            return Resultado.Fallo(Error.Conflicto("remesa.sin_adeudos_vivos", "Todos los adeudos de la remesa están devueltos: no hay nada que cobrar."));
        }

        suyas.ForEach(l => l.Cobrar(cobros[l.Id]));
        AlDia(fecha);
        return Resultado.Ok();
    }

    /// <summary>Está cobrada mientras no quede ningún adeudo por cobrar.</summary>
    private void AlDia(DateOnly? fecha)
    {
        var cobrada = !PorCobrar.Any() && _lineas.Exists(l => l.Cobrada);
        (Estado, FechaCobro) = cobrada ? (EstadoRemesa.Cobrada, fecha ?? FechaCobro ?? Liquidaciones.LastOrDefault(l => l.Tipo == TipoLiquidacion.Cobro)?.Fecha) : (EstadoRemesa.Generada, null);
    }

    /// <summary>Por qué no se puede anular la operación de una de sus liquidaciones. Null si se puede.</summary>
    /// <param name="movimientos">Los movimientos de la operación.</param>
    public Error? NoSeDeshace(Guid operacionId, IReadOnlyCollection<Guid> movimientos)
    {
        ArgumentNullException.ThrowIfNull(movimientos);
        if (Liquidaciones.Any(l => l.OperacionId == operacionId && l.Tipo == TipoLiquidacion.Anticipo) && _lineas.Exists(l => l.Cobrada || l.OperacionDevolucionId is not null))
        {
            return Error.Conflicto("remesa.con_cobros", $"La remesa nº {Numero} tiene adeudos cobrados o devueltos: anula antes esos movimientos.");
        }

        return _lineas.Find(l => l.MovimientoId is { } m && movimientos.Contains(m) && l.Estado == EstadoLineaRemesa.Devuelta) is { } devuelta
            ? Error.Conflicto("remesa.linea_devuelta", $"El adeudo de {devuelta.Descripcion} está devuelto: anula antes su devolución.") : null;
    }

    /// <summary>Se ha anulado la operación de una de sus liquidaciones: lo que recogía vuelve a estar como antes.</summary>
    /// <param name="movimientos">Los movimientos de la operación.</param>
    /// <returns>Los adeudos que vuelven a estar en la remesa porque se deshace su devolución.</returns>
    public Resultado<IReadOnlyList<LineaRemesaAdeudo>> Deshacer(Guid operacionId, IReadOnlyCollection<Guid> movimientos)
    {
        ArgumentNullException.ThrowIfNull(movimientos);
        if (NoSeDeshace(operacionId, movimientos) is { } no)
        {
            return Resultado.Fallo<IReadOnlyList<LineaRemesaAdeudo>>(no);
        }

        _lineas.Where(l => l.MovimientoId is { } m && movimientos.Contains(m)).ToList().ForEach(l => l.DeshacerCobro());
        var devueltas = _lineas.Where(l => l.OperacionDevolucionId == operacionId).ToList();
        devueltas.ForEach(l => l.DeshacerDevolucion());
        if (Liquidaciones.Any(l => l.OperacionId == operacionId && l.Tipo == TipoLiquidacion.Anticipo))
        {
            FechaAnticipo = null;
        }

        Liquidaciones = Liquidaciones.Where(l => l.OperacionId != operacionId).ToList();
        AlDia(null);
        return Resultado.Ok<IReadOnlyList<LineaRemesaAdeudo>>(devueltas);
    }

    /// <summary>Deshace una devolución que el banco no ha cargado en la cuenta: el adeudo vuelve a estar en la remesa.</summary>
    public Resultado<LineaRemesaAdeudo> Restituir(Guid lineaId)
    {
        if (_lineas.Find(l => l.Id == lineaId) is not { } linea)
        {
            return Resultado.Fallo<LineaRemesaAdeudo>(LineaNoEncontrada);
        }

        if (linea.Estado != EstadoLineaRemesa.Devuelta || linea.OperacionDevolucionId is not null)
        {
            return Resultado.Fallo<LineaRemesaAdeudo>(Error.Conflicto("remesa.linea_no_devuelta",
                linea.Estado == EstadoLineaRemesa.Devuelta ? $"La devolución de {linea.Descripcion} está registrada en la cuenta: anula su movimiento." : $"El adeudo de {linea.Descripcion} no está devuelto."));
        }

        linea.DeshacerDevolucion();
        AlDia(null);
        return Resultado.Ok(linea);
    }

    private static readonly Error LineaNoEncontrada = Error.NoEncontrado("remesa.linea_no_encontrada", "El adeudo no pertenece a esta remesa.");

    /// <summary>
    /// Devuelve un adeudo: lo rechaza o lo devuelve el banco. Su vencimiento queda libre. El cobro que tuviera sigue registrado; quien llama apunta su devolución.
    /// </summary>
    public Resultado<LineaRemesaAdeudo> DevolverLinea(Guid lineaId, DatosDevolucion datos, IReloj reloj)
    {
        ArgumentNullException.ThrowIfNull(datos);
        ArgumentNullException.ThrowIfNull(reloj);
        if (Estado == EstadoRemesa.Anulada)
        {
            return Resultado.Fallo<LineaRemesaAdeudo>(Error.Conflicto("remesa.anulada", $"La remesa nº {Numero} está anulada."));
        }

        var linea = _lineas.SingleOrDefault(l => l.Id == lineaId);
        if (linea is null)
        {
            return Resultado.Fallo<LineaRemesaAdeudo>(LineaNoEncontrada);
        }

        if (linea.Estado != EstadoLineaRemesa.Incluida)
        {
            return Resultado.Fallo<LineaRemesaAdeudo>(Error.Conflicto("remesa.linea_devuelta", $"El adeudo de {linea.Descripcion} ya está devuelto."));
        }

        if (datos.Gastos < 0m)
        {
            return Resultado.Fallo<LineaRemesaAdeudo>(Error.Validacion("remesa.gastos_no_validos", "Los gastos de devolución no pueden ser negativos."));
        }

        linea.Devolver(datos, reloj.AhoraUtc);
        AlDia(null);
        return Resultado.Ok(linea);
    }

    /// <summary>Anula una remesa que aún no se ha cobrado: todos sus vencimientos vuelven a estar libres.</summary>
    public Resultado Anular(string? motivo, IReloj reloj)
    {
        ArgumentNullException.ThrowIfNull(reloj);
        if (Estado != EstadoRemesa.Generada)
        {
            return Resultado.Fallo(Error.Conflicto("remesa.no_anulable",
                Estado == EstadoRemesa.Cobrada
                    ? $"La remesa nº {Numero} ya está cobrada: devuelve los adeudos que el banco no haya cargado."
                    : $"La remesa nº {Numero} ya está anulada."));
        }

        if (Liquidaciones.Count > 0)
        {
            return Resultado.Fallo(Error.Conflicto("remesa.no_anulable", $"La remesa nº {Numero} ya tiene liquidaciones del banco: anula antes sus movimientos o devuelve los adeudos que falten."));
        }

        foreach (var l in LineasIncluidas.ToList())
        {
            l.Anular();
        }

        Estado = EstadoRemesa.Anulada;
        AnuladaEn = reloj.AhoraUtc;
        MotivoAnulacion = string.IsNullOrWhiteSpace(motivo) ? null : motivo.Trim()[..Math.Min(motivo.Trim().Length, LineaRemesaAdeudo.LongitudMaximaMotivo)];
        return Resultado.Ok();
    }
}
