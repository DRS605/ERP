using System.Globalization;
using System.Text;
using AlxorCore.Nucleo.Resultados;

namespace AlxorCore.Informes.Aplicacion.Analisis;

/// <summary>Una sentencia con sus parámetros: lo que escribe quien consulta va siempre en ellos, nunca en el texto.</summary>
public sealed record SentenciaSql(string Texto, IReadOnlyList<KeyValuePair<string, object>> Parametros);

/// <summary>De quién son los datos y qué día es: van en todas las consultas.</summary>
public sealed record AlcanceAnalisis(Guid EmpresaId, DateOnly Hoy);

/// <summary>
/// Escribe el SQL de una consulta: las dimensiones y las medidas del origen de datos, con <c>GROUPING SETS</c> para tener a la vez el detalle, los
/// subtotales y el total.
/// </summary>
internal static class ConstructorSql
{
    public const int MaximoDimensiones = 4;
    public const int MaximoMedidas = 12;
    public const int MaximoColumnas = 60;
    public const int MaximoFilas = 20_000;
    public const int MaximoValores = 500;
    public const int MaximoLimite = 1_000;

    /// <summary>Una consulta comprobada contra su origen de datos.</summary>
    /// <param name="Dimensiones">Todas las que tiene, con la fecha que se use para las de fecha.</param>
    internal sealed record Plan(DatosAnalisis Datos, FechaAnalisis Fecha, IReadOnlyList<DimensionAnalisis> Dimensiones, IReadOnlyList<DimensionAnalisis> Filas, DimensionAnalisis? Columna, IReadOnlyList<MedidaAnalisis> Medidas)
    {
        public DimensionAnalisis Dimension(string clave) => Dimensiones.First(d => d.Clave == clave);

        /// <summary>La misma consulta con las dimensiones de fecha calculadas sobre otra: las del periodo con el que se compara caen en las de este.</summary>
        public Plan ConFecha(string sql)
        {
            var dimensiones = Datos.Dimensiones(sql);
            return this with { Dimensiones = dimensiones, Filas = Filas.Select(f => dimensiones.First(d => d.Clave == f.Clave)).ToList(), Columna = null };
        }
    }

    internal sealed record Periodo(DateOnly? Desde, DateOnly? Hasta);

    internal static Resultado<Plan> Validar(ConsultaAnalisis consulta, DatosAnalisis datos)
    {
        if (datos.BuscarFecha(consulta.Fecha) is not { } fecha)
        {
            return Fallo("fecha", $"La fecha «{consulta.Fecha}» no existe en {datos.Nombre}.");
        }

        var dimensiones = datos.Dimensiones(fecha.Sql);
        var filas = new List<DimensionAnalisis>();
        foreach (var clave in (consulta.Filas ?? []).Distinct())
        {
            if (dimensiones.FirstOrDefault(d => d.Clave == clave) is not { } dimension)
            {
                return Fallo("dimension", $"La dimensión «{clave}» no existe en {datos.Nombre}.");
            }

            filas.Add(dimension);
        }

        if (filas.Count > MaximoDimensiones)
        {
            return Fallo("dimensiones", $"Se puede agrupar por {MaximoDimensiones} dimensiones como máximo.");
        }

        DimensionAnalisis? columna = null;
        if (!string.IsNullOrWhiteSpace(consulta.Columna))
        {
            columna = dimensiones.FirstOrDefault(d => d.Clave == consulta.Columna);
            if (columna is null)
            {
                return Fallo("dimension", $"La dimensión «{consulta.Columna}» no existe en {datos.Nombre}.");
            }

            if (filas.Contains(columna))
            {
                return Fallo("columna", $"{columna.Nombre} ya está en las filas. Las columnas necesitan otra dimensión.");
            }
        }

        var medidas = new List<MedidaAnalisis>();
        foreach (var clave in (consulta.Medidas is { Count: > 0 } m ? m : [datos.Medidas[0].Clave]).Distinct())
        {
            if (datos.BuscarMedida(clave) is not { } medida)
            {
                return Fallo("medida", $"La medida «{clave}» no existe en {datos.Nombre}.");
            }

            medidas.Add(medida);
        }

        if (medidas.Count > MaximoMedidas)
        {
            return Fallo("medidas", $"Se pueden pedir {MaximoMedidas} medidas como máximo.");
        }

        if (ValidarFiltros(consulta.Filtros, dimensiones, datos) is { } filtro)
        {
            return Resultado.Fallo<Plan>(filtro);
        }

        foreach (var condicion in consulta.Condiciones ?? [])
        {
            if (datos.BuscarMedida(condicion.Medida) is null || !Enum.IsDefined(condicion.Operador) || (condicion.Operador == OperadorCondicion.Entre && condicion.Hasta is null))
            {
                return Fallo("condicion", $"La condición sobre «{condicion.Medida}» no es válida.");
            }
        }

        if (consulta is { Desde: { } desde, Hasta: { } hasta } && desde > hasta)
        {
            return Fallo("periodo", "La fecha inicial es posterior a la final.");
        }

        if (consulta.Comparar != Comparacion.Ninguna && (consulta.Desde is null || consulta.Hasta is null))
        {
            return Fallo("comparar", "Indica las fechas del periodo para compararlo con otro.");
        }

        if (consulta.Limite is < 1 or > MaximoLimite)
        {
            return Fallo("limite", $"El límite va de 1 a {MaximoLimite}.");
        }

        if (!string.IsNullOrWhiteSpace(consulta.Orden) && medidas.TrueForAll(x => x.Clave != consulta.Orden) && filas.TrueForAll(x => x.Clave != consulta.Orden))
        {
            return Fallo("orden", $"El informe no tiene «{consulta.Orden}» para ordenar por ello.");
        }

        return Resultado.Ok(new Plan(datos, fecha, dimensiones, filas, columna, medidas));
    }

