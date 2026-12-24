using System.Globalization;
using AlxorCore.Nucleo.Comun;
using AlxorCore.Nucleo.Resultados;
using AlxorCore.Nucleo.Tiempo;
using static AlxorCore.Informes.Aplicacion.Analisis.ConstructorSql;

namespace AlxorCore.Informes.Aplicacion.Analisis;

/// <summary>Ejecuta una sentencia de solo lectura, con la seguridad por filas de la empresa de la petición.</summary>
public interface IEjecutorAnalisis
{
    /// <returns>Error si tarda demasiado.</returns>
    Task<Resultado<IReadOnlyList<object?[]>>> EjecutarAsync(SentenciaSql sentencia, CancellationToken ct = default);
}

/// <summary>
/// Análisis con las dimensiones y las medidas que se elijan: comprueba la consulta, la ejecuta, la compara con otro periodo y ordena sus filas con
/// los subtotales, las columnas, los primeros grupos y su clase ABC.
/// </summary>
public sealed class MotorAnalisis
{
    private const decimal LimiteA = 80m;
    private const decimal LimiteB = 95m;

    private readonly IEjecutorAnalisis _ejecutor;
    private readonly IReloj _reloj;

    public MotorAnalisis(IEjecutorAnalisis ejecutor, IReloj reloj)
    {
        _ejecutor = ejecutor;
        _reloj = reloj;
    }

    /// <summary>Lo que se puede analizar de un área.</summary>
    public static IReadOnlyList<DatosAnalisisDto> Catalogo(string? area = null) =>
        OrigenesAnalisis.Todos.Where(d => area is null || d.Area == area).Select(d => new DatosAnalisisDto(
            d.Clave, d.Nombre, d.Area,
            d.Fechas.Select(f => new FechaDto(f.Clave, f.Nombre, f.Prevista)).ToList(),
            d.Dimensiones(d.Fechas[0].Sql).Select(Leida).ToList(),
            d.Medidas.Select(m => new MedidaDto(m.Clave, m.Nombre, m.Grupo, m.Formato, m.Aditiva)).ToList())).ToList();

