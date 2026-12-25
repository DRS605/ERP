using AlxorCore.Gastos.Aplicacion;
using AlxorCore.Nucleo.Comun;
using AlxorCore.Organizacion.Aplicacion.Puertos;
using AlxorCore.Terceros.Aplicacion;

namespace AlxorCore.Informes.Aplicacion;

/// <summary>
/// Un perceptor de rendimientos con retención de IRPF practicada por la empresa (un profesional, un
/// agricultor, un arrendador…), con el total de percepciones y de retenciones del periodo para una clave.
/// <paramref name="Clave"/> y <paramref name="Subclave"/> son las del modelo 190 (G/H y 01…04); para el
/// arrendamiento, la clave es <c>ARR</c> y la subclave va vacía.
/// </summary>
public sealed record PerceptorRetencionDto(
    string Clave,
    Guid? ProveedorId,
    string Nombre,
    string? Nif,
    string? Provincia,
    decimal BasePercepciones,
    decimal Retenciones,
    string Subclave = "01");

/// <summary>
/// Resumen del <b>modelo 111</b> (retenciones e ingresos a cuenta del IRPF, autoliquidación
/// trimestral). Recoge las retenciones que la empresa ha practicado a sus perceptores en el
/// trimestre. Con los datos del ERP se cubren las <b>retenciones a profesionales/actividades
/// económicas</b> (las soportadas en gastos con retención); las de rendimientos del trabajo
/// (nóminas) quedarían fuera al no gestionarse aquí.
/// </summary>
public sealed record Modelo111Dto(
    int Anio,
    int Trimestre,
    int NumeroPerceptores,
    decimal BasePercepciones,
    decimal Retenciones,
    decimal TotalAIngresar);

/// <summary>
/// Resumen del <b>modelo 115</b> (retenciones sobre arrendamientos de inmuebles urbanos, trimestral): las
/// retenciones practicadas a los arrendadores (gastos con clave ARR). Lista los arrendadores para
/// preparar el resumen anual (modelo 180), que pide además los datos del inmueble.
/// </summary>
public sealed record Modelo115Dto(
    int Anio,
    int Trimestre,
    int NumeroPerceptores,
    decimal BaseRetenciones,
    decimal Retenciones,
    decimal TotalAIngresar,
    IReadOnlyList<PerceptorRetencionDto> Perceptores);

/// <summary>
/// Resumen del <b>modelo 190</b> (resumen anual de retenciones e ingresos a cuenta del IRPF): el
/// detalle, perceptor a perceptor, de las retenciones practicadas durante el ejercicio (la suma de
/// los cuatro modelos 111). Los perceptores sin NIF (gastos sin proveedor en la ficha) se listan en
/// <see cref="PerceptoresSinNif"/> y no pueden incluirse en el fichero oficial.
/// </summary>
public sealed record Modelo190Dto(
    int Anio,
    int NumeroPerceptores,
    decimal TotalPercepciones,
    decimal TotalRetenciones,
    IReadOnlyList<PerceptorRetencionDto> Perceptores,
    IReadOnlyList<PerceptorRetencionDto> PerceptoresSinNif);

/// <summary>
/// Caso de uso: calcula los modelos 111 (trimestral), 190 (anual) y 115 (trimestral, arrendamientos) de
/// retenciones de IRPF a partir de los gastos con retención y del maestro de proveedores. Cada gasto se
/// declara con su clave de retención (la suya o, si no la tiene, la de la ficha del proveedor; G01 por
/// defecto): las claves G y H van al 111 y al 190; la de arrendamiento, al 115. Es una <b>ayuda</b>
/// para preparar la declaración con la gestoría.
/// </summary>
public sealed class GenerarRetencionesIrpf
{
    private readonly IConsultaGastos _gastos;
    private readonly IConsultaProveedores _proveedores;
    private readonly IConsultaEmpresas _empresas;

    public GenerarRetencionesIrpf(IConsultaGastos gastos, IConsultaProveedores proveedores, IConsultaEmpresas empresas)
    {
        _gastos = gastos;
        _proveedores = proveedores;
        _empresas = empresas;
    }

