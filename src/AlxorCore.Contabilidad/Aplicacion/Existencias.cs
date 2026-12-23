using AlxorCore.Contabilidad.Dominio;
using AlxorCore.Nucleo.Aplicacion;
using AlxorCore.Nucleo.Comun;
using AlxorCore.Nucleo.Resultados;
using AlxorCore.Nucleo.Tiempo;

namespace AlxorCore.Contabilidad.Aplicacion;

/// <summary>Importe final puesto a mano para una cuenta de existencias (p. ej. las que no se llevan por almacén).</summary>
public sealed record AjusteExistencias(string Cuenta, decimal Final);

/// <summary>Una cuenta de existencias: su saldo en libros, lo que valen sus artículos y lo que quedaría.</summary>
public sealed record LineaExistenciasDto(
    string Cuenta, string Nombre, string CuentaVariacion, string NombreVariacion, decimal Inicial, decimal Calculado, decimal Final, int Articulos);

/// <summary>Lo que saldría al regularizar a una fecha.</summary>
/// <param name="Avisos">Lo que conviene revisar antes (stock negativo, artículos sin coste…).</param>
/// <param name="Impedimento">Por qué no se puede contabilizar a esa fecha; null si se puede.</param>
public sealed record PrevisionExistenciasDto(
    DateOnly Fecha, string Metodo, decimal Inicial, decimal Final, IReadOnlyList<LineaExistenciasDto> Lineas,
    IReadOnlyList<ArticuloRegularizado> Articulos, IReadOnlyList<string> Avisos, string? Impedimento);

/// <summary>Una regularización del histórico.</summary>
public sealed record RegularizacionResumenDto(
    Guid Id, DateOnly Fecha, string Metodo, decimal Inicial, decimal Final, string Estado, Guid AsientoId, int AsientoNumero, int? AnulacionNumero, DateTimeOffset CreadoEn);

/// <summary>Una regularización con sus cuentas y los artículos que la calcularon.</summary>
public sealed record RegularizacionDetalleDto(RegularizacionResumenDto Regularizacion, IReadOnlyList<LineaExistenciasDto> Lineas, IReadOnlyList<ArticuloRegularizado> Articulos);

public interface IRepositorioRegularizaciones
{
    void Agregar(RegularizacionExistencias regularizacion);

    Task<RegularizacionExistencias?> ObtenerAsync(Guid empresaId, Guid id, CancellationToken ct = default);

    /// <summary>La última contabilizada (sin contar las anuladas). Null si no hay.</summary>
    Task<RegularizacionExistencias?> UltimaAsync(Guid empresaId, CancellationToken ct = default);

    /// <summary>Todas, de la más reciente a la más antigua, sin sus artículos.</summary>
    Task<IReadOnlyList<RegularizacionResumenDto>> ListarAsync(Guid empresaId, CancellationToken ct = default);
}

/// <summary>
/// Regularización de existencias. Valora el almacén a una fecha con el método de la empresa, reparte los artículos por su
/// cuenta de existencias y propone el asiento que lleva los libros a esa valoración.
/// </summary>
public sealed class RegularizarExistencias
{
    private readonly IValoracionExistencias _valoracion;
    private readonly ICuentasArticulo _cuentasArticulo;
    private readonly IRepositorioRegularizaciones _regularizaciones;
    private readonly IRepositorioAsientos _asientos;
    private readonly IRepositorioCuentas _cuentas;
    private readonly IRepositorioConfigContabilidad _config;
    private readonly IUnidadDeTrabajoContabilidad _unidad;
    private readonly IReloj _reloj;

    public RegularizarExistencias(IValoracionExistencias valoracion, ICuentasArticulo cuentasArticulo, IRepositorioRegularizaciones regularizaciones,
        IRepositorioAsientos asientos, IRepositorioCuentas cuentas, IRepositorioConfigContabilidad config, IUnidadDeTrabajoContabilidad unidad, IReloj reloj)
    {
        _valoracion = valoracion;
        _cuentasArticulo = cuentasArticulo;
        _regularizaciones = regularizaciones;
        _asientos = asientos;
        _cuentas = cuentas;
        _config = config;
        _unidad = unidad;
        _reloj = reloj;
    }

