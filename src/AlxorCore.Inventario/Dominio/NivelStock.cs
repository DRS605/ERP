using AlxorCore.Nucleo.Dominio;
using AlxorCore.Nucleo.Resultados;

namespace AlxorCore.Inventario.Dominio;

/// <summary>Cómo se repone lo que falta.</summary>
public enum FormaReponer
{
    /// <summary>Comprándolo a un proveedor.</summary>
    Compra = 1,

    /// <summary>Trayéndolo de otro almacén de la empresa.</summary>
    Traspaso = 2,
}

/// <summary>Los niveles de un artículo en un almacén (o en toda la empresa) y cómo se repone.</summary>
/// <param name="AlmacenId">Null = lo que hay en toda la empresa, esté donde esté.</param>
/// <param name="DesdeMes">Primer mes de la temporada (1 a 12), con <paramref name="HastaMes"/>. Null los dos = todo el año.</param>
/// <param name="HastaMes">Último mes de la temporada. Menor que el primero = pasa por fin de año (de noviembre a febrero).</param>
/// <param name="Maximo">Hasta dónde se repone. 0 = sin máximo: hasta el punto de pedido o el mínimo.</param>
/// <param name="PuntoPedido">Con esto o menos se repone. Null = se calcula: consumo medio × plazo + seguridad.</param>
/// <param name="PlazoEntregaDias">Lo que tarda en llegar. Null = el de la ficha del artículo; en un traspaso, lo de un día para otro.</param>
/// <param name="Multiplo">Se repone en múltiplos de esto (una caja, un palé), en la unidad del artículo. 0 = lo que falte.</param>
/// <param name="AlmacenOrigenId">De qué almacén se trae. Solo en los traspasos.</param>
/// <param name="ProveedorId">A quién se compra. Solo en las compras; null = el habitual del artículo.</param>
public sealed record DatosNivelStock(
    Guid? AlmacenId = null, int? DesdeMes = null, int? HastaMes = null, decimal Minimo = 0m, decimal Maximo = 0m, decimal StockSeguridad = 0m, decimal? PuntoPedido = null,
    int? PlazoEntregaDias = null, decimal Multiplo = 0m, FormaReponer Reponer = FormaReponer.Compra, Guid? AlmacenOrigenId = null, Guid? ProveedorId = null);

/// <summary>
/// Cuánto debe haber de un artículo en un almacén o en toda la empresa, todo el año o en una temporada, y cómo se repone:
/// comprándolo o trayéndolo de otro almacén. Sin ninguno valen los niveles de la ficha del artículo para toda la empresa.
/// </summary>
public sealed class NivelStock : RaizAgregadoEmpresa<Guid>
{
    private NivelStock() : base(Guid.Empty, Guid.Empty) { }

    private NivelStock(Guid empresaId, Guid productoId) : base(Guid.NewGuid(), empresaId) => ProductoId = productoId;

    public Guid ProductoId { get; private set; }

    /// <summary>Null = toda la empresa.</summary>
    public Guid? AlmacenId { get; private set; }

    public int? DesdeMes { get; private set; }

    public int? HastaMes { get; private set; }

    public decimal Minimo { get; private set; }

    public decimal Maximo { get; private set; }

    public decimal StockSeguridad { get; private set; }

    /// <summary>Null = se calcula con el consumo.</summary>
    public decimal? PuntoPedido { get; private set; }

    public int? PlazoEntregaDias { get; private set; }

    public decimal Multiplo { get; private set; }

    public FormaReponer Reponer { get; private set; } = FormaReponer.Compra;

    public Guid? AlmacenOrigenId { get; private set; }

    public Guid? ProveedorId { get; private set; }

    public bool DeTemporada => DesdeMes is not null;

    public static Resultado<NivelStock> Crear(Guid empresaId, Guid productoId, DatosNivelStock datos)
    {
        var nivel = new NivelStock(empresaId, productoId);
        var r = nivel.Cambiar(datos);
        return r.EsFallo ? Resultado.Fallo<NivelStock>(r.Error) : Resultado.Ok(nivel);
    }

