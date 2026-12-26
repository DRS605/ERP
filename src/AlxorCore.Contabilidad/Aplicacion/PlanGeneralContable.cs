namespace AlxorCore.Contabilidad.Aplicacion;

/// <summary>
/// Cuentas de tres dígitos del Plan General de Contabilidad (RD 1514/2007) que pueden ser cuenta de un proveedor, un
/// artículo o una familia: las de los grupos 2 (inmovilizado) y 6 (compras y gastos), las de existencias (grupo 3) y las de
/// ventas e ingresos de gestión (grupo 7). Una que no está en el plan de la empresa se da de alta al contabilizar con el
/// nombre oficial de su cuenta de tres dígitos.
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

    /// <summary>Existencias (grupo 3) y ventas e ingresos de gestión (grupo 7): código de tres dígitos → nombre oficial.</summary>
    public static IReadOnlyDictionary<string, string> CuentasExistenciasEIngresos { get; } = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        ["300"] = "Mercaderías A",
        ["301"] = "Mercaderías B",
        ["310"] = "Materias primas A",
        ["311"] = "Materias primas B",
        ["320"] = "Elementos y conjuntos incorporables",
        ["321"] = "Combustibles",
        ["322"] = "Repuestos",
        ["325"] = "Materiales diversos",
        ["326"] = "Embalajes",
        ["327"] = "Envases",
        ["328"] = "Material de oficina",
        ["330"] = "Productos en curso A",
        ["331"] = "Productos en curso B",
        ["340"] = "Productos semiterminados A",
        ["341"] = "Productos semiterminados B",
        ["350"] = "Productos terminados A",
        ["351"] = "Productos terminados B",
        ["360"] = "Subproductos A",
        ["361"] = "Subproductos B",
        ["365"] = "Residuos A",
        ["366"] = "Residuos B",
        ["368"] = "Materiales recuperados A",
        ["369"] = "Materiales recuperados B",
        ["700"] = "Ventas de mercaderías",
        ["701"] = "Ventas de productos terminados",
        ["702"] = "Ventas de productos semiterminados",
        ["703"] = "Ventas de subproductos y residuos",
        ["704"] = "Ventas de envases y embalajes",
        ["705"] = "Prestaciones de servicios",
        ["706"] = "Descuentos sobre ventas por pronto pago",
        ["708"] = "Devoluciones de ventas y operaciones similares",
        ["709"] = "«Rappels» sobre ventas",
        ["710"] = "Variación de existencias de productos en curso",
        ["711"] = "Variación de existencias de productos semiterminados",
        ["712"] = "Variación de existencias de productos terminados",
        ["713"] = "Variación de existencias de subproductos, residuos y materiales recuperados",
        ["752"] = "Ingresos por arrendamientos",
        ["753"] = "Ingresos de propiedad industrial cedida en explotación",
        ["754"] = "Ingresos por comisiones",
        ["755"] = "Ingresos por servicios al personal",
        ["759"] = "Ingresos por servicios diversos",
        ["778"] = "Ingresos excepcionales",
    };

    /// <summary>Las de Hacienda que se dan de alta al usarlas, con su nombre: no hace falta tenerlas en el plan si la empresa no paga ese impuesto.</summary>
    public static IReadOnlyDictionary<string, string> CuentasDeHacienda { get; } = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        ["470"] = "H.P. deudora por diversos conceptos",
        [PlanBasico.CuentaDevolucionImpuestos] = "H.P. deudora por devolución de impuestos",
        [PlanBasico.CuentaImpuestoPlastico] = PlanBasico.NombreImpuestoPlastico,
    };

    /// <summary>
    /// Las que usa Tesorería, de tres y de cuatro cifras: se dan de alta la primera vez que hacen falta. No se le pueden poner a un artículo ni a un proveedor.
    /// </summary>
    public static IReadOnlyDictionary<string, string> CuentasDeTesoreria { get; } = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        ["118"] = "Aportaciones de socios o propietarios",
        ["401"] = "Proveedores, efectos comerciales a pagar",
        ["407"] = "Anticipos a proveedores",
        ["411"] = "Acreedores, efectos comerciales a pagar",
        ["431"] = "Clientes, efectos comerciales a cobrar",
        ["4310"] = "Efectos comerciales en cartera",
        ["4311"] = "Efectos comerciales descontados",
        ["4312"] = "Efectos comerciales en gestión de cobro",
        ["4315"] = "Efectos comerciales impagados",
        ["436"] = "Clientes de dudoso cobro",
        ["438"] = "Anticipos de clientes",
        ["460"] = "Anticipos de remuneraciones",
        ["465"] = "Remuneraciones pendientes de pago",
        ["473"] = "H.P. retenciones y pagos a cuenta",
        ["476"] = "Organismos de la Seguridad Social, acreedores",
        ["490"] = "Deterioro de valor de créditos por operaciones comerciales",
        ["520"] = "Deudas a corto plazo con entidades de crédito",
        ["5201"] = "Deudas a corto plazo por crédito dispuesto",
        ["5208"] = "Deudas por efectos descontados",
        [PlanBasico.CuentaSuplidos] = "Partidas pendientes de aplicación",
        ["570"] = "Caja",
        ["572"] = "Bancos",
        ["768"] = "Diferencias positivas de cambio",
        ["769"] = "Otros ingresos financieros",
        ["794"] = "Reversión del deterioro de créditos por operaciones comerciales",
    };

    /// <summary>Las que pueden ser de un proveedor, un artículo o una familia.</summary>
    public static IReadOnlyDictionary<string, string> Cuentas { get; } =
        CuentasGastoEInversion.Concat(CuentasExistenciasEIngresos).ToDictionary(c => c.Key, c => c.Value, StringComparer.Ordinal);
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
    /// cuenta suya o es de una cuenta de tres dígitos del PGC (<see cref="PlanGeneralContable.Cuentas"/>; se da de alta al
    /// contabilizar).
    /// </summary>
    public static bool Admite(IEnumerable<string> planEmpresa, string codigo)
    {
        ArgumentNullException.ThrowIfNull(planEmpresa);
        if (string.IsNullOrWhiteSpace(codigo) || codigo.Length < 3 || !codigo.All(char.IsAsciiDigit))
        {
            return false;
        }

        var plan = planEmpresa.Concat(PlanBasico.Cuentas.Select(c => c.Codigo)).ToHashSet(StringComparer.Ordinal);
        return CuentaOPadre(plan, codigo) is not null || PlanGeneralContable.Cuentas.ContainsKey(codigo[..3]);
    }
}

