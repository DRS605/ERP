using AlxorCore.Facturacion.Dominio;
using AlxorCore.Nucleo.Aplicacion;
using AlxorCore.Nucleo.Comun;
using AlxorCore.Nucleo.Resultados;
using AlxorCore.Terceros.Aplicacion;

namespace AlxorCore.Facturacion.Aplicacion;

/// <summary>La moneda que se pide para un documento de venta.</summary>
/// <param name="Divisa">Su código ISO 4217. Null = la de los documentos de los que sale o la del cliente al que se factura; al cambiarlo, la que tiene.</param>
/// <param name="Cambio">Las unidades que se dan por un euro, si se ha acordado con el cliente. Null = no se dice; cero = el del día.</param>
public sealed record MonedaPedida(string? Divisa = null, decimal? Cambio = null)
{
    public static readonly MonedaPedida SinDecir = new();

    /// <summary>En euros aunque la ficha del cliente diga otra.</summary>
    public static readonly MonedaPedida EnEuros = new(DivisasConocidas.Euro);
}

/// <summary>
/// En qué moneda va un documento de venta y a qué cambio. Si no se dice, en la de los documentos de los que sale o, si no sale de ninguno, en la del cliente al que
/// se factura. El cambio es el que se haya acordado, que pasa de un documento a otro, o el que haya ese día en la empresa.
/// </summary>
public sealed class MonedasDeVenta
{
    /// <summary>Un cambio con más días ya no sirve: el Banco Central Europeo publica uno cada día laborable.</summary>
    internal const int DiasQueVale = 7;

    private readonly IConversorDivisa _conversor;
    private readonly IAvisosPeticion _avisos;

    public MonedasDeVenta(IConversorDivisa conversor, IAvisosPeticion avisos)
    {
        _conversor = conversor;
        _avisos = avisos;
    }

    /// <param name="pagador">Aquel al que se factura. Null si ya no existe.</param>
    /// <param name="fecha">El día del documento o, en una factura, el de la operación: es el cambio que hay que aplicar (art. 79.Once LIVA).</param>
    /// <param name="actual">La que tiene el documento que se cambia y de qué día es. Null si es nuevo.</param>
    /// <param name="vienen">Los documentos de los que sale: sus precios ya están en su moneda, y el que sale va en la misma.</param>
    internal async Task<Resultado<MonedaDocumento>> ResolverAsync(DocumentoConCabecera documento, Guid empresaId, MonedaPedida pedida, ClienteDto? pagador, DateOnly fecha,
        (MonedaDocumento Moneda, DateOnly Fecha)? actual, IReadOnlyCollection<IDocumentoConMoneda> vienen, CancellationToken ct)
    {
        var primero = vienen.FirstOrDefault();
        if (vienen.FirstOrDefault(v => !v.Moneda.MismaDivisa(primero!.Moneda)) is { } distinto)
        {
            return Fallo(Error.Validacion($"{documento.Codigo}.varias_divisas",
                $"Los documentos están en monedas distintas: {primero!.NumeroCompleto} en {primero.Moneda.Divisa} y {distinto.NumeroCompleto} en {distinto.Moneda.Divisa}. Crea {documento.Uno} con cada una."));
        }

        var codigo = string.IsNullOrWhiteSpace(pedida.Divisa) ? primero?.Moneda.Divisa ?? actual?.Moneda.Divisa ?? pagador?.Divisa ?? DivisasConocidas.Euro : pedida.Divisa.Trim();
        if (DivisasConocidas.Buscar(codigo) is not { } divisa)
        {
            return Fallo(Desconocida(codigo));
        }

        if (primero is not null && !DivisasConocidas.EsLaMisma(primero.Moneda.Divisa, divisa.Codigo))
        {
            return Fallo(Error.Validacion($"{documento.Codigo}.otra_divisa", $"{primero.NumeroCompleto} está en {primero.Moneda.Divisa}: los documentos posteriores usan la misma moneda."));
        }

        if (DivisasConocidas.EsEuro(divisa.Codigo))
        {
            return Resultado.Ok(MonedaDocumento.Euro);
        }

        if (divisa.Decimales != 2)
        {
            return Fallo(Error.Validacion("divisa.sin_centimos", $"Todavía no se puede facturar en {divisa.Codigo} ({divisa.Nombre}): es una moneda sin céntimos. Créalo en euros o en otra."));
        }

        var tenia = actual is { } a && DivisasConocidas.EsLaMisma(a.Moneda.Divisa, divisa.Codigo) ? actual : null;
        return pedida.Cambio is > 0m and var porEuro ? await AcordadoAsync(empresaId, divisa.Codigo, porEuro, fecha, tenia?.Moneda, ct).ConfigureAwait(false)
            : pedida.Cambio is < 0m ? Fallo(Error.Validacion("divisa.cambio_invalido", "El cambio ha de ser mayor que cero."))
            : pedida.Cambio is null && Heredado(tenia, fecha, vienen) is { } suyo ? Resultado.Ok(suyo)
            : await DelDiaAsync(empresaId, divisa.Codigo, fecha, ct).ConfigureAwait(false);
    }