    /// <summary>Lo que saldría a esa fecha, sin contabilizar nada.</summary>
    public async Task<PrevisionExistenciasDto> PreverAsync(Guid empresaId, DateOnly fecha, CancellationToken ct = default)
    {
        var ultima = await _regularizaciones.UltimaAsync(empresaId, ct).ConfigureAwait(false);
        var calculo = await CalcularAsync(empresaId, fecha, ultima, [], ct).ConfigureAwait(false);
        var impedimento = await ImpedimentoAsync(empresaId, fecha, ultima, ct).ConfigureAwait(false);
        impedimento ??= calculo.Lineas.Any(l => l.Inicial != 0m || l.Final != 0m) ? null : RegularizacionExistencias.SinExistencias(fecha);
        return new PrevisionExistenciasDto(fecha, calculo.Metodo.ToString(), Redondeo.Dos(calculo.Lineas.Sum(l => l.Inicial)), Redondeo.Dos(calculo.Lineas.Sum(l => l.Final)),
            await ConNombresAsync(empresaId, calculo.Lineas, calculo.Articulos, ct).ConfigureAwait(false), calculo.Articulos, calculo.Avisos, impedimento?.Mensaje);
    }

    /// <summary>Regulariza a esa fecha: genera el asiento y guarda con qué se calculó.</summary>
    public async Task<Resultado<RegularizacionDetalleDto>> ContabilizarAsync(Guid empresaId, DateOnly fecha, IReadOnlyList<AjusteExistencias>? ajustes, CancellationToken ct = default)
    {
        var ultima = await _regularizaciones.UltimaAsync(empresaId, ct).ConfigureAwait(false);
        if (await ImpedimentoAsync(empresaId, fecha, ultima, ct).ConfigureAwait(false) is { } impedimento)
        {
            return Resultado.Fallo<RegularizacionDetalleDto>(impedimento);
        }

        var limpios = (ajustes ?? []).Select(a => new AjusteExistencias(a.Cuenta?.Trim() ?? string.Empty, Redondeo.Dos(a.Final))).ToList();
        if (limpios.GroupBy(a => a.Cuenta).FirstOrDefault(g => g.Count() > 1) is { } repetida)
        {
            return Resultado.Fallo<RegularizacionDetalleDto>(Error.Validacion("existencias.cuenta_repetida", $"La cuenta {repetida.Key} está dos veces: deja un solo importe final."));
        }

        var calculo = await CalcularAsync(empresaId, fecha, ultima, limpios, ct).ConfigureAwait(false);
        var numero = await _asientos.SiguienteNumeroAsync(empresaId, fecha.Year, ct).ConfigureAwait(false);
        var creada = RegularizacionExistencias.Crear(empresaId, fecha, calculo.Metodo, numero, calculo.Lineas, calculo.Articulos, _reloj);
        if (creada.EsFallo)
        {
            return Resultado.Fallo<RegularizacionDetalleDto>(creada.Error);
        }

        var (regularizacion, asiento) = creada.Valor;
        foreach (var cuenta in regularizacion.Lineas.SelectMany(l => new[] { l.Cuenta, l.CuentaVariacion }).Distinct())
        {
            var alta = await AltaCuentas.AsegurarAsync(_cuentas, empresaId, cuenta, null, "de las existencias", ct).ConfigureAwait(false);
            if (alta.EsFallo)
            {
                return Resultado.Fallo<RegularizacionDetalleDto>(alta.Error);
            }
        }

        _asientos.Agregar(asiento);
        _regularizaciones.Agregar(regularizacion);
        await _unidad.GuardarCambiosAsync(ct).ConfigureAwait(false);
        return Resultado.Ok(await DetalleAsync(regularizacion, ct).ConfigureAwait(false));
    }