    public Resultado Cambiar(DatosNivelStock datos)
    {
        ArgumentNullException.ThrowIfNull(datos);
        if (datos.Minimo < 0m || datos.Maximo < 0m || datos.StockSeguridad < 0m || datos.PuntoPedido < 0m || datos.Multiplo < 0m || datos.PlazoEntregaDias < 0)
        {
            return Fallo("negativo", "Los niveles de stock no pueden ser negativos.");
        }

        if (datos.Maximo > 0m && datos.Maximo < Math.Max(datos.Minimo, datos.PuntoPedido ?? 0m))
        {
            return Fallo("incoherente", datos.Maximo < datos.Minimo ? "El stock máximo debe ser mayor o igual que el mínimo." : "El stock máximo debe ser mayor o igual que el punto de pedido.");
        }

        if (datos.DesdeMes is null != datos.HastaMes is null || datos.DesdeMes is < 1 or > 12 || datos.HastaMes is < 1 or > 12)
        {
            return Fallo("temporada", "Una temporada va de un mes a otro: indica los dos.");
        }

        if (!Enum.IsDefined(datos.Reponer))
        {
            return Fallo("reponer", "Indica si se repone comprando o con un traspaso.");
        }

        if (datos.Reponer == FormaReponer.Traspaso)
        {
            if (datos.AlmacenId is null)
            {
                return Fallo("traspaso_sin_almacen", "El nivel de toda la empresa se repone con compras: el traspaso requiere un almacén.");
            }

            if (datos.AlmacenOrigenId is null || datos.AlmacenOrigenId == datos.AlmacenId)
            {
                return Fallo("origen", "Indica el almacén de procedencia.");
            }
        }

        AlmacenId = datos.AlmacenId;
        DesdeMes = datos.DesdeMes;
        HastaMes = datos.HastaMes;
        Minimo = Redondear(datos.Minimo);
        Maximo = Redondear(datos.Maximo);
        StockSeguridad = Redondear(datos.StockSeguridad);
        PuntoPedido = datos.PuntoPedido is { } p ? Redondear(p) : null;
        PlazoEntregaDias = datos.PlazoEntregaDias;
        Multiplo = Redondear(datos.Multiplo);
        Reponer = datos.Reponer;
        AlmacenOrigenId = datos.Reponer == FormaReponer.Traspaso ? datos.AlmacenOrigenId : null;
        ProveedorId = datos.Reponer == FormaReponer.Compra ? datos.ProveedorId : null;
        return Resultado.Ok();
    }

    /// <summary>¿Vale en ese mes? El de todo el año vale siempre.</summary>
    public bool ValeEn(int mes) =>
        DesdeMes is not { } desde || HastaMes is not { } hasta || (desde <= hasta ? mes >= desde && mes <= hasta : mes >= desde || mes <= hasta);

    /// <summary>
    /// Los que mandan en un mes, uno por almacén: el de la temporada antes que el de todo el año.
    /// </summary>
    /// <param name="niveles">Los de un artículo.</param>
    public static IReadOnlyList<NivelStock> Vigentes(IEnumerable<NivelStock> niveles, int mes) =>
        niveles.Where(n => n.ValeEn(mes)).GroupBy(n => n.AlmacenId).Select(g => g.OrderBy(n => n.DeTemporada ? 0 : 1).First()).ToList();

    /// <summary>
    /// Comprueba que los niveles de un artículo no se pisan: uno por almacén todo el año, temporadas que no comparten mes y
    /// traspasos que no se piden unos almacenes a otros en círculo.
    /// </summary>
    public static Resultado Comprobar(IReadOnlyCollection<NivelStock> niveles, Func<Guid?, string> nombreAlmacen)
    {
        ArgumentNullException.ThrowIfNull(niveles);
        ArgumentNullException.ThrowIfNull(nombreAlmacen);
        foreach (var g in niveles.GroupBy(n => n.AlmacenId))
        {
            if (g.Count(n => !n.DeTemporada) > 1)
            {
                return Fallo("repetido", $"Nivel duplicado para {nombreAlmacen(g.Key)}: elimina uno o indica temporadas distintas.");
            }

            var meses = Enumerable.Range(1, 12).Where(m => g.Count(n => n.DeTemporada && n.ValeEn(m)) > 1).ToList();
            if (meses.Count > 0)
            {
                return Fallo("repetido", $"Las temporadas de {nombreAlmacen(g.Key)} se pisan en {Mes(meses[0])}.");
            }
        }

        for (var mes = 1; mes <= 12; mes++)
        {
            var origen = Vigentes(niveles, mes).Where(n => n.AlmacenOrigenId is not null).ToDictionary(n => n.AlmacenId!.Value, n => n.AlmacenOrigenId!.Value);
            foreach (var primero in origen.Keys)
            {
                var visitados = new HashSet<Guid> { primero };
                for (var a = primero; origen.TryGetValue(a, out var siguiente); a = siguiente)
                {
                    if (!visitados.Add(siguiente))
                    {
                        return Fallo("en_circulo", $"{nombreAlmacen(a)} y {nombreAlmacen(siguiente)} se reponen mutuamente: al menos uno debe reponerse con compras.");
                    }
                }
            }
        }

        return Resultado.Ok();
    }

    private static readonly string[] Meses = ["enero", "febrero", "marzo", "abril", "mayo", "junio", "julio", "agosto", "septiembre", "octubre", "noviembre", "diciembre"];

    public static string Mes(int mes) => Meses[mes - 1];

    private static Resultado Fallo(string codigo, string mensaje) => Resultado.Fallo(Error.Validacion($"nivel_stock.{codigo}", mensaje));

    private static decimal Redondear(decimal v) => Math.Round(v, 3, MidpointRounding.AwayFromZero);
}
