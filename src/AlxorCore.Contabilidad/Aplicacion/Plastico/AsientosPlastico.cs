using AlxorCore.Contabilidad.Dominio;
using AlxorCore.Contabilidad.Dominio.Plastico;
using AlxorCore.Nucleo.Aplicacion;
using AlxorCore.Nucleo.Comun;
using AlxorCore.Nucleo.Resultados;
using AlxorCore.Nucleo.Tiempo;

namespace AlxorCore.Contabilidad.Aplicacion.Plastico;

/// <summary>
/// Los asientos de las declaraciones del impuesto sobre los envases de plástico, contra la 4755. Lo que paga quien compra fuera es más coste de lo
/// comprado; lo que repercute quien fabrica ya lo dejaron ahí sus facturas, y solo falta la diferencia.
/// </summary>
public sealed class AsientosPlastico
{
    private const string Banco = "572";

    private readonly IRepositorioAsientos _asientos;
    private readonly IRepositorioCuentas _cuentas;
    private readonly IRepositorioConfigContabilidad _config;
    private readonly ICuentasArticulo _cuentasArticulo;
    private readonly IReloj _reloj;

    public AsientosPlastico(IRepositorioAsientos asientos, IRepositorioCuentas cuentas, IRepositorioConfigContabilidad config, ICuentasArticulo cuentasArticulo, IReloj reloj)
    {
        _asientos = asientos;
        _cuentas = cuentas;
        _config = config;
        _cuentasArticulo = cuentasArticulo;
        _reloj = reloj;
    }

    public void Agregar(Asiento asiento) => _asientos.Agregar(asiento);

    /// <summary>El asiento que saldría al presentar ese periodo. Sin líneas si no hay nada que apuntar.</summary>
    public async Task<AsientoPropuestoPlastico> ProponerAsync(Guid empresaId, ActividadPlastico actividad, PeriodoPlastico periodo, CasillasPlastico casillas,
        IReadOnlyList<AsientoPlastico> libro, DestinoPlastico destino, CancellationToken ct)
    {
        if (!await LlevaAsientosAsync(empresaId, ct).ConfigureAwait(false))
        {
            return new AsientoPropuestoPlastico([], "La empresa lleva la contabilidad en modo Simple, sin asientos.", null);
        }

        decimal? enFacturas = null;
        var lineas = new List<LineaAsiento>();
        if (actividad == ActividadPlastico.Fabricante)
        {
            enFacturas = await EnFacturasAsync(empresaId, periodo, ct).ConfigureAwait(false);
            lineas.AddRange(Mover(PlanBasico.CuentaOtrosTributos, PlanBasico.CuentaImpuestoPlastico, casillas.Cuota - casillas.Deduccion - enFacturas.Value,
                "Impuesto de los envases que no va en las facturas"));
        }
        else
        {
            // El impuesto es más coste de lo comprado, y lo que se recupera, menos: cada parte a la cuenta de compras de su artículo.
            var cuentas = await CuentasDeCompraAsync(empresaId, libro, ct).ConfigureAwait(false);
            var porCuenta = Repartir(libro.Where(a => a.Tributa), casillas.Cuota, cuentas).Concat(Repartir(libro.Where(a => a.Deduce), casillas.Deduccion, cuentas).Select(p => (p.Cuenta, Importe: -p.Importe)))
                .GroupBy(p => p.Cuenta, StringComparer.Ordinal).Select(g => (Cuenta: g.Key, Importe: g.Sum(p => p.Importe))).Where(p => p.Importe != 0m).OrderBy(p => p.Cuenta, StringComparer.Ordinal).ToList();
            var contra = actividad == ActividadPlastico.Devolucion ? PlanBasico.CuentaDevolucionImpuestos : PlanBasico.CuentaImpuestoPlastico;
            lineas.AddRange(porCuenta.Select(p => Linea(p.Cuenta, p.Importe, "Impuesto de los envases de plástico")));
            if (porCuenta.Sum(p => p.Importe) is var total and not 0m)
            {
                lineas.Add(Linea(contra, -total, "Impuesto de los envases de plástico"));
            }
        }

        if (actividad != ActividadPlastico.Devolucion && destino == DestinoPlastico.Devolver)
        {
            lineas.AddRange(Mover(PlanBasico.CuentaDevolucionImpuestos, PlanBasico.CuentaImpuestoPlastico, -casillas.Resultado, "Devolución pedida"));
        }

        var nombres = await AltaCuentas.NombresAsync(_cuentas, empresaId, ct).ConfigureAwait(false);
        return new AsientoPropuestoPlastico(lineas.ConvertAll(l => new LineaAsientoPlastico(l.CuentaCodigo, Nombre(l.CuentaCodigo), l.Debe, l.Haber, l.Concepto)), null, enFacturas);

        string Nombre(string codigo) => nombres.GetValueOrDefault(codigo) ?? nombres.GetValueOrDefault(codigo[..Math.Min(3, codigo.Length)], codigo);
    }

