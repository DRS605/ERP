using System.Text.RegularExpressions;
using AlxorCore.Documentos.Disenos;
using AlxorCore.Nucleo.Formulas;
using AlxorCore.Nucleo.Resultados;
using QuestPDF.Infrastructure;

namespace AlxorCore.Documentos.Infraestructura.Impresos;

/// <summary>Comprueba un diseño antes de usarlo: sus fórmulas, sus medidas y, en una factura, lo que tiene que llevar siempre.</summary>
internal sealed partial class RevisorDeDisenos
{
    private const int MaximoColumnas = 6;
    private const int MaximoColumnasTabla = 16;
    private const int MaximoDatos = 60;

    private readonly TipoImpreso _tipo;
    private readonly Diseno _diseno;
    private readonly IDiccionarioFormula _campos;
    private readonly IReadOnlyCollection<Guid> _imagenes;
    private readonly List<ReparoDiseno> _reparos = [];

    private RevisorDeDisenos(TipoImpreso tipo, Diseno diseno, IReadOnlyList<CampoPropio> propios, IReadOnlyCollection<Guid> imagenes)
    {
        (_tipo, _diseno, _campos, _imagenes) = (tipo, diseno, CamposDeImpreso.Diccionario(tipo, propios), imagenes);
    }

    public static IReadOnlyList<ReparoDiseno> Revisar(TipoImpreso tipo, Diseno diseno, IReadOnlyList<CampoPropio> propios, IReadOnlyCollection<Guid> imagenes)
    {
        var revisor = new RevisorDeDisenos(tipo, diseno, propios, imagenes);
        revisor.Hoja();
        revisor.Conjunto();
        revisor.Franjas(diseno.Cabecera, enCuerpo: false);
        revisor.Franjas(diseno.Cuerpo, enCuerpo: true);
        revisor.Franjas(diseno.Pie, enCuerpo: false);
        if (tipo == TipoImpreso.Factura)
        {
            revisor.Factura();
        }

        return revisor._reparos;
    }

    public static bool EsColor(string? color) => color is not null && Hexadecimal().IsMatch(color);

    [GeneratedRegex("^#[0-9A-Fa-f]{6}$")]
    private static partial Regex Hexadecimal();

    private void Mal(string? elemento, string mensaje) => _reparos.Add(new(elemento, mensaje));

    /// <summary>Tan mal que no se puede ni dibujar.</summary>
    private void Roto(string? elemento, string mensaje) => _reparos.Add(new(elemento, mensaje) { SinDibujo = true });

    private void Aviso(string? elemento, string mensaje) => _reparos.Add(new(elemento, mensaje, Impide: false));

    private void Entre(string? elemento, string que, decimal? valor, decimal minimo, decimal maximo, string unidad)
    {
        if (valor is { } v && (v < minimo || v > maximo))
        {
            Roto(elemento, $"{que}: entre {minimo:0.##} y {maximo:0.##} {unidad}.");
        }
    }

    private void Hoja()
    {
        var h = _diseno.Hoja;
        if (!Enum.IsDefined(h.Tamano))
        {
            Roto(null, "El tamaño de la hoja no existe.");
        }

        Entre(null, "Margen superior", h.MargenArriba, 4, 60, "mm");
        Entre(null, "Margen inferior", h.MargenAbajo, 4, 60, "mm");
        Entre(null, "Margen izquierdo", h.MargenIzquierda, 4, 60, "mm");
        Entre(null, "Margen derecho", h.MargenDerecha, 4, 60, "mm");
        Entre(null, "Tamaño de letra", h.Letra, 6, 16, "puntos");
        Entre(null, "Separación entre bandas", h.Separacion, 0, 60, "puntos");
        if (!string.IsNullOrWhiteSpace(h.Color) && !EsColor(h.Color))
        {
            Roto(null, "El color del documento no es válido.");
        }

        Texto(null, "Marca de agua", h.MarcaDeAgua, null);
        if (h.MarcaDeAgua is { Length: > 60 })
        {
            Mal(null, "La marca de agua no puede superar 60 caracteres.");
        }
    }

