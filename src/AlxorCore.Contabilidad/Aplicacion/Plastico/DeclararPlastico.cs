using AlxorCore.Contabilidad.Dominio;
using AlxorCore.Contabilidad.Dominio.Plastico;
using AlxorCore.Nucleo.Aplicacion;
using AlxorCore.Nucleo.Comun;
using AlxorCore.Nucleo.Resultados;
using AlxorCore.Nucleo.Tiempo;

namespace AlxorCore.Contabilidad.Aplicacion.Plastico;

/// <summary>De dónde salen los movimientos de plástico: ventas, compras y almacén.</summary>
public sealed class FuentesPlastico(IVentasPlastico ventas, IComprasPlastico compras, IFabricacionPlastico fabricacion)
{
    public IVentasPlastico Ventas { get; } = ventas;

    public IComprasPlastico Compras { get; } = compras;

    public IFabricacionPlastico Fabricacion { get; } = fabricacion;
}

/// <summary>
/// La declaración del impuesto sobre los envases de plástico no reutilizables: calcula el modelo 592 de cada periodo y su libro, y la solicitud de
/// devolución A22, y registra su presentación, su asiento y su pago.
/// </summary>
public sealed class DeclararPlastico
{
    // El transporte que sale a final de mes puede llegar dos meses después: su compra se recibe con el periodo ya acabado.
    private const int MesesDeMargen = 2;

    private readonly IRepositorioPlastico _plastico;
    private readonly FuentesPlastico _fuentes;
    private readonly AsientosPlastico _asientos;
    private readonly IUnidadDeTrabajoContabilidad _unidad;
    private readonly IReloj _reloj;

    public DeclararPlastico(IRepositorioPlastico plastico, FuentesPlastico fuentes, AsientosPlastico asientos, IUnidadDeTrabajoContabilidad unidad, IReloj reloj)
    {
        _plastico = plastico;
        _fuentes = fuentes;
        _asientos = asientos;
        _unidad = unidad;
        _reloj = reloj;
    }

    // ------------------------------------------------------------------------------ Datos

    public async Task<ConfiguracionPlasticoDto> ConfiguracionAsync(Guid empresaId, CancellationToken ct = default) =>
        ADto(await _plastico.ConfiguracionAsync(empresaId, ct).ConfigureAwait(false));

    public async Task<Resultado<ConfiguracionPlasticoDto>> ConfigurarAsync(Guid empresaId, DatosConfiguracionPlastico datos, CancellationToken ct = default)
    {
        var configuracion = await _plastico.ConfiguracionAsync(empresaId, ct).ConfigureAwait(false);
        var nueva = configuracion is null;
        configuracion ??= ConfiguracionPlastico.Nueva(empresaId);
        var puesta = configuracion.Actualizar(datos);
        if (puesta.EsFallo)
        {
            return Resultado.Fallo<ConfiguracionPlasticoDto>(puesta.Error);
        }

        if (nueva)
        {
            _plastico.Agregar(configuracion);
        }

        await _unidad.GuardarCambiosAsync(ct).ConfigureAwait(false);
        return Resultado.Ok(ADto(configuracion));
    }

    // ------------------------------------------------------------------------------ Periodo

    /// <summary>El periodo que toca: el que acaba de terminar mientras esté en plazo y, si no, el que corre.</summary>
    /// <param name="destino">Lo que se va a hacer con el resultado, para ver las casillas y el asiento que saldrían. Null: lo primero que se pueda.</param>
    public async Task<Resultado<PeriodoPlasticoDto>> ObtenerAsync(Guid empresaId, ActividadPlastico actividad, int? ejercicio, string? codigo, DestinoPlastico? destino = null, CancellationToken ct = default)
    {
        var configuracion = await _plastico.ConfiguracionAsync(empresaId, ct).ConfigureAwait(false);
        var periodo = Leer(actividad, configuracion, ejercicio, codigo);
        if (periodo is null)
        {
            return Resultado.Fallo<PeriodoPlasticoDto>(PeriodoMal);
        }

        return Resultado.Ok(await ComponerAsync(empresaId, actividad, periodo, configuracion, destino, ct).ConfigureAwait(false));
    }

