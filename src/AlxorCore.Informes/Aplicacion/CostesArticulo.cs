using AlxorCore.Catalogo.Aplicacion;
using AlxorCore.Nucleo.Aplicacion;
using AlxorCore.Nucleo.Comun;
using AlxorCore.Nucleo.Resultados;
using AlxorCore.Nucleo.Tiempo;
using AlxorCore.Terceros.Aplicacion;

namespace AlxorCore.Informes.Aplicacion;

/// <summary>De dónde sale lo que cuesta un artículo.</summary>
public enum ClaseCoste
{
    /// <summary>El precio de compra de su ficha.</summary>
    Ficha = 1,

    /// <summary>El de la ficha, que en un kit o un escandallo es la suma de sus componentes.</summary>
    Componentes = 2,

    /// <summary>Lo que cuesta de media lo que hay en el almacén.</summary>
    Medio = 3,

    /// <summary>El de la entrada más antigua que queda: la primera que sale.</summary>
    Fifo = 4,

    /// <summary>Lo que costó la última vez que entró.</summary>
    UltimaCompra = 5,

    /// <summary>El precio de hoy de un proveedor pidiéndole lo mínimo.</summary>
    Proveedor = 6,
}

/// <summary>Uno de los costes de un artículo, en euros por unidad base.</summary>
/// <param name="Fecha">El día de la última entrada.</param>
/// <param name="Detalle">El documento de la última entrada o el nombre del proveedor.</param>
/// <param name="Habitual">Es el proveedor habitual.</param>
/// <param name="DeValoracion">Es con el que la empresa valora sus existencias.</param>
public sealed record CosteArticuloDto(ClaseCoste Clase, decimal Importe, DateOnly? Fecha = null, string? Detalle = null, Guid? ProveedorId = null, bool Habitual = false, bool DeValoracion = false);

/// <summary>Lo que cuesta un artículo se mire como se mire, para poner su precio.</summary>
public sealed record CostesArticuloDto(MetodoValoracion Metodo, decimal Existencias, decimal Valor, IReadOnlyList<CosteArticuloDto> Costes);

/// <summary>Los costes de un artículo: el de la ficha, los del almacén de la empresa y el de cada proveedor.</summary>
public sealed class ConsultarCostesArticulo
{
    private readonly IConsultaProductos _productos;
    private readonly IValoracionExistencias _almacen;
    private readonly CondicionesCompra _condiciones;
    private readonly IConsultaProveedores _proveedores;
    private readonly IReloj _reloj;

    public ConsultarCostesArticulo(IConsultaProductos productos, IValoracionExistencias almacen, CondicionesCompra condiciones, IConsultaProveedores proveedores, IReloj reloj)
    {
        _productos = productos;
        _almacen = almacen;
        _condiciones = condiciones;
        _proveedores = proveedores;
        _reloj = reloj;
    }

    /// <param name="conProveedores">También lo que cuesta a cada proveedor (hace falta permiso para verlos).</param>
    /// <param name="actividadesProveedores">Actividades de los proveedores que puede ver el usuario. Null = todos.</param>
    public async Task<Resultado<CostesArticuloDto>> EjecutarAsync(Guid empresaId, Guid grupoId, Guid productoId, bool conProveedores = true, IReadOnlyCollection<Guid>? actividadesProveedores = null,
        CancellationToken ct = default)
    {
        if (await _productos.ObtenerAsync(productoId, ct).ConfigureAwait(false) is not { } articulo)
        {
            return Resultado.Fallo<CostesArticuloDto>(Error.NoEncontrado("producto.no_encontrado", "El producto no existe."));
        }

        var almacen = await _almacen.DeArticuloAsync(empresaId, productoId, ct).ConfigureAwait(false);
        var costes = new List<CosteArticuloDto>();
        void Anotar(ClaseCoste clase, decimal? importe, MetodoValoracion? metodo, DateOnly? fecha = null, string? detalle = null)
        {
            if (importe is > 0m)
            {
                costes.Add(new CosteArticuloDto(clase, Redondeo.Precio(importe.Value), fecha, detalle, DeValoracion: metodo == almacen.Metodo && articulo.ControlarStock));
            }
        }

        Anotar(articulo.CosteSegunComponentes ? ClaseCoste.Componentes : ClaseCoste.Ficha, articulo.PrecioCompra, MetodoValoracion.Estandar);
        Anotar(ClaseCoste.Medio, almacen.Medio, MetodoValoracion.Pmp);
        Anotar(ClaseCoste.Fifo, almacen.Fifo, MetodoValoracion.Fifo);
        Anotar(ClaseCoste.UltimaCompra, almacen.Ultima?.Coste, MetodoValoracion.UltimaCompra, almacen.Ultima?.Fecha, almacen.Ultima?.Documento ?? almacen.Ultima?.Motivo);

        if (conProveedores)
        {
            var proveedores = (await _proveedores.ListarAsync(grupoId, false, actividadesProveedores, ct).ConfigureAwait(false)).ToDictionary(p => p.Id);
            var ofertas = await _condiciones.OfertasAsync(grupoId, empresaId, [new NecesidadArticulo(articulo, 0m)], _reloj.Hoy, proveedores.ToDictionary(p => p.Key, p => p.Value.PlazoEntregaDias), ct)
                .ConfigureAwait(false);
            // El habitual sin condiciones propias sirve al coste de la ficha, que ya está.
            costes.AddRange(ofertas[productoId].Where(o => o is { DeFicha: false, PrecioBase: > 0m }).OrderByDescending(o => o.Habitual).ThenBy(o => o.PrecioBase)
                .Select(o => new CosteArticuloDto(ClaseCoste.Proveedor, Redondeo.Precio(o.PrecioBase!.Value), Detalle: proveedores[o.ProveedorId].Nombre, ProveedorId: o.ProveedorId, Habitual: o.Habitual)));
        }

        return Resultado.Ok(new CostesArticuloDto(almacen.Metodo, almacen.Cantidad, almacen.Valor, costes));
    }
}