    public async Task<Modelo111Dto> Modelo111Async(Guid empresaId, int anio, int trimestre, CancellationToken ct = default)
    {
        var (desde, hasta) = RangoTrimestre(anio, trimestre);
        var perceptores = await PerceptoresAsync(empresaId, desde, hasta, ModeloRetencion.Modelo111, ct).ConfigureAwait(false);
        var todos = perceptores.ConNif.Concat(perceptores.SinNif).ToList();

        var basePercepciones = Redondeo.Dos(todos.Sum(p => p.BasePercepciones));
        var retenciones = Redondeo.Dos(todos.Sum(p => p.Retenciones));
        return new Modelo111Dto(anio, trimestre, ContarPerceptores(todos), basePercepciones, retenciones, retenciones);
    }

    public async Task<Modelo115Dto> Modelo115Async(Guid empresaId, int anio, int trimestre, CancellationToken ct = default)
    {
        var (desde, hasta) = RangoTrimestre(anio, trimestre);
        var perceptores = await PerceptoresAsync(empresaId, desde, hasta, ModeloRetencion.Modelo115, ct).ConfigureAwait(false);
        var todos = perceptores.ConNif.Concat(perceptores.SinNif).ToList();

        var baseRetenciones = Redondeo.Dos(todos.Sum(p => p.BasePercepciones));
        var retenciones = Redondeo.Dos(todos.Sum(p => p.Retenciones));
        return new Modelo115Dto(anio, trimestre, ContarPerceptores(todos), baseRetenciones, retenciones, retenciones, todos);
    }

    public async Task<Modelo190Dto> Modelo190Async(Guid empresaId, int anio, CancellationToken ct = default)
    {
        var desde = new DateOnly(anio, 1, 1);
        var hasta = new DateOnly(anio, 12, 31);
        var perceptores = await PerceptoresAsync(empresaId, desde, hasta, ModeloRetencion.Modelo111, ct).ConfigureAwait(false);

        var totalPercepciones = Redondeo.Dos(perceptores.ConNif.Concat(perceptores.SinNif).Sum(p => p.BasePercepciones));
        var totalRetenciones = Redondeo.Dos(perceptores.ConNif.Concat(perceptores.SinNif).Sum(p => p.Retenciones));
        var numero = ContarPerceptores(perceptores.ConNif.Concat(perceptores.SinNif));
        return new Modelo190Dto(anio, numero, totalPercepciones, totalRetenciones, perceptores.ConNif, perceptores.SinNif);
    }

    /// <summary>
    /// Genera el fichero telemático oficial del modelo 190 del ejercicio (bytes ISO-8859-1). Devuelve
    /// null si no hay empresa o no hay ningún perceptor con NIF (sin datos que declarar).
    /// </summary>
    public async Task<byte[]?> FicheroModelo190Async(
        Guid empresaId, int anio, PresentacionAeat? presentacion = null, CancellationToken ct = default)
    {
        var empresa = await _empresas.ObtenerAsync(empresaId, ct).ConfigureAwait(false);
        if (empresa is null)
        {
            return null;
        }

        var modelo = await Modelo190Async(empresaId, anio, ct).ConfigureAwait(false);
        if (modelo.Perceptores.Count == 0)
        {
            return null;
        }

        var declarante = DeclaranteAeat.Desde(empresa.Nif, empresa.RazonSocial, empresa.Telefono);
        return FicheroModelo190.Generar(declarante, modelo, presentacion);
    }

