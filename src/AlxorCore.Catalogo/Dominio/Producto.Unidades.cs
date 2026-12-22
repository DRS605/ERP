using AlxorCore.Nucleo.Resultados;
using AlxorCore.Nucleo.Tiempo;

namespace AlxorCore.Catalogo.Dominio;

// Unidades y códigos de barras del artículo.
public sealed partial class Producto
{
    /// <summary>Mayor cantidad que admite una unidad (y mayor factor resultante).</summary>
    public const decimal FactorMaximo = 1_000_000_000m;

    public const int MaximoUnidades = 20;
    public const int MaximoCodigosBarras = 50;

    private readonly List<UnidadArticulo> _unidades = new();
    private readonly List<CodigoBarrasArticulo> _codigosBarras = new();

    /// <summary>Otras unidades en las que se maneja, además de la base (caja, capa, palé), con lo que contiene cada una.</summary>
    public IReadOnlyList<UnidadArticulo> Unidades => _unidades;

    /// <summary>Códigos de barras del artículo, de la unidad base y de sus otras unidades.</summary>
    public IReadOnlyList<CodigoBarrasArticulo> CodigosBarras => _codigosBarras;

    /// <summary>Código de barras principal: el de los listados, las etiquetas y la factura electrónica. Null = no tiene.</summary>
    public string? CodigoBarras => _codigosBarras.Find(c => c.Principal)?.Codigo;

    /// <summary>
    /// Fija la unidad base, sus otras unidades y cuáles se usan al comprar y al vender. Sin lista
    /// (<paramref name="unidades"/> null) se conservan las que tiene. La unidad de compra o de venta que no esté en la
    /// lista se añade con su factor; si está, manda el factor que se haya cambiado: el suelto (<paramref name="factorCompra"/>)
    /// o el de la lista. No cambia nada si algo no es válido.
    /// </summary>
    private Error? FijarUnidades(string unidad, string? unidadCompra, decimal factorCompra, string? unidadVenta, decimal factorVenta,
        IReadOnlyList<DatosUnidadArticulo>? unidades)
    {
        var lista = new List<FilaUnidad>();
        foreach (var u in unidades ?? _unidades.Select(u => new DatosUnidadArticulo(u.Unidad, u.Cantidad, u.EnUnidad, u.Tara, u.Volumen)).ToList())
        {
            var codigo = NormalizarUnidadOpcional(u.Unidad);
            if (codigo is null)
            {
                return Error.Validacion("producto.unidad_vacia", "Falta la unidad en una de las filas de unidades del artículo.");
            }

            var en = NormalizarUnidadOpcional(u.EnUnidad);
            lista.Add(new FilaUnidad(codigo, u.Cantidad, en is null || Iguales(en, unidad) ? null : en, Redondeada(u.Tara), Redondeada(u.Volumen)));
        }

        if ((Encajar("compra", unidad, unidadCompra, factorCompra, FactorCompra, lista)
            ?? Encajar("venta", unidad, unidadVenta, factorVenta, FactorVenta, lista)) is { } errorUso)
        {
            return errorUso;
        }

        if (Comprobar(unidad, lista) is { } error)
        {
            return error;
        }

        // Todo es válido: se aplica conservando las filas que ya existían.
        Unidad = unidad;
        _unidades.RemoveAll(u => !lista.Exists(f => Iguales(f.Unidad, u.Unidad)));
        foreach (var fila in lista)
        {
            var actual = _unidades.Find(u => Iguales(u.Unidad, fila.Unidad));
            if (actual is null)
            {
                actual = new UnidadArticulo(GrupoId, fila.Unidad);
                _unidades.Add(actual);
            }

            actual.Fijar(fila.Cantidad, fila.En, fila.Factor, fila.Tara, fila.Volumen);
        }

        var compra = lista.Find(f => NormalizarUnidadOpcional(unidadCompra) is { } c && Iguales(f.Unidad, c));
        var venta = lista.Find(f => NormalizarUnidadOpcional(unidadVenta) is { } v && Iguales(f.Unidad, v));
        UnidadCompra = compra?.Unidad;
        FactorCompra = compra?.Factor ?? 1m;
        UnidadVenta = venta?.Unidad;
        FactorVenta = venta?.Factor ?? 1m;
        // Si ya no se maneja en la unidad en la que se transportaba, vuelve a ser la de venta.
        UnidadBulto = UnidadBulto is null ? null : UnidadPropia(UnidadBulto);

        // Un código de barras de una unidad que ya no existe pasa a la base.
        foreach (var c in _codigosBarras.Where(c => c.Unidad is { } u && !_unidades.Exists(x => Iguales(x.Unidad, u))))
        {
            c.Fijar(null, c.Principal);
        }

        return null;
    }

