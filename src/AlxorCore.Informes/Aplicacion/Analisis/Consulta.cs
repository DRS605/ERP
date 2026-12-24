namespace AlxorCore.Informes.Aplicacion.Analisis;

/// <summary>Cómo se compara una dimensión con los valores de un filtro.</summary>
public enum OperadorFiltro
{
    /// <summary>Es alguno de los valores. Uno vacío = los registros que no la tienen.</summary>
    Igual = 1,

    Distinto = 2,

    /// <summary>Su código o su nombre contiene alguno de los textos.</summary>
    Contiene = 3,

    ConValor = 4,

    SinValor = 5,

    Desde = 6,

    Hasta = 7,
}

/// <summary>Qué resultados de una medida se quedan.</summary>
public enum OperadorCondicion
{
    MayorQue = 1,

    MenorQue = 2,

    /// <summary>Entre los dos, incluidos.</summary>
    Entre = 3,
}

/// <summary>Con qué periodo se compara.</summary>
public enum Comparacion
{
    Ninguna = 0,

    /// <summary>Las mismas fechas del año anterior.</summary>
    AnioAnterior = 1,

    /// <summary>Los mismos días, justo antes. Si son meses enteros, los meses de antes.</summary>
    PeriodoAnterior = 2,
}

/// <summary>Por cuál de los valores de la medida se ordena cuando se compara con otro periodo.</summary>
public enum OrdenSobre
{
    Actual = 1,

    Anterior = 2,

    /// <summary>Lo que ha subido o bajado.</summary>
    Diferencia = 3,
}

public sealed record FiltroAnalisis(string Dimension, OperadorFiltro Operador = OperadorFiltro.Igual, IReadOnlyList<string>? Valores = null);

/// <summary>Una condición sobre el resultado: los clientes con más de 10.000 € de ventas, los artículos con un margen menor del 15 %…</summary>
public sealed record CondicionAnalisis(string Medida, OperadorCondicion Operador, decimal Valor, decimal? Hasta = null);

/// <summary>
/// Lo que se quiere ver: por qué dimensiones se agrupa (con subtotales de cada una), las medidas, los filtros, el periodo, con qué se compara y
/// cómo se ordena.
/// </summary>
/// <param name="Fecha">Cuál de las fechas del origen de datos acota el periodo. Null = la primera.</param>
/// <param name="Columna">Una dimensión más, en columnas.</param>
/// <param name="Orden">Una medida o una de las dimensiones de las filas. Null = la primera medida, o el orden propio de la dimensión si lo tiene.</param>
/// <param name="Limite">Solo los primeros grupos; los demás, sumados en una fila.</param>
/// <param name="Participacion">Qué parte del total es cada fila, en la medida por la que se ordena.</param>
/// <param name="Abc">El acumulado de cada grupo y su clase: A hasta el 80 %, B hasta el 95 % y C el resto.</param>
public sealed record ConsultaAnalisis(
    string Datos,
    IReadOnlyList<string>? Filas = null,
    IReadOnlyList<string>? Medidas = null,
    string? Columna = null,
    string? Fecha = null,
    DateOnly? Desde = null,
    DateOnly? Hasta = null,
    Comparacion Comparar = Comparacion.Ninguna,
    IReadOnlyList<FiltroAnalisis>? Filtros = null,
    IReadOnlyList<CondicionAnalisis>? Condiciones = null,
    string? Orden = null,
    bool Ascendente = false,
    OrdenSobre OrdenSobre = OrdenSobre.Actual,
    int? Limite = null,
    bool Participacion = false,
    bool Abc = false);

/// <summary>Una columna del resultado.</summary>
public sealed record ColumnaAnalisis(string Clave, string Nombre, FormatoDato Formato, bool Aditiva = true)
{
    /// <summary>Sin registros vale cero: una suma o un recuento.</summary>
    internal bool CeroSinDatos => Aditiva || Formato == FormatoDato.Entero;
}

/// <summary>Una dimensión del resultado, o del diseñador.</summary>
/// <param name="ConCodigo">Sus valores tienen código además de nombre.</param>
/// <param name="ConTexto">Se puede filtrar por un trozo de su nombre. Las demás, eligiendo sus valores.</param>
public sealed record DimensionResultado(string Clave, string Nombre, string Grupo, bool EsFecha = false, bool ConCodigo = false, bool ConTexto = false);

