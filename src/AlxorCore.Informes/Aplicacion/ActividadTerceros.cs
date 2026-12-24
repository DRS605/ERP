using AlxorCore.Facturacion.Aplicacion;
using AlxorCore.Gastos.Aplicacion;
using AlxorCore.Nucleo.Comun;
using AlxorCore.Nucleo.Resultados;
using AlxorCore.Nucleo.Tiempo;
using AlxorCore.Tesoreria.Aplicacion;
using AlxorCore.Tesoreria.Dominio;

namespace AlxorCore.Informes.Aplicacion;

// ---------------------------------------------------------------------------
// Actividad de los terceros en un ejercicio (UI-1c2): lo vendido a cada cliente o comprado a cada
// proveedor en el ejercicio, frente al anterior hasta la misma fecha y completo, con lo pendiente y
// los últimos documentos. Alimenta la columna «Ventas/Compras del ejercicio» de las listas y su
// vista rápida. Cuentan las facturas emitidas no anuladas ni sustituidas (las rectificativas restan)
// y los gastos registrados, con el mismo criterio que el resto de informes.
// ---------------------------------------------------------------------------

/// <summary>Clientes (facturas emitidas) o proveedores (facturas de proveedor registradas como gasto).</summary>
public enum LadoActividad
{
    Clientes = 1,
    Proveedores = 2,
}

/// <summary>Actividad de un tercero en la lista: importes sin IVA (base imponible).</summary>
public sealed record ActividadTerceroResumenDto(
    Guid TerceroId, int Documentos, decimal Base, decimal Total, decimal BaseAnteriorMismoPeriodo, decimal BaseAnterior, DateOnly? UltimoDocumento);

/// <summary>Actividad de todos los terceros con algún documento en el ejercicio o en el anterior.</summary>
public sealed record ActividadTercerosDto(
    LadoActividad Lado, int Ejercicio, DateOnly Hasta, decimal Base, decimal BaseAnteriorMismoPeriodo, decimal BaseAnterior,
    IReadOnlyList<ActividadTerceroResumenDto> Terceros);

/// <summary>Un documento reciente del tercero con lo que queda por cobrar o pagar.</summary>
public sealed record DocumentoRecienteDto(Guid Id, string Numero, string? Concepto, DateOnly Fecha, decimal Total, decimal Pendiente, string Estado);

/// <summary>
/// Actividad de un tercero: lo del ejercicio hasta <paramref name="Hasta"/>, el anterior hasta la misma
/// fecha y completo, la variación (null si el anterior es cero), lo pendiente de todos sus documentos y
/// los últimos documentos (cualquier estado).
/// </summary>
public sealed record ActividadTerceroDto(
    LadoActividad Lado, Guid TerceroId, int Ejercicio, DateOnly Hasta,
    int Documentos, decimal Base, decimal Total, decimal BaseAnteriorMismoPeriodo, decimal BaseAnterior, decimal? Variacion,
    decimal Pendiente, int DocumentosPendientes, DateOnly? UltimoDocumento, IReadOnlyList<DocumentoRecienteDto> Recientes);

/// <summary>Consulta la actividad de ventas por cliente o de compras por proveedor de un ejercicio.</summary>
public sealed class ConsultarActividadTerceros
{
    /// <summary>Documentos recientes que se devuelven por tercero.</summary>
    public const int Recientes = 5;

    private readonly IConsultaFacturas _facturas;
    private readonly IConsultaGastos _gastos;
    private readonly IConsultaTesoreria _tesoreria;
    private readonly IReloj _reloj;

    public ConsultarActividadTerceros(IConsultaFacturas facturas, IConsultaGastos gastos, IConsultaTesoreria tesoreria, IReloj reloj)
    {
        _facturas = facturas;
        _gastos = gastos;
        _tesoreria = tesoreria;
        _reloj = reloj;
    }

    /// <summary>Un documento de venta o de compra, reducido a lo que necesita la actividad.</summary>
    private sealed record Documento(
        Guid Id, Guid? TerceroId, string Numero, string? Concepto, DateOnly Fecha, decimal Base, decimal Total, string Estado, bool Cuenta);