    /// <summary>
    /// Anula la última regularización con su contrasiento, a su misma fecha. Las anteriores no: la siguiente partió de su saldo.
    /// </summary>
    public async Task<Resultado<RegularizacionDetalleDto>> AnularAsync(Guid empresaId, Guid id, CancellationToken ct = default)
    {
        var regularizacion = await _regularizaciones.ObtenerAsync(empresaId, id, ct).ConfigureAwait(false);
        if (regularizacion is null)
        {
            return Resultado.Fallo<RegularizacionDetalleDto>(NoEncontrada);
        }

        if (regularizacion.Estado == EstadoRegularizacion.Anulada)
        {
            return Resultado.Fallo<RegularizacionDetalleDto>(Error.Conflicto("existencias.ya_anulada", "Esa regularización ya está anulada."));
        }

        var ultima = await _regularizaciones.UltimaAsync(empresaId, ct).ConfigureAwait(false);
        if (ultima is not null && ultima.Id != id)
        {
            return Resultado.Fallo<RegularizacionDetalleDto>(Error.Conflicto("existencias.hay_posterior",
                $"Anula antes la del {ultima.Fecha:dd/MM/yyyy}: partió del saldo que dejó esta."));
        }

        if (await FechaCerradaAsync(empresaId, regularizacion.Fecha, ct).ConfigureAwait(false) is { } cerrada)
        {
            return Resultado.Fallo<RegularizacionDetalleDto>(cerrada);
        }

        var original = await _asientos.ObtenerAsync(regularizacion.AsientoId, ct).ConfigureAwait(false);
        if (original is null)
        {
            return Resultado.Fallo<RegularizacionDetalleDto>(Error.NoEncontrado("existencias.sin_asiento", "No se encuentra el asiento de esa regularización."));
        }

        var numero = await _asientos.SiguienteNumeroAsync(empresaId, original.Ejercicio, ct).ConfigureAwait(false);
        var contra = Asiento.Crear(empresaId, original.Ejercicio, numero, original.Fecha, "Anulación · " + original.Concepto, "Anulacion",
            original.Apuntes.Select(a => new LineaAsiento(a.CuentaCodigo, a.Haber, a.Debe, a.Concepto)).ToList(), _reloj);
        if (contra.EsFallo)
        {
            return Resultado.Fallo<RegularizacionDetalleDto>(contra.Error);
        }

        _asientos.Agregar(contra.Valor);
        regularizacion.Anular(contra.Valor);
        await _unidad.GuardarCambiosAsync(ct).ConfigureAwait(false);
        return Resultado.Ok(await DetalleAsync(regularizacion, ct).ConfigureAwait(false));
    }

    public Task<IReadOnlyList<RegularizacionResumenDto>> ListarAsync(Guid empresaId, CancellationToken ct = default) => _regularizaciones.ListarAsync(empresaId, ct);

    public async Task<Resultado<RegularizacionDetalleDto>> ObtenerAsync(Guid empresaId, Guid id, CancellationToken ct = default) =>
        await _regularizaciones.ObtenerAsync(empresaId, id, ct).ConfigureAwait(false) is { } r
            ? Resultado.Ok(await DetalleAsync(r, ct).ConfigureAwait(false))
            : Resultado.Fallo<RegularizacionDetalleDto>(NoEncontrada);

    // ------------------------------------------------------------------------------ Cálculo

    private sealed record Calculo(MetodoValoracion Metodo, List<LineaRegularizacion> Lineas, List<ArticuloRegularizado> Articulos, List<string> Avisos);

