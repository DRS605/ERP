using AlxorCore.Nucleo.Comun;
using AlxorCore.Nucleo.Dominio;
using AlxorCore.Nucleo.Resultados;

namespace AlxorCore.Organizacion.Dominio;

/// <summary>Un vencimiento calculado de un documento: su fecha y su importe.</summary>
public sealed record VencimientoCalculado(DateOnly Fecha, decimal Importe);

/// <summary>
/// Modalidad de pago de una empresa (contado, transferencia a 30 días, 30/60/90…). Define si el
/// documento genera <b>vencimientos</b>, en cuántos <b>plazos</b> y con qué separación, si el pago se
/// ajusta a un <b>día de pago fijo</b> del mes, y si al emitir/registrar el documento se registra el
/// <b>pago automáticamente</b> (para las que ya están pagadas al contado).
/// </summary>
public sealed class FormaPago : RaizAgregadoEmpresa<Guid>
{
    public const int LongitudMaximaNombre = 80;
    public const int DiasMaximos = 3650;
    public const int PlazosMaximos = 36;

    private FormaPago(Guid id)
        : base(id, Guid.Empty)
    {
        Nombre = null!;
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
        Activo = true;
    }

    public string Nombre { get; private set; }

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

            var dias = Enumerable.Range(0, Math.Max(1, NumeroPlazos)).Select(i => DiasVencimiento + (i * DiasEntrePlazos));
            var texto = string.Join("/", dias) + " días";
            return DiaPagoFijo is { } d ? $"{texto}, día {d}" : texto;
        }
    }

    public static Resultado<FormaPago> Crear(Guid empresaId, string? nombre, bool generaVencimiento, int diasVencimiento, bool registrarPagoAutomatico, int numeroPlazos = 1, int diasEntrePlazos = 0, int? diaPagoFijo = null)
    {
        var error = Validar(ref nombre, ref diasVencimiento, generaVencimiento, ref numeroPlazos, ref diasEntrePlazos, diaPagoFijo);
        if (error is not null)
        {
            return Resultado.Fallo<FormaPago>(error);
        }

        return Resultado.Ok(new FormaPago(Guid.NewGuid(), empresaId, nombre!, generaVencimiento, diasVencimiento, numeroPlazos, diasEntrePlazos, diaPagoFijo, registrarPagoAutomatico));
    }

    public Resultado Actualizar(string? nombre, bool generaVencimiento, int diasVencimiento, bool registrarPagoAutomatico, int numeroPlazos = 1, int diasEntrePlazos = 0, int? diaPagoFijo = null)
    {
        var error = Validar(ref nombre, ref diasVencimiento, generaVencimiento, ref numeroPlazos, ref diasEntrePlazos, diaPagoFijo);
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
        return Resultado.Ok();
    }

    public void Desactivar() => Activo = false;

    /// <summary>
    /// Reparte <paramref name="total"/> en los vencimientos de esta forma de pago a partir de
    /// <paramref name="fechaBase"/>: un vencimiento por plazo, con importe repartido a partes iguales (el
    /// último absorbe el redondeo) y la fecha ajustada al día de pago fijo si lo hay. Una forma de pago
    /// que no genera vencimiento devuelve un único vencimiento al contado en la fecha base.
    /// </summary>
    public IReadOnlyList<VencimientoCalculado> CalcularVencimientos(decimal total, DateOnly fechaBase)
    {
        var plazos = GeneraVencimiento ? Math.Max(1, NumeroPlazos) : 1;
        var lista = new List<VencimientoCalculado>(plazos);
        var cuota = Redondeo.Dos(total / plazos);
        decimal acumulado = 0m;

        for (var i = 0; i < plazos; i++)
        {
            var dias = GeneraVencimiento ? DiasVencimiento + (i * DiasEntrePlazos) : 0;
            var fecha = AjustarDiaFijo(fechaBase.AddDays(dias));
            var importe = i == plazos - 1 ? total - acumulado : cuota;
            acumulado += importe;
            lista.Add(new VencimientoCalculado(fecha, importe));
        }

        return lista;
    }

    /// <summary>Fecha del último vencimiento para un importe dado (equivale a la fecha de vencimiento clásica).</summary>
    public DateOnly FechaUltimoVencimiento(DateOnly fechaBase) =>
        CalcularVencimientos(0m, fechaBase)[^1].Fecha;

    private DateOnly AjustarDiaFijo(DateOnly fecha)
    {
        if (DiaPagoFijo is not { } dia)
        {
            return fecha;
        }

        var diasMes = DateTime.DaysInMonth(fecha.Year, fecha.Month);
        var ajustada = new DateOnly(fecha.Year, fecha.Month, Math.Min(dia, diasMes));
        return ajustada < fecha ? SiguienteMesConDia(fecha, dia) : ajustada;
    }

    private static DateOnly SiguienteMesConDia(DateOnly fecha, int dia)
    {
        var siguiente = fecha.AddMonths(1);
        var diasMes = DateTime.DaysInMonth(siguiente.Year, siguiente.Month);
        return new DateOnly(siguiente.Year, siguiente.Month, Math.Min(dia, diasMes));
    }

    private static Error? Validar(ref string? nombre, ref int diasVencimiento, bool generaVencimiento, ref int numeroPlazos, ref int diasEntrePlazos, int? diaPagoFijo)
    {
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
}