    private void Conjunto()
    {
        var elementos = _diseno.Elementos.ToList();
        if (elementos.Count > Diseno.MaximoElementos || _diseno.Franjas.Count() > Diseno.MaximoElementos)
        {
            Roto(null, $"El diseño no puede superar {Diseno.MaximoElementos} elementos.");
        }

        if (_diseno.Cuerpo.Count == 0)
        {
            Mal(null, "El cuerpo del documento está vacío.");
        }

        foreach (var repetido in elementos.GroupBy(e => e.Id, StringComparer.Ordinal).Where(g => g.Count() > 1))
        {
            Mal(repetido.Key, $"El identificador «{repetido.Key}» está repetido.");
        }

        if (_diseno.Traducciones.Count > 200 || _diseno.Traducciones.Any(t => t.Key.Length > Plantilla.LongitudMaxima || (t.Value?.Count ?? 0) > 10))
        {
            Mal(null, "El diseño no puede superar 200 textos traducidos.");
        }

        foreach (var (texto, suyas) in _diseno.Traducciones)
        {
            // La traducción puede llevar los mismos campos: tiene que poder leerse igual, en la tabla o en el documento.
            foreach (var (idioma, traducida) in suyas ?? new Dictionary<string, string>())
            {
                if (!string.IsNullOrWhiteSpace(traducida) && Plantilla.Leer(traducida, _campos) is { EsFallo: true } mal && Plantilla.Leer(traducida, _campos, CamposDeImpreso.Linea).EsFallo)
                {
                    Mal(null, $"Traducción de «{Recorte(texto)}» ({idioma}): {mal.Error.Mensaje}");
                }
            }
        }
    }

    private void Franjas(IReadOnlyList<Franja> franjas, bool enCuerpo)
    {
        foreach (var franja in franjas)
        {
            var primero = franja.Columnas.SelectMany(c => c.Elementos).FirstOrDefault()?.Id;
            Condicion(primero, "Condición de la banda", franja.Condicion, null);
            Entre(primero, "Separación entre columnas", franja.Hueco, 0, 100, "puntos");
            Entre(primero, "Espacio superior", franja.Antes, 0, 200, "puntos");
            if (franja.Columnas.Count > MaximoColumnas)
            {
                Roto(primero, $"Una banda no puede superar {MaximoColumnas} columnas.");
            }

            foreach (var columna in franja.Columnas)
            {
                var suyo = columna.Elementos.Count > 0 ? columna.Elementos[0].Id : primero;
                Entre(suyo, "Ancho de la columna", columna.AnchoFijo, 5, 280, "mm");
                Entre(suyo, "Proporción de la columna", columna.Ancho, 0.05m, 50, "partes");
                foreach (var elemento in columna.Elementos)
                {
                    Elemento(elemento, enCuerpo);
                }
            }

            foreach (var salto in franja.Columnas.SelectMany(c => c.Elementos).Where(e => e.Tipo == TipoElemento.SaltoPagina))
            {
                if (!enCuerpo || franja.Junta || franja.Columnas.Count > 1 || franja.Columnas[0].Elementos.Count > 1)
                {
                    Roto(salto.Id, "El salto de página ocupa una banda del cuerpo para él solo, sin la opción de no partirla.");
                }
            }
        }
    }

    private void Elemento(Elemento e, bool enCuerpo)
    {
        if (!Enum.IsDefined(e.Tipo))
        {
            Roto(e.Id, "El tipo de elemento no existe.");
            return;
        }

        if (!Admite(_tipo, e.Tipo))
        {
            Mal(e.Id, "Este documento no admite ese elemento.");
        }

        Condicion(e.Id, "Condición", e.Condicion, null);
        Estilo(e);
        Entre(e.Id, "Alto", e.Alto, 1, 250, "mm");
        Entre(e.Id, "Ancho", e.Ancho, 3, 280, "mm");
        Texto(e.Id, "Rótulo", e.Rotulo, null);
        switch (e.Tipo)
        {
            case TipoElemento.Texto:
                Texto(e.Id, "Texto", e.Texto, null, conPagina: true);
                break;
            case TipoElemento.Codigo:
                if (string.IsNullOrWhiteSpace(e.Texto))
                {
                    Mal(e.Id, "El código no tiene dato.");
                }

                Texto(e.Id, "Dato del código", e.Texto, null);
                break;
            case TipoElemento.Firma:
                Texto(e.Id, "Texto de la firma", e.Texto, null);
                break;
            case TipoElemento.Raya:
                Entre(e.Id, "Grosor", e.Grosor, 0.1m, 20, "puntos");
                break;
            case TipoElemento.Imagen when e.ImagenId is { } imagen && !_imagenes.Contains(imagen):
                Mal(e.Id, "La imagen ya no existe.");
                break;
            case TipoElemento.Datos:
                Datos(e);
                break;
            case TipoElemento.Tabla:
                if (!enCuerpo)
                {
                    Roto(e.Id, "Una tabla solo puede ir en el cuerpo del documento.");
                }

                Tabla(e);
                break;
        }
    }