    /// <summary>Actividad de todos los terceros del lado indicado (sin los que no tienen nada en los dos ejercicios).</summary>
    public async Task<Resultado<ActividadTercerosDto>> TodosAsync(Guid empresaId, LadoActividad lado, int? ejercicio, CancellationToken ct = default)
    {
        var periodo = Periodo(ejercicio);
        if (!periodo.EsCorrecto)
        {
            return Resultado.Fallo<ActividadTercerosDto>(periodo.Error);
        }

        var (anio, hasta) = periodo.Valor;
        var documentos = (await DocumentosAsync(empresaId, lado, ct).ConfigureAwait(false)).Suman.Where(d => d.TerceroId is not null).ToList();
        var terceros = documentos
            .GroupBy(d => d.TerceroId!.Value)
            .Select(g => Resumen(g.Key, g.ToList(), anio, hasta))
            .Where(r => r.Documentos > 0 || r.BaseAnterior != 0m)
            .OrderByDescending(r => r.Base)
            .ThenByDescending(r => r.BaseAnterior)
            .ToList();

        return Resultado.Ok(new ActividadTercerosDto(
            lado, anio, hasta,
            Redondeo.Dos(terceros.Sum(t => t.Base)), Redondeo.Dos(terceros.Sum(t => t.BaseAnteriorMismoPeriodo)), Redondeo.Dos(terceros.Sum(t => t.BaseAnterior)),
            terceros));
    }

    /// <summary>Actividad de un tercero con lo pendiente y sus últimos documentos (todo a cero si no tiene ninguno).</summary>
    public async Task<Resultado<ActividadTerceroDto>> TerceroAsync(Guid empresaId, LadoActividad lado, Guid terceroId, int? ejercicio, CancellationToken ct = default)
    {
        var periodo = Periodo(ejercicio);
        if (!periodo.EsCorrecto)
        {
            return Resultado.Fallo<ActividadTerceroDto>(periodo.Error);
        }

        var (anio, hasta) = periodo.Valor;
        var documentos = await DocumentosAsync(empresaId, lado, ct).ConfigureAwait(false);
        var suyos = documentos.Todos.Where(d => d.TerceroId == terceroId).ToList();
        var computables = suyos.Where(d => d.Cuenta).ToList();
        var r = Resumen(terceroId, documentos.Suman.Where(d => d.TerceroId == terceroId).ToList(), anio, hasta);

        var tipo = lado == LadoActividad.Clientes ? TipoDocumentoTesoreria.Factura : TipoDocumentoTesoreria.Gasto;
        var liquidado = await _tesoreria.LiquidadoPorDocumentosAsync(tipo, computables.Select(d => d.Id).ToList(), ct).ConfigureAwait(false);
        decimal PendienteDe(Documento d) => d.Cuenta ? Redondeo.Dos(d.Total - liquidado.GetValueOrDefault(d.Id)) : 0m;

        var pendientes = computables.Select(PendienteDe).Where(p => p != 0m).ToList();
        var recientes = suyos
            .OrderByDescending(d => d.Fecha)
            .ThenByDescending(d => d.Numero, StringComparer.Ordinal)
            .Take(Recientes)
            .Select(d => new DocumentoRecienteDto(d.Id, d.Numero, d.Concepto, d.Fecha, d.Total, PendienteDe(d), d.Estado))
            .ToList();

        decimal? variacion = r.BaseAnteriorMismoPeriodo == 0m
            ? null
            : Math.Round((r.Base - r.BaseAnteriorMismoPeriodo) / Math.Abs(r.BaseAnteriorMismoPeriodo) * 100m, 1, MidpointRounding.AwayFromZero);

        return Resultado.Ok(new ActividadTerceroDto(
            lado, terceroId, anio, hasta, r.Documentos, r.Base, r.Total, r.BaseAnteriorMismoPeriodo, r.BaseAnterior, variacion,
            Redondeo.Dos(pendientes.Sum()), pendientes.Count, r.UltimoDocumento, recientes));
    }

