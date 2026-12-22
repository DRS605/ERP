using System.Globalization;
using AlxorCore.Nucleo.Tiempo;

namespace AlxorCore.Catalogo.Dominio;

/// <summary>Lo que se puede llevar de una familia a los artículos que ya tiene.</summary>
public enum ValorDeFamilia
{
    IvaVenta = 1,
    IvaCompra = 2,
    Proveedor = 3,
    Clase = 4,
    ControlStock = 5,
    Trazabilidad = 6,
    SeVende = 7,
    SeCompra = 8,
    Intrastat = 9,
    PaisOrigen = 10,
    VidaUtil = 11,
    DiasMinimosVida = 12,
    SalidaLotes = 13,
}

/// <summary>Un valor del artículo que cambia al ponerle el de su familia; los dos, como se guardan (vacío = no tenía).</summary>
public sealed record CambioDeFamilia(ValorDeFamilia Valor, string? Antes, string? Despues);

public sealed partial class Producto
{
    /// <summary>
    /// Qué cambiaría en el artículo al ponerle los valores <paramref name="cuales"/> de su familia. Lo que la familia no fija
    /// no cambia, y lo que puede estar vacío en el artículo (IVA de compra, proveedor, código Intrastat, país, días de los lotes) solo se cambia
    /// si lo está, salvo que se quiera <paramref name="sobrescribir"/>.
    /// </summary>
    public IReadOnlyList<CambioDeFamilia> CambiosDeFamilia(ValoresFamilia valores, IReadOnlyCollection<ValorDeFamilia> cuales, bool sobrescribir)
    {
        ArgumentNullException.ThrowIfNull(valores);
        ArgumentNullException.ThrowIfNull(cuales);
        var cambios = new List<CambioDeFamilia>();
        void Mirar(ValorDeFamilia cual, string? antes, string? despues, bool puedeFaltar)
        {
            if (cuales.Contains(cual) && despues is not null && !string.Equals(antes, despues, StringComparison.OrdinalIgnoreCase)
                && (sobrescribir || !puedeFaltar || string.IsNullOrEmpty(antes)))
            {
                cambios.Add(new CambioDeFamilia(cual, antes, despues));
            }
        }

        Mirar(ValorDeFamilia.IvaVenta, CodigoIva, valores.CodigoIva, false);
        Mirar(ValorDeFamilia.IvaCompra, CodigoIvaCompra, valores.CodigoIvaCompra, true);
        Mirar(ValorDeFamilia.Proveedor, ProveedorHabitualId?.ToString(), valores.ProveedorHabitualId?.ToString(), true);
        Mirar(ValorDeFamilia.Clase, Clase.ToString(), valores.Clase?.ToString(), false);
        // Un artículo que es un servicio no pasa a llevar existencias porque las lleve su familia.
        var servicio = (cuales.Contains(ValorDeFamilia.Clase) ? valores.Clase ?? Clase : Clase) == ClaseArticulo.Servicio;
        var conStock = !servicio && (cuales.Contains(ValorDeFamilia.ControlStock) ? valores.ControlarStock ?? ControlarStock : ControlarStock);
        Mirar(ValorDeFamilia.ControlStock, ControlarStock.ToString(), valores.ControlarStock is null ? null : conStock.ToString(), false);
        Mirar(ValorDeFamilia.Trazabilidad, Seguimiento.ToString(), conStock ? valores.Seguimiento?.ToString() : null, false);
        Mirar(ValorDeFamilia.SeVende, SeVende.ToString(), valores.SeVende?.ToString(), false);
        Mirar(ValorDeFamilia.SeCompra, SeCompra.ToString(), valores.SeCompra?.ToString(), false);
        Mirar(ValorDeFamilia.Intrastat, CodigoIntrastat, servicio ? null : valores.CodigoIntrastat, true);
        Mirar(ValorDeFamilia.PaisOrigen, PaisOrigen, servicio ? null : valores.PaisOrigen, true);

        // Los días y el orden de salida de los lotes son de los que llevan lote (o lo van a llevar con estos cambios).
        var trazabilidad = cuales.Contains(ValorDeFamilia.Trazabilidad) ? valores.Seguimiento ?? Seguimiento : Seguimiento;
        if (conStock && trazabilidad != SeguimientoArticulo.Ninguno)
        {
            Mirar(ValorDeFamilia.VidaUtil, Texto(VidaUtilDias), Texto(valores.VidaUtilDias), true);
            var vida = cambios.Exists(c => c.Valor == ValorDeFamilia.VidaUtil) ? valores.VidaUtilDias : VidaUtilDias;
            if (ReglasLote.Fallo(vida, valores.DiasMinimosVida) is null)
            {
                Mirar(ValorDeFamilia.DiasMinimosVida, Texto(DiasMinimosVida), Texto(valores.DiasMinimosVida), true);
            }

            Mirar(ValorDeFamilia.SalidaLotes, SalidaLotes.ToString(), valores.SalidaLotes?.ToString(), false);
        }

        return cambios;

        static string? Texto(int? dias) => dias?.ToString(CultureInfo.InvariantCulture);
    }