    /// <summary>Hace el asiento propuesto. Si no hay nada que apuntar, no hace ninguno.</summary>
    public async Task<Resultado> ContabilizarAsync(Guid empresaId, LiquidacionPlastico liquidacion, AsientoPropuestoPlastico propuesto, DateOnly fecha, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(liquidacion);
        ArgumentNullException.ThrowIfNull(propuesto);
        if (propuesto.Impedimento is not null)
        {
            return Resultado.Fallo(ModoSimple);
        }

        if (propuesto.Lineas.Count == 0)
        {
            return Resultado.Ok();
        }

        var asiento = await CrearAsync(empresaId, fecha, Concepto(liquidacion), propuesto.Lineas.Select(l => new LineaAsiento(l.Cuenta, l.Debe, l.Haber, l.Concepto)).ToList(), ct).ConfigureAwait(false);
        if (asiento.EsFallo)
        {
            return Resultado.Fallo(asiento.Error);
        }

        _asientos.Agregar(asiento.Valor);
        liquidacion.Contabilizada(asiento.Valor);
        return Resultado.Ok();
    }

    /// <summary>El asiento del pago o del cobro. Null si la empresa no lleva asientos.</summary>
    public async Task<Resultado<Asiento?>> PagoAsync(Guid empresaId, LiquidacionPlastico liquidacion, DateOnly fecha, string? cuentaBanco, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(liquidacion);
        if (!liquidacion.SePaga || !await LlevaAsientosAsync(empresaId, ct).ConfigureAwait(false))
        {
            return Resultado.Ok<Asiento?>(null);
        }

        var banco = cuentaBanco?.Trim() is { Length: > 0 } suya ? suya : Banco;
        if (!banco.StartsWith("57", StringComparison.Ordinal))
        {
            return Resultado.Fallo<Asiento?>(Error.Validacion("plastico.cuenta_banco", $"La cuenta {banco} no es de banco ni de caja: ha de ser de las 57."));
        }

        var importe = Math.Abs(liquidacion.Resultado);
        var lineas = liquidacion.Destino == DestinoPlastico.Ingresar
            ? Mover(PlanBasico.CuentaImpuestoPlastico, banco, importe, "Pago del impuesto de los envases de plástico")
            : Mover(banco, PlanBasico.CuentaDevolucionImpuestos, importe, "Devolución del impuesto de los envases de plástico");
        var asiento = await CrearAsync(empresaId, fecha, (liquidacion.Destino == DestinoPlastico.Ingresar ? "Pago · " : "Cobro · ") + Concepto(liquidacion), lineas, ct).ConfigureAwait(false);
        return asiento.EsFallo ? Resultado.Fallo<Asiento?>(asiento.Error) : Resultado.Ok<Asiento?>(asiento.Valor);
    }

    /// <summary>Los contrasientos de lo que se apuntó con esa declaración, cada uno con la fecha del suyo.</summary>
    public async Task<Resultado> DeshacerAsync(Guid empresaId, LiquidacionPlastico liquidacion, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(liquidacion);
        var numeros = new Dictionary<int, int>();
        foreach (var id in new[] { liquidacion.AsientoId, liquidacion.PagoId }.OfType<Guid>())
        {
            if (await _asientos.ObtenerAsync(id, ct).ConfigureAwait(false) is not { } original)
            {
                return Resultado.Fallo(Error.NoEncontrado("plastico.sin_asiento", "No se encuentra el asiento de esa declaración."));
            }

            if (await FechaCerradaAsync(empresaId, original.Fecha, ct).ConfigureAwait(false) is { } cerrada)
            {
                return Resultado.Fallo(cerrada);
            }

            // Los dos pueden ser del mismo año: el segundo aún no ve en la base el número del primero.
            var numero = numeros.TryGetValue(original.Ejercicio, out var ultimo) ? ultimo + 1 : await _asientos.SiguienteNumeroAsync(empresaId, original.Ejercicio, ct).ConfigureAwait(false);
            numeros[original.Ejercicio] = numero;
            var contra = Asiento.Crear(empresaId, original.Ejercicio, numero, original.Fecha, "Anulación · " + original.Concepto, LiquidacionPlastico.Origen,
                original.Apuntes.Select(a => new LineaAsiento(a.CuentaCodigo, a.Haber, a.Debe, a.Concepto)).ToList(), _reloj);
            if (contra.EsFallo)
            {
                return Resultado.Fallo(contra.Error);
            }

            _asientos.Agregar(contra.Valor);
        }

        return Resultado.Ok();
    }

    // ------------------------------------------------------------------------------

    private static readonly Error ModoSimple = Error.Conflicto("plastico.modo_simple", "La empresa lleva la contabilidad en modo Simple, sin asientos. Pásala a Completo para contabilizar el impuesto.");

    private static string Concepto(LiquidacionPlastico l) =>
        l.Actividad == ActividadPlastico.Devolucion ? $"Modelo A22 · envases de plástico · {l.Periodo} de {l.Ejercicio}"
        : $"Modelo 592 · envases de plástico ({(l.Actividad == ActividadPlastico.Fabricante ? "fabricante" : "adquirente")}) · {l.Periodo} de {l.Ejercicio}";