    /// <summary>
    /// Agrupa los gastos con retención del periodo que van al <paramref name="modelo"/> por perceptor y
    /// clave, con el NIF y la provincia de la ficha (o el NIF guardado en el gasto si el proveedor es texto
    /// libre).
    /// </summary>
    private async Task<(List<PerceptorRetencionDto> ConNif, List<PerceptorRetencionDto> SinNif)> PerceptoresAsync(
        Guid empresaId, DateOnly desde, DateOnly hasta, ModeloRetencion modelo, CancellationToken ct)
    {
        var gastos = await _gastos.ListarAsync(empresaId, ct).ConfigureAwait(false);
        var proveedores = await _proveedores.ListarAsync(empresaId, true, ct: ct).ConfigureAwait(false);
        var mapa = proveedores.ToDictionary(p => p.Id);

        ClaveRetencion ClaveDe(GastoDto g) => ClaveRetencion.DeCodigoOPorDefecto(
            !string.IsNullOrWhiteSpace(g.ClaveRetencion) ? g.ClaveRetencion
            : g.ProveedorId is { } id && mapa.TryGetValue(id, out var prov) ? prov.ClaveRetencion
            : null);

        var conRetencion = gastos
            .Where(g => EstadosGasto.Computa(g.Estado) && g.RetencionIrpf != 0m && g.Fecha >= desde && g.Fecha <= hasta)
            .Select(g => (Gasto: g, Clave: ClaveDe(g)))
            .Where(x => x.Clave.Modelo == modelo)
            .ToList();

        var lineas = conRetencion
            .GroupBy(x => (Perceptor: ClavePerceptor(x.Gasto), x.Clave.Codigo))
            .Select(grupo =>
            {
                var primero = grupo.First().Gasto;
                var clave = grupo.First().Clave;
                string nombre;
                string? nif;
                string? provincia = null;
                if (primero.ProveedorId is { } id && mapa.TryGetValue(id, out var prov))
                {
                    nombre = prov.Nombre;
                    nif = !string.IsNullOrWhiteSpace(prov.NifFiscal) ? prov.NifFiscal : primero.ProveedorNif;
                    provincia = string.IsNullOrWhiteSpace(prov.Provincia) ? null : prov.Provincia;
                }
                else
                {
                    nombre = primero.ProveedorTexto ?? "Sin proveedor";
                    nif = grupo.Select(x => x.Gasto.ProveedorNif).FirstOrDefault(n => !string.IsNullOrWhiteSpace(n));
                }

                return new PerceptorRetencionDto(
                    clave.Clave,
                    primero.ProveedorId,
                    nombre,
                    string.IsNullOrWhiteSpace(nif) ? null : nif,
                    provincia,
                    Redondeo.Dos(grupo.Sum(x => x.Gasto.BaseImponible)),
                    Redondeo.Dos(grupo.Sum(x => x.Gasto.RetencionIrpf)),
                    clave.Subclave);
            })
            .OrderByDescending(p => p.Retenciones)
            .ToList();

        var conNif = lineas.Where(l => l.Nif is { Length: > 0 }).ToList();
        var sinNif = lineas.Where(l => l.Nif is not { Length: > 0 }).ToList();
        return (conNif, sinNif);
    }

    /// <summary>Un perceptor es el proveedor de la ficha, o el NIF (o el nombre) si es texto libre.</summary>
    private static string ClavePerceptor(GastoDto g) =>
        g.ProveedorId is { } id ? "id:" + id
        : !string.IsNullOrWhiteSpace(g.ProveedorNif) ? "nif:" + g.ProveedorNif.Trim().ToUpperInvariant()
        : "txt:" + (g.ProveedorTexto ?? "Sin proveedor");

    /// <summary>Nº de perceptores distintos (uno con dos claves cuenta una vez).</summary>
    private static int ContarPerceptores(IEnumerable<PerceptorRetencionDto> perceptores) =>
        perceptores.Select(p => p.ProveedorId is { } id ? "id:" + id : "nif:" + (p.Nif ?? p.Nombre)).Distinct().Count();

    private static (DateOnly Desde, DateOnly Hasta) RangoTrimestre(int anio, int trimestre)
    {
        var mesInicio = ((trimestre - 1) * 3) + 1;
        var desde = new DateOnly(anio, mesInicio, 1);
        var hasta = desde.AddMonths(3).AddDays(-1);
        return (desde, hasta);
    }
}