    private static Error? ValidarFiltros(IReadOnlyList<FiltroAnalisis>? filtros, IReadOnlyList<DimensionAnalisis> dimensiones, DatosAnalisis datos)
    {
        foreach (var filtro in filtros ?? [])
        {
            if (dimensiones.FirstOrDefault(d => d.Clave == filtro.Dimension) is not { } dimension || !Enum.IsDefined(filtro.Operador))
            {
                return Error.Validacion("analisis.filtro", $"No se puede filtrar por «{filtro.Dimension}» en {datos.Nombre}.");
            }

            if (filtro.Operador is not (OperadorFiltro.ConValor or OperadorFiltro.SinValor) && filtro.Valores is not { Count: > 0 and <= MaximoValores })
            {
                return Error.Validacion("analisis.filtro", $"El filtro de {char.ToLowerInvariant(dimension.Nombre[0]) + dimension.Nombre[1..]} necesita entre 1 y {MaximoValores} valores.");
            }

            if (filtro.Operador == OperadorFiltro.Contiene && dimension.Escribir is not null)
            {
                return Error.Validacion("analisis.filtro", $"«{dimension.Nombre}» se filtra eligiendo sus valores.");
            }
        }

        return null;
    }

    private static Resultado<Plan> Fallo(string codigo, string mensaje) => Resultado.Fallo<Plan>(Error.Validacion($"analisis.{codigo}", mensaje));