    /// <summary>Si ese documento tiene algo que poner en ese elemento.</summary>
    public static bool Admite(TipoImpreso tipo, TipoElemento elemento) => elemento switch
    {
        TipoElemento.QrTributario or TipoElemento.Avisos or TipoElemento.Contravalor or TipoElemento.Vencimientos or TipoElemento.CuentaCobro => tipo == TipoImpreso.Factura,
        TipoElemento.Impuestos => tipo is not (TipoImpreso.DevolucionVenta or TipoImpreso.DevolucionCompra or TipoImpreso.PeticionOferta),
        TipoElemento.Totales => tipo is not (TipoImpreso.DevolucionVenta or TipoImpreso.PeticionOferta),
        TipoElemento.Menciones => tipo is not (TipoImpreso.DevolucionVenta or TipoImpreso.PedidoCompra or TipoImpreso.AlbaranCompra or TipoImpreso.DevolucionCompra or TipoImpreso.PeticionOferta),
        _ => true,
    };

    private void Estilo(Elemento e)
    {
        var s = e.Estilo;
        Entre(e.Id, "Tamaño de letra", s.Letra, 5, 72, "puntos");
        Entre(e.Id, "Borde", s.Borde, 0, 10, "puntos");
        Entre(e.Id, "Relleno", s.Relleno, 0, 60, "puntos");
        foreach (var (que, color) in new[] { ("Color", s.Color), ("Color de fondo", s.Fondo), ("Color del borde", s.ColorBorde) })
        {
            if (!string.IsNullOrWhiteSpace(color) && color.Trim().ToLowerInvariant() is not ("tinta" or "gris" or "marca" or "rojo") && !EsColor(color.Trim()))
            {
                Roto(e.Id, $"{que}: valor no válido.");
            }
        }

        if (string.IsNullOrWhiteSpace(s.Fondo) && EsColor(s.Color?.Trim()) && PlantillaImpreso.Contraste(Color.FromHex(s.Color!.Trim())) < 2)
        {
            Aviso(e.Id, "El color apenas se lee sobre papel blanco.");
        }
    }

    private void Datos(Elemento e)
    {
        Entre(e.Id, "Datos por fila", e.PorFila, 1, 6, "columnas");
        if (e.Datos.Count is 0 or > MaximoDatos)
        {
            Mal(e.Id, e.Datos.Count == 0 ? "El bloque de datos está vacío." : $"Un bloque de datos no puede superar {MaximoDatos}.");
        }

        foreach (var dato in e.Datos)
        {
            Texto(e.Id, "Rótulo", dato.Rotulo, null);
            Texto(e.Id, $"Dato «{Recorte(dato.Rotulo)}»", dato.Valor, null);
            Condicion(e.Id, $"Condición de «{Recorte(dato.Rotulo)}»", dato.Condicion, null);
        }
    }

    private void Tabla(Elemento e)
    {
        if (!CamposDeImpreso.TablasDe(_tipo).Contains(e.Origen))
        {
            Roto(e.Id, "Este documento no tiene esa tabla.");
            return;
        }

        if (e.Columnas.Count is 0 or > MaximoColumnasTabla)
        {
            Roto(e.Id, e.Columnas.Count == 0 ? "La tabla no tiene columnas." : $"Una tabla no puede superar {MaximoColumnasTabla} columnas.");
        }

        Texto(e.Id, "Grupo", e.Grupo, e.Origen);
        Condicion(e.Id, "Filtro", e.Filtro, e.Origen);
        foreach (var c in e.Columnas)
        {
            var columna = $"Columna «{Recorte(c.Titulo)}»";
            Entre(e.Id, columna, c.Ancho, 10, 600, "puntos");
            Texto(e.Id, columna, c.Titulo, null);
            Condicion(e.Id, $"{columna}, condición", c.Condicion, null);
            Texto(e.Id, $"{columna}, detalle", c.Detalle, e.Origen);
            if (Texto(e.Id, columna, c.Valor, e.Origen) is not { } valor)
            {
                continue;
            }

            if (c.Suma && valor.Unica is not { Tipo: TipoValor.Numero })
            {
                Mal(e.Id, $"{columna}: solo se puede sumar un campo o una fórmula numérica.");
            }

            if (c.Formato is { } formato && (valor.Unica is not { } sola || Formatos.TipoDe(formato) != sola.Tipo))
            {
                Aviso(e.Id, $"{columna}: el formato no corresponde al valor y no se aplica.");
            }
        }

        if (e.Subtotales && (string.IsNullOrWhiteSpace(e.Grupo) || !e.Columnas.Any(c => c.Suma)))
        {
            Aviso(e.Id, "Los subtotales necesitan un grupo y alguna columna con suma.");
        }
    }

