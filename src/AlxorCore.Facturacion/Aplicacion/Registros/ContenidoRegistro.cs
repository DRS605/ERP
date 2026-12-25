using AlxorCore.Catalogo.Aplicacion;
using AlxorCore.Catalogo.Dominio;
using AlxorCore.Facturacion.Dominio;
using AlxorCore.Nucleo.Comun;
using AlxorCore.Organizacion.Aplicacion.Modelos;
using RegimenEmpresa = AlxorCore.Organizacion.Dominio.RegimenIva;

namespace AlxorCore.Facturacion.Aplicacion;

/// <summary>Pasa una factura al contenido de su registro de alta: la clave con la que se declara, el destinatario, el desglose y los totales.</summary>
internal static class ContenidoRegistro
{
    public const int LongitudMaximaNombre = 120;
    public const int LongitudMaximaDescripcion = 500;

    /// <param name="tipos">Los tipos de IVA de sus líneas, por su código.</param>
    public static AltaRegistro De(Factura f, EmpresaDto emisor, IReadOnlyDictionary<string, IvaResuelto> tipos)
    {
        var destinatario = Destinatario(f);
        var (tipo, sinIdentificar) = Tipo(f.CodigoTipo, destinatario is not null);
        var partes = Partes(f, emisor, tipos);
        var desglose = partes
            .GroupBy(p => (p.Impuesto, p.Clave, p.Tipo, p.TipoRecargo))
            .Select(g => new DetalleDesglose(g.Key.Impuesto, g.Key.Clave.Regimen, g.Key.Clave.Calificacion, g.Sum(p => p.Base), g.Key.Tipo,
                g.Key.Tipo is null ? null : g.Sum(p => p.Cuota), g.Key.TipoRecargo, g.Key.TipoRecargo is null ? null : g.Sum(p => p.Recargo)))
            .ToList();
        var cuota = partes.Sum(p => p.Cuota + p.Recargo);
        var rectificacion = RectificacionDto.De(f);
        return new AltaRegistro(new IdFactura(emisor.Nif, f.NumeroCompleto, f.FechaEmision), Nombre(emisor.RazonSocial), tipo, Descripcion(f), desglose, cuota, partes.Sum(p => p.Importe) + cuota)
        {
            Destinatario = tipo is "F2" or "R5" ? null : destinatario,
            SinIdentificar = sinIdentificar,
            FechaOperacion = f.FechaOperacion == f.FechaEmision ? null : f.FechaOperacion,
            TipoRectificativa = rectificacion is null ? null : rectificacion.Metodo == MetodoRectificacion.Sustitucion ? "S" : "I",
            Rectificadas = [.. (rectificacion?.Facturas ?? []).Select(x => new IdFactura(emisor.Nif, x.Numero, x.Fecha))],
            Rectificado = rectificacion is { Metodo: MetodoRectificacion.Sustitucion, Antes: var antes }
                ? new ImporteRectificado(antes.Base, antes.Iva, antes.Recargo == 0m ? null : antes.Recargo) : null,
            Sustituidas = [.. f.Canjeados.Select(t => new IdFactura(emisor.Nif, t.Numero, t.Fecha))],
        };
    }

    /// <summary>
    /// Una factura completa a quien no está obligado a dar su NIF se declara como las simplificadas, con la marca del artículo 6.1.d (AEAT, preguntas
    /// frecuentes de VERI*FACTU, tipos de factura), y su rectificativa, con la clave de las de aquellas.
    /// </summary>
    private static (string Tipo, bool SinIdentificar) Tipo(string codigo, bool identificado) => codigo switch
    {
        "F1" when !identificado => ("F2", true),
        "R1" or "R4" when !identificado => ("R5", true),
        _ => (codigo, false),
    };

    private static DestinatarioRegistro? Destinatario(Factura f)
    {
        if (IdentificacionDocumento.De(f.ClienteNif, f.Pais) is not { } id)
        {
            return null;
        }

        var nombre = Nombre(f.ClienteNombre);
        return id.Pais is null ? new DestinatarioRegistro(nombre, id.Numero)
            // El país de un NIF-IVA ya son sus dos primeras letras: si no coincide con ellas (Grecia es EL en el NIF-IVA y GR en lo demás), no se pone.
            : new DestinatarioRegistro(nombre, null, id.Tipo == TipoIdentificacion.NifIva && !id.Numero.StartsWith(id.Pais, StringComparison.Ordinal) ? null : id.Pais, id.ClaveAeat, id.Numero);
    }

    /// <summary>Lo que declara cada línea. <c>Importe</c> es lo que cuenta en el total aunque la base vaya a cero.</summary>
    private sealed record Parte(string Impuesto, ClaveDeclaracion Clave, decimal Base, decimal? Tipo, decimal Cuota, decimal? TipoRecargo, decimal Recargo, decimal Importe);