    public Task<IReadOnlyList<LiquidacionPlasticoDto>> PresentadasAsync(Guid empresaId, ActividadPlastico actividad, CancellationToken ct = default) =>
        _plastico.LiquidacionesAsync(empresaId, actividad, conAnuladas: true, ct);

    private PeriodoPlastico? Leer(ActividadPlastico actividad, ConfiguracionPlastico? configuracion, int? ejercicio, string? codigo)
    {
        if (string.IsNullOrWhiteSpace(codigo) && ejercicio is null)
        {
            var dia = _reloj.Hoy.AddDays(-20);
            return PeriodoPlastico.De(dia < ImpuestoPlastico.EnVigorDesde ? ImpuestoPlastico.EnVigorDesde : dia, EsMensual(actividad, configuracion));
        }

        return PeriodoPlastico.Leer(ejercicio ?? _reloj.Hoy.Year, codigo) is { } p && (actividad != ActividadPlastico.Devolucion || !p.EsMensual) ? p : null;
    }

    private static bool EsMensual(ActividadPlastico actividad, ConfiguracionPlastico? configuracion) => actividad != ActividadPlastico.Devolucion && configuracion?.Mensual == true;

    private async Task<PeriodoPlasticoDto> ComponerAsync(Guid empresaId, ActividadPlastico actividad, PeriodoPlastico periodo, ConfiguracionPlastico? configuracion, DestinoPlastico? destino,
        CancellationToken ct)
    {
        var liquidaciones = await _plastico.LiquidacionesAsync(empresaId, actividad, ct: ct).ConfigureAwait(false);
        var calculo = await CalcularAsync(empresaId, actividad, periodo, configuracion, liquidaciones, ct).ConfigureAwait(false);
        var presentada = liquidaciones.FirstOrDefault(l => l.Desde == periodo.Desde && l.Hasta == periodo.Hasta);
        var hoySaldria = CasillasPlastico.De(calculo.Libro);
        if (presentada is not null)
        {
            var guardada = (await _plastico.LiquidacionAsync(empresaId, presentada.Id, ct).ConfigureAwait(false))!;
            var casillas = new CasillasPlastico(guardada.Kg, guardada.KgNoReciclado, guardada.Tipo, guardada.Cuota, guardada.Deduccion, guardada.Compensacion);
            return new PeriodoPlasticoDto(actividad, periodo.Ejercicio, periodo.Codigo, periodo.EsMensual, periodo.Desde, periodo.Hasta, periodo.FinPlazo, Domiciliacion(), PlazoLibro(), guardada.Cip,
                casillas, [], guardada.Compensaciones, AFavorPara(liquidaciones, periodo), guardada.Libro, calculo.SinEfecto, calculo.Cuadre, calculo.PorRevisar, calculo.Propuestas, calculo.Avisos,
                presentada, Cambios(casillas, hoySaldria), null, null);
        }

        var pendiente = PorCompensar(liquidaciones, periodo);
        var compensaciones = Compensar(hoySaldria, pendiente, destino == DestinoPlastico.Devolver);
        var finales = hoySaldria with { Compensacion = compensaciones.Sum(c => c.Importe) };
        var destinos = LiquidacionPlastico.DestinosPosibles(actividad, periodo, finales.Resultado);

        // En la última del año se puede pedir todo lo que haya a favor, aunque esa sola salga a cero (art. 80.4).
        if (actividad != ActividadPlastico.Devolucion && periodo.EsElUltimoDelAnio && pendiente.Sum(l => l.AFavor) > Math.Max(0m, hoySaldria.Resultado))
        {
            destinos = hoySaldria.Resultado >= 0m ? [DestinoPlastico.SinCuota, DestinoPlastico.Devolver] : [DestinoPlastico.Compensar, DestinoPlastico.Devolver];
        }

        var asiento = await _asientos.ProponerAsync(empresaId, actividad, periodo, finales, calculo.Libro, destino ?? (destinos.Count > 0 ? destinos[0] : DestinoPlastico.SinCuota), ct).ConfigureAwait(false);
        return new PeriodoPlasticoDto(actividad, periodo.Ejercicio, periodo.Codigo, periodo.EsMensual, periodo.Desde, periodo.Hasta, periodo.FinPlazo, Domiciliacion(), PlazoLibro(),
            configuracion?.Cip(actividad), finales, destinos, compensaciones, pendiente.Sum(l => l.AFavor), calculo.Libro, calculo.SinEfecto, calculo.Cuadre, calculo.PorRevisar, calculo.Propuestas,
            calculo.Avisos, null, null, Impedimento(actividad, periodo, configuracion, liquidaciones, destinos), asiento);

        DateOnly? Domiciliacion() => actividad == ActividadPlastico.Devolucion ? null : periodo.FinDomiciliacion;
        DateOnly? PlazoLibro() => actividad == ActividadPlastico.Devolucion ? null : periodo.FinPlazoLibro;
    }

