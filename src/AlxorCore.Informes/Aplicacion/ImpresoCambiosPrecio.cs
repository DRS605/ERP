using System.Globalization;
using System.Text;
using AlxorCore.Catalogo.Aplicacion;
using AlxorCore.Catalogo.Dominio;
using AlxorCore.Documentos.Aplicacion;
using AlxorCore.Nucleo.Tiempo;
using static AlxorCore.Informes.Aplicacion.FormatoPrecios;

namespace AlxorCore.Informes.Aplicacion;

/// <summary>Los cambios de precio en papel y en hoja de cálculo.</summary>
public static class ImpresoCambiosPrecio
{
    public static InformePdf Pdf(CambiosPrecioDto datos)
    {
        ArgumentNullException.ThrowIfNull(datos);
        var cambios = datos.Grupos.SelectMany(g => g.Cambios).ToList();
        // Lo que ya dice el grupo o la cabecera no se repite en cada fila.
        var conDe = datos.DeNombre is null && datos.Agrupacion != AgrupacionCambiosPrecio.Origen;
        var conArticulo = datos.Articulo is null && datos.Agrupacion != AgrupacionCambiosPrecio.Articulo;
        var conQuien = datos.Agrupacion != AgrupacionCambiosPrecio.Usuario && cambios.Exists(c => c.Cambio.Usuario is not null);
        List<(InformePdfColumna Columna, Func<CambioPrecioListaDto, string> Valor)> columnas = 
            datos.Agrupacion == AgrupacionCambiosPrecio.Dia ? [(new("Hora", false, 0.6f), c => Cuando(c.Cambio.RegistradoEn, "HH:mm"))] : [(new("Fecha y hora", false, 1.5f), c => Cuando(c.Cambio.RegistradoEn, "dd/MM/yyyy HH:mm"))];
        if (conQuien)
        {
            columnas.Add((new("Usuario", false, 1.2f), c => c.Cambio.Usuario ?? ""));
        }

        if (conArticulo)
        {
            columnas.AddRange([(new("Código", false, 1f), c => c.Cambio.Codigo ?? ""), (new("Artículo", false, 2.3f), c => c.Cambio.Nombre)]);
        }

        if (conDe)
        {
            columnas.Add((new("Precio de", false, 1.7f), c => c.DeNombre));
        }

        columnas.AddRange(
        [
            (new("Vigencia", false, 1.6f), Vale),
            (new("Precio anterior", true, 1.5f), c => EnPalabras(c, c.Cambio.Anterior) ?? "Sin precio"),
            (new("Precio nuevo", true, 1.5f), c => EnPalabras(c, c.Cambio.Nuevo) ?? "Quitado"),
            (new("Variación", true, 0.9f), c => c.Cambio.Variacion is { } v and not 0m ? Porcentaje(v) : ""),
            (new("Origen", false, 1.8f), c => string.Join('\n', new[] { c is { De: OrigenCambioPrecio.Ficha, Cambio.Proceso: ProcesoPrecio.Manual } ? "Ficha" : Proceso(c.Cambio.Proceso), c.Cambio.Detalle }.OfType<string>())),
        ]);

        var filas = new List<IReadOnlyList<string>>();
        var estilos = new List<string>();
        foreach (var g in datos.Grupos)
        {
            if (datos.Agrupacion != AgrupacionCambiosPrecio.Ninguna)
            {
                filas.Add([g.Nombre, .. Enumerable.Repeat("", columnas.Count - 1)]);
                estilos.Add(EstiloFilaInforme.Grupo);
            }

            foreach (var c in g.Cambios)
            {
                filas.Add(columnas.Select(x => x.Valor(c)).ToList());
                estilos.Add("");
            }
        }

        var r = datos.Resumen;
        var cuenta = string.Join(", ", new[] { (r.Suben, "suben"), (r.Bajan, "bajan"), (r.Nuevos, "nuevos"), (r.Quitados, "quitados"), (r.Otros, "otros") }.Where(x => x.Item1 > 0).Select(x => $"{x.Item1} {x.Item2}"));
        string?[] partes = [datos.DeNombre, datos.Articulo, datos.Desde == datos.Hasta ? $"El {Fecha(datos.Desde)}" : $"Del {Fecha(datos.Desde)} al {Fecha(datos.Hasta)}", .. datos.Filtros,
            (datos.Total == 1 ? "1 cambio" : $"{datos.Total} cambios") + (datos.Total == r.Cambios && datos.Total > 1 ? $": {cuenta}" : "")];
        return new InformePdf("Cambios de precio", string.Join(" · ", partes.OfType<string>()), columnas.Select(c => c.Columna).ToList(), filas, null, estilos);
    }