    /// <summary>Pone en el artículo los cambios calculados con <see cref="CambiosDeFamilia"/>.</summary>
    public void PonerDeFamilia(IReadOnlyList<CambioDeFamilia> cambios, IReloj reloj)
    {
        ArgumentNullException.ThrowIfNull(cambios);
        ArgumentNullException.ThrowIfNull(reloj);
        foreach (var c in cambios)
        {
            var valor = c.Despues!;
            switch (c.Valor)
            {
                case ValorDeFamilia.IvaVenta: CodigoIva = valor; break;
                case ValorDeFamilia.IvaCompra: CodigoIvaCompra = valor; break;
                case ValorDeFamilia.Proveedor: ProveedorHabitualId = Guid.Parse(valor); break;
                case ValorDeFamilia.Clase:
                    Clase = Enum.Parse<ClaseArticulo>(valor);
                    Tipo = TipoPorClase(Clase);
                    break;
                case ValorDeFamilia.ControlStock:
                    ControlarStock = bool.Parse(valor);
                    Seguimiento = ControlarStock ? Seguimiento : SeguimientoArticulo.Ninguno;
                    break;
                case ValorDeFamilia.Trazabilidad: Seguimiento = Enum.Parse<SeguimientoArticulo>(valor); break;
                case ValorDeFamilia.SeVende: SeVende = bool.Parse(valor); break;
                case ValorDeFamilia.SeCompra: SeCompra = bool.Parse(valor); break;
                case ValorDeFamilia.Intrastat: CodigoIntrastat = valor; break;
                case ValorDeFamilia.PaisOrigen: PaisOrigen = valor; break;
                case ValorDeFamilia.VidaUtil: VidaUtilDias = int.Parse(valor, CultureInfo.InvariantCulture); break;
                case ValorDeFamilia.DiasMinimosVida: DiasMinimosVida = int.Parse(valor, CultureInfo.InvariantCulture); break;
                case ValorDeFamilia.SalidaLotes: SalidaLotes = Enum.Parse<OrdenSalidaLote>(valor); break;
                default: throw new ArgumentOutOfRangeException(nameof(cambios), c.Valor, "Valor de familia no previsto.");
            }
        }

        if (!RequiereLoteOSerie)
        {
            QuitarReglasLote();
        }

        if (cambios.Count > 0)
        {
            ActualizadoEn = reloj.AhoraUtc;
        }
    }

    /// <summary>Pasa el artículo a otra familia del catálogo.</summary>
    public void CambiarFamilia(Guid familiaId, string nombre, IReloj reloj)
    {
        ArgumentNullException.ThrowIfNull(reloj);
        EstablecerFamiliaId(familiaId, nombre);
        ActualizadoEn = reloj.AhoraUtc;
    }
}