    private async Task<ResultadoPlastico> CalcularAsync(Guid empresaId, ActividadPlastico actividad, PeriodoPlastico periodo, ConfiguracionPlastico? configuracion,
        IReadOnlyList<LiquidacionPlasticoDto> liquidaciones, CancellationToken ct)
    {
        if (actividad == ActividadPlastico.Fabricante)
        {
            return CalculoPlastico.DeFabricante(periodo,
                await _fuentes.Fabricacion.DelPeriodoAsync(empresaId, periodo.Desde, periodo.Hasta, ct).ConfigureAwait(false),
                await _fuentes.Ventas.EntregasAsync(empresaId, periodo.Desde, periodo.Hasta, ct: ct).ConfigureAwait(false),
                await _fuentes.Ventas.RectificacionesAsync(empresaId, periodo.Desde, periodo.Hasta, ct).ConfigureAwait(false),
                await _plastico.ApuntesAsync(empresaId, actividad, periodo.Hasta, ct).ConfigureAwait(false));
        }

        // Lo que sale después del periodo pero en plazo también cuenta: está exento.
        var compras = await _fuentes.Compras.AdquisicionesAsync(empresaId, periodo.Hasta.AddMonths(MesesDeMargen), ct).ConfigureAwait(false);
        var apuntes = await _plastico.ApuntesAsync(empresaId, ActividadPlastico.Adquirente, periodo.FinPlazo, ct).ConfigureAwait(false);
        if (actividad == ActividadPlastico.Adquirente)
        {
            var salidas = compras.Count == 0 && apuntes.Count == 0 ? []
                : await EnviadoFueraAsync(empresaId, ImpuestoPlastico.EnVigorDesde, periodo.FinPlazo, ct).ConfigureAwait(false);
            return CalculoPlastico.DeAdquirente(periodo, compras, salidas, apuntes, Presentaciones(liquidaciones));
        }

        var adquirente = await _plastico.LiquidacionesAsync(empresaId, ActividadPlastico.Adquirente, ct: ct).ConfigureAwait(false);
        return CalculoPlastico.DeDevolucion(periodo, configuracion?.Mensual == true, compras,
            await EnviadoFueraAsync(empresaId, compras.Count == 0 ? periodo.Desde : ImpuestoPlastico.EnVigorDesde, periodo.Hasta, ct).ConfigureAwait(false),
            apuntes, Presentaciones(adquirente), await _plastico.ApuntesAsync(empresaId, actividad, periodo.Hasta, ct).ConfigureAwait(false));

        static List<PresentacionPlastico> Presentaciones(IReadOnlyList<LiquidacionPlasticoDto> liquidaciones) =>
            liquidaciones.Select(l => new PresentacionPlastico(l.Desde, l.Hasta, l.Fecha)).ToList();
    }