    public static string Csv(CambiosPrecioDto datos)
    {
        ArgumentNullException.ThrowIfNull(datos);
        var sb = new StringBuilder(Fila(["Fecha", "Hora", "Usuario", "Precio de", "Código", "Artículo", "Familia", "Desde", "Hasta", "Cantidad desde", "Divisa", "IVA incluido", "Precio anterior", "Dto. anterior",
            "Unidad anterior", "Precio por anterior", "Precio nuevo", "Dto. nuevo", "Unidad nueva", "Precio por nuevo", "Variación %", "Situación", "Proceso", "Detalle"])).Append('\n');
        foreach (var fila in datos.Grupos.SelectMany(g => g.Cambios))
        {
            var (c, a, n) = (fila.Cambio, fila.Cambio.Anterior, fila.Cambio.Nuevo);
            sb.Append(Fila([c.RegistradoEn.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture), c.RegistradoEn.ToString("HH:mm", CultureInfo.InvariantCulture), c.Usuario, fila.DeNombre, c.Codigo,
                c.Nombre, fila.Familia, Fecha(c.Desde), Fecha(c.Hasta), Num(c.CantidadDesde), fila.Divisa, fila.ConIva ? "Sí" : "No", Base(a), Num(a?.Descuento), a?.Unidad, Num(a?.PrecioPor), Base(n), Num(n?.Descuento),
                n?.Unidad, Num(n?.PrecioPor), Num(c.Variacion), Situacion(fila.Situacion), Proceso(c.Proceso), c.Detalle])).Append('\n');
        }

        return sb.ToString();
    }

    /// <summary>«cambios-precio-20261201-20261222.pdf».</summary>
    public static string NombreArchivo(CambiosPrecioDto datos, string extension)
    {
        ArgumentNullException.ThrowIfNull(datos);
        return string.Create(CultureInfo.InvariantCulture, $"cambios-precio-{datos.Desde:yyyyMMdd}-{datos.Hasta:yyyyMMdd}.{extension}");
    }

    internal static string Proceso(ProcesoPrecio p) => p switch
    {
        ProcesoPrecio.Copia => "Copia",
        ProcesoPrecio.Modificacion => "Modificación de precios",
        ProcesoPrecio.Importacion => "Fichero",
        ProcesoPrecio.Compra => "Al recibir la compra",
        ProcesoPrecio.Componentes => "Por sus componentes",
        _ => "Manual",
    };

    private static string Situacion(SituacionCambioPrecio s) => s switch
    {
        SituacionCambioPrecio.Suben => "Sube",
        SituacionCambioPrecio.Bajan => "Baja",
        SituacionCambioPrecio.Nuevos => "Nuevo",
        SituacionCambioPrecio.Quitados => "Quitado",
        _ => "Otro",
    };

    private static string Cuando(DateTimeOffset d, string formato) => d.ToString(formato, CultureInfo.InvariantCulture);

    private static string Vale(CambioPrecioListaDto fila)
    {
        var c = fila.Cambio;
        var fechas = c switch
        {
            { Desde: null, Hasta: null } => "",
            { Desde: null } => $"Hasta el {Fecha(c.Hasta)}",
            { Hasta: null } => $"Desde el {Fecha(c.Desde)}",
            _ => $"Del {Fecha(c.Desde)} al {Fecha(c.Hasta)}",
        };
        return string.Join('\n', new[] { fechas, c.CantidadDesde > 0m ? $"{Cantidad(c.CantidadDesde)} o más" : "" }.Where(t => t.Length > 0));
    }

    // «24,95 −10 % por caja». El que no tiene precio propio parte del de la ficha o, en uno especial, del de la tarifa.
    private static string? EnPalabras(CambioPrecioListaDto fila, PrecioRegistradoDto? p)
    {
        if (p is null)
        {
            return null;
        }

        var partida = fila.De is OrigenCambioPrecio.Cliente or OrigenCambioPrecio.TipoCliente ? "Tarifa" : "Ficha";
        var precio = p.Precio is { } propio ? Precio(propio) : p.Variacion == 0m ? partida : $"{partida} {(p.Variacion > 0m ? "+" : "−")}{Precio(Math.Abs(p.Variacion))}";
        var descuento = p.Descuento == 0m ? "" : $" {(p.Descuento > 0m ? "−" : "+")}{Cantidad(Math.Abs(p.Descuento))} %";
        var por = p.Precio is null || p.Unidad.Length == 0 ? "" : $"\n{PorUnidad(fila.Divisa, p.PrecioPor, p.Unidad)}";
        return precio + descuento + por;
    }

    private static string Base(PrecioRegistradoDto? p) => p is null ? "" : p.Precio is { } propio ? Num(propio) : p.Variacion == 0m ? "" : (p.Variacion > 0m ? "+" : "") + Num(p.Variacion);
}
