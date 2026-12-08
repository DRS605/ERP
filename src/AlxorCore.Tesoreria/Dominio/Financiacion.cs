using AlxorCore.Nucleo.Comun;
using AlxorCore.Nucleo.Dominio;
using AlxorCore.Nucleo.Resultados;
using AlxorCore.Nucleo.Tiempo;

namespace AlxorCore.Tesoreria.Dominio;

/// <summary>Tipo de financiación.</summary>
public enum TipoFinanciacion
{
    /// <summary>Préstamo (se amortiza el capital completo).</summary>
    Prestamo = 1,

    /// <summary>Leasing / renting con opción de compra (queda un valor residual al final).</summary>
    Leasing = 2,
}

/// <summary>Estado de una financiación.</summary>
public enum EstadoFinanciacion
{
    Vigente = 1,
    Cancelada = 2,
}

/// <summary>Una línea del cuadro de amortización.</summary>
public sealed record LineaCuadro(int Numero, DateOnly Fecha, decimal Cuota, decimal Interes, decimal Amortizacion, decimal Pendiente, bool Pagada);

/// <summary>
/// Financiación: un <b>préstamo</b> o un <b>leasing</b>. Guarda las condiciones (capital, interés, número
/// de cuotas, periodicidad, valor residual) y calcula el <b>cuadro de amortización</b> por el método
/// francés (cuota constante). El valor residual permite modelar el leasing (la última cuota deja
/// pendiente ese importe como opción de compra). Se marcan las cuotas ya pagadas para derivar el capital
/// pendiente y alimentar la previsión de tesorería con las cuotas futuras.
/// </summary>
public sealed class Financiacion : RaizAgregadoEmpresa<Guid>
{
    public const int LongitudMaximaDescripcion = 160;
    public const int LongitudMaximaEntidad = 120;

    private Financiacion(Guid id)
        : base(id, Guid.Empty)
    {
        Descripcion = null!;
    }

    private Financiacion(
        Guid id, Guid empresaId, TipoFinanciacion tipo, string descripcion, string? entidad, decimal capital,
        decimal tipoInteresAnual, int numeroCuotas, int periodicidadMeses, DateOnly fechaPrimeraCuota, decimal valorResidual, DateTimeOffset ahora)
        : base(id, empresaId)
    {
        Tipo = tipo;
        Descripcion = descripcion;
        Entidad = entidad;
        Capital = capital;
        TipoInteresAnual = tipoInteresAnual;
        NumeroCuotas = numeroCuotas;
        PeriodicidadMeses = periodicidadMeses;
        FechaPrimeraCuota = fechaPrimeraCuota;
        ValorResidual = valorResidual;
        CuotasPagadas = 0;
        Estado = EstadoFinanciacion.Vigente;
        CreadoEn = ahora;
    }

    public TipoFinanciacion Tipo { get; private set; }

    public string Descripcion { get; private set; }

    public string? Entidad { get; private set; }

    /// <summary>Capital inicial financiado.</summary>
    public decimal Capital { get; private set; }

    /// <summary>Tipo de interés nominal anual (en %).</summary>
    public decimal TipoInteresAnual { get; private set; }

    public int NumeroCuotas { get; private set; }

    /// <summary>Meses entre cuotas (1 = mensual, 3 = trimestral…).</summary>
    public int PeriodicidadMeses { get; private set; }

    public DateOnly FechaPrimeraCuota { get; private set; }

    /// <summary>Valor residual / opción de compra al final (0 en un préstamo).</summary>
    public decimal ValorResidual { get; private set; }

    public int CuotasPagadas { get; private set; }

    public EstadoFinanciacion Estado { get; private set; }

    public DateTimeOffset CreadoEn { get; private set; }

