namespace AlxorCore.Contabilidad.Aplicacion;

/// <summary>
/// Cuentas de tres dígitos del Plan General de Contabilidad (RD 1514/2007) de los grupos 2 (inmovilizado) y
/// 6 (compras y gastos): las que pueden ser cuenta de gasto de un proveedor. Una cuenta de gasto que no está en el
/// plan de la empresa se da de alta al contabilizar con el nombre oficial de su cuenta de tres dígitos.
/// </summary>
public static class PlanGeneralContable
{
    /// <summary>Código de tres dígitos → nombre oficial.</summary>
    public static IReadOnlyDictionary<string, string> CuentasGastoEInversion { get; } = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        ["200"] = "Investigación",
        ["201"] = "Desarrollo",
        ["202"] = "Concesiones administrativas",
        ["203"] = "Propiedad industrial",
        ["204"] = "Fondo de comercio",
        ["205"] = "Derechos de traspaso",
        ["206"] = "Aplicaciones informáticas",
        ["209"] = "Anticipos para inmovilizaciones intangibles",
        ["210"] = "Terrenos y bienes naturales",
        ["211"] = "Construcciones",
        ["212"] = "Instalaciones técnicas",
        ["213"] = "Maquinaria",
        ["214"] = "Utillaje",
        ["215"] = "Otras instalaciones",
        ["216"] = "Mobiliario",
        ["217"] = "Equipos para procesos de información",
        ["218"] = "Elementos de transporte",
        ["219"] = "Otro inmovilizado material",
        ["220"] = "Inversiones en terrenos y bienes naturales",
        ["221"] = "Inversiones en construcciones",
        ["230"] = "Adaptación de terrenos y bienes naturales",
        ["231"] = "Construcciones en curso",
        ["232"] = "Instalaciones técnicas en montaje",
        ["233"] = "Maquinaria en montaje",
        ["237"] = "Equipos para procesos de información en montaje",
        ["239"] = "Anticipos para inmovilizaciones materiales",
        ["600"] = "Compras de mercaderías",
        ["601"] = "Compras de materias primas",
        ["602"] = "Compras de otros aprovisionamientos",
        ["606"] = "Descuentos sobre compras por pronto pago",
        ["607"] = "Trabajos realizados por otras empresas",
        ["608"] = "Devoluciones de compras y operaciones similares",
        ["609"] = "«Rappels» por compras",
        ["610"] = "Variación de existencias de mercaderías",
        ["611"] = "Variación de existencias de materias primas",
        ["612"] = "Variación de existencias de otros aprovisionamientos",
        ["620"] = "Gastos en investigación y desarrollo del ejercicio",
        ["621"] = "Arrendamientos y cánones",
        ["622"] = "Reparaciones y conservación",
        ["623"] = "Servicios de profesionales independientes",
        ["624"] = "Transportes",
        ["625"] = "Primas de seguros",
        ["626"] = "Servicios bancarios y similares",
        ["627"] = "Publicidad, propaganda y relaciones públicas",
        ["628"] = "Suministros",
        ["629"] = "Otros servicios",
        ["630"] = "Impuesto sobre beneficios",
        ["631"] = "Otros tributos",
        ["633"] = "Ajustes negativos en la imposición sobre beneficios",
        ["634"] = "Ajustes negativos en la imposición indirecta",
        ["636"] = "Devolución de impuestos",
        ["638"] = "Ajustes positivos en la imposición sobre beneficios",
        ["639"] = "Ajustes positivos en la imposición indirecta",
        ["640"] = "Sueldos y salarios",
        ["641"] = "Indemnizaciones",
        ["642"] = "Seguridad Social a cargo de la empresa",
        ["643"] = "Retribuciones a largo plazo mediante sistemas de aportación definida",
        ["644"] = "Retribuciones a largo plazo mediante sistemas de prestación definida",
        ["645"] = "Retribuciones al personal mediante instrumentos de patrimonio",
        ["649"] = "Otros gastos sociales",
        ["650"] = "Pérdidas de créditos comerciales incobrables",
        ["651"] = "Resultados de operaciones en común",
        ["659"] = "Otras pérdidas en gestión corriente",
        ["660"] = "Gastos financieros por actualización de provisiones",
        ["661"] = "Intereses de obligaciones y bonos",
        ["662"] = "Intereses de deudas",
        ["663"] = "Pérdidas por valoración de instrumentos financieros por su valor razonable",
        ["664"] = "Gastos por dividendos de acciones o participaciones consideradas como pasivos financieros",
        ["665"] = "Intereses por descuento de efectos y operaciones de «factoring»",
        ["666"] = "Pérdidas en participaciones y valores representativos de deuda",
        ["667"] = "Pérdidas de créditos no comerciales",
        ["668"] = "Diferencias negativas de cambio",
        ["669"] = "Otros gastos financieros",
        ["670"] = "Pérdidas procedentes del inmovilizado intangible",
        ["671"] = "Pérdidas procedentes del inmovilizado material",
        ["672"] = "Pérdidas procedentes de las inversiones inmobiliarias",
        ["673"] = "Pérdidas procedentes de participaciones a largo plazo en partes vinculadas",
        ["675"] = "Pérdidas por operaciones con obligaciones propias",
        ["678"] = "Gastos excepcionales",
        ["680"] = "Amortización del inmovilizado intangible",
        ["681"] = "Amortización del inmovilizado material",
        ["682"] = "Amortización de las inversiones inmobiliarias",
        ["690"] = "Pérdidas por deterioro del inmovilizado intangible",
        ["691"] = "Pérdidas por deterioro del inmovilizado material",
        ["692"] = "Pérdidas por deterioro de las inversiones inmobiliarias",
        ["693"] = "Pérdidas por deterioro de existencias",
        ["694"] = "Pérdidas por deterioro de créditos por operaciones comerciales",
        ["695"] = "Dotación a la provisión por operaciones comerciales",
        ["696"] = "Pérdidas por deterioro de participaciones y valores representativos de deuda a largo plazo",
        ["697"] = "Pérdidas por deterioro de créditos a largo plazo",
        ["698"] = "Pérdidas por deterioro de participaciones y valores representativos de deuda a corto plazo",
        ["699"] = "Pérdidas por deterioro de créditos a corto plazo",
    };
}

