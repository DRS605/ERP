using AlxorCore.Nucleo.Comun;

namespace AlxorCore.Inventario.Dominio;

/// <summary>Un movimiento de un artículo visto por la valoración: lo que entra (+) o sale (−) y, si se conoce, su coste.</summary>
public readonly record struct PasoValoracion(decimal Cantidad, decimal? Coste)
{
    /// <summary>Se devuelve al proveedor: sale a lo que costó, no a lo que valga entonces lo que hay.</summary>
    public bool AlProveedor { get; init; }

    public static PasoValoracion De(TipoMovimientoInventario tipo, decimal cantidad, decimal? coste) => new(cantidad, coste) { AlProveedor = tipo == TipoMovimientoInventario.DevolucionCompra };
}

/// <summary>Las existencias de un artículo ya valoradas.</summary>
/// <param name="CosteSalida">Coste de la próxima unidad que salga (en FIFO, el de la capa más antigua que queda).</param>
public readonly record struct ExistenciasValoradas(decimal Cantidad, decimal Valor, decimal CosteSalida)
{
    /// <summary>Coste medio de lo que hay; sin existencias, el de salida.</summary>
    public decimal CosteUnitario => Cantidad > 0m ? Redondeo.Precio(Valor / Cantidad) : CosteSalida;
}

/// <summary>Lo que vale un movimiento: a cuánto va cada unidad y, con su signo y sin redondear, el total.</summary>
public readonly record struct MovimientoValorado(decimal Coste, decimal Importe);

/// <summary>
/// Lleva la cuenta de lo que hay de un artículo y lo que vale, movimiento a movimiento y por orden de fecha:
/// <list type="bullet">
/// <item><b>Estándar</b>: el coste de la ficha.</item>
/// <item><b>Última compra</b>: el de la última entrada con coste.</item>
/// <item><b>PMP</b>: precio medio ponderado móvil. Cada entrada con coste lo recalcula con lo que quedaba en ese momento;
/// las salidas no lo cambian, salvo lo que se devuelve al proveedor, que se lleva lo que costó.</item>
/// <item><b>FIFO</b>: cada entrada es una capa con su coste y las salidas gastan las más antiguas; lo que hay vale lo que
/// suman las capas que quedan. Lo que se devuelve al proveedor gasta antes las capas que entraron a ese coste.</item>
/// </list>
/// Lo que entra sin coste (un recuento, una devolución) lo hace al coste que lleva el artículo en ese momento y,
/// si aún no tiene ninguno, al de la ficha.
/// </summary>
public sealed class LibroValoracion
{
    private readonly MetodoValoracion _metodo;

    // En FIFO, lo que entró y aún queda. Las capas se gastan por el principio: «_primera» es la más antigua que queda.
    private readonly List<(decimal Cantidad, decimal Coste)> _capas = [];
    private int _primera;
    private decimal _enCapas;

    // Coste que lleva el artículo: el de la ficha, el de la última entrada o el medio, según el método.
    private decimal _coste;

    public LibroValoracion(MetodoValoracion metodo, decimal costeFicha)
    {
        _metodo = metodo;
        _coste = costeFicha;
    }

    public decimal Cantidad { get; private set; }

    /// <summary>Lo que vale lo que hay, sin redondear.</summary>
    public decimal Valor => EnCapas ? _enCapas : Cantidad * _coste;

    public ExistenciasValoradas Ahora => new(Cantidad, Redondeo.Dos(Valor), Redondeo.Precio(EnCapas ? _capas[_primera].Coste : _coste));

    private bool EnCapas => _metodo == MetodoValoracion.Fifo && _primera < _capas.Count;

    /// <summary>Anota un movimiento y dice lo que vale.</summary>
    public MovimientoValorado Anotar(PasoValoracion paso)
    {
        if (paso.Cantidad == 0m)
        {
            return new MovimientoValorado(Redondeo.Precio(_coste), 0m);
        }

        var importe = _metodo switch
        {
            MetodoValoracion.Fifo => PorCapas(paso),
            MetodoValoracion.Pmp => PorMedio(paso),
            MetodoValoracion.UltimaCompra => PorUltimaCompra(paso),
            _ => paso.Cantidad * _coste,
        };
        Cantidad += paso.Cantidad;
        return new MovimientoValorado(Redondeo.Precio(importe / paso.Cantidad), importe);
    }