/// <summary>El valor de una dimensión: la clave con la que se filtra, y su código y su nombre para leerlo.</summary>
/// <param name="Clave">Null = los registros que no la tienen.</param>
public sealed record ValorAnalisis(string? Clave, string? Codigo, string Nombre);

/// <summary>
/// Una fila del resultado. Vienen en el orden en el que se leen: cada grupo y, detrás, lo que lleva dentro.
/// </summary>
/// <param name="Nivel">Cero, el total; uno, los grupos de la primera dimensión; dos, los de la segunda dentro de cada uno…</param>
/// <param name="Valor">El de la dimensión de su nivel.</param>
/// <param name="Medidas">En el orden pedido. Con una dimensión en columnas, las de toda la fila.</param>
/// <param name="Anteriores">Las del periodo con el que se compara.</param>
/// <param name="Celdas">Con una dimensión en columnas, las medidas de cada una.</param>
/// <param name="Participacion">El tanto por ciento del total.</param>
/// <param name="Acumulado">Con el análisis ABC, el tanto por ciento que suman este grupo y los anteriores.</param>
/// <param name="EsResto">La suma de los grupos que no caben en el límite.</param>
public sealed record FilaAnalisis(int Nivel, ValorAnalisis Valor, IReadOnlyList<decimal?> Medidas, IReadOnlyList<decimal?>? Anteriores = null, IReadOnlyList<IReadOnlyList<decimal?>>? Celdas = null,
    decimal? Participacion = null, decimal? Acumulado = null, string? Clase = null, bool EsResto = false);

/// <summary>Un filtro escrito para leerlo: «Comercial», «Laura Gil, Juan Pérez».</summary>
public sealed record FiltroEscrito(string Dimension, string Nombre, OperadorFiltro Operador, IReadOnlyList<ValorAnalisis> Valores);

/// <param name="Titulo">«Ventas por cliente y mes».</param>
/// <param name="Fecha">La fecha que acota el periodo.</param>
/// <param name="Grupos">Cuántos hay de la primera dimensión, salgan todos o no.</param>
/// <param name="Incompleto">Hay más filas de las que se devuelven: los totales son los de todo.</param>
public sealed record ResultadoAnalisis(
    string Datos,
    string Titulo,
    ColumnaAnalisis Fecha,
    DateOnly? Desde,
    DateOnly? Hasta,
    DateOnly? DesdeAnterior,
    DateOnly? HastaAnterior,
    IReadOnlyList<DimensionResultado> Dimensiones,
    IReadOnlyList<ColumnaAnalisis> Medidas,
    DimensionResultado? Columna,
    IReadOnlyList<ValorAnalisis> Columnas,
    IReadOnlyList<FilaAnalisis> Filas,
    IReadOnlyList<FiltroEscrito> Filtros,
    int Grupos,
    bool Incompleto);

/// <summary>Los registros que forman una cifra.</summary>
/// <param name="Documento">La ruta de la ficha del documento.</param>
/// <param name="Totales">La suma de las columnas que se suman, de todos los registros aunque no se devuelvan. Null en las demás.</param>
public sealed record RegistrosAnalisis(IReadOnlyList<ColumnaAnalisis> Columnas, IReadOnlyList<RegistroAnalisis> Filas, IReadOnlyList<decimal?> Totales, string Documento, int Registros);

/// <param name="Celdas">Textos, números o fechas, en el orden de las columnas.</param>
public sealed record RegistroAnalisis(string? DocumentoId, IReadOnlyList<object?> Celdas);

/// <summary>Un origen de datos, para el diseñador de informes.</summary>
public sealed record DatosAnalisisDto(string Clave, string Nombre, string Area, IReadOnlyList<FechaDto> Fechas, IReadOnlyList<DimensionResultado> Dimensiones, IReadOnlyList<MedidaDto> Medidas);

/// <param name="Prevista">Puede ser posterior a hoy.</param>
public sealed record FechaDto(string Clave, string Nombre, bool Prevista);

public sealed record MedidaDto(string Clave, string Nombre, string Grupo, FormatoDato Formato, bool Aditiva);

/// <summary>Un valor de una dimensión, para elegirlo en un filtro.</summary>
public sealed record ValorDeFiltro(ValorAnalisis Valor, int Registros);
