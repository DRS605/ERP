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

/// <summary>
/// Un adeudo de la remesa: un <b>vencimiento</b> concreto de una factura (o de una partida de cartera
/// inicial) con el importe que se carga y la fecha de cargo pedida al banco.
/// </summary>
public sealed class LineaRemesaAdeudo : EntidadBase<Guid>
{
    public const int LongitudMaximaReferencia = 60;
    public const int LongitudMaximaCliente = 200;
    public const int LongitudMaximaMotivo = 300;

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

    /// <summary>Texto con el plazo: «F-2026/0001» o «F-2026/0001 · plazo 2/3».</summary>
    public string Descripcion => TotalVencimientos > 1 ? $"{Referencia} · plazo {NumeroVencimiento}/{TotalVencimientos}" : Referencia;

    internal void Cobrar(Guid movimientoId) => MovimientoId = movimientoId;

    internal void Devolver(string? motivo, DateTimeOffset ahora)
    {
        Estado = EstadoLineaRemesa.Devuelta;
        MotivoDevolucion = string.IsNullOrWhiteSpace(motivo) ? null : Recortar(motivo.Trim(), LongitudMaximaMotivo);
        DevueltaEn = ahora;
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

    public IReadOnlyList<LineaRemesaAdeudo> Lineas => _lineas.AsReadOnly();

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
    public void AdjuntarFichero(string nombreArchivo, string fichero)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(nombreArchivo);
        ArgumentNullException.ThrowIfNull(fichero);
        NombreArchivo = nombreArchivo.Length <= LongitudMaximaNombreArchivo ? nombreArchivo : nombreArchivo[..LongitudMaximaNombreArchivo];
        Fichero = fichero;
    }

    /// <summary>Líneas vivas: las que ocupan su vencimiento.</summary>
    public IEnumerable<LineaRemesaAdeudo> LineasIncluidas => _lineas.Where(l => l.Estado == EstadoLineaRemesa.Incluida);

    /// <summary>
    /// Marca la remesa como cobrada. <paramref name="cobros"/> da el movimiento de cobro registrado para cada
    /// línea incluida (lo crea quien llama, que sabe registrar cobros).
    /// </summary>
    public Resultado MarcarCobrada(DateOnly fecha, IReadOnlyDictionary<Guid, Guid> cobros)
    {
        ArgumentNullException.ThrowIfNull(cobros);
        if (Estado != EstadoRemesa.Generada)
        {
            return Resultado.Fallo(Error.Conflicto("remesa.no_generada", $"La remesa nº {Numero} está {Estado.ToString().ToLowerInvariant()}: solo se cobra una remesa generada."));
        }

        var incluidas = LineasIncluidas.ToList();
        if (incluidas.Count == 0)
        {
            return Resultado.Fallo(Error.Conflicto("remesa.sin_adeudos_vivos", "Todos los adeudos de la remesa están devueltos: no hay nada que cobrar."));
        }

        if (incluidas.Any(l => !cobros.ContainsKey(l.Id)))
        {
            return Resultado.Fallo(Error.Validacion("remesa.cobro_incompleto", "Falta el cobro de algún adeudo de la remesa."));
        }

        foreach (var l in incluidas)
        {
            l.Cobrar(cobros[l.Id]);
        }

        Estado = EstadoRemesa.Cobrada;
        FechaCobro = fecha;
        return Resultado.Ok();
    }

    /// <summary>
    /// Devuelve un adeudo (lo rechaza o lo devuelve el banco). Libera su vencimiento y devuelve el cobro que
    /// tenía registrado, para que quien llama lo deshaga.
    /// </summary>
    public Resultado<Guid?> DevolverLinea(Guid lineaId, string? motivo, IReloj reloj)
    {
        ArgumentNullException.ThrowIfNull(reloj);
        if (Estado == EstadoRemesa.Anulada)
        {
            return Resultado.Fallo<Guid?>(Error.Conflicto("remesa.anulada", $"La remesa nº {Numero} está anulada."));
        }

        var linea = _lineas.SingleOrDefault(l => l.Id == lineaId);
        if (linea is null)
        {
            return Resultado.Fallo<Guid?>(Error.NoEncontrado("remesa.linea_no_encontrada", "El adeudo no pertenece a esta remesa."));
        }

        if (linea.Estado != EstadoLineaRemesa.Incluida)
        {
            return Resultado.Fallo<Guid?>(Error.Conflicto("remesa.linea_devuelta", $"El adeudo de {linea.Descripcion} ya está devuelto."));
        }

        var movimiento = linea.MovimientoId;
        linea.Devolver(motivo, reloj.AhoraUtc);
        return Resultado.Ok(movimiento);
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