    private decimal PorUltimaCompra(PasoValoracion paso)
    {
        if (paso is { Cantidad: > 0m, Coste: { } coste })
        {
            _coste = coste;
        }

        return paso.Cantidad * _coste;
    }

    private decimal PorMedio(PasoValoracion paso)
    {
        if (paso is { AlProveedor: true, Cantidad: < 0m, Coste: { } costo } && Cantidad > 0m)
        {
            var (antes, quedan) = (Cantidad * _coste, Cantidad + paso.Cantidad);
            if (quedan <= 0m)
            {
                return paso.Cantidad * _coste;
            }

            var despues = Math.Max(0m, antes + (paso.Cantidad * costo));
            _coste = despues / quedan;
            return despues - antes;
        }

        if (paso is not { Cantidad: > 0m, Coste: { } coste })
        {
            return paso.Cantidad * _coste;
        }

        // Sin existencias (o en negativo, por una venta sin stock) no hay nada con lo que promediar.
        _coste = Cantidad <= 0m ? coste : ((Cantidad * _coste) + (paso.Cantidad * coste)) / (Cantidad + paso.Cantidad);
        return paso.Cantidad * coste;
    }

    private decimal PorCapas(PasoValoracion paso)
    {
        if (paso.Cantidad > 0m)
        {
            _coste = paso.Coste ?? _coste;
            // Lo que se vendió sin tenerlo sale de esta entrada.
            var queda = paso.Cantidad - Math.Min(Math.Max(0m, -Cantidad), paso.Cantidad);
            if (queda > 0m)
            {
                _capas.Add((queda, _coste));
                _enCapas += queda * _coste;
            }

            return paso.Cantidad * _coste;
        }

        var (sale, importe) = (-paso.Cantidad, 0m);
        if (paso is { AlProveedor: true, Coste: { } costo })
        {
            // De las que entraron a lo que costó, primero la última.
            for (var i = _capas.Count - 1; i >= _primera && sale > 0m; i--)
            {
                var (hay, coste) = _capas[i];
                if (coste != costo)
                {
                    continue;
                }

                var gasta = Math.Min(hay, sale);
                (sale, importe) = (sale - gasta, importe + (gasta * coste));
                if (gasta == hay)
                {
                    _capas.RemoveAt(i);
                }
                else
                {
                    _capas[i] = (hay - gasta, coste);
                }
            }
        }

        while (sale > 0m && _primera < _capas.Count)
        {
            var (hay, coste) = _capas[_primera];
            var gasta = Math.Min(hay, sale);
            if (gasta == hay)
            {
                _primera++;
            }
            else
            {
                _capas[_primera] = (hay - gasta, coste);
            }

            sale -= gasta;
            importe += gasta * coste;
        }

        _enCapas -= importe;
        // Lo que sale sin tenerlo, a lo que costó lo último que entró.
        return -(importe + (sale * _coste));
    }
}

/// <summary>Valora las existencias de un artículo repasando todos sus movimientos (ver <see cref="LibroValoracion"/>).</summary>
public static class ValoradorExistencias
{
    public static ExistenciasValoradas Valorar(MetodoValoracion metodo, decimal costeFicha, IEnumerable<PasoValoracion> pasos)
    {
        ArgumentNullException.ThrowIfNull(pasos);
        var libro = new LibroValoracion(metodo, costeFicha);
        foreach (var paso in pasos)
        {
            libro.Anotar(paso);
        }

        return libro.Ahora;
    }

    /// <summary>Coste unitario de sacar una cantidad: en FIFO, el medio de las capas que gasta; en los demás, el de salida.</summary>
    public static decimal CosteDeSalida(MetodoValoracion metodo, decimal costeFicha, IReadOnlyCollection<PasoValoracion> pasos, decimal cantidad)
    {
        var antes = Valorar(metodo, costeFicha, pasos);
        if (metodo != MetodoValoracion.Fifo || cantidad <= 0m || antes.Cantidad < cantidad)
        {
            return antes.CosteSalida;
        }

        var despues = Valorar(metodo, costeFicha, pasos.Append(new PasoValoracion(-cantidad, null)));
        return Redondeo.Precio((antes.Valor - despues.Valor) / cantidad);
    }
}