    public async Task<Resultado<ResultadoAnalisis>> ConsultarAsync(Guid empresaId, ConsultaAnalisis consulta, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(consulta);
        var comprobada = Comprobar(consulta);
        if (comprobada.EsFallo)
        {
            return Resultado.Fallo<ResultadoAnalisis>(comprobada.Error);
        }

        var plan = comprobada.Valor;
        var alcance = new AlcanceAnalisis(empresaId, _reloj.Hoy);
        var periodo = new Periodo(consulta.Desde, consulta.Hasta);
        var leido = await _ejecutor.EjecutarAsync(Agrupado(plan, periodo, consulta, alcance), ct).ConfigureAwait(false);
        if (leido.EsFallo)
        {
            return Resultado.Fallo<ResultadoAnalisis>(leido.Error);
        }

        var arbol = new Arbol(plan);
        arbol.Poner(leido.Valor.Take(MaximoFilas));

        var antes = consulta is { Desde: { } desde, Hasta: { } hasta } ? PeriodoDeComparacion(consulta.Comparar, desde, hasta) : null;
        if (antes is not null)
        {
            var desplazado = plan.ConFecha($"(({plan.Fecha.Sql}) + interval '{antes.Value.Salto}')::date");
            var previo = await _ejecutor.EjecutarAsync(Agrupado(desplazado, new Periodo(antes.Value.Desde, antes.Value.Hasta), consulta, alcance, plan), ct).ConfigureAwait(false);
            if (previo.EsFallo)
            {
                return Resultado.Fallo<ResultadoAnalisis>(previo.Error);
            }

            arbol.PonerAnteriores(previo.Valor.Take(MaximoFilas));
        }

        // En una serie de fechas salen también los periodos sin registros, hasta hoy: un mes en blanco es un dato.
        if (consulta is { Desde: { } d, Hasta: { } h })
        {
            var fin = h < _reloj.Hoy || d > _reloj.Hoy ? h : _reloj.Hoy;
            var filtradas = (consulta.Filtros ?? []).Select(f => f.Dimension).ToHashSet();
            if (consulta.Condiciones is not { Count: > 0 } && plan.Filas.Count > 0 && Continua(plan.Filas[0], filtradas) && DimensionesDeFecha.Serie(plan.Filas[0].Clave, d, fin) is { } filas)
            {
                arbol.CompletarGrupos(filas);
            }

            if (plan.Columna is { } c && Continua(c, filtradas) && DimensionesDeFecha.Serie(c.Clave, d, fin) is { } columnas)
            {
                arbol.CompletarColumnas(columnas);
            }
        }

        if (arbol.Columnas.Count > MaximoColumnas)
        {
            return Resultado.Fallo<ResultadoAnalisis>(Error.Validacion("analisis.columnas",
                $"{plan.Columna!.Nombre} tiene {arbol.Columnas.Count} valores y en columnas caben {MaximoColumnas}: filtra el informe o ponla en las filas."));
        }

        var filtros = consulta.Filtros ?? [];
        var nombres = await NombresAsync(plan, arbol, filtros, ct).ConfigureAwait(false);
        if (nombres.EsFallo)
        {
            return Resultado.Fallo<ResultadoAnalisis>(nombres.Error);
        }

        var columna = plan.Columna is null ? [] : arbol.Columnas.Select(c => nombres.Valor.De(plan.Columna, c)).ToList();
        if (plan.Columna is { EnOrden: false })
        {
            // Por nombre, y las celdas de cada fila en el mismo orden.
            var orden = Enumerable.Range(0, columna.Count).OrderBy(i => columna[i].Clave is null).ThenBy(i => FormatoPrecios.Plano(columna[i].Nombre), StringComparer.Ordinal).ToList();
            arbol.OrdenarColumnas(orden);
            columna = orden.Select(i => columna[i]).ToList();
        }

        var grupos = arbol.Raiz.Hijos.Count;
        return Resultado.Ok(new ResultadoAnalisis(
            plan.Datos.Clave, Titulo(plan), new ColumnaAnalisis(plan.Fecha.Clave, plan.Fecha.Nombre, FormatoDato.Fecha), consulta.Desde, consulta.Hasta, antes?.Desde, antes?.Hasta,
            plan.Filas.Select(Leida).ToList(), plan.Medidas.Select(m => new ColumnaAnalisis(m.Clave, m.Nombre, m.Formato, m.Aditiva)).ToList(),
            plan.Columna is null ? null : Leida(plan.Columna), columna, new Escritor(plan, consulta, arbol, nombres.Valor, antes is not null).Filas(),
            filtros.Select(f => Escrito(plan, f, nombres.Valor)).ToList(), grupos, leido.Valor.Count > MaximoFilas));
    }

    /// <summary>Los valores de una dimensión que hay en el periodo, para elegirlos en un filtro.</summary>
    public async Task<Resultado<IReadOnlyList<ValorDeFiltro>>> ValoresAsync(Guid empresaId, string datos, string dimension, string? texto, string? fecha, DateOnly? desde, DateOnly? hasta, CancellationToken ct = default)
    {
        var comprobada = Comprobar(new ConsultaAnalisis(datos, [dimension], Fecha: fecha, Desde: desde, Hasta: hasta));
        if (comprobada.EsFallo)
        {
            return Resultado.Fallo<IReadOnlyList<ValorDeFiltro>>(comprobada.Error);
        }

        var plan = comprobada.Valor;
        var eje = plan.Filas[0];
        // De los que se guardan con una clave, lo que se busca es lo que se lee.
        var sinClave = eje.Escribir is null;
        var filas = await _ejecutor.EjecutarAsync(Valores(plan, eje, sinClave ? texto : null, new Periodo(desde, hasta), new AlcanceAnalisis(empresaId, _reloj.Hoy), 200), ct).ConfigureAwait(false);
        if (filas.EsFallo)
        {
            return Resultado.Fallo<IReadOnlyList<ValorDeFiltro>>(filas.Error);
        }

        var claves = filas.Valor.Select(f => Clave(f[0])).ToList();
        var nombres = new NombresAnalisis();
        return await LeerNombresAsync(nombres, eje, claves, ct).ConfigureAwait(false) is { } error
            ? Resultado.Fallo<IReadOnlyList<ValorDeFiltro>>(error)
            : Resultado.Ok<IReadOnlyList<ValorDeFiltro>>(filas.Valor.Select((f, i) => new ValorDeFiltro(nombres.De(eje, claves[i]), (int)(Numero(f[1]) ?? 0m)))
                .Where(v => sinClave || string.IsNullOrWhiteSpace(texto) || TextoPlano.SinAcentos(v.Valor.Nombre).Contains(TextoPlano.SinAcentos(texto.Trim()), StringComparison.OrdinalIgnoreCase)).ToList());
    }

