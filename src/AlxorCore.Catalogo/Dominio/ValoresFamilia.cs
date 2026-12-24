using AlxorCore.Nucleo.Resultados;

namespace AlxorCore.Catalogo.Dominio;

/// <summary>
/// Lo que una familia propone a sus artículos nuevos. Null = la familia no lo fija y se toma el de la familia de la que
/// cuelga (véase <see cref="Heredar"/>); si nadie lo fija, el de siempre (el IVA general, la unidad de los ajustes…).
/// </summary>
/// <param name="CodigoIva">IVA de venta (p. ej. <c>IVA21</c>).</param>
/// <param name="CodigoIvaCompra">IVA de compra, si no es el de venta.</param>
/// <param name="ProveedorHabitualId">Proveedor al que se le compra normalmente.</param>
/// <param name="MargenObjetivo">Margen que se quiere sobre el precio de venta (%): con el coste, da el PVP propuesto.</param>
/// <param name="PrefijoArticulos">Comienzo de los códigos de sus artículos: el alta sin código toma el siguiente con él («CIT0012»).</param>
/// <param name="Clase">Qué son sus artículos (mercadería, materia prima, servicio…).</param>
/// <param name="Unidad">Unidad base en la que se cuentan.</param>
/// <param name="ControlarStock">Si se llevan existencias.</param>
/// <param name="Seguimiento">Si van por lote o número de serie.</param>
/// <param name="SeVende">Si se ofrecen en los documentos de venta.</param>
/// <param name="SeCompra">Si se ofrecen en los de compra.</param>
/// <param name="CodigoIntrastat">Código de la nomenclatura combinada (8 cifras) o TARIC (10).</param>
/// <param name="PaisOrigen">País de origen (ISO-3166 alfa-2).</param>
/// <param name="VidaUtilDias">Días que duran desde que se fabrican (véase <see cref="ReglasLote"/>).</param>
/// <param name="DiasMinimosVida">Días de vida que les tienen que quedar para servirlos.</param>
/// <param name="SalidaLotes">Qué lote sale antes: el que antes caduca o el que antes entró.</param>
/// <param name="ComisionVenta">Comisión (%) que gana un comercial al vender sus artículos (véase <see cref="Producto.ComisionVenta"/>). No se copia en ellos: manda la que tenga la familia el día de la venta.</param>
public sealed record ValoresFamilia(
    string? CodigoIva = null,
    string? CodigoIvaCompra = null,
    Guid? ProveedorHabitualId = null,
    decimal? MargenObjetivo = null,
    string? PrefijoArticulos = null,
    ClaseArticulo? Clase = null,
    string? Unidad = null,
    bool? ControlarStock = null,
    SeguimientoArticulo? Seguimiento = null,
    bool? SeVende = null,
    bool? SeCompra = null,
    string? CodigoIntrastat = null,
    string? PaisOrigen = null,
    int? VidaUtilDias = null,
    int? DiasMinimosVida = null,
    OrdenSalidaLote? SalidaLotes = null,
    decimal? ComisionVenta = null)
{
    public const int LongitudMaximaPrefijo = 20;
    public const int LongitudMaximaUnidad = 20;

    /// <summary>Limpia los textos y comprueba que los valores son posibles y no se contradicen entre sí.</summary>
    public Resultado<ValoresFamilia> Normalizar()
    {
        var v = this with
        {
            CodigoIva = Limpio(CodigoIva)?.ToUpperInvariant(),
            CodigoIvaCompra = Limpio(CodigoIvaCompra)?.ToUpperInvariant(),
            ProveedorHabitualId = ProveedorHabitualId is { } p && p != Guid.Empty ? p : null,
            MargenObjetivo = MargenObjetivo is { } m ? Math.Round(m, 2, MidpointRounding.AwayFromZero) : null,
            PrefijoArticulos = Limpio(PrefijoArticulos),
            Unidad = Limpio(Unidad),
            CodigoIntrastat = CodigoMercancia.Limpiar(CodigoIntrastat),
            PaisOrigen = Limpio(PaisOrigen)?.ToUpperInvariant(),
            ComisionVenta = ComisionVenta is { } comision ? Math.Round(comision, 2, MidpointRounding.AwayFromZero) : null,
        };
        return v.Fallo() is { } error ? Resultado.Fallo<ValoresFamilia>(error) : Resultado.Ok(v);
    }

    private Error? Fallo()
    {
        if (MargenObjetivo is < 0m or >= 100m)
        {
            return Error.Validacion("familia.margen_no_valido", "El margen objetivo es un porcentaje sobre el precio de venta: de 0 a menos de 100.");
        }

        if (ComisionVenta is < 0m or > 100m)
        {
            return Error.Validacion("familia.comision_no_valida", "La comisión es un porcentaje de la venta: de 0 a 100.");
        }

        if (PrefijoArticulos is { } prefijo)
        {
            if (prefijo.Length > LongitudMaximaPrefijo || prefijo.Any(char.IsControl))
            {
                return Error.Validacion("familia.prefijo_no_valido", $"El prefijo de los artículos admite {LongitudMaximaPrefijo} caracteres como máximo.");
            }

            if (char.IsAsciiDigit(prefijo[^1]))
            {
                return Error.Validacion("familia.prefijo_no_valido", $"El prefijo «{prefijo}» no puede acabar en número: se confundiría con la numeración. Termínalo en letra o guion.");
            }
        }

        if (Clase is { } clase && !Enum.IsDefined(clase))
        {
            return Error.Validacion("familia.clase_no_valida", "La clase de los artículos no es válida.");
        }

        if (Seguimiento is { } seguimiento && !Enum.IsDefined(seguimiento))
        {
            return Error.Validacion("familia.seguimiento_no_valido", "La trazabilidad de los artículos no es válida.");
        }

        if (Unidad is { Length: > LongitudMaximaUnidad })
        {
            return Error.Validacion("familia.unidad_larga", $"La unidad admite {LongitudMaximaUnidad} caracteres como máximo.");
        }

        var conLote = Seguimiento is SeguimientoArticulo.Lote or SeguimientoArticulo.Serie;
        if (Clase == ClaseArticulo.Servicio && (ControlarStock == true || conLote))
        {
            return Error.Validacion("familia.servicio_con_stock", "Los servicios no tienen existencias: quita el control de stock y la trazabilidad, o selecciona otra clase.");
        }

        if (ControlarStock == false && conLote)
        {
            return Error.Validacion("familia.seguimiento_sin_stock", "La gestión por lote o número de serie requiere control de stock.");
        }

        if (ReglasLote.Fallo(VidaUtilDias, DiasMinimosVida) is { } diasNoValidos)
        {
            return diasNoValidos;
        }

        if (SalidaLotes is { } salida && !Enum.IsDefined(salida))
        {
            return Error.Validacion("lote.salida_no_valida", "El orden de salida de los lotes no es válido.");
        }

        if ((ControlarStock == false || Clase == ClaseArticulo.Servicio || Seguimiento == SeguimientoArticulo.Ninguno)
            && (VidaUtilDias is not null || DiasMinimosVida is not null || SalidaLotes is not null))
        {
            return Error.Validacion("familia.reglas_sin_lote", "La vida útil y el orden de salida son para artículos con lote o número de serie.");
        }

        if (CodigoIntrastat is { } nc && !CodigoMercancia.EsValido(nc))
        {
            return Error.Validacion("familia.intrastat_no_valido", "El código Intrastat tiene 8 cifras (nomenclatura combinada) o 10 (TARIC).");
        }

        return PaisOrigen is { } pais && (pais.Length != 2 || !pais.All(char.IsAsciiLetterUpper))
            ? Error.Validacion("familia.pais_no_valido", "El país de origen son las dos letras de su código (ES, PT, MA…).")
            : null;
    }

    /// <summary>
    /// Lo que reciben los artículos de una familia: de cada valor, el de la más cercana que lo fija. <paramref name="rama"/> es
    /// la familia y las de las que cuelga, de abajo arriba. Un servicio no lleva existencias y sin ellas no hay lote, aunque
    /// una familia de más arriba los ponga.
    /// </summary>
    public static ValoresFamilia Heredar(IEnumerable<ValoresFamilia> rama)
    {
        ArgumentNullException.ThrowIfNull(rama);
        var v = rama.Aggregate(new ValoresFamilia(), (a, b) => new ValoresFamilia(
            a.CodigoIva ?? b.CodigoIva,
            a.CodigoIvaCompra ?? b.CodigoIvaCompra,
            a.ProveedorHabitualId ?? b.ProveedorHabitualId,
            a.MargenObjetivo ?? b.MargenObjetivo,
            a.PrefijoArticulos ?? b.PrefijoArticulos,
            a.Clase ?? b.Clase,
            a.Unidad ?? b.Unidad,
            a.ControlarStock ?? b.ControlarStock,
            a.Seguimiento ?? b.Seguimiento,
            a.SeVende ?? b.SeVende,
            a.SeCompra ?? b.SeCompra,
            a.CodigoIntrastat ?? b.CodigoIntrastat,
            a.PaisOrigen ?? b.PaisOrigen,
            a.VidaUtilDias ?? b.VidaUtilDias,
            a.DiasMinimosVida ?? b.DiasMinimosVida,
            a.SalidaLotes ?? b.SalidaLotes,
            a.ComisionVenta ?? b.ComisionVenta));
        if (v.Clase == ClaseArticulo.Servicio)
        {
            v = v with { ControlarStock = false };
        }

        if (v.ControlarStock == false)
        {
            v = v with { Seguimiento = null };
        }

        return v.ControlarStock == false || v.Seguimiento == SeguimientoArticulo.Ninguno
            ? v with { VidaUtilDias = null, DiasMinimosVida = null, SalidaLotes = null }
            : v;
    }

    private static string? Limpio(string? texto) => string.IsNullOrWhiteSpace(texto) ? null : texto.Trim();
}