    private static List<Parte> Partes(Factura f, EmpresaDto emisor, IReadOnlyDictionary<string, IvaResuelto> tipos)
    {
        var suyo = Territorio(emisor.Pais, emisor.CodigoPostal);
        var enOtroTerritorio = (string.IsNullOrWhiteSpace(f.Pais) || DomicilioEnLineas.EsEspana(f.Pais)) && Territorio(f.Pais, f.ClienteCodigoPostal) != suyo;
        var enRecargo = emisor.RegimenIva == RegimenEmpresa.RecargoEquivalencia;

        // Los portes, los descuentos y el impuesto de los envases se declaran con lo que se vende.
        var principales = f.Lineas.Where(l => !EsAccesoria(l)).ToList();
        var soloServicios = principales.Count > 0 && principales.TrueForAll(l => l.EsServicio);
        return f.Lineas.Select(l =>
        {
            var iva = tipos.GetValueOrDefault(l.CodigoIva);
            var clase = iva?.Clase ?? (Impuesto.EsIgic(l.CodigoIva) ? ClaseIva.Igic : l.PorcentajeIva > 0m ? ClaseIva.Ordinario : ClaseIva.Exento);
            var servicio = EsAccesoria(l) ? soloServicios : l.EsServicio;
            var clave = clase == ClaseIva.Exportacion && servicio && enOtroTerritorio && iva is not { ClaveRegimen: not null } and not { Calificacion: not null }
                ? new ClaveDeclaracion("08", "N2") // un servicio que se localiza en Canarias, Ceuta o Melilla (o, desde allí, en la península)
                : ClavesDeclaracion.De(clase, iva?.ClaveRegimen, iva?.Calificacion, servicio, enRecargo);
            var impuesto = clase == ClaseIva.Igic ? "03" : clase.Repercute() ? "01" : suyo;
            if (clave.Calificacion == "S1" && clase.Repercute())
            {
                return new Parte(impuesto, clave, l.Base, l.PorcentajeIva, l.CuotaIva, l.PorcentajeRecargo == 0m ? null : l.PorcentajeRecargo, l.CuotaRecargo, l.Base);
            }

            // En los regímenes que gravan el margen la factura no lleva la base ni la cuota: van a cero, y el total es el de la factura.
            return clave.Calificacion switch
            {
                "S1" => new Parte(impuesto, clave, 0m, 0m, 0m, null, 0m, l.Base),
                "S2" => new Parte(impuesto, clave, l.Base, 0m, 0m, null, 0m, l.Base),
                _ => new Parte(impuesto, clave, l.Base, null, 0m, null, 0m, l.Base),
            };
        }).ToList();
    }

    private static bool EsAccesoria(LineaFactura l) => l.CalculoCargo is not null || l.EsImpuestoPlastico;

    /// <summary>El impuesto de un domicilio español: 01 (IVA), 02 (IPSI, Ceuta y Melilla) o 03 (IGIC, Canarias).</summary>
    private static string Territorio(string? pais, string? codigoPostal)
    {
        var cp = codigoPostal?.Trim() ?? string.Empty;
        return !(string.IsNullOrWhiteSpace(pais) || DomicilioEnLineas.EsEspana(pais)) || cp.Length < 2 ? "01" : cp[..2] switch
        {
            "35" or "38" => "03",
            "51" or "52" => "02",
            _ => "01",
        };
    }

    private static string Descripcion(Factura f)
    {
        var texto = Texto(string.Join("; ", f.Lineas.Select(l => l.Descripcion.Trim()).Distinct(StringComparer.OrdinalIgnoreCase)));
        return texto.Length > 0 ? texto : f.NumeroCompleto;
    }

    /// <summary>Una descripción de la operación como la admite la AEAT.</summary>
    public static string Texto(string texto) =>
        Limpiar(texto, c => c switch { '"' => '”', '\'' => '’', '<' => '‹', '>' => '›', '=' => '-', _ => c }, LongitudMaximaDescripcion);

    /// <summary>Un nombre como lo admite la AEAT: sin &lt; &gt; " ' =.</summary>
    public static string Nombre(string nombre) => Limpiar(nombre, c => c is '"' or '\'' or '<' or '>' or '=' ? ' ' : c, LongitudMaximaNombre);

    private static string Limpiar(string texto, Func<char, char> cambiar, int maximo)
    {
        var palabras = new string(texto.Select(c => char.IsControl(c) ? ' ' : cambiar(c)).ToArray()).Split(' ', StringSplitOptions.RemoveEmptyEntries);
        var limpio = string.Join(' ', palabras);
        if (limpio.Length <= maximo)
        {
            return limpio;
        }

        // Sin partir un carácter que ocupe dos.
        return limpio[..(char.IsHighSurrogate(limpio[maximo - 1]) ? maximo - 1 : maximo)].TrimEnd();
    }
}