    /// <summary>Los registros que forman una cifra.</summary>
    /// <param name="consulta">El informe, con un filtro más por cada dimensión de la fila elegida.</param>
    public async Task<Resultado<RegistrosAnalisis>> RegistrosAsync(Guid empresaId, ConsultaAnalisis consulta, int limite, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(consulta);
        var comprobada = Comprobar(consulta with { Comparar = Comparacion.Ninguna });
        if (comprobada.EsFallo)
        {
            return Resultado.Fallo<RegistrosAnalisis>(comprobada.Error);
        }

        var plan = comprobada.Valor;
        var leido = await _ejecutor.EjecutarAsync(Registros(plan, new Periodo(consulta.Desde, consulta.Hasta), consulta, new AlcanceAnalisis(empresaId, _reloj.Hoy), limite), ct).ConfigureAwait(false);
        if (leido.EsFallo)
        {
            return Resultado.Fallo<RegistrosAnalisis>(leido.Error);
        }

        var columnas = plan.Datos.Registro;
        var filas = leido.Valor;
        return Resultado.Ok(new RegistrosAnalisis(
            columnas.Select((c, i) => new ColumnaAnalisis("x" + i.ToString(CultureInfo.InvariantCulture), c.Nombre, c.Formato, c.Suma)).ToList(),
            filas.Select(f => new RegistroAnalisis(f[0] as string, columnas.Select((_, i) => Celda(f[3 + (i * 2)])).ToList())).ToList(),
            columnas.Select((c, i) => c.Suma && filas.Count > 0 ? Numero(filas[0][2 + (i * 2)]) : null).ToList(),
            plan.Datos.Documento, filas.Count > 0 ? (int)(Numero(filas[0][1]) ?? 0m) : 0));
    }

    /// <summary>Las fechas del periodo con el que se compara y lo que hay que sumarles para que caigan en este. Null = no se compara.</summary>
    internal static (DateOnly Desde, DateOnly Hasta, string Salto)? PeriodoDeComparacion(Comparacion comparar, DateOnly desde, DateOnly hasta)
    {
        // El 28 de febrero de un año normal es fin de mes, y en el bisiesto de antes el mes acaba el 29.
        var finDeMes = hasta.AddDays(1).Day == 1;
        switch (comparar)
        {
            case Comparacion.AnioAnterior:
                return (desde.AddYears(-1), finDeMes ? hasta.AddDays(1).AddYears(-1).AddDays(-1) : hasta.AddYears(-1), "1 year");
            // Meses naturales: los anteriores, y si el último está en curso, hasta el mismo día.
            case Comparacion.PeriodoAnterior when desde.Day == 1:
                var meses = ((hasta.Year - desde.Year) * 12) + hasta.Month - desde.Month + 1;
                return (desde.AddMonths(-meses), finDeMes ? desde.AddDays(-1) : hasta.AddMonths(-meses), $"{meses.ToString(CultureInfo.InvariantCulture)} months");
            case Comparacion.PeriodoAnterior:
                var dias = hasta.DayNumber - desde.DayNumber + 1;
                return (desde.AddDays(-dias), desde.AddDays(-1), $"{dias.ToString(CultureInfo.InvariantCulture)} days");
            default:
                return null;
        }
    }

    private static Resultado<Plan> Comprobar(ConsultaAnalisis consulta) => OrigenesAnalisis.Buscar(consulta.Datos) is { } datos
        ? Validar(consulta, datos)
        : Resultado.Fallo<Plan>(Error.NoEncontrado("analisis.datos", $"No existe el origen de datos «{consulta.Datos}»."));

    private static bool Continua(DimensionAnalisis dimension, HashSet<string> filtradas) => dimension.EsFecha && !filtradas.Overlaps(DimensionesDeFecha.De("").Select(d => d.Clave));