    // Encaja en la lista la unidad de compra o de venta con su factor suelto. Un factor igual al que tenía (o 1 en un
    // artículo nuevo) no dice nada: manda la lista. Uno distinto manda sobre una fila que no se haya tocado.
    private Error? Encajar(string uso, string unidad, string? indicada, decimal factor, decimal factorActual, List<FilaUnidad> lista)
    {
        if (factor <= 0m)
        {
            return Error.Validacion("producto.factor_invalido", "Los factores de conversión de unidades deben ser mayores que cero.");
        }

        var codigo = NormalizarUnidadOpcional(indicada);
        if (codigo is null || Iguales(codigo, unidad))
        {
            return factor == 1m || factor == factorActual ? null
                : Error.Validacion("producto.factor_sin_unidad", $"Indica la unidad de {uso}: el factor {Numero(factor)} no tiene unidad.");
        }

        var fila = lista.Find(f => Iguales(f.Unidad, codigo));
        if (fila is null)
        {
            lista.Add(new FilaUnidad(codigo, factor, null, null, null) { Suelto = factor != 1m });
            return null;
        }

        if (factor == factorActual)
        {
            return null;
        }

        if (fila.Suelto)
        {
            return fila.Cantidad == factor ? null : Error.Validacion("producto.unidad_dos_factores",
                $"«{codigo}» no puede contener {Numero(fila.Cantidad)} al comprar y {Numero(factor)} al vender: si son envases distintos, dales unidades distintas.");
        }

        var guardada = _unidades.Find(u => Iguales(u.Unidad, codigo));
        if (guardada is not null && guardada.Cantidad == fila.Cantidad && Iguales(guardada.EnUnidad, fila.En) && guardada.Factor != factor)
        {
            fila.Cantidad = factor;
            fila.En = null;
            fila.Suelto = true;
        }

        return null;
    }

    // Comprueba la lista entera y calcula el factor de cada unidad siguiendo la cadena.
    private static Error? Comprobar(string unidad, List<FilaUnidad> lista)
    {
        if (lista.Count > MaximoUnidades)
        {
            return Error.Validacion("producto.demasiadas_unidades", $"Un artículo admite como mucho {MaximoUnidades} unidades además de la base.");
        }

        foreach (var f in lista)
        {
            if (Iguales(f.Unidad, unidad))
            {
                return Error.Validacion("producto.unidad_base_repetida", $"«{f.Unidad}» es la unidad base: no puede estar además entre las otras unidades.");
            }

            if (lista.Count(x => Iguales(x.Unidad, f.Unidad)) > 1)
            {
                return Error.Validacion("producto.unidad_repetida", $"La unidad «{f.Unidad}» está repetida.");
            }

            if (f.Cantidad <= 0m || f.Cantidad > FactorMaximo)
            {
                return Error.Validacion("producto.unidad_cantidad", $"Indica cuánto contiene «{f.Unidad}»: tiene que ser mayor que cero.");
            }

            f.Cantidad = decimal.Round(f.Cantidad, 6, MidpointRounding.AwayFromZero);
        }

        foreach (var f in lista)
        {
            var factor = f.Cantidad;
            var en = f.En;
            for (var pasos = 0; en is not null; pasos++)
            {
                var contenida = lista.Find(x => Iguales(x.Unidad, en));
                if (contenida is null)
                {
                    return Error.Validacion("producto.unidad_desconocida", $"«{f.Unidad}» se cuenta en «{en}», que no es una unidad de este artículo.");
                }

                if (pasos > lista.Count || ReferenceEquals(contenida, f))
                {
                    return Error.Validacion("producto.unidad_circular", $"«{f.Unidad}» se contiene a sí misma: revisa en qué unidad se cuenta cada una.");
                }

                factor *= contenida.Cantidad;
                if (factor > FactorMaximo)
                {
                    break;
                }

                en = contenida.En;
            }

            factor = decimal.Round(factor, 6, MidpointRounding.AwayFromZero);
            if (factor <= 0m || factor > FactorMaximo)
            {
                return Error.Validacion("producto.unidad_cantidad", $"Lo que contiene «{f.Unidad}» no es una cantidad razonable: revísalo.");
            }

            f.Factor = factor;
        }

        return null;
    }

