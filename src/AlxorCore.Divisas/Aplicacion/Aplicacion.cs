using System.Globalization;
using AlxorCore.Divisas.Dominio;
using AlxorCore.Nucleo.Aplicacion;
using AlxorCore.Nucleo.Comun;
using AlxorCore.Nucleo.Resultados;
using AlxorCore.Nucleo.Tiempo;

namespace AlxorCore.Divisas.Aplicacion;

/// <summary>Vista de una divisa del catálogo.</summary>
public sealed record DivisaDto(string Codigo, string Nombre, int Decimales)
{
    public static DivisaDto Desde(DivisaInfo d) => new(d.Codigo, d.Nombre, d.Decimales);
}

/// <summary>Vista de un tipo de cambio.</summary>
/// <param name="TasaEur">Los euros que vale una unidad.</param>
/// <param name="PorEuro">Las unidades que se dan por un euro.</param>
public sealed record TipoCambioDto(Guid Id, string Divisa, DateOnly Fecha, decimal TasaEur, decimal PorEuro, OrigenCambio Origen)
{
    public static TipoCambioDto Desde(TipoCambio t) => new(t.Id, t.Divisa, t.Fecha, t.TasaEur, t.PorEuro, t.Origen);
}

/// <summary>Una divisa con su último tipo de cambio.</summary>
/// <param name="Ultimo">Null = no tiene ninguno.</param>
/// <param name="Cambios">Cuántos tiene guardados.</param>
public sealed record DivisaConCambioDto(string Codigo, string Nombre, int Decimales, TipoCambioDto? Ultimo, int Cambios);

/// <summary>Unidad de trabajo del módulo Divisas.</summary>
public interface IUnidadDeTrabajoDivisas : IUnidadDeTrabajo;

/// <summary>Repositorio de tipos de cambio (escritura y listado).</summary>
public interface IRepositorioTiposCambio
{
    Task<TipoCambio?> ObtenerPorIdAsync(Guid id, CancellationToken ct = default);

    /// <summary>Tipo de cambio exacto de una divisa en una fecha concreta (para crear o actualizar).</summary>
    Task<TipoCambio?> ObtenerPorDivisaFechaAsync(Guid empresaId, string divisa, DateOnly fecha, CancellationToken ct = default);

    /// <summary>Los de unas fechas, para cambiarlos.</summary>
    Task<IReadOnlyList<TipoCambio>> DeFechasAsync(Guid empresaId, DateOnly desde, DateOnly hasta, CancellationToken ct = default);

    void Agregar(TipoCambio tipoCambio);

    void Eliminar(TipoCambio tipoCambio);

    /// <summary>El más reciente primero. <paramref name="divisa"/> null = de todas; <paramref name="limite"/> null = todos.</summary>
    Task<IReadOnlyList<TipoCambio>> ListarAsync(Guid empresaId, string? divisa = null, int? limite = null, CancellationToken ct = default);

    /// <summary>El último de cada divisa y cuántos tiene.</summary>
    Task<IReadOnlyDictionary<string, (TipoCambio Ultimo, int Cambios)>> UltimosAsync(Guid empresaId, CancellationToken ct = default);
}

/// <summary>Consulta de la tasa vigente (para conversiones).</summary>
public interface IConsultaTiposCambio
{
    /// <summary>El tipo de cambio más reciente de una divisa con fecha ≤ la indicada, o null si no hay.</summary>
    Task<CambioVigente?> VigenteAsync(Guid empresaId, string divisa, DateOnly fecha, CancellationToken ct = default);
}

/// <summary>Caso de uso: listar el catálogo de divisas admitidas.</summary>
public static class ListarDivisas
{
    public static IReadOnlyList<DivisaDto> Ejecutar() => DivisasConocidas.Todas.Select(DivisaDto.Desde).ToList();
}

/// <summary>Caso de uso: registrar (o actualizar) el tipo de cambio de una divisa en una fecha.</summary>
public sealed class RegistrarTipoCambio
{
    private readonly IRepositorioTiposCambio _repositorio;
    private readonly IConsultaTiposCambio _consulta;
    private readonly IUnidadDeTrabajoDivisas _unidadDeTrabajo;
    private readonly IReloj _reloj;
    private readonly IAvisosPeticion _avisos;