    /// <summary>
    /// Ejercicio y fecha hasta la que se mira: hoy en el ejercicio en curso, el 31 de diciembre en uno pasado
    /// (y en uno futuro, que saldrá vacío).
    /// </summary>
    private Resultado<(int Anio, DateOnly Hasta)> Periodo(int? ejercicio)
    {
        var hoy = _reloj.Hoy;
        var anio = ejercicio ?? hoy.Year;
        if (anio is < 2000 or > 2100)
        {
            return Resultado.Fallo<(int, DateOnly)>(Error.Validacion("actividad.ejercicio", "El ejercicio no es válido."));
        }

        return Resultado.Ok((anio, anio == hoy.Year ? hoy : new DateOnly(anio, 12, 31)));
    }

    /// <summary>Lo del ejercicio hasta la fecha y lo del anterior, hasta el mismo día (el 28 si era 29 de febrero) y completo.</summary>
    private static ActividadTerceroResumenDto Resumen(Guid terceroId, IReadOnlyList<Documento> documentos, int anio, DateOnly hasta)
    {
        var desde = new DateOnly(anio, 1, 1);
        var desdeAnterior = new DateOnly(anio - 1, 1, 1);
        var finAnterior = new DateOnly(anio - 1, 12, 31);
        var mismoDiaAnterior = new DateOnly(anio - 1, hasta.Month, Math.Min(hasta.Day, DateTime.DaysInMonth(anio - 1, hasta.Month)));

        var delEjercicio = documentos.Where(d => d.Fecha >= desde && d.Fecha <= hasta).ToList();
        var anteriores = documentos.Where(d => d.Fecha >= desdeAnterior && d.Fecha <= finAnterior).ToList();
        return new ActividadTerceroResumenDto(
            terceroId,
            delEjercicio.DistinctBy(d => d.Id).Count(),
            Redondeo.Dos(delEjercicio.Sum(d => d.Base)),
            Redondeo.Dos(delEjercicio.Sum(d => d.Total)),
            Redondeo.Dos(anteriores.Where(d => d.Fecha <= mismoDiaAnterior).Sum(d => d.Base)),
            Redondeo.Dos(anteriores.Sum(d => d.Base)),
            documentos.Count == 0 ? null : documentos.Max(d => d.Fecha));
    }

    /// <summary>Los documentos tal como son y lo que suma cada uno: una rectificativa, solo la diferencia con la factura que corrige.</summary>
    private async Task<(IReadOnlyList<Documento> Todos, IReadOnlyList<Documento> Suman)> DocumentosAsync(Guid empresaId, LadoActividad lado, CancellationToken ct)
    {
        if (lado == LadoActividad.Clientes)
        {
            var facturas = await _facturas.ListarAsync(empresaId, ct).ConfigureAwait(false);
            var canjes = await _facturas.ListarCanjesAsync(empresaId, ct).ConfigureAwait(false);
            return (EfectoDeFacturas.ANombreDeSuFactura(facturas).Concat(canjes).Select(De).ToList(), EfectoDeFacturas.DeVentas(facturas).Select(De).ToList());
        }

        var gastos = (await _gastos.ListarAsync(empresaId, ct).ConfigureAwait(false))
            .Select(g => new Documento(
                g.Id, g.ProveedorId, string.IsNullOrWhiteSpace(g.NumeroFacturaProveedor) ? "" : g.NumeroFacturaProveedor, g.Concepto, g.Fecha,
                g.BaseImponible, g.Total, g.Estado, EstadosGasto.Computa(g.Estado)))
            .ToList();
        return (gastos, gastos.Where(d => d.Cuenta).ToList());

        static Documento De(FacturaResumen f) =>
            new(f.Id, f.ClienteId, f.NumeroCompleto, null, f.FechaEmision, f.BaseImponible, f.Total, f.Estado, EstadosVentaFactura.Cuenta(f.Estado));
    }
}