    private static DimensionResultado Leida(DimensionAnalisis d) => new(d.Clave, d.Nombre, d.Grupo, d.EsFecha, d.Maestro?.Codigo is not null, d.Escribir is null);

    private static string Titulo(Plan plan)
    {
        var ejes = plan.Filas.Append(plan.Columna).OfType<DimensionAnalisis>().Select(d => char.IsUpper(d.Nombre[1]) ? d.Nombre : char.ToLowerInvariant(d.Nombre[0]) + d.Nombre[1..]).ToList();
        return ejes.Count switch
        {
            0 => plan.Datos.Nombre,
            1 => $"{plan.Datos.Nombre} por {ejes[0]}",
            _ => $"{plan.Datos.Nombre} por {string.Join(", ", ejes.Take(ejes.Count - 1))} y {ejes[^1]}",
        };
    }

    private static FiltroEscrito Escrito(Plan plan, FiltroAnalisis filtro, NombresAnalisis nombres)
    {
        var dimension = plan.Dimension(filtro.Dimension);
        var valores = (filtro.Valores ?? []).Select(v => filtro.Operador == OperadorFiltro.Contiene ? new ValorAnalisis(v, null, v) : nombres.De(dimension, v.Length == 0 ? null : v)).ToList();
        return new FiltroEscrito(dimension.Clave, dimension.Nombre, filtro.Operador, valores);
    }

    private async Task<Resultado<NombresAnalisis>> NombresAsync(Plan plan, Arbol arbol, IReadOnlyList<FiltroAnalisis> filtros, CancellationToken ct)
    {
        var nombres = new NombresAnalisis();
        var claves = plan.Filas.Select((f, i) => (Dimension: f, Claves: arbol.Claves(i + 1)))
            .Append((Dimension: plan.Columna!, Claves: arbol.Columnas))
            .Concat(filtros.Where(f => f.Operador != OperadorFiltro.Contiene).Select(f => (Dimension: plan.Dimension(f.Dimension), Claves: (IEnumerable<string?>)(f.Valores ?? []))))
            .Where(d => d.Dimension is not null);
        foreach (var grupo in claves.GroupBy(d => d.Dimension.Clave))
        {
            if (await LeerNombresAsync(nombres, grupo.First().Dimension, grupo.SelectMany(g => g.Claves), ct).ConfigureAwait(false) is { } error)
            {
                return Resultado.Fallo<NombresAnalisis>(error);
            }
        }

        return Resultado.Ok(nombres);
    }

    private async Task<Error?> LeerNombresAsync(NombresAnalisis nombres, DimensionAnalisis dimension, IEnumerable<string?> claves, CancellationToken ct)
    {
        if (dimension.Maestro is not { } maestro)
        {
            return null;
        }

        var suyas = claves.OfType<string>().Where(c => maestro.Clave != "id" || Guid.TryParse(c, out _)).Distinct(StringComparer.Ordinal).ToList();
        if (suyas.Count == 0)
        {
            return null;
        }

        var filas = await _ejecutor.EjecutarAsync(Nombres(maestro, suyas), ct).ConfigureAwait(false);
        if (filas.EsFallo)
        {
            return filas.Error;
        }

        nombres.Poner(maestro.Tabla, filas.Valor.Select(f => (Clave(f[0])!, Clave(f[1]), Clave(f[2]) ?? "")));
        return null;
    }

    internal static string? Clave(object? v) => v is string { Length: > 0 } s ? s : null;

    internal static decimal? Numero(object? v) => v is null or DBNull ? null : Convert.ToDecimal(v, CultureInfo.InvariantCulture);

    private static object? Celda(object? v) => v switch
    {
        null or DBNull => null,
        DateTime d => DateOnly.FromDateTime(d),
        DateOnly d => d,
        decimal or int or long or short or double => Numero(v),
        _ => v.ToString(),
    };

    /// <summary>De las claves a lo que se lee.</summary>
    private sealed class NombresAnalisis
    {
        private readonly Dictionary<(string Tabla, string Clave), (string? Codigo, string Nombre)> _maestros = [];

        public void Poner(string tabla, IEnumerable<(string Clave, string? Codigo, string Nombre)> filas)
        {
            foreach (var (clave, codigo, nombre) in filas)
            {
                _maestros[(tabla, clave)] = (codigo, nombre);
            }
        }