    public RegistrarTipoCambio(IRepositorioTiposCambio repositorio, IConsultaTiposCambio consulta, IUnidadDeTrabajoDivisas unidadDeTrabajo, IReloj reloj, IAvisosPeticion avisos)
    {
        _repositorio = repositorio;
        _consulta = consulta;
        _unidadDeTrabajo = unidadDeTrabajo;
        _reloj = reloj;
        _avisos = avisos;
    }

    /// <param name="tasa">Los euros que vale una unidad.</param>
    /// <param name="porEuro">O, al revés, las unidades que se dan por un euro. Si se dicen los dos, manda este.</param>
    public async Task<Resultado<TipoCambioDto>> EjecutarAsync(Guid empresaId, string? divisa, DateOnly fecha, decimal? tasa, decimal? porEuro = null, CancellationToken ct = default)
    {
        var tasaEur = porEuro is > 0m and var alReves ? TasaDeCambio.DePorEuro(alReves) : porEuro ?? tasa ?? 0m;
        var codigo = DivisasConocidas.Normalizar(divisa);
        if (codigo is not null)
        {
            if (tasaEur > 0m && await _consulta.VigenteAsync(empresaId, codigo, fecha.AddDays(-1), ct).ConfigureAwait(false) is { } anterior
                && EsRaro(tasaEur, anterior.Tasa))
            {
                _avisos.Avisar($"El {anterior.Fecha:dd/MM/yyyy} un euro eran {Numero(TasaDeCambio.PorEuro(anterior.Tasa))} {codigo} y ahora son {Numero(TasaDeCambio.PorEuro(tasaEur))}: revisa que el cambio no esté puesto al revés.");
            }

            var existente = await _repositorio.ObtenerPorDivisaFechaAsync(empresaId, codigo, fecha, ct).ConfigureAwait(false);
            if (existente is not null)
            {
                var act = existente.Actualizar(tasaEur, _reloj);
                if (act.EsFallo)
                {
                    return Resultado.Fallo<TipoCambioDto>(act.Error);
                }

                await _unidadDeTrabajo.GuardarCambiosAsync(ct).ConfigureAwait(false);
                return Resultado.Ok(TipoCambioDto.Desde(existente));
            }
        }

        var tipo = TipoCambio.Crear(empresaId, divisa, fecha, tasaEur, _reloj);
        if (tipo.EsFallo)
        {
            return Resultado.Fallo<TipoCambioDto>(tipo.Error);
        }

        _repositorio.Agregar(tipo.Valor);
        await _unidadDeTrabajo.GuardarCambiosAsync(ct).ConfigureAwait(false);
        return Resultado.Ok(TipoCambioDto.Desde(tipo.Valor));
    }

    /// <summary>Se mueve más de una cuarta parte, o se parece más al último puesto al revés que al último: un dólar a 0,92 por euro cuando ayer estaba a 1,08.</summary>
    private static bool EsRaro(decimal tasa, decimal anterior)
    {
        var salto = Math.Abs((tasa / anterior) - 1m);
        return salto > 0.25m || (salto > 0.05m && Math.Abs((tasa * anterior) - 1m) < salto / 2m);
    }

    private static string Numero(decimal n) => n.ToString("0.####", CultureInfo.InvariantCulture).Replace('.', ',');
}

/// <summary>Caso de uso: quitar un tipo de cambio mal puesto. Los documentos guardan el suyo y no cambian.</summary>
public sealed class EliminarTipoCambio
{
    private readonly IRepositorioTiposCambio _repositorio;
    private readonly IUnidadDeTrabajoDivisas _unidadDeTrabajo;

    public EliminarTipoCambio(IRepositorioTiposCambio repositorio, IUnidadDeTrabajoDivisas unidadDeTrabajo)
    {
        _repositorio = repositorio;
        _unidadDeTrabajo = unidadDeTrabajo;
    }

    public async Task<Resultado> EjecutarAsync(Guid id, CancellationToken ct = default)
    {
        if (await _repositorio.ObtenerPorIdAsync(id, ct).ConfigureAwait(false) is not { } tipo)
        {
            return Resultado.Fallo(Error.NoEncontrado("divisa.cambio_no_encontrado", "No se encontró el tipo de cambio."));
        }

        _repositorio.Eliminar(tipo);
        await _unidadDeTrabajo.GuardarCambiosAsync(ct).ConfigureAwait(false);
        return Resultado.Ok();
    }
}