    private async Task<Calculo> CalcularAsync(Guid empresaId, DateOnly fecha, RegularizacionExistencias? ultima, List<AjusteExistencias> ajustes, CancellationToken ct)
    {
        var (metodo, existencias) = await _valoracion.ValorarAsync(empresaId, fecha, ct).ConfigureAwait(false);
        var niveles = await _cuentasArticulo.NivelesAsync(empresaId, existencias.Select(e => e.ProductoId).ToList(), ct).ConfigureAwait(false);
        var saldos = (await _asientos.SaldosAFechaAsync(empresaId, fecha, "3", ct).ConfigureAwait(false))
            .Where(s => CuentasExistencias.Es(s.CuentaCodigo))
            .ToDictionary(s => s.CuentaCodigo, s => Redondeo.Dos(s.Debe - s.Haber), StringComparer.Ordinal);

        var articulos = new List<ArticuloRegularizado>();
        var variaciones = new Dictionary<string, Dictionary<string, decimal>>(StringComparer.Ordinal);
        foreach (var e in existencias)
        {
            var (cuenta, variacion) = CuentasDe(niveles.GetValueOrDefault(e.ProductoId) ?? [], e.CuentaPorClase, e.CuentaDeAlmacen);
            // Con stock negativo no hay nada que valorar: sale en la lista a 0 para que se revise.
            var valor = e.Cantidad > 0m ? e.Valor : 0m;
            articulos.Add(new ArticuloRegularizado(e.ProductoId, e.Referencia, e.Nombre, e.Cantidad, e.CosteUnitario, valor, cuenta));
            var suyas = variaciones.TryGetValue(cuenta, out var v) ? v : variaciones[cuenta] = new Dictionary<string, decimal>(StringComparer.Ordinal);
            suyas[variacion] = suyas.GetValueOrDefault(variacion) + valor;
        }

        var avisos = new List<string>();
        var lineas = new List<LineaRegularizacion>();
        var valores = articulos.GroupBy(a => a.Cuenta).ToDictionary(g => g.Key, g => Redondeo.Dos(g.Sum(a => a.Valor)), StringComparer.Ordinal);
        foreach (var cuenta in valores.Keys.Union(saldos.Keys).Union(ajustes.Select(a => a.Cuenta)).Order(StringComparer.Ordinal))
        {
            var variacion = ultima?.Lineas.FirstOrDefault(l => l.Cuenta == cuenta)?.CuentaVariacion ?? CuentasExistencias.VariacionDe(cuenta);
            if (variaciones.TryGetValue(cuenta, out var suyas))
            {
                variacion = suyas.OrderByDescending(x => x.Value).ThenBy(x => x.Key, StringComparer.Ordinal).First().Key;
                if (suyas.Count > 1)
                {
                    avisos.Add($"Los artículos de la cuenta {cuenta} tienen distintas cuentas de variación ({string.Join(", ", suyas.Keys.Order(StringComparer.Ordinal))}): se usa la {variacion}, la de más importe.");
                }
            }

            var calculado = valores.GetValueOrDefault(cuenta);
            var inicial = saldos.GetValueOrDefault(cuenta);
            var final = ajustes.FirstOrDefault(a => a.Cuenta == cuenta)?.Final ?? calculado;
            if (inicial != 0m || calculado != 0m || final != 0m)
            {
                lineas.Add(new LineaRegularizacion(cuenta, variacion, inicial, calculado, final));
            }
        }

        Avisar(avisos, articulos.Where(a => a.Cantidad < 0m), "con stock negativo: no se valora", "con stock negativo: no se valoran");
        Avisar(avisos, articulos.Where(a => a.Cantidad > 0m && a.CosteUnitario == 0m), "sin coste: vale 0", "sin coste: valen 0");
        return new Calculo(metodo, lineas, articulos, avisos);
    }

    /// <summary>
    /// La cuenta de existencias es la del nivel más cercano que tenga una (artículo, familia, familias de arriba) y, si no la
    /// tiene ninguno, la de la clase del artículo. La de variación solo vale si está en ese nivel o en uno más cercano: la de
    /// uno más lejano era para otra cuenta de existencias. Si no hay, la que el PGC empareja con la de existencias.
    /// La del almacén, si tiene la suya, manda sobre todas; la variación es entonces la de su pareja, salvo que el artículo tenga una.
    /// </summary>
    internal static (string Cuenta, string Variacion) CuentasDe(IReadOnlyList<NivelCuentasArticulo> niveles, string porClase, string? deAlmacen = null)
    {
        if (deAlmacen is not null)
        {
            var suya = niveles.Select(n => De(n, UsoCuentaArticulo.VariacionExistencias)).FirstOrDefault(c => c is not null);
            return (deAlmacen, suya ?? CuentasExistencias.VariacionDe(deAlmacen));
        }

        string? variacion = null;
        foreach (var nivel in niveles)
        {
            variacion ??= De(nivel, UsoCuentaArticulo.VariacionExistencias);
            if (De(nivel, UsoCuentaArticulo.Existencias) is { } cuenta)
            {
                return (cuenta, variacion ?? CuentasExistencias.VariacionDe(cuenta));
            }
        }

        return (porClase, variacion ?? CuentasExistencias.VariacionDe(porClase));
    }