        public ValorAnalisis De(DimensionAnalisis dimension, string? clave)
        {
            if (string.IsNullOrEmpty(clave))
            {
                return new ValorAnalisis(null, null, dimension.SinValor);
            }

            return dimension.Maestro is { } m && _maestros.TryGetValue((m.Tabla, clave), out var ficha)
                ? new ValorAnalisis(clave, ficha.Codigo, ficha.Nombre)
                : new ValorAnalisis(clave, null, dimension.Escribir?.Invoke(clave) ?? clave);
        }
    }

    /// <summary>Un grupo: lo que suman los registros que comparten las claves de su nivel y de los de encima.</summary>
    private sealed class Nodo(int nivel, string? clave, int medidas)
    {
        public int Nivel { get; } = nivel;

        public string? Clave { get; } = clave;

        public decimal?[] Medidas { get; set; } = new decimal?[medidas];

        public decimal?[] Anteriores { get; set; } = new decimal?[medidas];

        public Dictionary<int, decimal?[]> Celdas { get; set; } = [];

        public Dictionary<string, Nodo> Hijos { get; } = [];
    }

    /// <summary>Los grupos, cada uno dentro del suyo.</summary>
    private sealed class Arbol(Plan plan)
    {
        private const string Vacia = "\0";
        private readonly Dictionary<string, int> _columnas = [];
        private readonly decimal?[] _nada = plan.Medidas.Select(m => m.CeroSinDatos ? 0m : (decimal?)null).ToArray();

        public Nodo Raiz { get; } = new(0, null, plan.Medidas.Count) { Medidas = plan.Medidas.Select(m => m.CeroSinDatos ? 0m : (decimal?)null).ToArray() };

        public List<string?> Columnas { get; private set; } = [];

        public IEnumerable<string?> Claves(int nivel)
        {
            IEnumerable<Nodo> nodos = [Raiz];
            for (var i = 0; i < nivel; i++)
            {
                nodos = nodos.SelectMany(n => n.Hijos.Values);
            }

            return nodos.Select(n => n.Clave);
        }

        public void Poner(IEnumerable<object?[]> filas)
        {
            foreach (var (nodo, medidas, enColumna, columna) in Leer(plan, filas))
            {
                if (enColumna)
                {
                    nodo.Celdas[Columna(columna)] = medidas;
                }
                else
                {
                    nodo.Medidas = medidas;
                }
            }

            if (plan.Columna is not null)
            {
                Ordenadas();
            }
        }

        public void PonerAnteriores(IEnumerable<object?[]> filas)
        {
            // Los grupos que solo están en el periodo anterior también salen: son los clientes o los artículos que ya no compran o no se venden.
            foreach (var (nodo, medidas, _, _) in Leer(plan with { Columna = null }, filas))
            {
                nodo.Anteriores = medidas;
            }
        }

        public void CompletarGrupos(IEnumerable<string> claves)
        {
            foreach (var clave in claves)
            {
                Raiz.Hijos.TryAdd(clave, new Nodo(1, clave, plan.Medidas.Count) { Medidas = [.. _nada] });
            }
        }

        public void CompletarColumnas(IEnumerable<string> claves)
        {
            foreach (var clave in claves)
            {
                Columna(clave);
            }

            Ordenadas();
        }

        /// <param name="orden">De la nueva posición a la de ahora.</param>
        public void OrdenarColumnas(IReadOnlyList<int> orden)
        {
            var nueva = orden.Select((vieja, i) => (vieja, i)).ToDictionary(x => x.vieja, x => x.i);
            Columnas = orden.Select(i => Columnas[i]).ToList();
            foreach (var nodo in Todos(Raiz))
            {
                nodo.Celdas = nodo.Celdas.ToDictionary(c => nueva[c.Key], c => c.Value);
            }

            _columnas.Clear();
            for (var i = 0; i < Columnas.Count; i++)
            {
                _columnas[Columnas[i] ?? Vacia] = i;
            }
        }

        private void Ordenadas() => OrdenarColumnas(Enumerable.Range(0, Columnas.Count).OrderBy(i => Columnas[i] is null).ThenBy(i => Columnas[i], StringComparer.Ordinal).ToList());