/// <summary>Las unidades de una divisa que se dan por un euro un día.</summary>
public sealed record CambioPublicado(DateOnly Fecha, string Divisa, decimal PorEuro);

/// <summary>Los tipos de cambio de referencia que publica el Banco Central Europeo cada día laborable, a media tarde.</summary>
public interface ITiposBancoCentralEuropeo
{
    /// <summary>Los de los últimos noventa días.</summary>
    Task<Resultado<IReadOnlyList<CambioPublicado>>> UltimosAsync(CancellationToken ct = default);
}

/// <summary>Lo que se ha traído del Banco Central Europeo.</summary>
/// <param name="Fecha">El último día que ha publicado.</param>
/// <param name="Nuevos">Cuántos no estaban o han cambiado.</param>
/// <param name="APropios">Cuántos se han dejado como estaban porque se pusieron a mano.</param>
public sealed record TiposTraidosDto(DateOnly Fecha, int Divisas, int Nuevos, int APropios);

/// <summary>Caso de uso: traer los tipos de cambio de los últimos noventa días del Banco Central Europeo. Los puestos a mano no se tocan.</summary>
public sealed class TraerTiposBancoCentral
{
    private readonly ITiposBancoCentralEuropeo _banco;
    private readonly IRepositorioTiposCambio _repositorio;
    private readonly IUnidadDeTrabajoDivisas _unidadDeTrabajo;
    private readonly IReloj _reloj;

    public TraerTiposBancoCentral(ITiposBancoCentralEuropeo banco, IRepositorioTiposCambio repositorio, IUnidadDeTrabajoDivisas unidadDeTrabajo, IReloj reloj)
    {
        _banco = banco;
        _repositorio = repositorio;
        _unidadDeTrabajo = unidadDeTrabajo;
        _reloj = reloj;
    }

    public async Task<Resultado<TiposTraidosDto>> EjecutarAsync(Guid empresaId, CancellationToken ct = default)
    {
        var publicados = await _banco.UltimosAsync(ct).ConfigureAwait(false);
        if (publicados.EsFallo)
        {
            return Resultado.Fallo<TiposTraidosDto>(publicados.Error);
        }

        var suyos = publicados.Valor.Where(c => c.PorEuro > 0m && !DivisasConocidas.EsEuro(c.Divisa) && DivisasConocidas.EsConocida(c.Divisa)).DistinctBy(c => (c.Fecha, c.Divisa)).ToList();
        if (suyos.Count == 0)
        {
            return Resultado.Fallo<TiposTraidosDto>(Error.Conflicto("divisa.bce_vacio", "El Banco Central Europeo no ha devuelto ningún tipo de cambio. Prueba más tarde o ponlo a mano."));
        }

        var fecha = suyos.Max(c => c.Fecha);
        var yaEstan = (await _repositorio.DeFechasAsync(empresaId, suyos.Min(c => c.Fecha), fecha, ct).ConfigureAwait(false)).ToDictionary(t => (t.Fecha, t.Divisa));
        var (nuevos, propios) = (0, 0);
        foreach (var c in suyos)
        {
            var tasa = TasaDeCambio.DePorEuro(c.PorEuro);
            if (!yaEstan.TryGetValue((c.Fecha, c.Divisa), out var actual))
            {
                if (TipoCambio.Crear(empresaId, c.Divisa, c.Fecha, tasa, _reloj, OrigenCambio.BancoCentralEuropeo) is { EsCorrecto: true, Valor: var nuevo })
                {
                    _repositorio.Agregar(nuevo);
                    nuevos++;
                }
            }
            else if (actual.Origen == OrigenCambio.Manual)
            {
                propios++;
            }
            else if (actual.TasaEur != tasa && actual.Actualizar(tasa, _reloj, OrigenCambio.BancoCentralEuropeo).EsCorrecto)
            {
                nuevos++;
            }
        }

        await _unidadDeTrabajo.GuardarCambiosAsync(ct).ConfigureAwait(false);
        return Resultado.Ok(new TiposTraidosDto(fecha, suyos.Select(c => c.Divisa).Distinct().Count(), nuevos, propios));
    }
}