    /// <summary>
    /// Las filas agrupadas: <c>d0…</c> las claves de las dimensiones, <c>c</c> la de la columna, <c>m0…</c> las medidas y <c>g</c>, qué dimensiones
    /// están sumadas en cada fila. Primero el total y los subtotales: si hay demasiadas filas, los que faltan son del detalle.
    /// </summary>
    /// <param name="actual">Al compararlo con otro periodo, la consulta del que se mira: sus condiciones deciden los grupos de los dos.</param>
    internal static SentenciaSql Agrupado(Plan plan, Periodo periodo, ConsultaAnalisis consulta, AlcanceAnalisis alcance, Plan? actual = null)
    {
        var p = Comunes(alcance);
        var grupos = plan.Filas.Select(f => f.Expresion).ToList();
        var columna = plan.Columna?.Expresion;
        var todas = columna is null ? grupos : [.. grupos, columna];

        // (a, b), (a) y (): cada nivel, el de encima y el total. Con una dimensión en columnas, cada uno con ella y sin ella.
        var niveles = Enumerable.Range(0, grupos.Count + 1).Select(grupos.Take).Select(n => n.ToList()).ToList();
        var conjuntos = columna is null ? niveles : niveles.SelectMany(n => new[] { [.. n, columna], n }).ToList();
        string[] campos =
        [
            .. grupos.Select((g, i) => $"{g} AS d{i}"),
            .. columna is null ? Array.Empty<string>() : [$"{columna} AS c"],
            .. plan.Medidas.Select((m, i) => $"({m.Sql})::numeric AS m{i}"),
            todas.Count == 0 ? "0 AS g" : $"GROUPING({string.Join(", ", todas)}) AS g",
        ];

        var donde = Donde(plan, periodo, consulta.Filtros, p)
            + Condiciones(plan, actual ?? plan, actual is null ? periodo : new Periodo(consulta.Desde, consulta.Hasta), consulta, p);
        var sql = $"""
            SELECT {string.Join(", ", campos)}
            FROM {plan.Datos.Desde}
            WHERE {donde}{(todas.Count == 0 ? "" : $"\nGROUP BY GROUPING SETS ({string.Join(", ", conjuntos.Select(c => $"({string.Join(", ", c)})"))})")}
            ORDER BY g DESC
            LIMIT {MaximoFilas + 1}
            """;
        return new SentenciaSql(sql, p);
    }

    /// <summary>
    /// Se quedan los registros de los grupos que cumplen las condiciones, y así los subtotales y el total son los de lo que se ve.
    /// </summary>
    private static string Condiciones(Plan plan, Plan actual, Periodo periodo, ConsultaAnalisis consulta, List<KeyValuePair<string, object>> p)
    {
        if (consulta.Condiciones is not { Count: > 0 } condiciones || plan.Filas.Count == 0)
        {
            return "";
        }

        var tienen = condiciones.Select(c =>
        {
            var medida = $"({plan.Datos.BuscarMedida(c.Medida)!.Sql})";
            return c.Operador switch
            {
                OperadorCondicion.MayorQue => $"{medida} > {Param(p, c.Valor)}",
                OperadorCondicion.MenorQue => $"{medida} < {Param(p, c.Valor)}",
                _ => $"{medida} BETWEEN {Param(p, c.Valor)} AND {Param(p, c.Hasta!.Value)}",
            };
        }).ToList();
        var claves = Claves(actual);
        return $" AND ({Claves(plan)}) IN (SELECT {claves} FROM {plan.Datos.Desde} WHERE {Donde(actual, periodo, consulta.Filtros, p)} GROUP BY {claves} HAVING {string.Join(" AND ", tienen)})";
    }

    private static string Claves(Plan plan) => string.Join(", ", plan.Filas.Select(f => $"coalesce({f.Expresion}, '')"));

    /// <summary>El periodo y los filtros.</summary>
    internal static string Donde(Plan plan, Periodo periodo, IReadOnlyList<FiltroAnalisis>? filtros, List<KeyValuePair<string, object>> p)
    {
        var donde = new List<string>();
        if (periodo.Desde is { } desde)
        {
            donde.Add($"{plan.Fecha.Sql} >= {Param(p, desde)}");
        }

        if (periodo.Hasta is { } hasta)
        {
            donde.Add($"{plan.Fecha.Sql} <= {Param(p, hasta)}");
        }

        donde.AddRange((filtros ?? []).Select(f => Filtro(plan.Dimension(f.Dimension), f, p)));
        return donde.Count == 0 ? "true" : string.Join(" AND ", donde);
    }

    private static string Filtro(DimensionAnalisis dimension, FiltroAnalisis filtro, List<KeyValuePair<string, object>> p)
    {
        var clave = $"coalesce({dimension.Expresion}, '')";
        var valores = (filtro.Valores ?? []).Select(v => v ?? "").ToArray();
        return filtro.Operador switch
        {
            OperadorFiltro.Igual => $"{clave} = ANY({Param(p, valores)})",
            OperadorFiltro.Distinto => $"NOT {clave} = ANY({Param(p, valores)})",
            OperadorFiltro.Contiene => $"({string.Join(" OR ", valores.Where(v => v.Trim().Length > 0).Select(v => Contiene(dimension, v, p)).DefaultIfEmpty("true"))})",
            OperadorFiltro.ConValor => $"{clave} <> ''",
            OperadorFiltro.SinValor => $"{clave} = ''",
            OperadorFiltro.Desde => $"{clave} >= {Param(p, valores[0])}",
            _ => $"({clave} <> '' AND {clave} <= {Param(p, valores[0])})",
        };
    }