    /// <summary>
    /// Fija los códigos de barras. Sin lista (<paramref name="codigos"/> null) se conservan los que tiene. El
    /// <paramref name="principal"/> suelto cambia el principal si es distinto del que hay: null lo quita. Los códigos que
    /// ya tenía no se vuelven a comprobar.
    /// </summary>
    public Resultado EstablecerCodigosBarras(string? principal, IReadOnlyList<DatosCodigoBarras>? codigos, IReloj reloj)
    {
        ArgumentNullException.ThrowIfNull(reloj);
        var indicado = Dominio.CodigosBarras.Limpiar(principal);
        var cambiaPrincipal = !string.Equals(indicado, CodigoBarras ?? "", StringComparison.Ordinal);
        // Una lista igual a la que hay (la ficha se envía entera) es como no enviarla.
        if (codigos is not null && codigos.Count == _codigosBarras.Count && codigos.All(c => _codigosBarras.Exists(a =>
                string.Equals(a.Codigo, c.Codigo, StringComparison.Ordinal) && a.Principal == c.Principal && Iguales(a.Unidad ?? Unidad, NormalizarUnidadOpcional(c.Unidad) ?? Unidad))))
        {
            codigos = null;
        }

        var filas = new List<(CodigoBarrasValido Codigo, string? Unidad, bool Principal)>();
        foreach (var c in codigos ?? _codigosBarras.Select(c => new DatosCodigoBarras(c.Codigo, c.Unidad, c.Principal, c.Tipo)).ToList())
        {
            // Sin lista nueva, el principal suelto ocupa el sitio del que había (y su unidad).
            if (codigos is null && cambiaPrincipal && c.Principal)
            {
                continue;
            }

            var valido = Comprobado(c.Codigo, c.Tipo);
            if (valido.EsFallo)
            {
                return Resultado.Fallo(valido.Error);
            }

            var unidad = NormalizarUnidadOpcional(c.Unidad);
            unidad = unidad is null || Iguales(unidad, Unidad) ? null : _unidades.Find(u => Iguales(u.Unidad, unidad))?.Unidad ?? $"\0{unidad}";
            if (unidad is ['\0', .. var desconocida])
            {
                return Fallo("producto.codigo_barras_unidad", $"El código {valido.Valor.Codigo} es de «{desconocida}», que no es una unidad de este artículo.");
            }

            filas.Add((valido.Valor, unidad, c.Principal));
        }

        if (cambiaPrincipal && indicado.Length > 0)
        {
            var valido = Comprobado(indicado, null);
            if (valido.EsFallo)
            {
                return Resultado.Fallo(valido.Error);
            }

            var unidad = codigos is null ? _codigosBarras.Find(c => c.Principal)?.Unidad : null;
            var i = filas.FindIndex(f => f.Codigo.Clave == valido.Valor.Clave);
            filas = filas.ConvertAll(f => (f.Codigo, f.Unidad, false));
            if (i >= 0)
            {
                filas[i] = (filas[i].Codigo, filas[i].Unidad, true);
            }
            else
            {
                filas.Insert(0, (valido.Valor, unidad, true));
            }
        }

        if (filas.Count > MaximoCodigosBarras)
        {
            return Fallo("producto.demasiados_codigos_barras", $"Un artículo admite como mucho {MaximoCodigosBarras} códigos de barras.");
        }

        if (filas.GroupBy(f => f.Codigo.Clave, StringComparer.Ordinal).FirstOrDefault(g => g.Count() > 1) is { } repetido)
        {
            return Fallo("producto.codigo_barras_repetido", $"El código de barras {repetido.First().Codigo.Codigo} está repetido.");
        }

        if (filas.Count(f => f.Principal) > 1)
        {
            return Fallo("producto.varios_codigos_principales", "Solo puede haber un código de barras principal.");
        }

        // Habiendo códigos, uno es el principal: el de la unidad base o, si no hay, el primero.
        if (filas.Count > 0 && !filas.Exists(f => f.Principal))
        {
            var i = Math.Max(0, filas.FindIndex(f => f.Unidad is null));
            filas[i] = (filas[i].Codigo, filas[i].Unidad, true);
        }

        _codigosBarras.RemoveAll(c => !filas.Exists(f => f.Codigo.Clave == c.Clave && f.Codigo.Codigo == c.Codigo && f.Codigo.Tipo == c.Tipo));
        foreach (var f in filas)
        {
            var actual = _codigosBarras.Find(c => c.Clave == f.Codigo.Clave);
            if (actual is null)
            {
                _codigosBarras.Add(new CodigoBarrasArticulo(GrupoId, f.Codigo, f.Unidad, f.Principal));
            }
            else
            {
                actual.Fijar(f.Unidad, f.Principal);
            }
        }

        ActualizadoEn = reloj.AhoraUtc;
        return Resultado.Ok();
    }

    // Un código que ya estaba en la ficha vale como está (los anteriores a la comprobación quedaron como internos).
    private Resultado<CodigoBarrasValido> Comprobado(string? codigo, TipoCodigoBarras? tipo)
    {
        var limpio = Dominio.CodigosBarras.Limpiar(codigo);
        var actual = _codigosBarras.Find(c => string.Equals(c.Codigo, limpio, StringComparison.Ordinal));
        return actual is not null && (tipo is null || tipo == actual.Tipo)
            ? Resultado.Ok(new CodigoBarrasValido(actual.Codigo, actual.Clave, actual.Tipo))
            : Dominio.CodigosBarras.Validar(limpio, tipo == TipoCodigoBarras.Interno ? tipo : null);
    }