    public static Resultado<Financiacion> Crear(
        Guid empresaId, TipoFinanciacion tipo, string? descripcion, string? entidad, decimal capital,
        decimal tipoInteresAnual, int numeroCuotas, int periodicidadMeses, DateOnly fechaPrimeraCuota, decimal valorResidual, IReloj reloj)
    {
        ArgumentNullException.ThrowIfNull(reloj);

        var desc = (descripcion ?? string.Empty).Trim();
        if (desc.Length == 0)
        {
            return Resultado.Fallo<Financiacion>(Error.Validacion("financiacion.descripcion_vacia", "Indica una descripción (p. ej. «Préstamo ICO» o «Leasing furgoneta»)."));
        }

        if (desc.Length > LongitudMaximaDescripcion)
        {
            return Resultado.Fallo<Financiacion>(Error.Validacion("financiacion.descripcion_larga", $"La descripción no puede superar {LongitudMaximaDescripcion} caracteres."));
        }

        if (capital <= 0m)
        {
            return Resultado.Fallo<Financiacion>(Error.Validacion("financiacion.capital_invalido", "El capital debe ser mayor que cero."));
        }

        if (tipoInteresAnual < 0m)
        {
            return Resultado.Fallo<Financiacion>(Error.Validacion("financiacion.interes_invalido", "El tipo de interés no puede ser negativo."));
        }

        if (numeroCuotas < 1)
        {
            return Resultado.Fallo<Financiacion>(Error.Validacion("financiacion.cuotas_invalidas", "El número de cuotas debe ser al menos 1."));
        }

        if (periodicidadMeses < 1)
        {
            return Resultado.Fallo<Financiacion>(Error.Validacion("financiacion.periodicidad_invalida", "La periodicidad debe ser de al menos 1 mes."));
        }

        var residual = Redondeo.Dos(Math.Max(0m, valorResidual));
        if (residual >= capital)
        {
            return Resultado.Fallo<Financiacion>(Error.Validacion("financiacion.residual_invalido", "El valor residual debe ser menor que el capital."));
        }

        var entidadLimpia = string.IsNullOrWhiteSpace(entidad) ? null : entidad.Trim();
        if (entidadLimpia is { Length: > LongitudMaximaEntidad })
        {
            entidadLimpia = entidadLimpia[..LongitudMaximaEntidad];
        }

        var financiacion = new Financiacion(
            Guid.NewGuid(), empresaId, tipo, desc, entidadLimpia, Redondeo.Dos(capital),
            tipoInteresAnual, numeroCuotas, periodicidadMeses, fechaPrimeraCuota, residual, reloj.AhoraUtc);
        return Resultado.Ok(financiacion);
    }

    /// <summary>Marca como pagada la siguiente cuota pendiente.</summary>
    public Resultado RegistrarCuotaPagada()
    {
        if (Estado != EstadoFinanciacion.Vigente)
        {
            return Resultado.Fallo(Error.Conflicto("financiacion.no_vigente", "La financiación no está vigente."));
        }

        if (CuotasPagadas >= NumeroCuotas)
        {
            return Resultado.Fallo(Error.Conflicto("financiacion.liquidada", "Ya se han pagado todas las cuotas."));
        }

        CuotasPagadas++;
        return Resultado.Ok();
    }

    /// <summary>Deshace el pago de la última cuota registrada.</summary>
    public Resultado DeshacerUltimaCuota()
    {
        if (CuotasPagadas <= 0)
        {
            return Resultado.Fallo(Error.Conflicto("financiacion.sin_cuotas", "No hay cuotas pagadas que deshacer."));
        }

        CuotasPagadas--;
        return Resultado.Ok();
    }

    public void Cancelar() => Estado = EstadoFinanciacion.Cancelada;

    /// <summary>Capital pendiente tras las cuotas ya pagadas.</summary>
    public decimal PendienteActual()
    {
        var cuadro = CalcularCuadro();
        if (CuotasPagadas <= 0)
        {
            return Capital;
        }

        var idx = Math.Min(CuotasPagadas, cuadro.Count) - 1;
        return cuadro[idx].Pendiente;
    }

    /// <summary>Importe de la cuota periódica (constante, método francés).</summary>
    public decimal CuotaPeriodica()
    {
        var cuadro = CalcularCuadro();
        return cuadro.Count > 0 ? cuadro[0].Cuota : 0m;
    }

    /// <summary>
    /// Calcula el cuadro de amortización por el método francés (cuota constante), dejando al final el
    /// valor residual como pendiente (opción de compra del leasing). La última cuota se ajusta para
    /// absorber los redondeos.
    /// </summary>
    public IReadOnlyList<LineaCuadro> CalcularCuadro()
    {
        var n = NumeroCuotas;
        var r = (double)(TipoInteresAnual / 100m) * (PeriodicidadMeses / 12.0);

        decimal cuotaBase;
        if (r <= 0)
        {
            cuotaBase = Redondeo.Dos((Capital - ValorResidual) / n);
        }
        else
        {
            var f = Math.Pow(1 + r, n);
            // Cuota de un préstamo con valor final (balloon) = r·(PV·f − FV) / (f − 1).
            cuotaBase = Redondeo.Dos((decimal)((r * ((double)Capital * f - (double)ValorResidual)) / (f - 1)));
        }

        var lineas = new List<LineaCuadro>(n);
        var pendiente = Capital;
        for (var k = 1; k <= n; k++)
        {
            var fecha = FechaPrimeraCuota.AddMonths((k - 1) * PeriodicidadMeses);
            var interes = Redondeo.Dos(pendiente * (decimal)r);
            decimal amortizacion;
            decimal cuota;
            if (k == n)
            {
                // Última cuota: amortiza lo que queda hasta el valor residual (absorbe redondeos).
                amortizacion = Redondeo.Dos(pendiente - ValorResidual);
                cuota = Redondeo.Dos(amortizacion + interes);
            }
            else
            {
                cuota = cuotaBase;
                amortizacion = Redondeo.Dos(cuota - interes);
            }

            pendiente = Redondeo.Dos(pendiente - amortizacion);
            lineas.Add(new LineaCuadro(k, fecha, cuota, interes, amortizacion, pendiente, k <= CuotasPagadas));
        }

        return lineas;
    }
}
