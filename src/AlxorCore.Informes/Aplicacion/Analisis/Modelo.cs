using System.Globalization;
using AlxorCore.Nucleo.Comun;

namespace AlxorCore.Informes.Aplicacion.Analisis;

/// <summary>Cómo se escribe un dato del análisis en pantalla, en papel y en Excel.</summary>
public enum FormatoDato
{
    Texto,
    Fecha,

    /// <summary>Un recuento, sin decimales.</summary>
    Entero,

    /// <summary>Unidades, kilos, bultos o días: con los decimales que tenga, hasta tres.</summary>
    Cantidad,

    /// <summary>Euros, con dos decimales.</summary>
    Importe,

    /// <summary>Euros por unidad, con cuatro decimales como mucho.</summary>
    Precio,

    Porcentaje,
}

/// <summary>El maestro del que salen el código y el nombre de una dimensión que agrupa por su identificador.</summary>
/// <param name="Clave">La columna que es la clave de la dimensión: el identificador o, si los documentos solo guardan su código, el código.</param>
public sealed record MaestroDimension(string Tabla, string? Codigo = "codigo", string Nombre = "nombre", string Clave = "id");

/// <summary>
/// Un eje de análisis: cliente, artículo, mes… <see cref="Sql"/> da su clave en cada registro y siempre es fijo: nunca viene de quien consulta.
/// </summary>
/// <param name="Grupo">Bajo qué título sale en el diseñador.</param>
/// <param name="EnOrden">Se ordena por su valor y no por importe: una fecha, un número de documento…</param>
/// <param name="Maestro">Si la clave es el identificador de un maestro, cuál. Lo que no esté en él se escribe tal cual.</param>
/// <param name="Escribir">De la clave a lo que se lee: «2026-03» → «Marzo 2026». Null = la propia clave.</param>
public sealed record DimensionAnalisis(string Clave, string Nombre, string Grupo, string Sql, bool EnOrden = false, MaestroDimension? Maestro = null, Func<string, string>? Escribir = null)
{
    /// <summary>De las que salen de la fecha elegida para el periodo.</summary>
    public bool EsFecha { get; init; }

    /// <summary>La clave, como texto. Vacía es lo mismo que no tenerla.</summary>
    internal string Expresion => $"nullif(({Sql})::text, '')";

    /// <summary>Lo que se lee cuando un registro no la tiene: «Sin comercial».</summary>
    public string SinValor => "Sin " + (char.IsUpper(Nombre[1]) ? Nombre : char.ToLowerInvariant(Nombre[0]) + Nombre[1..]);
}

/// <summary>Una cifra: ventas, margen, kilos… <see cref="Sql"/> es la expresión de agregación, siempre fija.</summary>
/// <param name="Aditiva">Se puede sumar. Un porcentaje, un precio medio o un número de clientes se vuelven a calcular en cada subtotal.</param>
/// <param name="Grupo">Bajo qué título sale en el diseñador.</param>
public sealed record MedidaAnalisis(string Clave, string Nombre, string Sql, FormatoDato Formato = FormatoDato.Importe, bool Aditiva = true, string Grupo = "Importes")
{
    /// <summary>Sin registros vale cero: una suma o un recuento. De un precio medio o un porcentaje no hay dato.</summary>
    public bool CeroSinDatos => Aditiva || Formato == FormatoDato.Entero;
}

/// <summary>Una columna de los registros que forman una cifra.</summary>
public sealed record ColumnaRegistro(string Nombre, string Sql, FormatoDato Formato = FormatoDato.Texto, bool Suma = false);

/// <summary>Una fecha por la que se puede acotar el periodo.</summary>
/// <param name="Prevista">Puede ser posterior a hoy: una entrega, un vencimiento. En las demás, el año en curso acaba hoy.</param>
public sealed record FechaAnalisis(string Clave, string Nombre, string Sql, bool Prevista = false);

/// <summary>
/// Un origen de datos: de dónde salen los registros, las fechas que acotan el periodo y las dimensiones, medidas y registros que ofrece. Las
/// expresiones usan dos parámetros que siempre van: <c>@empresa</c> y <c>@hoy</c>.
/// </summary>
/// <param name="Area">El área del menú a la que pertenece.</param>
/// <param name="Documento">La ruta de la ficha del documento, delante de su identificador: «facturas».</param>
/// <param name="DocumentoSql">El identificador del documento de cada registro.</param>
public sealed record DatosAnalisis(
    string Clave,
    string Nombre,
    string Area,
    string Desde,
    IReadOnlyList<FechaAnalisis> Fechas,
    IReadOnlyList<DimensionAnalisis> Propias,
    IReadOnlyList<MedidaAnalisis> Medidas,
    IReadOnlyList<ColumnaRegistro> Registro,
    string Documento,
    string DocumentoSql)
{
    public FechaAnalisis? BuscarFecha(string? clave) => string.IsNullOrWhiteSpace(clave) ? Fechas[0] : Fechas.FirstOrDefault(f => f.Clave == clave);

    public MedidaAnalisis? BuscarMedida(string? clave) => Medidas.FirstOrDefault(m => m.Clave == clave);

    /// <summary>Las propias y las que salen de esa fecha.</summary>
    public IReadOnlyList<DimensionAnalisis> Dimensiones(string fechaSql) => [.. DimensionesDeFecha.De(fechaSql), .. Propias];
}

