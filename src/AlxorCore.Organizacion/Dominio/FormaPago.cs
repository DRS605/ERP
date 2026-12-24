using AlxorCore.Nucleo.Comun;
using AlxorCore.Nucleo.Dominio;
using AlxorCore.Nucleo.Resultados;

namespace AlxorCore.Organizacion.Dominio;

/// <summary>Un vencimiento calculado de un documento: su fecha y su importe.</summary>
public sealed record VencimientoCalculado(DateOnly Fecha, decimal Importe);

/// <summary>
/// Modalidad de pago de una empresa (contado, transferencia a 30 días, recibo 30/60/90…). Tiene un
/// <b>código</b> único, el <b>medio</b> con el que se cobra o paga (recibo domiciliado, transferencia,
/// confirming, efectivo…) y su <b>uso</b> (cobros, pagos o ambos). Define si el documento genera
/// <b>vencimientos</b>, en cuántos <b>plazos</b> y con qué separación, o con <b>tramos</b> de días y porcentaje
/// propios; si cada vencimiento se lleva a <b>fin de mes</b> o a un <b>día de pago fijo</b>, y si al
/// emitir/registrar el documento se registra el <b>pago automáticamente</b> (las que ya están pagadas al contado).
/// </summary>
public sealed class FormaPago : RaizAgregadoEmpresa<Guid>
{
    public const int LongitudMaximaNombre = 80;
    public const int LongitudMaximaCodigo = 10;
    public const int DiasMaximos = 3650;
    public const int PlazosMaximos = 36;

    private FormaPago(Guid id)
        : base(id, Guid.Empty)
    {
        Nombre = null!;
        Codigo = null!;
        Tramos = [];
    }

    private FormaPago(Guid id, Guid empresaId, string nombre, bool generaVencimiento, int diasVencimiento, int numeroPlazos, int diasEntrePlazos, int? diaPagoFijo, bool registrarPagoAutomatico)
        : base(id, empresaId)
    {
        Nombre = nombre;
        GeneraVencimiento = generaVencimiento;
        DiasVencimiento = diasVencimiento;
        NumeroPlazos = numeroPlazos;
        DiasEntrePlazos = diasEntrePlazos;
        DiaPagoFijo = diaPagoFijo;
        RegistrarPagoAutomatico = registrarPagoAutomatico;
        Codigo = string.Empty;
        Tramos = [];
        Activo = true;
    }

    /// <summary>Código corto y único en la empresa (p. ej. «01», «REC30»). Se autonumera si no se indica.</summary>
    public string Codigo { get; private set; }

    public string Nombre { get; private set; }

    /// <summary>Su nombre en los otros idiomas de los documentos, por código de idioma.</summary>
    public IReadOnlyDictionary<string, string> NombreEnIdiomas { get; private set; } = Traducciones.Ninguna;

    public Resultado EstablecerNombreEnIdiomas(IReadOnlyDictionary<string, string?>? nombres)
    {
        var leidos = Traducciones.Leer(nombres, LongitudMaximaNombre);
        if (leidos.EsFallo)
        {
            return Resultado.Fallo(leidos.Error);
        }

        NombreEnIdiomas = leidos.Valor;
        return Resultado.Ok();
    }

    /// <summary>Medio con el que se cobra o paga: decide remesas, ficheros de pago y el método del cobro/pago registrado.</summary>
    public MedioPago Medio { get; private set; }

    /// <summary>Para qué se puede elegir: cobros a clientes, pagos a proveedores o ambos.</summary>
    public UsoFormaPago Uso { get; private set; }

    /// <summary>Cada vencimiento se lleva al último día de su mes (antes de los días de pago del tercero).</summary>
    public bool FinDeMes { get; private set; }

    /// <summary>
    /// Plazos con días y porcentaje propios (p. ej. 20 % al contado y 80 % a 60 días). Vacío = plazos iguales con
    /// <see cref="DiasVencimiento"/>, <see cref="NumeroPlazos"/> y <see cref="DiasEntrePlazos"/>.
    /// </summary>
    public IReadOnlyList<TramoVencimiento> Tramos { get; private set; }