        private static IEnumerable<Nodo> Todos(Nodo nodo) => nodo.Hijos.Values.SelectMany(Todos).Prepend(nodo);

        private int Columna(string? clave)
        {
            if (!_columnas.TryGetValue(clave ?? Vacia, out var i))
            {
                i = Columnas.Count;
                _columnas[clave ?? Vacia] = i;
                Columnas.Add(clave);
            }

            return i;
        }

        /// <summary>
        /// Cada fila leída con su grupo. En <c>g</c> (GROUPING), el bit más alto es el de la primera dimensión y un uno dice que está sumada: como los
        /// niveles van de fuera adentro, los ceros son los de las primeras.
        /// </summary>
        private IEnumerable<(Nodo Nodo, decimal?[] Medidas, bool EnColumna, string? Columna)> Leer(Plan de, IEnumerable<object?[]> filas)
        {
            var dimensiones = de.Filas.Count;
            var conColumna = de.Columna is null ? 0 : 1;
            foreach (var f in filas)
            {
                var g = (int)(Numero(f[dimensiones + conColumna + de.Medidas.Count]) ?? 0m);
                var nodo = Raiz;
                for (var i = 0; i < dimensiones && (g & (1 << (dimensiones + conColumna - 1 - i))) == 0; i++)
                {
                    var clave = Clave(f[i]);
                    if (!nodo.Hijos.TryGetValue(clave ?? Vacia, out var hijo))
                    {
                        hijo = new Nodo(i + 1, clave, de.Medidas.Count) { Medidas = [.. _nada] };
                        nodo.Hijos[clave ?? Vacia] = hijo;
                    }

                    nodo = hijo;
                }

                // Lo que suma y no tiene nada es cero; en una celda se deja en blanco, que se lee mejor.
                var enColumna = conColumna == 1 && (g & 1) == 0;
                var medidas = de.Medidas.Select((m, i) => Numero(f[dimensiones + conColumna + i]) ?? (m.CeroSinDatos && !enColumna ? 0m : null)).ToArray();
                yield return (nodo, medidas, enColumna, conColumna == 1 ? Clave(f[dimensiones]) : null);
            }
        }
    }

    /// <summary>Pone las filas en el orden en el que se leen.</summary>
    private sealed class Escritor
    {
        private readonly Plan _plan;
        private readonly ConsultaAnalisis _consulta;
        private readonly Arbol _arbol;
        private readonly NombresAnalisis _nombres;
        private readonly bool _comparada;
        private readonly int _medida;
        private readonly List<FilaAnalisis> _filas = [];

        public Escritor(Plan plan, ConsultaAnalisis consulta, Arbol arbol, NombresAnalisis nombres, bool comparada)
        {
            (_plan, _consulta, _arbol, _nombres, _comparada) = (plan, consulta, arbol, nombres, comparada);
            var pedida = plan.Medidas.Select((m, i) => (m.Clave, i)).Where(m => m.Clave == consulta.Orden).Select(m => (int?)m.i).FirstOrDefault();
            _medida = pedida ?? 0;
        }

        public List<FilaAnalisis> Filas()
        {
            var raiz = _arbol.Raiz;
            _filas.Add(Fila(raiz, new ValorAnalisis(null, null, "Total")));
            Escribir(raiz);
            return _filas;
        }

        private void Escribir(Nodo padre)
        {
            if (padre.Nivel == _plan.Filas.Count)
            {
                return;
            }

            var dimension = _plan.Filas[padre.Nivel];
            var hijos = Ordenados(padre, dimension);
            var salen = padre.Nivel == 0 && _consulta.Limite is { } limite && hijos.Count > limite ? hijos.Take(limite).ToList() : hijos;
            var acumulado = 0m;
            var total = _arbol.Raiz.Medidas[_medida] ?? 0m;
            foreach (var (nodo, valor) in salen)
            {
                var fila = Fila(nodo, valor);
                if (_consulta.Abc && padre.Nivel == 0 && _plan.Medidas[_medida].Aditiva && total > 0m)
                {
                    // El que cruza el 80 % es todavía de la clase A.
                    var antes = acumulado / total * 100m;
                    acumulado += nodo.Medidas[_medida] ?? 0m;
                    fila = fila with { Acumulado = Redondeo.Dos(acumulado / total * 100m), Clase = antes < LimiteA ? "A" : antes < LimiteB ? "B" : "C" };
                }

                _filas.Add(fila);
                Escribir(nodo);
            }

            if (salen.Count < hijos.Count)
            {
                _filas.Add(Resto(hijos.Skip(salen.Count).Select(h => h.Nodo).ToList()));
            }
        }