    private Plantilla? Texto(string? elemento, string que, string? texto, string? tabla, bool conPagina = false)
    {
        if (string.IsNullOrWhiteSpace(texto))
        {
            return null;
        }

        var leido = Plantilla.Leer(texto, _campos, tabla);
        if (leido.EsFallo)
        {
            Mal(elemento, $"{que}: {leido.Error.Mensaje}");
            return null;
        }

        if (!conPagina && leido.Valor.Campos.Any(EsPagina))
        {
            Mal(elemento, $"{que}: el número de página solo puede ir en un texto.");
        }

        return leido.Valor;
    }

    private void Condicion(string? elemento, string que, string? condicion, string? tabla)
    {
        if (string.IsNullOrWhiteSpace(condicion))
        {
            return;
        }

        Resultado<Formula> leida = Formula.Leer(condicion, _campos, tabla);
        if (leida.EsFallo)
        {
            Mal(elemento, $"{que}: {leida.Error.Mensaje}");
        }
        else if (leida.Valor.Tipo != TipoValor.Logico)
        {
            Mal(elemento, $"{que}: tiene que dar sí o no.");
        }
        else if (leida.Valor.Campos.Any(EsPagina))
        {
            Mal(elemento, $"{que}: el número de página solo puede ir en un texto.");
        }
    }

    private static bool EsPagina(string campo) => campo.Equals("Pagina", StringComparison.OrdinalIgnoreCase) || campo.Equals("Paginas", StringComparison.OrdinalIgnoreCase);

    // ------------------------------------------------------------------------- Lo que lleva toda factura

    /// <summary>
    /// Lo que manda el Reglamento de facturación (RD 1619/2012, arts. 6 y 15) y la Orden HAC/1177/2024. Solo cuenta lo que sale siempre: ni lo que depende de una condición, ni lo
    /// que no se imprime en la primera página.
    /// </summary>
    private void Factura()
    {
        var fijos = _diseno.Cabecera.Concat(_diseno.Pie).Where(f => f.EnPaginas != EnPaginas.Siguientes).Concat(_diseno.Cuerpo)
            .Where(f => string.IsNullOrWhiteSpace(f.Condicion)).SelectMany(f => f.Columnas).SelectMany(c => c.Elementos).Where(e => string.IsNullOrWhiteSpace(e.Condicion)).ToList();
        var campos = fijos.SelectMany(CamposFijos).ToHashSet(StringComparer.OrdinalIgnoreCase);
        bool Hay(TipoElemento tipo) => fijos.Exists(e => e.Tipo == tipo);
        bool Escribe(params string[] suyos) => suyos.All(campos.Contains);
        void Exigir(bool esta, string que)
        {
            if (!esta)
            {
                Mal(null, $"La factura tiene que llevar siempre {que}.");
            }
        }

        Exigir(Hay(TipoElemento.Titulo) || Escribe("Documento", "Numero", "Fecha"), "la clase de documento, el número y la fecha");
        Exigir(Hay(TipoElemento.Emisor) || (Escribe("Empresa.Nombre", "Empresa.Nif") && (Escribe("Empresa.Domicilio") || Escribe("Empresa.Calle", "Empresa.CodigoPostal", "Empresa.Poblacion"))),
            "el nombre, el NIF y el domicilio de la empresa");
        Exigir(Hay(TipoElemento.Cliente) || (Escribe("Cliente.Nombre", "Cliente.Nif") && (Escribe("Cliente.Domicilio") || Escribe("Cliente.Calle", "Cliente.CodigoPostal", "Cliente.Poblacion"))),
            "el nombre, el NIF y el domicilio del cliente");
        Exigir(Escribe("FechaOperacion"), "la fecha de la operación cuando es distinta de la de emisión");
        Exigir(Hay(TipoElemento.Impuestos) || fijos.Exists(EsCuadroCompleto), "la base, el tipo y la cuota de cada impuesto");
        Exigir(Hay(TipoElemento.Totales) || Escribe("Total", "Retencion", "Suplidos"), "las sumas y el total");
        Exigir(Hay(TipoElemento.Avisos), "los datos de la rectificación o de la anulación (elemento «Avisos»)");
        Exigir(Hay(TipoElemento.Menciones), "las menciones fiscales");
        Exigir(Hay(TipoElemento.Contravalor), "el contravalor en euros de las facturas en otra moneda");
        Exigir(fijos.Exists(EsTablaDeLineas), "una tabla con todas las líneas: descripción, cantidad, precio y descuento");
        Qr();
    }