    /// <summary>Si es <c>false</c>, el documento no genera un vencimiento abierto (se considera al contado).</summary>
    public bool GeneraVencimiento { get; private set; }

    /// <summary>Días desde la fecha del documento hasta el <b>primer</b> vencimiento (solo si <see cref="GeneraVencimiento"/>).</summary>
    public int DiasVencimiento { get; private set; }

    /// <summary>Número de plazos (vencimientos) en que se reparte el importe. 1 = pago único. Por defecto 1.</summary>
    public int NumeroPlazos { get; private set; }

    /// <summary>Días entre plazos consecutivos (p. ej. 30 para 30/60/90). Solo aplica si <see cref="NumeroPlazos"/> &gt; 1.</summary>
    public int DiasEntrePlazos { get; private set; }

    /// <summary>Día de pago fijo del mes (1–31) al que se ajusta cada vencimiento. Null = sin ajuste.</summary>
    public int? DiaPagoFijo { get; private set; }

    /// <summary>
    /// Si es <c>true</c>, al emitir/registrar el documento se registra el cobro/pago por el total en la
    /// fecha del documento (queda saldado). Se deja en <c>false</c> cuando el pago se registra aparte.
    /// </summary>
    public bool RegistrarPagoAutomatico { get; private set; }

    public bool Activo { get; private set; }

    /// <summary>Resumen legible de los plazos (p. ej. «30/60/90 días» o «Contado»).</summary>
    public string ResumenPlazos
    {
        get
        {
            if (!GeneraVencimiento)
            {
                return "Contado";
            }

            var texto = Tramos.Count > 0
                ? string.Join(" · ", Tramos.Select(t => $"{Redondeo.FormatearCompacto(t.Porcentaje)} % a {t.Dias} d"))
                : string.Join("/", Enumerable.Range(0, Math.Max(1, NumeroPlazos)).Select(i => DiasVencimiento + (i * DiasEntrePlazos))) + " días";
            if (FinDeMes)
            {
                texto += ", fin de mes";
            }

            return DiaPagoFijo is { } d ? $"{texto}, día {d}" : texto;
        }
    }

    /// <summary>Crea una forma de pago. El código lo fija después quien la da de alta (autonumerado o el indicado).</summary>
    public static Resultado<FormaPago> Crear(Guid empresaId, string? nombre, bool generaVencimiento, int diasVencimiento, bool registrarPagoAutomatico, int numeroPlazos = 1, int diasEntrePlazos = 0, int? diaPagoFijo = null,
        MedioPago medio = MedioPago.NoIndicado, UsoFormaPago uso = UsoFormaPago.Ambos, bool finDeMes = false, IReadOnlyList<TramoVencimiento>? tramos = null)
    {
        var lista = tramos?.ToList() ?? [];
        var error = Validar(ref nombre, ref diasVencimiento, generaVencimiento, ref numeroPlazos, ref diasEntrePlazos, diaPagoFijo, medio, uso, lista);
        if (error is not null)
        {
            return Resultado.Fallo<FormaPago>(error);
        }

        var forma = new FormaPago(Guid.NewGuid(), empresaId, nombre!, generaVencimiento, diasVencimiento, numeroPlazos, diasEntrePlazos, diaPagoFijo, registrarPagoAutomatico)
        {
            Medio = medio,
            Uso = uso,
            FinDeMes = generaVencimiento && finDeMes,
            Tramos = lista,
        };
        return Resultado.Ok(forma);
    }