    private static string? De(NivelCuentasArticulo nivel, UsoCuentaArticulo uso) => nivel.Cuentas.FirstOrDefault(c => c.Uso == uso)?.Cuenta;

    private static void Avisar(List<string> avisos, IEnumerable<ArticuloRegularizado> articulos, string uno, string varios)
    {
        const int aLaVista = 5;
        var nombres = articulos.Select(a => a.Nombre).ToList();
        if (nombres.Count > 0)
        {
            var lista = string.Join(", ", nombres.Take(aLaVista)) + (nombres.Count > aLaVista ? $" y {nombres.Count - aLaVista} más" : string.Empty);
            avisos.Add($"{(nombres.Count == 1 ? "1 artículo " + uno : $"{nombres.Count} artículos {varios}")} ({lista}).");
        }
    }

    // ------------------------------------------------------------------------------ Comprobaciones

    private static readonly Error NoEncontrada = Error.NoEncontrado("existencias.no_encontrada", "No se encuentra esa regularización de existencias.");

    private async Task<Error?> ImpedimentoAsync(Guid empresaId, DateOnly fecha, RegularizacionExistencias? ultima, CancellationToken ct)
    {
        if ((await _config.ObtenerAsync(empresaId, ct).ConfigureAwait(false))?.Modo != ModoContabilidad.Completo)
        {
            return Error.Conflicto("existencias.modo_simple", "La empresa lleva la contabilidad en modo Simple, sin asientos. Pásala a Completo para regularizar existencias.");
        }

        if (fecha > _reloj.Hoy)
        {
            return Error.Validacion("existencias.fecha_futura", "No se puede regularizar a una fecha que no ha llegado: aún pueden cambiar las existencias.");
        }

        if (ultima is not null && fecha <= ultima.Fecha)
        {
            return Error.Conflicto("existencias.fecha_anterior", fecha == ultima.Fecha
                ? $"Las existencias ya están regularizadas a {fecha:dd/MM/yyyy}. Para cambiarlas, anula esa regularización y haz otra."
                : $"Hay una regularización posterior, a {ultima.Fecha:dd/MM/yyyy}: anúlala antes o elige una fecha más reciente.");
        }

        return await FechaCerradaAsync(empresaId, fecha, ct).ConfigureAwait(false);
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

    // ------------------------------------------------------------------------------ Salida

    private async Task<RegularizacionDetalleDto> DetalleAsync(RegularizacionExistencias r, CancellationToken ct) => new(
        new RegularizacionResumenDto(r.Id, r.Fecha, r.Metodo.ToString(), r.Inicial, r.Final, r.Estado.ToString(), r.AsientoId, r.AsientoNumero, r.AnulacionNumero, r.CreadoEn),
        await ConNombresAsync(r.EmpresaId, r.Lineas, r.Articulos, ct).ConfigureAwait(false), r.Articulos);

    private async Task<List<LineaExistenciasDto>> ConNombresAsync(Guid empresaId, IReadOnlyList<LineaRegularizacion> lineas, IReadOnlyList<ArticuloRegularizado> articulos, CancellationToken ct)
    {
        var nombres = await AltaCuentas.NombresAsync(_cuentas, empresaId, ct).ConfigureAwait(false);
        return lineas.Select(l => new LineaExistenciasDto(l.Cuenta, Nombre(l.Cuenta), l.CuentaVariacion, Nombre(l.CuentaVariacion),
            l.Inicial, l.Calculado, l.Final, articulos.Count(a => a.Cuenta == l.Cuenta))).ToList();

        // Una subcuenta que aún no está en el plan toma el nombre de la suya de tres dígitos, como al darla de alta.
        string Nombre(string codigo) => nombres.GetValueOrDefault(codigo) ?? nombres.GetValueOrDefault(codigo[..3], codigo);
    }
}