    /// <summary>
    /// Unidades base que contiene una <paramref name="unidad"/> del artículo (1 para la base). Null si el artículo no se
    /// maneja en esa unidad.
    /// </summary>
    public decimal? FactorDe(string? unidad)
    {
        var codigo = NormalizarUnidadOpcional(unidad);
        return codigo is null || Iguales(codigo, Unidad) ? 1m : _unidades.Find(u => Iguales(u.Unidad, codigo))?.Factor;
    }

    /// <summary>La unidad tal como la lleva el artículo («CAJA» → «caja»); sin decirla, la base. Null si no se maneja en ella.</summary>
    public string? UnidadPropia(string? unidad)
    {
        var codigo = NormalizarUnidadOpcional(unidad);
        return codigo is null || Iguales(codigo, Unidad) ? Unidad : _unidades.Find(u => Iguales(u.Unidad, codigo))?.Unidad;
    }

    /// <summary>
    /// Peso bruto (kg) de una <paramref name="unidad"/> del artículo: el de lo que contiene más su tara, de dentro afuera.
    /// Null si la ficha no lleva el peso de la unidad base o el artículo no se maneja en esa unidad.
    /// </summary>
    public decimal? PesoBrutoDe(string? unidad)
    {
        var codigo = NormalizarUnidadOpcional(unidad);
        if ((PesoBruto ?? PesoNeto) is not { } peso)
        {
            return null;
        }

        if (codigo is null || Iguales(codigo, Unidad))
        {
            return peso;
        }

        var u = _unidades.Find(x => Iguales(x.Unidad, codigo));
        return u is not null && PesoBrutoDe(u.EnUnidad) is { } contenido
            ? Math.Round((u.Cantidad * contenido) + (u.Tara ?? 0m), 3, MidpointRounding.AwayFromZero)
            : null;
    }

    /// <summary>
    /// Cambia el código de una unidad en todo el artículo (al renombrarla o unificarla en el maestro). False si el
    /// artículo usa las dos, porque entonces son dos cosas distintas.
    /// </summary>
    public bool SustituirUnidad(string de, string a, IReloj reloj)
    {
        ArgumentNullException.ThrowIfNull(reloj);
        bool Usa(string u) => Iguales(u, Unidad) || _unidades.Exists(x => Iguales(x.Unidad, u));
        if (!Usa(de))
        {
            return true;
        }

        if (!Iguales(de, a) && Usa(a))
        {
            return false;
        }

        string? Nueva(string? u) => Iguales(u, de) ? a : u;
        Unidad = Nueva(Unidad)!;
        UnidadCompra = Nueva(UnidadCompra);
        UnidadVenta = Nueva(UnidadVenta);
        UnidadBulto = Nueva(UnidadBulto);
        foreach (var u in _unidades)
        {
            u.Renombrar(Nueva(u.Unidad)!);
            u.RenombrarContenido(Nueva(u.EnUnidad));
        }

        foreach (var c in _codigosBarras)
        {
            c.Fijar(Nueva(c.Unidad), c.Principal);
        }

        ActualizadoEn = reloj.AhoraUtc;
        return true;
    }

    private static decimal? Redondeada(decimal? medida) => medida is > 0m ? decimal.Round(medida.Value, 3, MidpointRounding.AwayFromZero) : null;

    /// <summary>¿Es la misma unidad? Sin distinguir mayúsculas.</summary>
    private static bool Iguales(string? a, string? b) => string.Equals(a, b, StringComparison.OrdinalIgnoreCase);

    private static string Numero(decimal n) => n.ToString("0.######", System.Globalization.CultureInfo.InvariantCulture).Replace('.', ',');

    private static Resultado Fallo(string codigo, string mensaje) => Resultado.Fallo(Error.Validacion(codigo, mensaje));

    // Fila de trabajo mientras se comprueba la lista.
    private sealed class FilaUnidad(string unidad, decimal cantidad, string? en, decimal? tara, decimal? volumen)
    {
        public string Unidad { get; } = unidad;

        public decimal Cantidad { get; set; } = cantidad;

        public string? En { get; set; } = en;

        public decimal? Tara { get; } = tara;

        public decimal? Volumen { get; } = volumen;

        public decimal Factor { get; set; }

        /// <summary>Su cantidad la ha fijado el factor suelto de compra o de venta.</summary>
        public bool Suelto { get; set; }
    }
}