    private async Task<bool> LlevaAsientosAsync(Guid empresaId, CancellationToken ct) => (await _config.ObtenerAsync(empresaId, ct).ConfigureAwait(false))?.Modo == ModoContabilidad.Completo;

    /// <summary>Lo que las facturas y albaranes de esas fechas dejaron en la 4755, sin los asientos de las propias declaraciones.</summary>
    private async Task<decimal> EnFacturasAsync(Guid empresaId, PeriodoPlastico periodo, CancellationToken ct) =>
        (await _asientos.AsientosDeCuentaAsync(empresaId, periodo.Ejercicio, PlanBasico.CuentaImpuestoPlastico, ct).ConfigureAwait(false))
            .Where(a => a.Fecha >= periodo.Desde && a.Fecha <= periodo.Hasta && a.Origen != LiquidacionPlastico.Origen)
            .SelectMany(a => a.Apuntes).Where(a => a.CuentaCodigo == PlanBasico.CuentaImpuestoPlastico).Sum(a => a.Haber - a.Debe);

    private async Task<Dictionary<Guid, string>> CuentasDeCompraAsync(Guid empresaId, IReadOnlyList<AsientoPlastico> libro, CancellationToken ct)
    {
        var ids = libro.Where(a => a.Tributa || a.Deduce).Select(a => a.ProductoId).OfType<Guid>().Distinct().ToList();
        var niveles = await _cuentasArticulo.NivelesAsync(empresaId, ids, ct).ConfigureAwait(false);
        return ids.ToDictionary(id => id, id => ResolverCuentasReglas.DeNiveles(niveles.GetValueOrDefault(id) ?? [], UsoCuentaArticulo.Compras, null)?.Cuenta ?? PlanBasico.CuentaComprasEnvases);
    }

    /// <summary>Reparte un importe según los kilos no reciclados de cada cuenta; los céntimos del redondeo van a la que más tiene.</summary>
    private static List<(string Cuenta, decimal Importe)> Repartir(IEnumerable<AsientoPlastico> asientos, decimal total, Dictionary<Guid, string> cuentas)
    {
        var kilos = asientos.GroupBy(a => a.ProductoId is { } id ? cuentas[id] : PlanBasico.CuentaComprasEnvases, StringComparer.Ordinal)
            .Select(g => (Cuenta: g.Key, Kg: g.Sum(a => a.KgNoReciclado))).OrderByDescending(x => x.Kg).ToList();
        var suma = kilos.Sum(k => k.Kg);
        if (total == 0m || suma == 0m)
        {
            return [];
        }

        var partes = kilos.ConvertAll(k => (k.Cuenta, Importe: Redondeo.Dos(total * k.Kg / suma)));
        partes[0] = (partes[0].Cuenta, partes[0].Importe + total - partes.Sum(p => p.Importe));
        return partes;
    }

    private static LineaAsiento Linea(string cuenta, decimal importe, string concepto) => new(cuenta, Math.Max(importe, 0m), Math.Max(-importe, 0m), concepto);

    private static List<LineaAsiento> Mover(string debe, string haber, decimal importe, string concepto) =>
        importe == 0m ? [] : [Linea(debe, importe, concepto), Linea(haber, -importe, concepto)];

    private async Task<Resultado<Asiento>> CrearAsync(Guid empresaId, DateOnly fecha, string concepto, IReadOnlyList<LineaAsiento> lineas, CancellationToken ct)
    {
        if (fecha > _reloj.Hoy)
        {
            return Resultado.Fallo<Asiento>(Error.Validacion("plastico.fecha_asiento", "La fecha del asiento no puede ser futura."));
        }

        if (await FechaCerradaAsync(empresaId, fecha, ct).ConfigureAwait(false) is { } cerrada)
        {
            return Resultado.Fallo<Asiento>(cerrada);
        }

        foreach (var cuenta in lineas.Select(l => l.CuentaCodigo).Distinct())
        {
            var alta = await AltaCuentas.AsegurarAsync(_cuentas, empresaId, cuenta, null, "del impuesto de los envases de plástico", ct).ConfigureAwait(false);
            if (alta.EsFallo)
            {
                return Resultado.Fallo<Asiento>(alta.Error);
            }
        }

        var numero = await _asientos.SiguienteNumeroAsync(empresaId, fecha.Year, ct).ConfigureAwait(false);
        return Asiento.Crear(empresaId, fecha.Year, numero, fecha, concepto, LiquidacionPlastico.Origen, lineas, _reloj);
    }

    private async Task<Error?> FechaCerradaAsync(Guid empresaId, DateOnly fecha, CancellationToken ct)
    {
        if (await _asientos.TieneCierreAsync(empresaId, fecha.Year, ct).ConfigureAwait(false))
        {
            return Error.Conflicto("asiento.ejercicio_cerrado", $"El ejercicio {fecha.Year} está cerrado; no admite nuevos asientos.");
        }

        var periodo = await GuardaPeriodo.VerificarAsync(empresaId, fecha, _config, ct).ConfigureAwait(false);
        return periodo.EsFallo ? periodo.Error : null;
    }
}