    /// <summary>Lo que sale de España: lo vendido fuera y lo devuelto a proveedores de otro país.</summary>
    private async Task<IReadOnlyList<OperacionPlastico>> EnviadoFueraAsync(Guid empresaId, DateOnly desde, DateOnly hasta, CancellationToken ct)
    {
        var ventas = await _fuentes.Ventas.EntregasAsync(empresaId, desde, hasta, soloFuera: true, ct).ConfigureAwait(false);
        var devuelto = await _fuentes.Compras.DevolucionesAsync(empresaId, desde, hasta, ct).ConfigureAwait(false);
        return devuelto.Count == 0 ? ventas : ventas.Concat(devuelto).OrderBy(o => o.Fecha).ToList();
    }

    private string? Impedimento(ActividadPlastico actividad, PeriodoPlastico periodo, ConfiguracionPlastico? configuracion, IReadOnlyList<LiquidacionPlasticoDto> liquidaciones,
        IReadOnlyList<DestinoPlastico> destinos) =>
        periodo.EsMensual != EsMensual(actividad, configuracion) ? $"La empresa presenta este impuesto cada {(periodo.EsMensual ? "trimestre" : "mes")}: cámbialo en Datos del impuesto si no es así."
        : liquidaciones.FirstOrDefault(l => l.Desde <= periodo.Hasta && l.Hasta >= periodo.Desde) is { } otra ? $"Parte de ese periodo ya se presentó en el {otra.Periodo} de {otra.Ejercicio}."
        : periodo.Hasta >= _reloj.Hoy ? $"El periodo acaba el {periodo.Hasta:dd/MM/yyyy}: hasta entonces puede cambiar."
        : configuracion?.Cip(actividad) is null ? "Falta el CIP de la empresa: indícalo en Datos del impuesto."
        : destinos.Count == 0 ? "No hay nada que pedir en ese trimestre."
        : null;

    /// <summary>Lo que cambia si se calculara hoy, para que se vea que hay que rectificarla.</summary>
    private static string? Cambios(CasillasPlastico presentada, CasillasPlastico hoy)
    {
        var cambios = new List<string>();
        Mirar("la base", presentada.KgNoReciclado, hoy.KgNoReciclado, " kg", 3);
        Mirar("los kilos de plástico", presentada.Kg, hoy.Kg, " kg", 3);
        Mirar("la deducción", presentada.Deduccion, hoy.Deduccion, " €", 2);
        return cambios.Count == 0 ? null : $"Desde que se presentó ha cambiado {string.Join(" y ", cambios)}.";

        void Mirar(string que, decimal antes, decimal ahora, string unidad, int decimales)
        {
            if (antes != ahora)
            {
                cambios.Add($"{que}: se declaró {Cifra(antes, decimales)}{unidad} y hoy saldría {Cifra(ahora, decimales)}{unidad}");
            }
        }
    }

    private static string Cifra(decimal valor, int decimales) =>
        valor.ToString("F" + decimales.ToString(System.Globalization.CultureInfo.InvariantCulture), System.Globalization.CultureInfo.InvariantCulture).Replace('.', ',');

    // ------------------------------------------------------------------------------ Compensar

    /// <summary>Las que dejaron algo a favor y aún se puede usar, de la más antigua a la más reciente.</summary>
    private static List<LiquidacionPlasticoDto> PorCompensar(IReadOnlyList<LiquidacionPlasticoDto> liquidaciones, PeriodoPlastico periodo) =>
        liquidaciones.Where(l => l.AFavor > 0m && l.Hasta < periodo.Desde && l.Caduca >= periodo.Hasta).OrderBy(l => l.Hasta).ToList();