        private List<(Nodo Nodo, ValorAnalisis Valor)> Ordenados(Nodo padre, DimensionAnalisis dimension)
        {
            var hijos = padre.Hijos.Values.Select(n => (Nodo: n, Valor: _nombres.De(dimension, n.Clave))).ToList();
            var porEsta = _consulta.Orden == dimension.Clave;
            var porMedida = !string.IsNullOrWhiteSpace(_consulta.Orden) && _plan.Medidas.Any(m => m.Clave == _consulta.Orden);
            if (porEsta || (!porMedida && !_consulta.Abc && dimension.EnOrden))
            {
                // Los que no tienen valor, al final. Una dimensión con orden propio va por su clave; las demás, por su nombre.
                Func<(Nodo Nodo, ValorAnalisis Valor), string> clave = dimension.EnOrden ? h => h.Valor.Clave ?? "" : h => FormatoPrecios.Plano(h.Valor.Nombre);
                var conValor = hijos.OrderBy(h => h.Valor.Clave is null);
                return (porEsta && !_consulta.Ascendente ? conValor.ThenByDescending(clave, StringComparer.Ordinal) : conValor.ThenBy(clave, StringComparer.Ordinal)).ToList();
            }

            var ascendente = porMedida && _consulta.Ascendente;
            decimal? Valor(Nodo n) => !_comparada || _consulta.OrdenSobre == OrdenSobre.Actual ? n.Medidas[_medida]
                : _consulta.OrdenSobre == OrdenSobre.Anterior ? n.Anteriores[_medida]
                : (n.Medidas[_medida] ?? 0m) - (n.Anteriores[_medida] ?? 0m);
            var porValor = hijos.OrderBy(h => Valor(h.Nodo) is null);
            return (ascendente ? porValor.ThenBy(h => Valor(h.Nodo)) : porValor.ThenByDescending(h => Valor(h.Nodo)))
                .ThenBy(h => FormatoPrecios.Plano(h.Valor.Nombre), StringComparer.Ordinal).ToList();
        }

        private FilaAnalisis Fila(Nodo nodo, ValorAnalisis valor) => Fila(nodo.Nivel, valor, nodo.Medidas, nodo.Anteriores,
            i => nodo.Celdas.TryGetValue(i, out var celda) ? celda : new decimal?[_plan.Medidas.Count]);

        private FilaAnalisis Fila(int nivel, ValorAnalisis valor, decimal?[] medidas, decimal?[] anteriores, Func<int, IReadOnlyList<decimal?>> celda)
        {
            var total = _arbol.Raiz.Medidas[_medida];
            return new FilaAnalisis(nivel, valor, medidas, _comparada ? anteriores : null, _plan.Columna is null ? null : Enumerable.Range(0, _arbol.Columnas.Count).Select(celda).ToList())
            {
                Participacion = _consulta.Participacion && _plan.Medidas[_medida].Aditiva && total is { } t && t != 0m && medidas[_medida] is { } parte ? Redondeo.Dos(parte / t * 100m) : null,
            };
        }

        /// <summary>Los que no caben en el límite, juntos. Lo que no se puede sumar se queda sin dato.</summary>
        private FilaAnalisis Resto(List<Nodo> nodos)
        {
            decimal?[] Suma(Func<Nodo, decimal?[]?> de) => _plan.Medidas.Select((m, i) => m.Aditiva ? nodos.Sum(n => de(n)?[i] ?? 0m) : (decimal?)null).ToArray();
            return Fila(1, new ValorAnalisis(null, null, $"Resto ({((decimal)nodos.Count).EnEspanol()})"), Suma(n => n.Medidas), Suma(n => n.Anteriores), i => Suma(n => n.Celdas.GetValueOrDefault(i))) with { EsResto = true };
        }
    }
}
