using AlxorCore.Nucleo.Comun;
using AlxorCore.Nucleo.Dominio;
using AlxorCore.Nucleo.Resultados;

namespace AlxorCore.Facturacion.Dominio;

/// <summary>Una línea de un ticket que está a medias.</summary>
/// <param name="PrecioConIva">El que se ha puesto a mano. Null = el de su tarifa.</param>
/// <param name="Descuento">El que se ha puesto a mano, en %. Null = el de su tarifa.</param>
public sealed record LineaAparcada(Guid? ProductoId, string Descripcion, decimal Cantidad, decimal? PrecioConIva = null, decimal? Descuento = null, string? CodigoIva = null);

/// <summary>
/// Un ticket que se deja a medias para atender a otro cliente: lo que lleva, sin número ni efecto en el almacén. Lo recupera cualquiera, desde cualquier
/// puesto de la empresa, y al recuperarlo desaparece.
/// </summary>
public sealed class TicketAparcado : RaizAgregadoEmpresa<Guid>
{
    public const int LongitudMaximaNombre = 80;
    public const int LineasMaximas = 500;

    private TicketAparcado(Guid id, Guid empresaId)
        : base(id, empresaId)
    {
        Nombre = null!;
        AparcadoPorNombre = null!;
    }

    /// <summary>Para reconocerlo: el del cliente, el de la mesa, el de la caja...</summary>
    public string Nombre { get; private set; }

    public Guid? ClienteId { get; private set; }

    public string? ClienteNombre { get; private set; }

    /// <summary>Se le iba a hacer una factura completa.</summary>
    public bool ConFactura { get; private set; }

    public IReadOnlyList<LineaAparcada> Lineas { get; private set; } = [];

    /// <summary>Lo que sumaba al aparcarlo. Al recuperarlo se vuelve a calcular.</summary>
    public decimal Total { get; private set; }

    public DateTimeOffset AparcadoEn { get; private set; }

    public Guid? AparcadoPorId { get; private set; }

    public string AparcadoPorNombre { get; private set; }

    public static Resultado<TicketAparcado> Crear(Guid empresaId, string? nombre, (Guid Id, string Nombre)? cliente, bool conFactura, IReadOnlyList<LineaAparcada> lineas, decimal total, Autor quien, DateTimeOffset ahora)
    {
        ArgumentNullException.ThrowIfNull(lineas);
        ArgumentNullException.ThrowIfNull(quien);
        if (lineas.Count is 0 or > LineasMaximas)
        {
            return Resultado.Fallo<TicketAparcado>(Error.Validacion("ticket.sin_lineas", "El ticket no tiene líneas que guardar."));
        }

        if (lineas.Any(l => l.Cantidad <= 0m || (l.ProductoId is null && string.IsNullOrWhiteSpace(l.Descripcion))))
        {
            return Resultado.Fallo<TicketAparcado>(Error.Validacion("ticket.linea_no_valida", "Indica el artículo y la cantidad de cada línea."));
        }

        var suyo = string.IsNullOrWhiteSpace(nombre) ? cliente?.Nombre ?? $"Ticket de {quien.Nombre}" : nombre.Trim();
        return Resultado.Ok(new TicketAparcado(Guid.NewGuid(), empresaId)
        {
            Nombre = CabeceraPresupuesto.Recortar(suyo, LongitudMaximaNombre)!,
            ClienteId = cliente?.Id,
            ClienteNombre = cliente?.Nombre,
            ConFactura = conFactura,
            Lineas = lineas.Select(l => l with { Descripcion = l.Descripcion?.Trim() ?? string.Empty }).ToList(),
            Total = Redondeo.Dos(total),
            AparcadoEn = ahora,
            AparcadoPorId = quien.Id,
            AparcadoPorNombre = quien.Nombre,
        });
    }
}