    public Resultado Actualizar(string? nombre, bool generaVencimiento, int diasVencimiento, bool registrarPagoAutomatico, int numeroPlazos = 1, int diasEntrePlazos = 0, int? diaPagoFijo = null,
        MedioPago medio = MedioPago.NoIndicado, UsoFormaPago uso = UsoFormaPago.Ambos, bool finDeMes = false, IReadOnlyList<TramoVencimiento>? tramos = null)
    {
        var lista = tramos?.ToList() ?? [];
        var error = Validar(ref nombre, ref diasVencimiento, generaVencimiento, ref numeroPlazos, ref diasEntrePlazos, diaPagoFijo, medio, uso, lista);
        if (error is not null)
        {
            return Resultado.Fallo(error);
        }

        Nombre = nombre!;
        GeneraVencimiento = generaVencimiento;
        DiasVencimiento = diasVencimiento;
        NumeroPlazos = numeroPlazos;
        DiasEntrePlazos = diasEntrePlazos;
        DiaPagoFijo = diaPagoFijo;
        RegistrarPagoAutomatico = registrarPagoAutomatico;
        Medio = medio;
        Uso = uso;
        FinDeMes = generaVencimiento && finDeMes;
        Tramos = lista;
        return Resultado.Ok();
    }

    /// <summary>
    /// Normaliza un código de forma de pago (mayúsculas, sin espacios a los lados) y comprueba que sea corto y
    /// solo de letras, dígitos, guion, punto o barra baja. Vacío devuelve null (se autonumera).
    /// </summary>
    public static Resultado<string?> NormalizarCodigo(string? codigo)
    {
        if (string.IsNullOrWhiteSpace(codigo))
        {
            return Resultado.Ok<string?>(null);
        }

        var limpio = codigo.Trim().ToUpperInvariant();
        if (limpio.Length > LongitudMaximaCodigo)
        {
            return Resultado.Fallo<string?>(Error.Validacion("forma_pago.codigo_largo", $"El código de la forma de pago admite {LongitudMaximaCodigo} caracteres como máximo."));
        }

        if (!limpio.All(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '.' or '_'))
        {
            return Resultado.Fallo<string?>(Error.Validacion("forma_pago.codigo_invalido", "El código de la forma de pago solo admite letras, dígitos, guion, punto y barra baja."));
        }

        return Resultado.Ok<string?>(limpio);
    }