/// <summary>Caso de uso: listar los tipos de cambio de la empresa (más reciente primero).</summary>
public sealed class ListarTiposCambio
{
    private readonly IRepositorioTiposCambio _repositorio;

    public ListarTiposCambio(IRepositorioTiposCambio repositorio) => _repositorio = repositorio;

    public async Task<IReadOnlyList<TipoCambioDto>> EjecutarAsync(Guid empresaId, string? divisa = null, int? limite = null, CancellationToken ct = default) =>
        (await _repositorio.ListarAsync(empresaId, divisa?.Trim().ToUpperInvariant(), limite, ct).ConfigureAwait(false)).Select(TipoCambioDto.Desde).ToList();

    /// <summary>Todas las divisas del catálogo, menos el euro, con el último tipo de cambio de cada una: antes las que tienen alguno.</summary>
    public async Task<IReadOnlyList<DivisaConCambioDto>> UltimosAsync(Guid empresaId, CancellationToken ct = default)
    {
        var ultimos = await _repositorio.UltimosAsync(empresaId, ct).ConfigureAwait(false);
        return DivisasConocidas.Todas.Where(d => !DivisasConocidas.EsEuro(d.Codigo)).Select(d => ultimos.TryGetValue(d.Codigo, out var u)
            ? new DivisaConCambioDto(d.Codigo, d.Nombre, d.Decimales, TipoCambioDto.Desde(u.Ultimo), u.Cambios) : new DivisaConCambioDto(d.Codigo, d.Nombre, d.Decimales, null, 0))
            .OrderByDescending(d => d.Cambios > 0).ToList();
    }
}

/// <summary>Resultado de una conversión a euros.</summary>
public sealed record ConversionDto(string Divisa, decimal Importe, DateOnly Fecha, decimal TasaEur, decimal ImporteEur);

/// <summary>Caso de uso: convertir un importe en divisa a euros a una fecha, con la tasa vigente.</summary>
public sealed class ConvertirImporte
{
    private readonly IConsultaTiposCambio _consulta;

    public ConvertirImporte(IConsultaTiposCambio consulta) => _consulta = consulta;

    public async Task<Resultado<ConversionDto>> EjecutarAsync(Guid empresaId, string? divisa, decimal importe, DateOnly fecha, CancellationToken ct = default)
    {
        var codigo = DivisasConocidas.Normalizar(divisa);
        if (codigo is null)
        {
            return Resultado.Fallo<ConversionDto>(Error.Validacion("divisa.desconocida", "La divisa no está en el catálogo admitido."));
        }

        if (DivisasConocidas.EsEuro(codigo))
        {
            return Resultado.Ok(new ConversionDto(codigo, importe, fecha, 1m, Redondeo.Dos(importe)));
        }

        var tasa = (await _consulta.VigenteAsync(empresaId, codigo, fecha, ct).ConfigureAwait(false))?.Tasa;
        if (tasa is null)
        {
            return Resultado.Fallo<ConversionDto>(Error.NoEncontrado("divisa.sin_tasa", $"No hay tipo de cambio para {codigo} a esa fecha."));
        }

        return Resultado.Ok(new ConversionDto(codigo, importe, fecha, tasa.Value, CalculadoraDivisa.AEuros(importe, tasa.Value)));
    }
}

/// <summary>Una posición abierta en divisa a revalorizar (p. ej. una factura pendiente de cobro).</summary>
public sealed record PosicionDivisa(string Referencia, string Divisa, decimal ImporteDivisa, decimal TasaOrigen, bool EsActivo);

/// <summary>Comando para calcular diferencias de cambio de un conjunto de posiciones a una fecha.</summary>
public sealed record DiferenciasCambioComando(DateOnly FechaValoracion, IReadOnlyList<PosicionDivisa> Posiciones);

/// <summary>Diferencia de cambio calculada de una posición.</summary>
public sealed record LineaDiferenciaDto(
    string Referencia, string Divisa, decimal ImporteDivisa, decimal TasaOrigen, decimal TasaValoracion,
    decimal DiferenciaEur, bool EsIngreso, string Cuenta);