/// <summary>Una cuenta para elegir en la ficha de un proveedor, un artículo o una familia. <paramref name="EnPlan"/> = ya está en el plan de la empresa.</summary>
public sealed record CuentaGastoDto(string Codigo, string Nombre, bool EnPlan);

/// <summary>
/// Cuentas para elegir la cuenta de gasto de un proveedor (grupos 6 y 2) o las de un artículo o familia (además, existencias
/// e ingresos: 3 y 7): las del plan de la empresa y, aunque aún no estén en él, las del plan básico y las de tres dígitos
/// del PGC de esos grupos (se dan de alta al contabilizar).
/// </summary>
public sealed class ListarCuentasGasto
{
    private readonly IRepositorioCuentas _cuentas;

    public ListarCuentasGasto(IRepositorioCuentas cuentas) => _cuentas = cuentas;

    public Task<IReadOnlyList<CuentaGastoDto>> EjecutarAsync(Guid empresaId, CancellationToken ct = default) => DeGruposAsync(empresaId, "62", ct);

    public Task<IReadOnlyList<CuentaGastoDto>> DeArticulosAsync(Guid empresaId, CancellationToken ct = default) => DeGruposAsync(empresaId, "2367", ct);

    /// <summary>Las de terceros y financieras: donde se apunta lo que se paga en nombre de un cliente.</summary>
    public Task<IReadOnlyList<CuentaGastoDto>> DeSuplidosAsync(Guid empresaId, CancellationToken ct = default) => DeGruposAsync(empresaId, "45", ct);

    private async Task<IReadOnlyList<CuentaGastoDto>> DeGruposAsync(Guid empresaId, string grupos, CancellationToken ct)
    {
        bool DeEllos(string codigo) => codigo.Length > 0 && grupos.Contains(codigo[0]);

        var lista = (await _cuentas.ListarAsync(empresaId, ct).ConfigureAwait(false))
            .Where(c => DeEllos(c.Codigo))
            .Select(c => new CuentaGastoDto(c.Codigo, c.Nombre, true))
            .ToList();
        var codigos = lista.Select(c => c.Codigo).ToHashSet(StringComparer.Ordinal);
        foreach (var (codigo, nombre) in PlanBasico.Cuentas.Where(c => DeEllos(c.Codigo))
                     .Concat(PlanGeneralContable.Cuentas.Where(c => DeEllos(c.Key)).Select(c => (Codigo: c.Key, Nombre: c.Value))))
        {
            if (codigos.Add(codigo))
            {
                lista.Add(new CuentaGastoDto(codigo, nombre, false));
            }
        }

        return lista.OrderBy(c => c.Codigo, StringComparer.Ordinal).ToList();
    }
}