    /// <summary>La de un documento que se está escribiendo, para calcular sus precios. No avisa de nada: eso se dice al guardarlo.</summary>
    /// <param name="divisa">Null = el euro.</param>
    /// <param name="porEuro">Las unidades que se dan por un euro. Null o cero = el cambio de ese día.</param>
    public async Task<Resultado<MonedaDocumento>> ParaCalcularAsync(Guid empresaId, string? divisa, decimal? porEuro, DateOnly fecha, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(divisa) || DivisasConocidas.EsEuro(divisa))
        {
            return Resultado.Ok(MonedaDocumento.Euro);
        }

        if (DivisasConocidas.Buscar(divisa) is not { } conocida)
        {
            return Fallo(Desconocida(divisa));
        }

        var tasa = porEuro is > 0m and var suyo ? TasaDeCambio.DePorEuro(suyo)
            : (await _conversor.CambioVigenteAsync(empresaId, conocida.Codigo, fecha, ct).ConfigureAwait(false))?.Tasa ?? 0m;
        return tasa > 0m ? Resultado.Ok(new MonedaDocumento(conocida.Codigo, tasa)) : Fallo(SinCambio(conocida.Codigo, fecha));
    }

    /// <summary>El que ya tenía, si no se ha movido de día, o el que se acordó en los documentos de los que sale. Null = hay que ponerle el del día.</summary>
    private MonedaDocumento? Heredado((MonedaDocumento Moneda, DateOnly Fecha)? tenia, DateOnly fecha, IReadOnlyCollection<IDocumentoConMoneda> vienen)
    {
        if (tenia is { } t)
        {
            return t.Moneda.Pactado || t.Fecha == fecha ? t.Moneda : null;
        }

        var pactados = vienen.Select(v => v.Moneda).Where(m => m.Pactado).ToList();
        if (pactados.Count == 0)
        {
            return null;
        }

        if (pactados.Count == vienen.Count && pactados.TrueForAll(m => m.Tasa == pactados[0].Tasa))
        {
            return pactados[0];
        }

        _avisos.Avisar("Los documentos tienen distintos tipos de cambio acordados: se aplica el del día. Si no procede, indícalo.");
        return null;
    }

    private async Task<Resultado<MonedaDocumento>> AcordadoAsync(Guid empresaId, string divisa, decimal porEuro, DateOnly fecha, MonedaDocumento? tenia, CancellationToken ct)
    {
        // El que ya tenía llega escrito con menos decimales: no es otro.
        if (tenia is not null && tenia.PorEuro == Math.Round(porEuro, TasaDeCambio.DecimalesPorEuro, MidpointRounding.AwayFromZero))
        {
            return Resultado.Ok(tenia with { Pactado = true });
        }

        var tasa = TasaDeCambio.DePorEuro(porEuro);
        if (tasa <= 0m || tasa > TasaDeCambio.Maxima)
        {
            return Fallo(Error.Validacion("divisa.cambio_invalido", $"Tipo de cambio no válido: un euro no puede equivaler a {porEuro.EnEspanol()} {divisa}."));
        }

        if (await _conversor.CambioVigenteAsync(empresaId, divisa, fecha, ct).ConfigureAwait(false) is { Tasa: > 0m } vigente && TasaDeCambio.SeAleja(tasa, vigente.Tasa))
        {
            _avisos.Avisar($"El cambio indicado (1 € = {Redondeo.FormatearPrecio(porEuro)} {divisa}) difiere del registrado en Divisas (1 € = {Redondeo.FormatearPrecio(TasaDeCambio.PorEuro(vigente.Tasa))} {divisa}). Revísalo.");
        }

        return Resultado.Ok(new MonedaDocumento(divisa, tasa, Pactado: true));
    }

    private async Task<Resultado<MonedaDocumento>> DelDiaAsync(Guid empresaId, string divisa, DateOnly fecha, CancellationToken ct)
    {
        if (await _conversor.CambioVigenteAsync(empresaId, divisa, fecha, ct).ConfigureAwait(false) is not { Tasa: > 0m } vigente)
        {
            return Fallo(SinCambio(divisa, fecha));
        }

        if (fecha.DayNumber - vigente.Fecha.DayNumber > DiasQueVale)
        {
            _avisos.Avisar($"El último cambio de {divisa} es del {vigente.Fecha:dd/MM/yyyy}: registra el del {fecha:dd/MM/yyyy} en Divisas.");
        }

        return Resultado.Ok(new MonedaDocumento(divisa, vigente.Tasa));
    }

    private static Error Desconocida(string codigo) => Error.Validacion("divisa.desconocida", $"No hay ninguna moneda con el código «{codigo.Trim()}».");

    internal static Error SinCambio(string divisa, DateOnly fecha) =>
        Error.Validacion("divisa.sin_tasa", $"Sin tipo de cambio de {divisa} para el {fecha:dd/MM/yyyy}. Regístralo en Divisas o indica el acordado con el cliente.");

    private static Resultado<MonedaDocumento> Fallo(Error error) => Resultado.Fallo<MonedaDocumento>(error);
}