    /// <summary>Fija el código ya normalizado y comprobado como único (ver <see cref="NormalizarCodigo"/>).</summary>
    public void EstablecerCodigo(string codigo)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(codigo);
        Codigo = codigo;
    }

    public void Desactivar() => Activo = false;

    /// <summary>Vuelve a dejarla disponible para nuevos documentos.</summary>
    public void Reactivar() => Activo = true;

    /// <summary>
    /// Reparte <paramref name="total"/> en los vencimientos de esta forma de pago a partir de
    /// <paramref name="fechaBase"/>: un vencimiento por plazo, con importe repartido a partes iguales (el
    /// último absorbe el redondeo) y la fecha ajustada al día de pago fijo si lo hay. Una forma de pago
    /// que no genera vencimiento devuelve un único vencimiento al contado en la fecha base.
    /// </summary>
    public IReadOnlyList<VencimientoCalculado> CalcularVencimientos(decimal total, DateOnly fechaBase) =>
        CalendarioVencimientos
            .CalcularConDiasPago(total, fechaBase, GeneraVencimiento, DiasVencimiento, NumeroPlazos, DiasEntrePlazos, DiaPagoFijo is { } d ? [d] : null, FinDeMes, Tramos)
            .Select(v => new VencimientoCalculado(v.Fecha, v.Importe))
            .ToList();

    /// <summary>Fecha del último vencimiento para un importe dado (equivale a la fecha de vencimiento clásica).</summary>
    public DateOnly FechaUltimoVencimiento(DateOnly fechaBase) =>
        CalcularVencimientos(0m, fechaBase)[^1].Fecha;

    private static Error? Validar(ref string? nombre, ref int diasVencimiento, bool generaVencimiento, ref int numeroPlazos, ref int diasEntrePlazos, int? diaPagoFijo,
        MedioPago medio, UsoFormaPago uso, List<TramoVencimiento> tramos)
    {
        if (!Enum.IsDefined(medio))
        {
            return Error.Validacion("forma_pago.medio_invalido", "El medio de pago no es válido.");
        }

        if (!Enum.IsDefined(uso))
        {
            return Error.Validacion("forma_pago.uso_invalido", "El uso de la forma de pago no es válido (cobros, pagos o ambos).");
        }

        if (!generaVencimiento)
        {
            tramos.Clear();
        }

        var errorTramos = ValidarTramos(tramos);
        if (errorTramos is not null)
        {
            return errorTramos;
        }

        if (tramos.Count > 0)
        {
            // Con tramos, los plazos son los suyos: el primero da los días y no hay separación fija.
            diasVencimiento = tramos[0].Dias;
            numeroPlazos = tramos.Count;
            diasEntrePlazos = 0;
        }

        nombre = string.IsNullOrWhiteSpace(nombre) ? null : nombre.Trim();
        if (nombre is null)
        {
            return Error.Validacion("forma_pago.nombre_vacio", "El nombre de la forma de pago es obligatorio.");
        }

        if (nombre.Length > LongitudMaximaNombre)
        {
            return Error.Validacion("forma_pago.nombre_largo", "El nombre de la forma de pago es demasiado largo.");
        }

        if (!generaVencimiento)
        {
            diasVencimiento = 0;
            numeroPlazos = 1;
            diasEntrePlazos = 0;
        }

        if (diasVencimiento is < 0 or > DiasMaximos)
        {
            return Error.Validacion("forma_pago.dias_invalidos", "Los días de vencimiento no son válidos.");
        }

        if (numeroPlazos is < 1 or > PlazosMaximos)
        {
            return Error.Validacion("forma_pago.plazos_invalidos", "El número de plazos debe estar entre 1 y 36.");
        }

        if (numeroPlazos == 1)
        {
            diasEntrePlazos = 0;
        }

        if (diasEntrePlazos is < 0 or > DiasMaximos)
        {
            return Error.Validacion("forma_pago.dias_entre_plazos_invalidos", "Los días entre plazos no son válidos.");
        }

        if (diaPagoFijo is < 1 or > 31)
        {
            return Error.Validacion("forma_pago.dia_pago_invalido", "El día de pago fijo debe estar entre 1 y 31.");
        }

        return null;
    }

    private static Error? ValidarTramos(List<TramoVencimiento> tramos)
    {
        if (tramos.Count == 0)
        {
            return null;
        }

        if (tramos.Count is < 2 or > PlazosMaximos)
        {
            return Error.Validacion("forma_pago.tramos_numero", $"Con porcentajes por plazo se requieren entre 2 y {PlazosMaximos} plazos (para uno solo, usa los días del primer vencimiento).");
        }

        for (var i = 0; i < tramos.Count; i++)
        {
            var t = tramos[i];
            if (t.Dias is < 0 or > DiasMaximos)
            {
                return Error.Validacion("forma_pago.tramo_dias", $"Los días del plazo {i + 1} deben estar entre 0 y {DiasMaximos}.");
            }

            if (i > 0 && t.Dias < tramos[i - 1].Dias)
            {
                return Error.Validacion("forma_pago.tramos_orden", $"Los plazos deben estar en orden: el {i + 1} vence antes que el {i}.");
            }

            if (t.Porcentaje <= 0m || t.Porcentaje > 100m || decimal.Round(t.Porcentaje, 2) != t.Porcentaje)
            {
                return Error.Validacion("forma_pago.tramo_porcentaje", $"El porcentaje del plazo {i + 1} debe ser mayor que 0 y no superior a 100, con dos decimales.");
            }
        }

        var suma = tramos.Sum(t => t.Porcentaje);
        if (suma != 100m)
        {
            return Error.Validacion("forma_pago.tramos_suma", $"Los porcentajes de los plazos suman {Redondeo.FormatearCompacto(suma)} %; deben sumar 100 %.");
        }

        return null;
    }
}
