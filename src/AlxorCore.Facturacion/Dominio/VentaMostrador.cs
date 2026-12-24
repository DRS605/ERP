using System.Text.Json.Serialization;
using AlxorCore.Nucleo.Comun;
using AlxorCore.Nucleo.Resultados;

namespace AlxorCore.Facturacion.Dominio;

/// <summary>Con qué se ha pagado en el mostrador, y cuánto.</summary>
/// <param name="Metodo">Efectivo, tarjeta, Bizum...</param>
/// <param name="Importe">Lo que se queda la empresa.</param>
/// <param name="Entregado">Lo que ha dado el cliente, si es más. Null = justo.</param>
public sealed record CobroMostrador(string Metodo, decimal Importe, decimal? Entregado = null)
{
    public const int LongitudMaximaMetodo = 40;

    /// <summary>Con lo que se suele pagar en un mostrador, por orden de uso.</summary>
    public static readonly IReadOnlyList<string> Habituales = [Efectivo, "Tarjeta", Bizum, "Transferencia", "Cheque"];

    public const string Efectivo = LimiteEfectivo.Metodo;
    private const string Bizum = "Bizum";

    /// <summary>Lo que se le devuelve.</summary>
    [JsonIgnore]
    public decimal Cambio => Entregado is { } dado && dado > Importe ? dado - Importe : 0m;

    /// <summary>Dentro de una frase: «con tarjeta», «en efectivo».</summary>
    public static string EnFrase(string metodo)
    {
        ArgumentNullException.ThrowIfNull(metodo);
        return metodo == Bizum ? metodo : metodo.ToLowerInvariant();
    }
}

/// <summary>Una venta hecha en el mostrador: a qué hora, quién atendió y cómo se pagó.</summary>
/// <param name="Pendiente">Lo que ha quedado a deber el cliente.</param>
/// <param name="Caja">En qué caja. Null si la empresa no las lleva.</param>
/// <param name="TurnoCajaId">El turno que tenía abierto.</param>
public sealed record VentaMostrador(TimeOnly Hora, string? Atendio, IReadOnlyList<CobroMostrador> Cobros, decimal Pendiente = 0m, string? Caja = null, Guid? TurnoCajaId = null)
{
    /// <summary>Más formas de pagar un solo ticket es que algo está mal escrito.</summary>
    public const int CobrosMaximos = 10;

    [JsonIgnore]
    public decimal Cobrado => Cobros.Sum(c => c.Importe);

    /// <summary>Con qué se pagó: «Efectivo», «Tarjeta y efectivo». Null si no se pagó nada.</summary>
    [JsonIgnore]
    public string? Metodos => Cobros.Select(c => c.Metodo).Distinct(StringComparer.OrdinalIgnoreCase).ToList() switch
    {
        [] => null,
        [var uno] => uno,
        [.. var antes, var ultimo] => $"{string.Join(", ", antes)} y {CobroMostrador.EnFrase(ultimo)}",
    };

    /// <summary>Comprueba los cobros con lo que suma la venta: entre todos, el total; menos, solo si se sabe quién lo debe; más, nunca.</summary>
    /// <param name="sabemosQuien">El cliente está identificado: puede dejar algo a deber.</param>
    public static Resultado<VentaMostrador> Crear(TimeOnly hora, string? atendio, IReadOnlyList<CobroMostrador> cobros, decimal total, bool sabemosQuien)
    {
        ArgumentNullException.ThrowIfNull(cobros);
        if (cobros.Count > CobrosMaximos)
        {
            return Fallo("ticket.demasiados_cobros", $"Un ticket no se puede pagar de más de {CobrosMaximos} maneras.");
        }

        var suyos = new List<CobroMostrador>(cobros.Count);
        foreach (var cobro in cobros)
        {
            var metodo = cobro.Metodo?.Trim() ?? string.Empty;
            var importe = Redondeo.Dos(cobro.Importe);
            var entregado = cobro.Entregado is { } dado ? Redondeo.Dos(dado) : (decimal?)null;
            if (metodo.Length is 0 or > CobroMostrador.LongitudMaximaMetodo)
            {
                return Fallo("ticket.cobro_sin_metodo", "Indica la forma de pago de cada importe.");
            }

            if (importe <= 0m)
            {
                return Fallo("ticket.cobro_no_valido", $"El importe pagado con {CobroMostrador.EnFrase(metodo)} debe ser mayor que cero.");
            }

            if (entregado < importe)
            {
                return Fallo("ticket.entregado_corto", $"Con {Redondeo.Formatear(entregado.Value)} € no llega para cobrar {Redondeo.Formatear(importe)} € con {CobroMostrador.EnFrase(metodo)}.");
            }

            suyos.Add(new CobroMostrador(metodo, importe, entregado > importe ? entregado : null));
        }

        var pendiente = total - suyos.Sum(c => c.Importe);
        return pendiente < 0m ? Fallo("ticket.cobro_excedido", $"Se cobra de más: suma {Redondeo.Formatear(total)} € y se cobran {Redondeo.Formatear(total - pendiente)} €.")
            : pendiente > 0m && !sabemosQuien ? Fallo("ticket.sin_cobrar", $"Faltan {Redondeo.Formatear(pendiente)} € por cobrar. Para dejarlos pendientes, identifica al cliente.")
            : Resultado.Ok(new VentaMostrador(new TimeOnly(hora.Hour, hora.Minute, hora.Second), string.IsNullOrWhiteSpace(atendio) ? null : atendio.Trim(), suyos, pendiente));

        static Resultado<VentaMostrador> Fallo(string codigo, string mensaje) => Resultado.Fallo<VentaMostrador>(Error.Validacion(codigo, mensaje));
    }
}
