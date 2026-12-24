using AlxorCore.Nucleo.Resultados;

namespace AlxorCore.Nucleo.Aplicacion;

/// <summary>La caja en la que se está vendiendo.</summary>
/// <param name="TurnoId">El que tiene abierto.</param>
/// <param name="Metodos">Con qué se puede cobrar en ella. Vacía = con todo.</param>
public sealed record CajaAbierta(Guid Id, string Nombre, Guid TurnoId, Guid? AlmacenId, Guid? CentroCosteId, string? SerieTickets, string? SerieFacturas, IReadOnlyList<string> Metodos);

/// <summary>
/// Puerto para vender en una caja. Lo implementa Tesorería, que sabe cuáles hay y si están abiertas, y lo consume Facturación al emitir en el mostrador.
/// </summary>
public interface ICajasMostrador
{
    /// <summary>La caja en la que se vende. Null si la empresa no lleva cajas.</summary>
    /// <param name="cajaId">Null = no se ha dicho.</param>
    /// <param name="paraCobrar">Se va a cobrar en ella: no se puede cerrar hasta que quede apuntado. Si no, solo se mira.</param>
    Task<Resultado<CajaAbierta?>> EnAsync(Guid empresaId, Guid? cajaId, bool paraCobrar, CancellationToken ct = default);
}