    /// <summary>El código QR de la AEAT va al principio, con sus 32 mm y su leyenda (arts. 20 y 21 de la Orden HAC/1177/2024).</summary>
    private void Qr()
    {
        var columna = _diseno.Cabecera.Where(f => f.EnPaginas != EnPaginas.Siguientes && string.IsNullOrWhiteSpace(f.Condicion)).SelectMany(f => f.Columnas)
            .FirstOrDefault(c => c.Elementos.Any(e => e.Tipo == TipoElemento.QrTributario && string.IsNullOrWhiteSpace(e.Condicion)));
        if (columna is null)
        {
            Mal(null, "La factura tiene que llevar siempre el código QR tributario en la cabecera de la primera página.");
        }
        else if (columna.AnchoFijo is { } fijo && fijo < 34)
        {
            Mal(columna.Elementos.First(e => e.Tipo == TipoElemento.QrTributario).Id, "La columna del código QR tributario mide como mínimo 34 mm.");
        }
    }

    private static bool EsTablaDeLineas(Elemento e)
    {
        if (e.Tipo != TipoElemento.Tabla || e.Origen != CamposDeImpreso.Linea || !string.IsNullOrWhiteSpace(e.Filtro))
        {
            return false;
        }

        var campos = CamposDeTabla(e);
        return campos.Contains("Linea.Descripcion") && campos.Contains("Linea.Cantidad") && (campos.Contains("Linea.PrecioNeto") || (campos.Contains("Linea.Precio") && campos.Contains("Linea.Descuento")));
    }

    private static bool EsCuadroCompleto(Elemento e) =>
        e.Tipo == TipoElemento.Tabla && e.Origen == CamposDeImpreso.Impuesto && string.IsNullOrWhiteSpace(e.Filtro)
        && CamposDeTabla(e).IsSupersetOf(["Impuesto.Base", "Impuesto.Tipo", "Impuesto.Cuota", "Impuesto.TipoRecargo", "Impuesto.CuotaRecargo"]);

    /// <summary>La columna del descuento puede salir solo cuando lo hay.</summary>
    private static HashSet<string> CamposDeTabla(Elemento e) =>
        e.Columnas.Where(c => string.IsNullOrWhiteSpace(c.Condicion) || c.Condicion.Trim().TrimStart('=').Trim().Equals("HayDescuentos", StringComparison.OrdinalIgnoreCase))
            .SelectMany(c => Sueltos(c.Valor).Concat(Sueltos(c.Detalle))).ToHashSet(StringComparer.OrdinalIgnoreCase);

    private static IEnumerable<string> CamposFijos(Elemento e) => e.Tipo switch
    {
        TipoElemento.Texto => Sueltos(e.Texto),
        TipoElemento.Datos => e.Datos.Where(d => string.IsNullOrWhiteSpace(d.Condicion)).SelectMany(d => Sueltos(d.Valor)),
        _ => [],
    };

    /// <summary>Los campos que se escriben tal cual. Uno dentro de una fórmula puede no salir.</summary>
    private static IEnumerable<string> Sueltos(string? texto) => string.IsNullOrEmpty(texto) ? [] : Solos().Matches(texto).Select(m => m.Groups[1].Value);

    [GeneratedRegex(@"\{\s*([\p{L}][\p{L}\p{N}_.]*)\s*\}")]
    private static partial Regex Solos();

    private static string Recorte(string? texto) => texto is { Length: > 40 } ? texto[..40] + "…" : texto ?? string.Empty;
}