/// <summary>Búsquedas en el plan contable de la empresa.</summary>
public static class PlanContable
{
    /// <summary>
    /// La cuenta <paramref name="codigo"/> si está en <paramref name="plan"/> o, si no, la cuenta más larga del plan de la
    /// que cuelga (de al menos 3 dígitos); null si no existe ni cuelga de ninguna.
    /// </summary>
    public static string? CuentaOPadre(IReadOnlySet<string> plan, string codigo)
    {
        ArgumentNullException.ThrowIfNull(plan);
        ArgumentNullException.ThrowIfNull(codigo);
        for (var largo = codigo.Length; largo >= 3; largo--)
        {
            if (plan.Contains(codigo[..largo]))
            {
                return codigo[..largo];
            }
        }

        return null;
    }

    /// <summary>
    /// Si <paramref name="codigo"/> puede usarse como cuenta de un documento en una empresa cuyo plan tiene
    /// <paramref name="planEmpresa"/>: está en él o en el plan básico (que se siembra al contabilizar), cuelga de una
    /// cuenta suya o es de una cuenta de tres dígitos del PGC de los grupos 2 o 6 (se da de alta al contabilizar).
    /// </summary>
    public static bool Admite(IEnumerable<string> planEmpresa, string codigo)
    {
        ArgumentNullException.ThrowIfNull(planEmpresa);
        if (string.IsNullOrWhiteSpace(codigo) || codigo.Length < 3 || !codigo.All(char.IsAsciiDigit))
        {
            return false;
        }

        var plan = planEmpresa.Concat(PlanBasico.Cuentas.Select(c => c.Codigo)).ToHashSet(StringComparer.Ordinal);
        return CuentaOPadre(plan, codigo) is not null || PlanGeneralContable.CuentasGastoEInversion.ContainsKey(codigo[..3]);
    }
}

/// <summary>Una cuenta que puede ser cuenta de gasto de un proveedor. <paramref name="EnPlan"/> = ya está en el plan de la empresa.</summary>
public sealed record CuentaGastoDto(string Codigo, string Nombre, bool EnPlan);

/// <summary>
/// Cuentas para elegir la cuenta de gasto de un proveedor: las de los grupos 6 y 2 del plan de la empresa y, aunque
/// aún no estén en él, las del plan básico y las de tres dígitos del PGC de esos grupos (se dan de alta al contabilizar).
/// </summary>
public sealed class ListarCuentasGasto
{
    private readonly IRepositorioCuentas _cuentas;

    public ListarCuentasGasto(IRepositorioCuentas cuentas) => _cuentas = cuentas;

    public async Task<IReadOnlyList<CuentaGastoDto>> EjecutarAsync(Guid empresaId, CancellationToken ct = default)
    {
        static bool DeGasto(string codigo) => codigo.Length > 0 && codigo[0] is '6' or '2';

        var lista = (await _cuentas.ListarAsync(empresaId, ct).ConfigureAwait(false))
            .Where(c => DeGasto(c.Codigo))
            .Select(c => new CuentaGastoDto(c.Codigo, c.Nombre, true))
            .ToList();
        var codigos = lista.Select(c => c.Codigo).ToHashSet(StringComparer.Ordinal);
        foreach (var (codigo, nombre) in PlanBasico.Cuentas.Where(c => DeGasto(c.Codigo))
                     .Concat(PlanGeneralContable.CuentasGastoEInversion.Select(c => (Codigo: c.Key, Nombre: c.Value))))
        {
            if (codigos.Add(codigo))
            {
                lista.Add(new CuentaGastoDto(codigo, nombre, false));
            }
        }

        return lista.OrderBy(c => c.Codigo, StringComparer.Ordinal).ToList();
    }
}