    private static decimal AFavorPara(IReadOnlyList<LiquidacionPlasticoDto> liquidaciones, PeriodoPlastico periodo) => PorCompensar(liquidaciones, periodo).Sum(l => l.AFavor);

    /// <summary>Lo que se usa: hasta dejar la cuota a cero, o todo si se pide la devolución del saldo.</summary>
    private static List<CompensacionPlastico> Compensar(CasillasPlastico casillas, List<LiquidacionPlasticoDto> pendientes, bool todo)
    {
        var porUsar = todo ? pendientes.Sum(l => l.AFavor) : Math.Max(0m, casillas.Cuota - casillas.Deduccion);
        var usadas = new List<CompensacionPlastico>();
        foreach (var l in pendientes.TakeWhile(_ => porUsar > 0m))
        {
            var importe = Math.Min(porUsar, l.AFavor);
            porUsar -= importe;
            usadas.Add(new CompensacionPlastico(l.Id, $"{l.Periodo} de {l.Ejercicio}", importe));
        }

        return usadas;
    }

    // ------------------------------------------------------------------------------ Presentar

    public async Task<Resultado<LiquidacionPlasticoDto>> PresentarAsync(Guid empresaId, PresentarPlastico peticion, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(peticion);
        var configuracion = await _plastico.ConfiguracionAsync(empresaId, ct).ConfigureAwait(false);
        if (peticion.Periodo is null || !Enum.IsDefined(peticion.Actividad) || !Enum.IsDefined(peticion.Destino)
            || Leer(peticion.Actividad, configuracion, peticion.Ejercicio, peticion.Periodo) is not { } periodo)
        {
            return Resultado.Fallo<LiquidacionPlasticoDto>(PeriodoMal);
        }

        var estado = await ComponerAsync(empresaId, peticion.Actividad, periodo, configuracion, peticion.Destino, ct).ConfigureAwait(false);
        if (estado.Presentada is not null || estado.Impedimento is not null)
        {
            return Resultado.Fallo<LiquidacionPlasticoDto>(estado.Presentada is { } ya
                ? Error.Conflicto("plastico.ya_presentada", $"El {periodo} ya se presentó el {ya.Fecha:dd/MM/yyyy}. Anúlalo para modificarlo.")
                : Error.Conflicto("plastico.no_se_puede", estado.Impedimento!));
        }

        var creada = LiquidacionPlastico.Presentar(empresaId, peticion.Actividad, periodo, estado.Cip, estado.Casillas, estado.Libro, estado.Compensaciones,
            new DatosPresentacionPlastico(peticion.Fecha, peticion.Destino, peticion.Justificante, peticion.Nrc, peticion.Iban), _reloj);
        if (creada.EsFallo)
        {
            return Resultado.Fallo<LiquidacionPlasticoDto>(creada.Error);
        }

        if (peticion.Contabilizar)
        {
            var asiento = await _asientos.ContabilizarAsync(empresaId, creada.Valor, estado.Asiento!, peticion.FechaAsiento ?? periodo.Hasta, ct).ConfigureAwait(false);
            if (asiento.EsFallo)
            {
                return Resultado.Fallo<LiquidacionPlasticoDto>(asiento.Error);
            }
        }

        _plastico.Agregar(creada.Valor);
        await _unidad.GuardarCambiosAsync(ct).ConfigureAwait(false);
        return Resultado.Ok(await UnaAsync(empresaId, creada.Valor, ct).ConfigureAwait(false));
    }

    public async Task<Resultado<LiquidacionPlasticoDto>> CompletarAsync(Guid empresaId, Guid id, string? justificante, string? nrc, CancellationToken ct = default) =>
        await CambiarAsync(empresaId, id, l => Task.FromResult(l.Completar(justificante, nrc)), ct).ConfigureAwait(false);