    /// <summary>El código o el nombre contiene ese texto. Los de un maestro se buscan en él.</summary>
    private static string Contiene(DimensionAnalisis dimension, string texto, List<KeyValuePair<string, object>> p)
    {
        var busca = Param(p, "%" + Escapar(texto.Trim()) + "%");
        var propio = $"{dimension.Expresion} ILIKE {busca}";
        if (dimension.Maestro is not { } m)
        {
            return propio;
        }

        var codigo = m.Codigo is null ? "" : $" OR mae.{m.Codigo} ILIKE {busca}";
        return $"({propio} OR {dimension.Expresion} IN (SELECT mae.{m.Clave}::text FROM {m.Tabla} mae WHERE mae.{m.Nombre} ILIKE {busca}{codigo}))";
    }

    /// <summary>Los valores que tiene una dimensión en el periodo: primero los que más se repiten, o en su orden.</summary>
    internal static SentenciaSql Valores(Plan plan, DimensionAnalisis dimension, string? texto, Periodo periodo, AlcanceAnalisis alcance, int limite)
    {
        var p = Comunes(alcance);
        var donde = Donde(plan, periodo, null, p) + (string.IsNullOrWhiteSpace(texto) ? "" : " AND " + Contiene(dimension, texto, p));
        return new SentenciaSql(
            $"SELECT {dimension.Expresion} AS v, count(*) AS n FROM {plan.Datos.Desde} WHERE {donde} GROUP BY 1 ORDER BY {(dimension.EnOrden ? "v" : "n DESC, v")} LIMIT {limite.ToString(CultureInfo.InvariantCulture)}", p);
    }

    /// <summary>Los códigos y los nombres de unos registros de un maestro.</summary>
    internal static SentenciaSql Nombres(MaestroDimension maestro, IReadOnlyList<string> claves) => new(
        $"SELECT {maestro.Clave}::text, {(maestro.Codigo is null ? "NULL::text" : $"{maestro.Codigo}::text")}, {maestro.Nombre} FROM {maestro.Tabla} WHERE {maestro.Clave}::text = ANY(@claves)",
        [new("claves", claves.ToArray())]);

    /// <summary>Los registros de una cifra, del más reciente al más antiguo: el documento, cuántos hay, las sumas de todos y sus columnas.</summary>
    internal static SentenciaSql Registros(Plan plan, Periodo periodo, ConsultaAnalisis consulta, AlcanceAnalisis alcance, int limite)
    {
        var p = Comunes(alcance);
        var campos = new StringBuilder($"({plan.Datos.DocumentoSql})::text AS documento, count(*) OVER () AS registros");
        for (var i = 0; i < plan.Datos.Registro.Count; i++)
        {
            var c = plan.Datos.Registro[i];
            campos.Append(CultureInfo.InvariantCulture, $", {(c.Suma ? $"sum({c.Sql}) OVER ()" : "NULL::numeric")} AS s{i}, {c.Sql} AS x{i}");
        }

        return new SentenciaSql(
            $"SELECT {campos} FROM {plan.Datos.Desde} WHERE {Donde(plan, periodo, consulta.Filtros, p)}{Condiciones(plan, plan, periodo, consulta, p)} ORDER BY {plan.Fecha.Sql} DESC NULLS LAST, 1 LIMIT {limite.ToString(CultureInfo.InvariantCulture)}", p);
    }

    private static List<KeyValuePair<string, object>> Comunes(AlcanceAnalisis alcance) => [new("empresa", alcance.EmpresaId), new("hoy", alcance.Hoy)];

    private static string Param(List<KeyValuePair<string, object>> p, object valor)
    {
        var nombre = "p" + p.Count.ToString(CultureInfo.InvariantCulture);
        p.Add(new(nombre, valor));
        return "@" + nombre;
    }

    private static string Escapar(string v) => v.Replace("\\", "\\\\", StringComparison.Ordinal).Replace("%", "\\%", StringComparison.Ordinal).Replace("_", "\\_", StringComparison.Ordinal);
}