/// <summary>Resultado del cálculo de diferencias de cambio, con el asiento propuesto (668/768).</summary>
public sealed record DiferenciasCambioDto(
    DateOnly FechaValoracion, decimal TotalDiferencia, decimal TotalIngresos, decimal TotalGastos, IReadOnlyList<LineaDiferenciaDto> Lineas);

/// <summary>
/// Caso de uso: calcula las <b>diferencias de cambio</b> de una lista de posiciones abiertas en divisa
/// a una fecha de valoración (típicamente el cierre del ejercicio). Para cada posición usa la tasa de
/// origen indicada y la tasa vigente a la fecha de valoración; resume ingresos (768) y gastos (668).
/// </summary>
public sealed class CalcularDiferenciasCambio
{
    private readonly IConsultaTiposCambio _consulta;

    public CalcularDiferenciasCambio(IConsultaTiposCambio consulta) => _consulta = consulta;

    public async Task<Resultado<DiferenciasCambioDto>> EjecutarAsync(Guid empresaId, DiferenciasCambioComando comando, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(comando);

        var lineas = new List<LineaDiferenciaDto>();
        foreach (var p in comando.Posiciones ?? Array.Empty<PosicionDivisa>())
        {
            var codigo = DivisasConocidas.Normalizar(p.Divisa);
            if (codigo is null || DivisasConocidas.EsEuro(codigo))
            {
                continue; // el euro no genera diferencias de cambio
            }

            var tasa = (await _consulta.VigenteAsync(empresaId, codigo, comando.FechaValoracion, ct).ConfigureAwait(false))?.Tasa;
            if (tasa is null)
            {
                return Resultado.Fallo<DiferenciasCambioDto>(Error.NoEncontrado("divisa.sin_tasa", $"No hay tipo de cambio para {codigo} a la fecha de valoración."));
            }

            var dif = CalculadoraDivisa.Diferencia(p.ImporteDivisa, p.TasaOrigen, tasa.Value, p.EsActivo);
            lineas.Add(new LineaDiferenciaDto(p.Referencia, codigo, p.ImporteDivisa, p.TasaOrigen, tasa.Value, dif.DiferenciaEur, dif.EsIngreso, dif.Cuenta));
        }

        var ingresos = Redondeo.Dos(lineas.Where(l => l.DiferenciaEur > 0m).Sum(l => l.DiferenciaEur));
        var gastos = Redondeo.Dos(lineas.Where(l => l.DiferenciaEur < 0m).Sum(l => -l.DiferenciaEur));
        var total = Redondeo.Dos(lineas.Sum(l => l.DiferenciaEur));
        return Resultado.Ok(new DiferenciasCambioDto(comando.FechaValoracion, total, ingresos, gastos, lineas));
    }
}

/// <summary>Implementación del puerto transversal <see cref="IConversorDivisa"/> sobre los tipos de cambio.</summary>
public sealed class ConversorDivisa : IConversorDivisa
{
    private readonly IConsultaTiposCambio _consulta;

    public ConversorDivisa(IConsultaTiposCambio consulta) => _consulta = consulta;

    public Task<CambioVigente?> CambioVigenteAsync(Guid empresaId, string divisa, DateOnly fecha, CancellationToken ct = default) =>
        DivisasConocidas.Normalizar(divisa) is not { } codigo ? Task.FromResult<CambioVigente?>(null)
        : DivisasConocidas.EsEuro(codigo) ? Task.FromResult<CambioVigente?>(new CambioVigente(1m, fecha))
        : _consulta.VigenteAsync(empresaId, codigo, fecha, ct);

    public async Task<decimal?> TasaVigenteAsync(Guid empresaId, string divisa, DateOnly fecha, CancellationToken ct = default) =>
        (await CambioVigenteAsync(empresaId, divisa, fecha, ct).ConfigureAwait(false))?.Tasa;

    public async Task<decimal?> AEurosAsync(Guid empresaId, string divisa, decimal importe, DateOnly fecha, CancellationToken ct = default)
    {
        var tasa = await TasaVigenteAsync(empresaId, divisa, fecha, ct).ConfigureAwait(false);
        return tasa is null ? null : CalculadoraDivisa.AEuros(importe, tasa.Value);
    }
}