/// <summary>Año, trimestre, mes, semana y día: las tienen todos los orígenes de datos.</summary>
public static class DimensionesDeFecha
{
    private const string Grupo = "Fecha";

    private static readonly string[] Meses = ["Enero", "Febrero", "Marzo", "Abril", "Mayo", "Junio", "Julio", "Agosto", "Septiembre", "Octubre", "Noviembre", "Diciembre"];
    private static readonly string[] Dias = ["Lunes", "Martes", "Miércoles", "Jueves", "Viernes", "Sábado", "Domingo"];

    public static IReadOnlyList<DimensionAnalisis> De(string sql) =>
    [
        Una("anio", "Año", $"to_char({sql}, 'YYYY')"),
        Una("trimestre", "Trimestre", $"to_char({sql}, 'YYYY-Q')", c => $"{c[5..]}T de {c[..4]}"),
        Una("mes", "Mes", $"to_char({sql}, 'YYYY-MM')", c => $"{Meses[Entero(c[5..]) - 1]} {c[..4]}"),
        Una("mes_del_anio", "Mes del año", $"to_char({sql}, 'MM')", c => Meses[Entero(c) - 1]),
        Una("semana", "Semana", $"to_char({sql}, 'IYYY-IW')", c => $"Semana {Entero(c[5..])} de {c[..4]}"),
        Una("dia", "Día", $"to_char({sql}, 'YYYY-MM-DD')", c => $"{c[8..]}/{c[5..7]}/{c[..4]}"),
        Una("dia_de_la_semana", "Día de la semana", $"to_char({sql}, 'ID')", c => Dias[Entero(c) - 1]),
    ];

    /// <summary>Las claves de todos los periodos entre dos fechas, tengan registros o no. Null si no es de las que forman una serie o son demasiados.</summary>
    internal static IReadOnlyList<string>? Serie(string clave, DateOnly desde, DateOnly hasta)
    {
        var (primero, siguiente, escribir) = clave switch
        {
            "anio" => (new DateOnly(desde.Year, 1, 1), (Func<DateOnly, DateOnly>)(d => d.AddYears(1)), (Func<DateOnly, string>)(d => d.ToString("yyyy", CultureInfo.InvariantCulture))),
            "trimestre" => (new DateOnly(desde.Year, (((desde.Month - 1) / 3) * 3) + 1, 1), d => d.AddMonths(3), d => $"{d.ToString("yyyy", CultureInfo.InvariantCulture)}-{((d.Month - 1) / 3) + 1}"),
            "mes" => (new DateOnly(desde.Year, desde.Month, 1), d => d.AddMonths(1), d => d.ToString("yyyy-MM", CultureInfo.InvariantCulture)),
            "dia" => (desde, d => d.AddDays(1), d => d.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)),
            _ => (desde, null!, null!),
        };
        if (siguiente is null)
        {
            return null;
        }

        var claves = new List<string>();
        for (var d = primero; d <= hasta; d = siguiente(d))
        {
            if (claves.Count == ConstructorSql.MaximoColumnas)
            {
                return null;
            }

            claves.Add(escribir(d));
        }

        return claves;
    }

    private static DimensionAnalisis Una(string clave, string nombre, string sql, Func<string, string>? escribir = null) =>
        new(clave, nombre, Grupo, sql, EnOrden: true, Escribir: escribir is null ? null : c => Legible(c, escribir)) { EsFecha = true };

    // Una clave que no salga de la base de datos (de un informe guardado a mano, por ejemplo) se deja como está.
    private static string Legible(string clave, Func<string, string> escribir)
    {
        try
        {
            return escribir(clave);
        }
        catch (Exception e) when (e is ArgumentOutOfRangeException or IndexOutOfRangeException or FormatException)
        {
            return clave;
        }
    }

    private static int Entero(string s) => int.Parse(s, CultureInfo.InvariantCulture);
}

/// <summary>Cómo se escriben los datos del análisis en los impresos.</summary>
internal static class EscribirDato
{
    public static string De(decimal? valor, FormatoDato formato) => valor is not { } v ? "" : formato switch
    {
        FormatoDato.Entero or FormatoDato.Cantidad => v.EnEspanol(),
        FormatoDato.Precio => Redondeo.FormatearPrecio(Redondeo.Precio(v)),
        FormatoDato.Porcentaje => Redondeo.Formatear(v) + " %",
        _ => Redondeo.Formatear(v),
    };
}
