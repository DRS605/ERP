using AlxorCore.Nucleo.Aplicacion;
using AlxorCore.Nucleo.Comun;
using AlxorCore.Nucleo.Dominio;
using AlxorCore.Nucleo.Resultados;
using AlxorCore.Nucleo.Tiempo;

namespace AlxorCore.Contabilidad.Dominio;

public enum EstadoRegularizacion
{
    /// <summary>Con su asiento en el diario.</summary>
    Contabilizada = 1,

    /// <summary>Anulada con su contrasiento.</summary>
    Anulada = 2,
}

/// <summary>Una cuenta de existencias en la regularización: lo que había en libros y lo que queda.</summary>
/// <param name="Inicial">Saldo de la cuenta en libros antes de regularizar.</param>
/// <param name="Calculado">Lo que valen sus artículos con el método de la empresa.</param>
/// <param name="Final">Lo que queda en libros: lo calculado o el importe puesto a mano.</param>
public sealed record LineaRegularizacion(string Cuenta, string CuentaVariacion, decimal Inicial, decimal Calculado, decimal Final);

/// <summary>Un artículo tal y como se valoró al regularizar.</summary>
public sealed record ArticuloRegularizado(Guid ProductoId, string? Referencia, string Nombre, decimal Cantidad, decimal CosteUnitario, decimal Valor, string Cuenta);

/// <summary>
/// Regularización de existencias a una fecha: lleva las cuentas de existencias (grupo 3) de lo que había en libros a lo que
/// vale el almacén, contra las de variación (61 y 71), y guarda con qué artículos y a qué coste se calculó. No se modifica:
/// se anula con su contrasiento y se hace otra.
/// </summary>
public sealed class RegularizacionExistencias : RaizAgregadoEmpresa<Guid>
{
    /// <summary>Origen de sus asientos en el diario.</summary>
    public const string Origen = "Existencias";

    private RegularizacionExistencias(Guid id)
        : base(id, Guid.Empty)
    {
    }

    private RegularizacionExistencias(Guid id, Guid empresaId, DateOnly fecha, MetodoValoracion metodo, Asiento asiento,
        IReadOnlyList<LineaRegularizacion> lineas, IReadOnlyList<ArticuloRegularizado> articulos, DateTimeOffset ahora)
        : base(id, empresaId)
    {
        Fecha = fecha;
        Metodo = metodo;
        AsientoId = asiento.Id;
        AsientoNumero = asiento.Numero;
        Lineas = lineas;
        Articulos = articulos;
        Inicial = Redondeo.Dos(lineas.Sum(l => l.Inicial));
        Final = Redondeo.Dos(lineas.Sum(l => l.Final));
        CreadoEn = ahora;
    }

    public DateOnly Fecha { get; private set; }

    /// <summary>Método con el que se valoraron.</summary>
    public MetodoValoracion Metodo { get; private set; }

    public decimal Inicial { get; private set; }

    public decimal Final { get; private set; }

    public EstadoRegularizacion Estado { get; private set; } = EstadoRegularizacion.Contabilizada;

    public Guid AsientoId { get; private set; }

    public int AsientoNumero { get; private set; }

    /// <summary>Contrasiento que la anuló.</summary>
    public Guid? AnulacionId { get; private set; }

    public int? AnulacionNumero { get; private set; }

    public IReadOnlyList<LineaRegularizacion> Lineas { get; private set; } = [];

    public IReadOnlyList<ArticuloRegularizado> Articulos { get; private set; } = [];

    public DateTimeOffset CreadoEn { get; private set; }

    /// <summary>
    /// Compone la regularización y su asiento. Por cada cuenta se da de baja lo que había (variación a existencias) y de alta
    /// lo que queda (existencias a variación), como pide el PGC; si un importe es negativo, va al otro lado.
    /// </summary>
    public static Resultado<(RegularizacionExistencias Regularizacion, Asiento Asiento)> Crear(Guid empresaId, DateOnly fecha, MetodoValoracion metodo,
        int numeroAsiento, IReadOnlyList<LineaRegularizacion> lineas, IReadOnlyList<ArticuloRegularizado> articulos, IReloj reloj)
    {
        ArgumentNullException.ThrowIfNull(lineas);
        ArgumentNullException.ThrowIfNull(articulos);
        ArgumentNullException.ThrowIfNull(reloj);

        var mala = lineas.FirstOrDefault(l => !CuentasExistencias.Es(l.Cuenta) || !CuentasExistencias.EsVariacion(l.CuentaVariacion));
        if (mala is not null)
        {
            return Resultado.Fallo<(RegularizacionExistencias, Asiento)>(Error.Validacion("existencias.cuenta_no_valida",
                $"No se pueden regularizar existencias en la cuenta {mala.Cuenta} contra la {mala.CuentaVariacion}: han de ser del grupo 3 y de las 61 o 71."));
        }

        if (lineas.FirstOrDefault(l => l.Final < 0m) is { } negativa)
        {
            return Resultado.Fallo<(RegularizacionExistencias, Asiento)>(Error.Validacion("existencias.final_negativo",
                $"Las existencias finales de la cuenta {negativa.Cuenta} no pueden ser negativas."));
        }

        var conImporte = lineas.Where(l => l.Inicial != 0m || l.Final != 0m).ToList();
        if (conImporte.Count == 0)
        {
            return Resultado.Fallo<(RegularizacionExistencias, Asiento)>(SinExistencias(fecha));
        }

        var apuntes = conImporte.SelectMany(l => Baja(l)).Concat(conImporte.SelectMany(l => Alta(l))).ToList();
        var asiento = Asiento.Crear(empresaId, fecha.Year, numeroAsiento, fecha, $"Regularización de existencias a {fecha:dd/MM/yyyy}", Origen, apuntes, reloj);
        return asiento.EsFallo
            ? Resultado.Fallo<(RegularizacionExistencias, Asiento)>(asiento.Error)
            : Resultado.Ok((new RegularizacionExistencias(Guid.NewGuid(), empresaId, fecha, metodo, asiento.Valor, conImporte, articulos, reloj.AhoraUtc), asiento.Valor));
    }

    public static Error SinExistencias(DateOnly fecha) => Error.Validacion("existencias.sin_existencias",
        $"No hay existencias que regularizar a {fecha:dd/MM/yyyy}: ni en el almacén ni en las cuentas del grupo 3.");

    /// <summary>La anula con su contrasiento, a su misma fecha.</summary>
    public void Anular(Asiento contrasiento)
    {
        ArgumentNullException.ThrowIfNull(contrasiento);
        Estado = EstadoRegularizacion.Anulada;
        AnulacionId = contrasiento.Id;
        AnulacionNumero = contrasiento.Numero;
    }

    private static IEnumerable<LineaAsiento> Baja(LineaRegularizacion l) => Mover(l.CuentaVariacion, l.Cuenta, l.Inicial, "Existencias iniciales");

    private static IEnumerable<LineaAsiento> Alta(LineaRegularizacion l) => Mover(l.Cuenta, l.CuentaVariacion, l.Final, "Existencias finales");

    private static IEnumerable<LineaAsiento> Mover(string debe, string haber, decimal importe, string concepto)
    {
        if (importe == 0m)
        {
            return [];
        }

        var (d, h) = importe > 0m ? (debe, haber) : (haber, debe);
        return [new LineaAsiento(d, Math.Abs(importe), 0m, concepto), new LineaAsiento(h, 0m, Math.Abs(importe), concepto)];
    }
}
