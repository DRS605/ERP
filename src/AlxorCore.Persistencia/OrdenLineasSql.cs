namespace AlxorCore.Persistencia;

/// <summary>
/// Relleno, en las migraciones, del puesto de las líneas de los documentos que ya existían cuando se empezó a guardar.
/// El orden en que se escribieron no quedó registrado en ningún sitio: se fija uno, el mismo para siempre, en lugar de
/// que cambie al releer el documento.
/// </summary>
public static class OrdenLineasSql
{
    /// <summary>Numera 1, 2, 3… dentro de cada documento las líneas que no tienen puesto (<c>orden = 0</c>).</summary>
    /// <param name="tabla">Tabla de líneas, con su esquema.</param>
    /// <param name="documento">Columna que apunta a la cabecera.</param>
    /// <param name="criterio">Expresión por la que ir antes que por el identificador, si hay una que diga algo (alias <c>l</c>).</param>
    /// <param name="union">Unión que necesita el criterio (p. ej. con la línea del pedido del que viene la del albarán).</param>
    public static string Numerar(string tabla, string documento, string? criterio = null, string? union = null) => $"""
        UPDATE {tabla} destino
        SET orden = numeradas.puesto
        FROM (SELECT l.id, row_number() OVER (PARTITION BY l.{documento} ORDER BY {(criterio is null ? "" : criterio + ", ")}l.id) AS puesto
              FROM {tabla} l {union}
              WHERE l.orden = 0) numeradas
        WHERE destino.id = numeradas.id;
        """;
}