    /// <summary>Apunta que se pagó o se cobró. Con la contabilidad completa, con su asiento contra la cuenta del banco.</summary>
    public Task<Resultado<LiquidacionPlasticoDto>> PagarAsync(Guid empresaId, Guid id, DateOnly fecha, string? cuentaBanco, CancellationToken ct = default) =>
        CambiarAsync(empresaId, id, async l =>
        {
            var asiento = await _asientos.PagoAsync(empresaId, l, fecha, cuentaBanco, ct).ConfigureAwait(false);
            if (asiento.EsFallo)
            {
                return Resultado.Fallo(asiento.Error);
            }

            var pagada = l.Pagar(fecha, asiento.Valor, _reloj.Hoy);
            if (pagada.EsCorrecto && asiento.Valor is { } suyo)
            {
                _asientos.Agregar(suyo);
            }

            return pagada;
        }, ct);

    /// <summary>La anula y deshace sus asientos. No se puede si otra posterior compensó su saldo.</summary>
    public Task<Resultado<LiquidacionPlasticoDto>> AnularAsync(Guid empresaId, Guid id, CancellationToken ct = default) =>
        CambiarAsync(empresaId, id, async l =>
        {
            if (l.Estado == EstadoLiquidacionPlastico.Anulada)
            {
                return Resultado.Fallo(Error.Conflicto("plastico.anulada", "Esa declaración ya está anulada."));
            }

            var otras = await _plastico.LiquidacionesAsync(empresaId, l.Actividad, ct: ct).ConfigureAwait(false);
            if (otras.FirstOrDefault(o => o.Compensaciones.Any(c => c.LiquidacionId == id)) is { } posterior)
            {
                return Resultado.Fallo(Error.Conflicto("plastico.saldo_usado", $"Anula antes la del {posterior.Periodo} de {posterior.Ejercicio}: compensó el saldo a favor de esta."));
            }

            var deshecha = await _asientos.DeshacerAsync(empresaId, l, ct).ConfigureAwait(false);
            if (deshecha.EsCorrecto)
            {
                l.Anular();
            }

            return deshecha;
        }, ct);

    private async Task<Resultado<LiquidacionPlasticoDto>> CambiarAsync(Guid empresaId, Guid id, Func<LiquidacionPlastico, Task<Resultado>> cambio, CancellationToken ct)
    {
        var liquidacion = await _plastico.LiquidacionAsync(empresaId, id, ct).ConfigureAwait(false);
        if (liquidacion is null)
        {
            return Resultado.Fallo<LiquidacionPlasticoDto>(Error.NoEncontrado("plastico.no_encontrada", "No se encuentra esa declaración."));
        }

        var hecho = await cambio(liquidacion).ConfigureAwait(false);
        if (hecho.EsFallo)
        {
            return Resultado.Fallo<LiquidacionPlasticoDto>(hecho.Error);
        }

        await _unidad.GuardarCambiosAsync(ct).ConfigureAwait(false);
        return Resultado.Ok(await UnaAsync(empresaId, liquidacion, ct).ConfigureAwait(false));
    }

    private async Task<LiquidacionPlasticoDto> UnaAsync(Guid empresaId, LiquidacionPlastico l, CancellationToken ct) =>
        (await _plastico.LiquidacionesAsync(empresaId, l.Actividad, conAnuladas: true, ct).ConfigureAwait(false)).Single(x => x.Id == l.Id);

    private static readonly Error PeriodoMal = Error.Validacion("plastico.periodo",
        "Ese periodo no existe: los trimestres van de 1T a 4T y los meses de 1 a 12, desde 2023. La solicitud de devolución es siempre por trimestres.");

    private static ConfiguracionPlasticoDto ADto(ConfiguracionPlastico? c) => new(c?.CipFabricante, c?.CipAdquirente, c?.Mensual ?? false, c?.ContactoNombre, c?.ContactoTelefono, c?.ContactoEmail,
        CodigoPlastico.Oficina(c?.CipFabricante)?.Nombre, CodigoPlastico.Oficina(c?.CipAdquirente)?.Nombre);
}
